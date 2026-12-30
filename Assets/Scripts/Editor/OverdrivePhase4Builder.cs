using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Overdrive.Car;
using Overdrive.CameraSystem;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.Map;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Non-destructive Phase 4 OpenWorld builder.
    /// Reads Blender-split working chunks from Assets/Models/WorkingCopies/MapSplit/ (gitignored).
    /// Never modifies original Assets/Models/map.glb or car.glb.
    /// </summary>
    public static class OverdrivePhase4Builder
    {
        private const string SplitDir = "Assets/Models/WorkingCopies/MapSplit";
        private const string ChunkPrefabDir = "Assets/Prefabs/MapChunks";
        private const string MapMatDir = "Assets/Materials/Map";
        private const string MapSoPath = "Assets/ScriptableObjects/Map/OpenWorld_RespawnPaths.asset";
        private const string OpenWorldMapTexPath = "Assets/Textures/Minimap/OpenWorld_Map.png";
        private const string OpenWorldScenePath = "Assets/Scenes/OpenWorld.unity";
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";

        [Serializable]
        private class ManifestChunk
        {
            public string name;
            public string file;
            public int cx;
            public int cz;
            public float centerX;
            public float centerZ;
            public int tris;
            public long bytes;
        }

        [Serializable]
        private class ManifestSpawn
        {
            public float x, y, z, fx, fz;
        }

        [Serializable]
        private class MapManifest
        {
            public float chunkSize;
            public float worldMinX, worldMaxX, worldMinZ, worldMaxZ;
            public ManifestSpawn spawn;
            public float oceanY;
            public ManifestChunk[] chunks;
        }

        [Serializable]
        private class RawRoadList
        {
            public ManifestSpawn[] items;
        }

        [MenuItem("Overdrive/Build Phase 4 (Open World Chunks & Minimap)")]
        public static void BuildPhase4()
        {
            try
            {
                string manifestPath = Path.Combine(SplitDir, "map_manifest.json");
                if (!File.Exists(manifestPath))
                    throw new FileNotFoundException($"Missing {manifestPath}. Run Blender map split first.");

                EnsureDirs();
                AssetDatabase.Refresh();

                var manifest = JsonUtility.FromJson<MapManifest>(File.ReadAllText(manifestPath));
                var respawnData = CreateRespawnAsset();

                // Build chunk prefabs with combined meshes, Cutout vegetation, colliders, surface tags & water triggers
                var matCache = new Dictionary<Material, Material>();
                var entries = new List<MapChunkEntry>();

                foreach (var mc in manifest.chunks)
                {
                    string glbPath = $"{SplitDir}/{mc.file}";
                    var glbAsset = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
                    if (glbAsset == null)
                    {
                        Debug.LogWarning($"[Overdrive] Chunk GLB not imported yet: {glbPath}");
                        continue;
                    }

                    var prefab = BuildChunkPrefab(mc, glbAsset, respawnData, matCache);
                    entries.Add(new MapChunkEntry
                    {
                        Name = mc.name,
                        Center = new Vector3(mc.centerX, 0f, mc.centerZ),
                        Prefab = prefab
                    });
                }

                // Configure real top-down minimap sprite
                var mapSpr = ConfigureSprite(OpenWorldMapTexPath);

                // Assemble OpenWorld.unity
                BuildOpenWorldScene(manifest, entries.ToArray(), respawnData, mapSpr);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"[Overdrive] Phase 4 complete: {entries.Count} chunk prefabs, {respawnData.Points.Length} respawn points, saved {OpenWorldScenePath}!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Phase 4 build failed: " + ex);
                throw;
            }
        }

        private static void EnsureDirs()
        {
            string[] dirs = { ChunkPrefabDir, MapMatDir, "Assets/ScriptableObjects/Map", "Assets/Scenes" };
            foreach (var d in dirs)
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
        }

        private static RespawnPathDataSO CreateRespawnAsset()
        {
            string jsonPath = Path.Combine(SplitDir, "roads_respawn.json");
            var points = new List<RoadRespawnPoint>();
            if (File.Exists(jsonPath))
            {
                string wrapped = "{\"items\":" + File.ReadAllText(jsonPath) + "}";
                var raw = JsonUtility.FromJson<RawRoadList>(wrapped);
                if (raw?.items != null)
                {
                    foreach (var p in raw.items)
                    {
                        points.Add(new RoadRespawnPoint
                        {
                            Position = new Vector3(p.x, p.y, p.z),
                            Forward = new Vector3(p.fx, 0f, p.fz)
                        });
                    }
                }
            }

            var existing = AssetDatabase.LoadAssetAtPath<RespawnPathDataSO>(MapSoPath);
            if (existing == null)
            {
                existing = ScriptableObject.CreateInstance<RespawnPathDataSO>();
                AssetDatabase.CreateAsset(existing, MapSoPath);
            }
            existing.Points = points.ToArray();
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static GameObject BuildChunkPrefab(
            ManifestChunk mc,
            GameObject glbAsset,
            RespawnPathDataSO respawnData,
            Dictionary<Material, Material> matCache)
        {
            var tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(tempScene);
            try
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(glbAsset);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = mc.name;

                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    string nm = mr.name;
                    bool isVeg = nm.Contains("__Vegetation__");
                    bool isWater = nm.Contains("__Water__");
                    bool isRoad = nm.Contains("__Road__");
                    bool isDirt = nm.Contains("__Dirt__");

                    // Remap material to editable URP copy (Cutout for vegetation, back-face cull for opaque, GPU Instancing ON)
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null) continue;
                        mats[i] = GetOptimizedMapMaterial(mats[i], isVeg, isWater, matCache);
                    }
                    mr.sharedMaterials = mats;

                    if (isVeg)
                    {
                        // No collider on foliage; disable shadow casting to massively boost Ryzen/Intel UHD 620 FPS!
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = true;
                        continue;
                    }

                    if (isWater)
                    {
                        var col = mr.gameObject.AddComponent<MeshCollider>();
                        col.sharedMesh = mf.sharedMesh;
                        col.convex = true;
                        col.isTrigger = true;
                        mr.gameObject.AddComponent<WaterRespawnTrigger>().Configure(respawnData, null, null, false);
                        continue;
                    }

                    // Solid ground, roads, bridges, cliffs, buildings
                    var mcCol = mr.gameObject.AddComponent<MeshCollider>();
                    mcCol.sharedMesh = mf.sharedMesh;

                    var tag = mr.gameObject.AddComponent<SurfaceTag>();
                    if (isRoad) tag.SurfaceType = SurfaceType.Road;
                    else if (isDirt) tag.SurfaceType = SurfaceType.Dirt;
                    else if (nm.Contains("__GroundBlocks__")) tag.SurfaceType = SurfaceType.Grass;
                    else tag.SurfaceType = SurfaceType.Road;
                }

                string outPath = $"{ChunkPrefabDir}/{mc.name}.prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, outPath);
                return prefab;
            }
            finally
            {
                EditorSceneManager.CloseScene(tempScene, true);
            }
        }

        private static Material GetOptimizedMapMaterial(Material src, bool isVeg, bool isWater, Dictionary<Material, Material> cache)
        {
            if (cache.TryGetValue(src, out var cached)) return cached;

            string safe = src.name;
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            safe = safe.Replace(' ', '_').Replace(':', '_');
            if (isVeg) safe += "_Cutout";

            string path = $"{MapMatDir}/{safe}.mat";
            var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (copy == null)
            {
                copy = new Material(src);
                copy.name = safe;
                copy.enableInstancing = true;

                if (isVeg)
                {
                    // Switch BLEND -> Alpha-Clipped Cutout (huge overdraw & sorting speedup!)
                    if (copy.HasProperty("_Surface")) copy.SetFloat("_Surface", 0f);
                    if (copy.HasProperty("_AlphaClip")) copy.SetFloat("_AlphaClip", 1f);
                    if (copy.HasProperty("_Cutoff")) copy.SetFloat("_Cutoff", 0.42f);
                    copy.EnableKeyword("_ALPHATEST_ON");
                    copy.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    copy.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
                else if (isWater)
                {
                    if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", new Color(0.08f, 0.24f, 0.40f, 0.92f));
                    if (copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", 0.92f);
                }
                else
                {
                    // Disable double-sided rendering on opaque buildings/roads
                    if (copy.HasProperty("_Cull"))
                        copy.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
                }

                AssetDatabase.CreateAsset(copy, path);
            }
            cache[src] = copy;
            return copy;
        }

        private static void BuildOpenWorldScene(
            MapManifest manifest,
            MapChunkEntry[] entries,
            RespawnPathDataSO respawnData,
            Sprite mapSpr)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Sun Light & Sky
            var sunGo = new GameObject("Sun Light");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.color = new Color(1.0f, 0.96f, 0.89f);
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            RenderSettings.sun = sun;

            // Spawn Car cleanly on central road
            var carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefabPath);
            Vector3 spawnPos = new Vector3(manifest.spawn.x, manifest.spawn.y + 0.35f, manifest.spawn.z);
            Vector3 spawnFwd = new Vector3(manifest.spawn.fx, 0f, manifest.spawn.fz);
            if (spawnFwd.sqrMagnitude < 0.01f) spawnFwd = Vector3.forward;
            Quaternion spawnRot = Quaternion.LookRotation(spawnFwd.normalized, Vector3.up);

            var carObj = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            carObj.transform.SetPositionAndRotation(spawnPos, spawnRot);
            var car = carObj.GetComponent<CarController>();
            var input = carObj.GetComponent<CarInputReader>();

            // Chunk Streamer
            var worldGo = new GameObject("OpenWorldStreamer");
            var streamer = worldGo.AddComponent<ChunkStreamer>();
            streamer.SetChunks(carObj.transform, entries);

            // Global Ocean Water Plane around coast/island (triggers respawn on splash!)
            var oceanMatPath = $"{MapMatDir}/OceanWater.mat";
            var oceanMat = AssetDatabase.LoadAssetAtPath<Material>(oceanMatPath);
            if (oceanMat == null)
            {
                oceanMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                oceanMat.SetColor("_BaseColor", new Color(0.06f, 0.22f, 0.38f, 1f));
                oceanMat.SetFloat("_Smoothness", 0.90f);
                AssetDatabase.CreateAsset(oceanMat, oceanMatPath);
            }
            var ocean = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ocean.name = "OceanWaterPlane";
            ocean.transform.position = new Vector3(
                (manifest.worldMinX + manifest.worldMaxX) * 0.5f,
                manifest.oceanY - 0.5f,
                (manifest.worldMinZ + manifest.worldMaxZ) * 0.5f
            );
            ocean.transform.localScale = new Vector3(9000f, 1f, 9000f);
            ocean.GetComponent<Renderer>().sharedMaterial = oceanMat;
            var oceanCol = ocean.GetComponent<BoxCollider>();
            oceanCol.isTrigger = true;
            ocean.AddComponent<WaterRespawnTrigger>().Configure(respawnData, car, streamer, true);

            // Camera Rig
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 1800f;
            cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<CameraRigController>();
            rig.SetReferences(
                car,
                input,
                FindChild(carObj.transform, "InteriorCameraMount"),
                FindChild(carObj.transform, "SteeringWheelSpinner"),
                FindChild(carObj.transform, "RearViewCamera")?.GetComponent<Camera>(),
                FindChild(carObj.transform, "RearViewScreen")?.gameObject
            );

            // Environment Day/Night & Wet Road
            var envGo = new GameObject("EnvironmentSystems");
            var dn = envGo.AddComponent<EnvironmentDayNight>();
            var wr = envGo.AddComponent<WetRoadController>();
            var roadMats = new List<Material>();
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MapMatDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.ToLowerInvariant().Contains("street") || p.ToLowerInvariant().Contains("parking"))
                    roadMats.Add(AssetDatabase.LoadAssetAtPath<Material>(p));
            }
            var wso = new SerializedObject(wr);
            wso.FindProperty("car").objectReferenceValue = car;
            var arr = wso.FindProperty("roadMaterials");
            arr.arraySize = roadMats.Count;
            for (int i = 0; i < roadMats.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = roadMats[i];
            wso.ApplyModifiedPropertiesWithoutUndo();

            // EventSystem & SettingsManager
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();

            var testHudGo = new GameObject("TestModeHUD");
            var testHud = testHudGo.AddComponent<TestModeHUD>();
            testHud.Configure(car, spawnPos, spawnRot);
            testHud.SetVisible(false);

            var smGo = new GameObject("SettingsManager");
            var sm = smGo.AddComponent<SettingsManager>();
            sm.BindReferences(dn, wr, testHud);

            // Clone TestTrack's polished OverdriveUI and wire to REAL OpenWorld_Map.png bounds!
            BuildOpenWorldUI(scene, car, input, sm, testHud, mapSpr,
                new Vector2(manifest.worldMinX, manifest.worldMinZ),
                new Vector2(manifest.worldMaxX, manifest.worldMaxZ));

            EditorSceneManager.SaveScene(scene, OpenWorldScenePath);
            Debug.Log($"[Overdrive] Saved {OpenWorldScenePath} (TestTrack remains Build Settings scene 0 until you approve swapping!).");
        }

        private static void BuildOpenWorldUI(
            Scene openWorldScene,
            CarController car,
            CarInputReader input,
            SettingsManager sm,
            TestModeHUD testHud,
            Sprite mapSpr,
            Vector2 wMin,
            Vector2 wMax)
        {
            var ttScene = EditorSceneManager.OpenScene("Assets/Scenes/TestTrack.unity", OpenSceneMode.Additive);
            GameObject srcCanvas = null;
            foreach (var r in ttScene.GetRootGameObjects())
                if (r.name == "OverdriveUI") { srcCanvas = r; break; }

            if (srcCanvas != null)
            {
                var clone = UnityEngine.Object.Instantiate(srcCanvas);
                clone.name = "OverdriveUI";
                SceneManager.MoveGameObjectToScene(clone, openWorldScene);

                // Swap map sprite & exact world bounds on MinimapUI and FullMapUI
                var mm = clone.GetComponentInChildren<MinimapUI>(true);
                if (mm != null)
                {
                    mm.SetWorldBounds(wMin, wMax);
                    var mmImg = FindChild(mm.transform, "MapImage")?.GetComponent<Image>();
                    if (mmImg != null && mapSpr != null) mmImg.sprite = mapSpr;
                    var mmso = new SerializedObject(mm);
                    mmso.FindProperty("car").objectReferenceValue = car;
                    mmso.ApplyModifiedPropertiesWithoutUndo();
                }

                var fm = clone.GetComponentInChildren<FullMapUI>(true);
                if (fm != null)
                {
                    var fmso = new SerializedObject(fm);
                    fmso.FindProperty("car").objectReferenceValue = car;
                    fmso.FindProperty("inputReader").objectReferenceValue = input;
                    fmso.FindProperty("worldMinXZ").vector2Value = wMin;
                    fmso.FindProperty("worldMaxXZ").vector2Value = wMax;
                    fmso.ApplyModifiedPropertiesWithoutUndo();
                    var fmImg = FindChild(fm.transform, "MapFrame")?.GetComponent<Image>();
                    if (fmImg != null && mapSpr != null) fmImg.sprite = mapSpr;
                }

                var sp = clone.GetComponentInChildren<SpeedometerUI>(true);
                if (sp != null)
                {
                    var spso = new SerializedObject(sp);
                    spso.FindProperty("car").objectReferenceValue = car;
                    spso.ApplyModifiedPropertiesWithoutUndo();
                }

                var pm = clone.GetComponentInChildren<PauseMenuUI>(true);
                if (pm != null)
                {
                    var pmso = new SerializedObject(pm);
                    pmso.FindProperty("car").objectReferenceValue = car;
                    pmso.FindProperty("inputReader").objectReferenceValue = input;
                    pmso.FindProperty("settings").objectReferenceValue = sm;
                    pmso.FindProperty("testModeHud").objectReferenceValue = testHud;
                    pmso.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            EditorSceneManager.CloseScene(ttScene, true);
        }

        private static Sprite ConfigureSprite(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static Transform FindChild(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChild(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
