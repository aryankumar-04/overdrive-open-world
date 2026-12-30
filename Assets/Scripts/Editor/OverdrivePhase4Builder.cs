using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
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
    /// Applies:
    ///   - Per-trunk CapsuleColliders extracted from merged Vegetation meshes (leaves/branches/bushes stay non-solid)
    ///   - Per-triangle surface tagging (Road/Pavement, Grass, Dirt/Sand) on shared-atlas ground meshes
    ///   - Removal of invisible wall colliders (Default-Material, alpha = 0)
    ///   - Subdivision of collider triangles exceeding 350 m (fixes PhysX >500-unit warnings)
    ///   - Smooth low-friction zero-bounce PhysicsMaterial on car body colliders (clean wall sliding)
    /// </summary>
    public static class OverdrivePhase4Builder
    {
        private const string SplitDir = "Assets/Models/WorkingCopies/MapSplit";
        private const string ChunkPrefabDir = "Assets/Prefabs/MapChunks";
        private const string ColliderMeshDir = "Assets/Prefabs/MapChunks/ColliderMeshes";
        private const string MapMatDir = "Assets/Materials/Map";
        private const string MapSoPath = "Assets/ScriptableObjects/Map/OpenWorld_RespawnPaths.asset";
        private const string OpenWorldMapTexPath = "Assets/Textures/Minimap/OpenWorld_Map.png";
        private const string OpenWorldScenePath = "Assets/Scenes/OpenWorld.unity";
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";
        private const string CarSlideMatPath = "Assets/Settings/CarBodySlide.physicMaterial";
        private const float MaxColliderEdgeLength = 350f;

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

        private struct TrunkCapsuleSpec
        {
            public Vector3 CenterLocalToChunk;
            public float Radius;
            public float Height;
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

                ApplyCarSlidePhysicsMaterial();

                var manifest = JsonUtility.FromJson<MapManifest>(File.ReadAllText(manifestPath));
                var respawnData = CreateRespawnAsset();

                var matCache = new Dictionary<Material, Material>();
                var entries = new List<MapChunkEntry>();
                int totalTrunks = 0;
                int totalSubdivided = 0;
                int totalInvisibleSkipped = 0;

                foreach (var mc in manifest.chunks)
                {
                    string glbPath = $"{SplitDir}/{mc.file}";
                    var glbAsset = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
                    if (glbAsset == null)
                    {
                        Debug.LogWarning($"[Overdrive] Chunk GLB not imported yet: {glbPath}");
                        continue;
                    }

                    var prefab = BuildChunkPrefab(
                        mc, glbAsset, respawnData, matCache,
                        out int chunkTrunks, out int chunkSubdivided, out int chunkInvSkipped);
                    totalTrunks += chunkTrunks;
                    totalSubdivided += chunkSubdivided;
                    totalInvisibleSkipped += chunkInvSkipped;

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
                Debug.Log($"[Overdrive] Phase 4 complete: {entries.Count} chunks, {totalTrunks} tree trunk capsules, {totalSubdivided} large triangles subdivided, {totalInvisibleSkipped} invisible-wall meshes skipped, saved {OpenWorldScenePath}!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Phase 4 build failed: " + ex);
                throw;
            }
        }

        /// <summary>
        /// Rebuilds ONLY chunk prefabs (colliders, trunk capsules, surface tagging, large-tri tessellation)
        /// and updates the car body PhysicsMaterial without overwriting OpenWorld.unity wiring.
        /// Safe to run anytime without losing Phase 5 audio/effects/preset setup.
        /// </summary>
        [MenuItem("Overdrive/Rebuild Chunk Colliders & Surfaces Only")]
        public static void RebuildChunkCollidersOnly()
        {
            try
            {
                string manifestPath = Path.Combine(SplitDir, "map_manifest.json");
                if (!File.Exists(manifestPath))
                    throw new FileNotFoundException($"Missing {manifestPath}.");

                EnsureDirs();
                AssetDatabase.Refresh();

                ApplyCarSlidePhysicsMaterial();

                var manifest = JsonUtility.FromJson<MapManifest>(File.ReadAllText(manifestPath));
                var respawnData = AssetDatabase.LoadAssetAtPath<RespawnPathDataSO>(MapSoPath);
                if (respawnData == null) respawnData = CreateRespawnAsset();

                var matCache = new Dictionary<Material, Material>();
                int chunkCount = 0;
                int totalTrunks = 0;
                int totalSubdivided = 0;
                int totalInvisibleSkipped = 0;

                foreach (var mc in manifest.chunks)
                {
                    string glbPath = $"{SplitDir}/{mc.file}";
                    var glbAsset = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
                    if (glbAsset == null)
                    {
                        Debug.LogWarning($"[Overdrive] Chunk GLB not found: {glbPath}");
                        continue;
                    }

                    BuildChunkPrefab(
                        mc, glbAsset, respawnData, matCache,
                        out int chunkTrunks, out int chunkSubdivided, out int chunkInvSkipped);
                    chunkCount++;
                    totalTrunks += chunkTrunks;
                    totalSubdivided += chunkSubdivided;
                    totalInvisibleSkipped += chunkInvSkipped;
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"[Overdrive] Rebuilt colliders on {chunkCount} chunks: {totalTrunks} tree trunk capsules, {totalSubdivided} large triangles subdivided, {totalInvisibleSkipped} invisible-wall meshes skipped.");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Rebuild chunk colliders failed: " + ex);
                throw;
            }
        }

        private static void EnsureDirs()
        {
            string[] dirs =
            {
                ChunkPrefabDir,
                ColliderMeshDir,
                MapMatDir,
                "Assets/ScriptableObjects/Map",
                "Assets/Scenes",
                "Assets/Settings"
            };
            foreach (var d in dirs)
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
        }

        public static void ApplyCarSlidePhysicsMaterial()
        {
            var pMat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(CarSlideMatPath);
            if (pMat == null)
            {
                pMat = new PhysicsMaterial("CarBodySlide");
                AssetDatabase.CreateAsset(pMat, CarSlideMatPath);
            }
            pMat.dynamicFriction = 0.06f;
            pMat.staticFriction = 0.04f;
            pMat.bounciness = 0.0f;
            pMat.frictionCombine = PhysicsMaterialCombine.Minimum;
            pMat.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(pMat);

            var carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefabPath);
            if (carPrefab == null) return;

            var root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            try
            {
                bool changed = false;
                foreach (var bc in root.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (bc.isTrigger) continue;
                    bc.sharedMaterial = pMat;
                    changed = true;
                }
                if (changed)
                    PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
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
            Dictionary<Material, Material> matCache,
            out int chunkTrunks,
            out int chunkSubdivided,
            out int chunkInvisibleSkipped)
        {
            chunkTrunks = 0;
            chunkSubdivided = 0;
            chunkInvisibleSkipped = 0;

            var tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(tempScene);
            try
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(glbAsset);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = mc.name;

                // Ensure deterministic transform before extracting trunk positions
                var allTrunkCandidates = new List<TrunkCapsuleSpec>();

                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    string nm = mr.name;
                    bool isVeg = nm.Contains("__Vegetation__");
                    bool isWater = nm.Contains("__Water__");
                    bool isRoad = nm.Contains("__Road__");
                    bool isDirt = nm.Contains("__Dirt__");
                    bool isGroundBlocks = nm.Contains("__GroundBlocks__");
                    bool isInvisibleDefault = nm.Contains("__Default_Material");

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
                        // No collider on foliage; disable shadow casting to keep iGPU FPS high
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = true;

                        // Extract solid tree trunk CapsuleColliders (leaves/branches/bushes/flowers stay non-solid)
                        ExtractTrunkCandidates(mf.sharedMesh, mr.transform, go.transform, allTrunkCandidates);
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

                    if (isInvisibleDefault)
                    {
                        // Default-Material in this map has alpha = 0 (no texture) — skip collider to prevent invisible walls!
                        chunkInvisibleSkipped++;
                        continue;
                    }

                    // Shared-atlas ground meshes: split collider triangles accurately by atlas UV (Road/Pavement, Grass, Dirt/Sand)
                    if (isGroundBlocks || isDirt)
                    {
                        bool useBlocksAtlas = nm.Contains("__Blocks") || nm.Contains("__GroundBlocks__");
                        bool useVegAtlas = nm.Contains("Vegetation_001");
                        if (!useVegAtlas && mf.sharedMesh.uv != null && mf.sharedMesh.uv.Length == mf.sharedMesh.vertexCount)
                        {
                            int splitSub = BuildAtlasSplitColliders(mr.gameObject, mf.sharedMesh, useBlocksAtlas, nm);
                            chunkSubdivided += splitSub;
                            continue;
                        }
                    }

                    // Standard solid road, pavement, building, wall, pole, fence, obstacle or prop collider
                    Mesh colMesh = mf.sharedMesh;
                    int splitCount = 0;
                    if (HasLargeTriangles(colMesh, MaxColliderEdgeLength))
                    {
                        colMesh = BuildTessellatedColliderMesh(colMesh, MaxColliderEdgeLength, nm, out splitCount);
                        chunkSubdivided += splitCount;
                    }

                    var mcCol = mr.gameObject.AddComponent<MeshCollider>();
                    mcCol.sharedMesh = colMesh;

                    var tag = mr.gameObject.AddComponent<SurfaceTag>();
                    if (isRoad) tag.SurfaceType = SurfaceType.Road;
                    else if (isDirt)
                        tag.SurfaceType = nm.Contains("Vegetation_001") ? SurfaceType.Grass : SurfaceType.Dirt;
                    else if (isGroundBlocks) tag.SurfaceType = SurfaceType.Grass;
                    else tag.SurfaceType = SurfaceType.Road;
                }

                // Filter stacked upper branches & add clean vertical CapsuleColliders for ground-level tree trunks
                var groundTrunks = FilterGroundLevelTrunks(allTrunkCandidates);
                if (groundTrunks.Count > 0)
                {
                    var holder = new GameObject("TrunkColliders");
                    holder.transform.SetParent(go.transform, false);
                    for (int i = 0; i < groundTrunks.Count; i++)
                    {
                        var t = groundTrunks[i];
                        var tGo = new GameObject($"Trunk_{i}");
                        tGo.transform.SetParent(holder.transform, false);
                        tGo.transform.localPosition = t.CenterLocalToChunk;

                        var cap = tGo.AddComponent<CapsuleCollider>();
                        cap.direction = 1; // Y-axis
                        cap.radius = t.Radius;
                        cap.height = Mathf.Max(t.Radius * 2f + 0.1f, t.Height);
                        cap.center = Vector3.zero;
                    }
                    chunkTrunks = groundTrunks.Count;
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

        /// <summary>
        /// Splits a shared-atlas ground mesh's collider into up to 3 non-overlapping MeshColliders
        /// tagged accurately as Road (concrete/sidewalk/stone/plaza), Grass, or Dirt (soil/sand).
        /// Visual mesh is never modified.
        /// </summary>
        private static int BuildAtlasSplitColliders(GameObject owner, Mesh src, bool isBlocksAtlas, string meshName)
        {
            var verts = src.vertices;
            var uvs = src.uv;
            var tris = src.triangles;
            int triCount = tris.Length / 3;

            var roadTris = new List<int>();
            var grassTris = new List<int>();
            var dirtTris = new List<int>();

            for (int t = 0; t < triCount; t++)
            {
                int i0 = tris[t * 3];
                int i1 = tris[t * 3 + 1];
                int i2 = tris[t * 3 + 2];

                float u = (uvs[i0].x + uvs[i1].x + uvs[i2].x) / 3f;
                float vUnity = (uvs[i0].y + uvs[i1].y + uvs[i2].y) / 3f;
                // Wrap [0, 1)
                u = u - Mathf.Floor(u);
                // Convert Unity UV (bottom-left) to glTF atlas UV (top-left)
                float vTop = 1f - (vUnity - Mathf.Floor(vUnity));

                SurfaceType st = isBlocksAtlas ? ClassifyBlocksAtlasUV(u, vTop) : ClassifyMaterialPisoUV(u, vTop);
                if (st == SurfaceType.Grass)
                {
                    grassTris.Add(i0); grassTris.Add(i1); grassTris.Add(i2);
                }
                else if (st == SurfaceType.Dirt)
                {
                    dirtTris.Add(i0); dirtTris.Add(i1); dirtTris.Add(i2);
                }
                else
                {
                    roadTris.Add(i0); roadTris.Add(i1); roadTris.Add(i2);
                }
            }

            int totalSplits = 0;
            totalSplits += AddSubColliderChild(owner, "Col_Road", verts, roadTris, SurfaceType.Road, meshName);
            totalSplits += AddSubColliderChild(owner, "Col_Grass", verts, grassTris, SurfaceType.Grass, meshName);
            totalSplits += AddSubColliderChild(owner, "Col_Dirt", verts, dirtTris, SurfaceType.Dirt, meshName);
            return totalSplits;
        }

        private static SurfaceType ClassifyBlocksAtlasUV(float u, float v)
        {
            // Verified against Blocks.png atlas layout (top-left origin):
            // Large green grass squares: u in [0.295, 0.505], v in [0.595, 0.905]
            if (u >= 0.295f && u <= 0.505f && v >= 0.595f && v <= 0.905f)
                return SurfaceType.Grass;
            // Small bottom-left grass swatch
            if (u <= 0.145f && v >= 0.91f && u >= 0.0f)
                return SurfaceType.Grass;
            // Secondary grass patches inside bottom-right tile area
            if (u >= 0.26f && u <= 0.34f && v >= 0.90f && v <= 0.96f)
                return SurfaceType.Grass;

            // Tan sand swatch: u in [0.155, 0.235], v in [0.565, 0.655]
            if (u >= 0.155f && u <= 0.235f && v >= 0.565f && v <= 0.655f)
                return SurfaceType.Dirt;
            // Dark brown soil swatch: u in [0.228, 0.298], v in [0.695, 0.775]
            if (u >= 0.228f && u <= 0.298f && v >= 0.695f && v <= 0.775f)
                return SurfaceType.Dirt;
            // Sandy beach strip: u in [0.40, 0.505], v in [0.485, 0.55]
            if (u >= 0.40f && u <= 0.505f && v >= 0.485f && v <= 0.55f)
                return SurfaceType.Dirt;
            // Rough dirt swatch: u in [0.295, 0.355], v in [0.55, 0.60]
            if (u >= 0.295f && u <= 0.355f && v >= 0.55f && v <= 0.60f)
                return SurfaceType.Dirt;

            // Everything else (concrete sidewalks, stone tiles, cobblestone, asphalt plazas) = Road/Pavement
            return SurfaceType.Road;
        }

        private static SurfaceType ClassifyMaterialPisoUV(float u, float v)
        {
            // Verified against MaterialPiso.png / Auxiliar_texture_1024.png (top-left origin):
            // Right-hand large green grass squares
            if (u >= 0.59f && v >= 0.20f && v <= 0.81f)
                return SurfaceType.Grass;
            if (u >= 0.46f && u <= 0.60f && v >= 0.26f && v <= 0.40f)
                return SurfaceType.Grass;
            if (u >= 0.46f && u <= 0.60f && v >= 0.66f && v <= 0.81f)
                return SurfaceType.Grass;
            if (u >= 0.52f && u <= 0.65f && v >= 0.80f && v <= 0.94f)
                return SurfaceType.Grass;
            // Bottom-left tiny grass swatches
            if (u <= 0.07f && v >= 0.74f && v <= 0.82f)
                return SurfaceType.Grass;
            if (u >= 0.45f && u <= 0.53f && v >= 0.91f)
                return SurfaceType.Grass;

            // Sand swatch (top center-left)
            if (u >= 0.32f && u <= 0.46f && v >= 0.14f && v <= 0.29f)
                return SurfaceType.Dirt;
            // Beach sand (top right)
            if (u >= 0.73f && v <= 0.12f)
                return SurfaceType.Dirt;
            // Dark brown soil & red-brown dirt squares
            if (u >= 0.46f && u <= 0.60f && v >= 0.43f && v <= 0.66f)
                return SurfaceType.Dirt;
            if (u >= 0.33f && u <= 0.46f && v >= 0.72f && v <= 0.81f)
                return SurfaceType.Dirt;
            if (u >= 0.0f && u <= 0.14f && v >= 0.66f && v <= 0.74f)
                return SurfaceType.Dirt;

            // Concrete slabs, stone tiles, cobblestone = Road/Pavement
            return SurfaceType.Road;
        }

        private static int AddSubColliderChild(
            GameObject owner,
            string childName,
            Vector3[] srcVerts,
            List<int> triIndices,
            SurfaceType surface,
            string baseMeshName)
        {
            if (triIndices == null || triIndices.Count < 3) return 0;

            // Compact vertices to only those referenced by this surface's triangles
            var remap = new Dictionary<int, int>(triIndices.Count / 2);
            var newVerts = new List<Vector3>(triIndices.Count / 2);
            var newTris = new List<int>(triIndices.Count);
            for (int i = 0; i < triIndices.Count; i++)
            {
                int oldIdx = triIndices[i];
                if (!remap.TryGetValue(oldIdx, out int newIdx))
                {
                    newIdx = newVerts.Count;
                    remap[oldIdx] = newIdx;
                    newVerts.Add(srcVerts[oldIdx]);
                }
                newTris.Add(newIdx);
            }

            var subMesh = new Mesh
            {
                name = $"{baseMeshName}_{childName}",
                indexFormat = newVerts.Count > 65000
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16
            };
            subMesh.SetVertices(newVerts);
            subMesh.SetTriangles(newTris, 0, true);
            subMesh.RecalculateBounds();

            int splitCount = 0;
            if (HasLargeTriangles(subMesh, MaxColliderEdgeLength))
            {
                subMesh = BuildTessellatedColliderMesh(subMesh, MaxColliderEdgeLength, subMesh.name, out splitCount);
            }
            else
            {
                subMesh = SaveColliderMeshAsset(subMesh, subMesh.name);
            }

            var go = new GameObject(childName);
            go.transform.SetParent(owner.transform, false);
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = subMesh;
            var tag = go.AddComponent<SurfaceTag>();
            tag.SurfaceType = surface;
            return splitCount;
        }

        private static bool HasLargeTriangles(Mesh mesh, float maxEdge)
        {
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            float maxSq = maxEdge * maxEdge;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = verts[tris[t]];
                Vector3 b = verts[tris[t + 1]];
                Vector3 c = verts[tris[t + 2]];
                if ((a - b).sqrMagnitude > maxSq || (b - c).sqrMagnitude > maxSq || (c - a).sqrMagnitude > maxSq)
                    return true;
            }
            return false;
        }

        private static Mesh BuildTessellatedColliderMesh(Mesh src, float maxEdge, string baseName, out int splitOps)
        {
            splitOps = 0;
            var verts = new List<Vector3>(src.vertices);
            var workTris = new Queue<Vector3Int>();
            var srcTris = src.triangles;
            for (int t = 0; t < srcTris.Length; t += 3)
                workTris.Enqueue(new Vector3Int(srcTris[t], srcTris[t + 1], srcTris[t + 2]));

            var outTris = new List<int>(srcTris.Length);
            float maxSq = maxEdge * maxEdge;
            const int maxSplitsSafety = 8000;

            while (workTris.Count > 0)
            {
                var tri = workTris.Dequeue();
                Vector3 a = verts[tri.x];
                Vector3 b = verts[tri.y];
                Vector3 c = verts[tri.z];
                float ab = (a - b).sqrMagnitude;
                float bc = (b - c).sqrMagnitude;
                float ca = (c - a).sqrMagnitude;

                float longest = ab;
                if (bc > longest) longest = bc;
                if (ca > longest) longest = ca;

                if (longest > maxSq && splitOps < maxSplitsSafety)
                {
                    splitOps++;
                    if (longest == ab)
                    {
                        int m = verts.Count;
                        verts.Add((a + b) * 0.5f);
                        workTris.Enqueue(new Vector3Int(tri.x, m, tri.z));
                        workTris.Enqueue(new Vector3Int(m, tri.y, tri.z));
                    }
                    else if (longest == bc)
                    {
                        int m = verts.Count;
                        verts.Add((b + c) * 0.5f);
                        workTris.Enqueue(new Vector3Int(tri.x, tri.y, m));
                        workTris.Enqueue(new Vector3Int(tri.x, m, tri.z));
                    }
                    else
                    {
                        int m = verts.Count;
                        verts.Add((c + a) * 0.5f);
                        workTris.Enqueue(new Vector3Int(tri.x, tri.y, m));
                        workTris.Enqueue(new Vector3Int(m, tri.y, tri.z));
                    }
                }
                else
                {
                    outTris.Add(tri.x);
                    outTris.Add(tri.y);
                    outTris.Add(tri.z);
                }
            }

            var mesh = new Mesh
            {
                name = $"{baseName}_ColSplit",
                indexFormat = verts.Count > 65000
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetTriangles(outTris, 0, true);
            mesh.RecalculateBounds();
            return SaveColliderMeshAsset(mesh, mesh.name);
        }

        private static Mesh SaveColliderMeshAsset(Mesh mesh, string safeName)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
            safeName = safeName.Replace(' ', '_').Replace(':', '_');
            string path = $"{ColliderMeshDir}/{safeName}.asset";

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// Extracts upright tree trunk capsules from merged Vegetation__Vegetation_001 / Vegetation meshes
        /// using connected-component welding + verified bark UV region on the Vegetation.001 atlas.
        /// Leaves, grass tufts, flowers, hedges, and small bushes are ignored (non-solid).
        /// </summary>
        private static void ExtractTrunkCandidates(
            Mesh mesh,
            Transform meshTransform,
            Transform chunkRoot,
            List<TrunkCapsuleSpec> outList)
        {
            var verts = mesh.vertices;
            var uvs = mesh.uv;
            var tris = mesh.triangles;
            if (verts == null || uvs == null || uvs.Length != verts.Length || tris == null || tris.Length < 36)
                return;

            int vCount = verts.Length;
            var parent = new int[vCount];
            for (int i = 0; i < vCount; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra != rb) parent[ra] = rb;
            }

            // Weld vertices quantized to 1 cm so split UV seams on trunks merge into a single component
            var posMap = new Dictionary<Vector3Int, int>(vCount);
            for (int i = 0; i < vCount; i++)
            {
                Vector3 p = verts[i];
                var key = new Vector3Int(
                    Mathf.RoundToInt(p.x * 100f),
                    Mathf.RoundToInt(p.y * 100f),
                    Mathf.RoundToInt(p.z * 100f));
                if (posMap.TryGetValue(key, out int existing))
                    Union(i, existing);
                else
                    posMap[key] = i;
            }

            for (int t = 0; t < tris.Length; t += 3)
            {
                Union(tris[t], tris[t + 1]);
                Union(tris[t + 1], tris[t + 2]);
            }

            var compTriCounts = new Dictionary<int, int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int r = Find(tris[t]);
                if (compTriCounts.TryGetValue(r, out int c)) compTriCounts[r] = c + 1;
                else compTriCounts[r] = 1;
            }

            var compVerts = new Dictionary<int, List<int>>();
            for (int i = 0; i < vCount; i++)
            {
                int r = Find(i);
                if (!compTriCounts.TryGetValue(r, out int tc) || tc < 12) continue;
                if (!compVerts.TryGetValue(r, out var lst))
                {
                    lst = new List<int>();
                    compVerts[r] = lst;
                }
                lst.Add(i);
            }

            Matrix4x4 toChunk = chunkRoot.worldToLocalMatrix * meshTransform.localToWorldMatrix;

            foreach (var kv in compVerts)
            {
                var idxs = kv.Value;
                if (idxs.Count < 8) continue;

                // Bark strip in Vegetation.001 atlas:
                // glTF UV: u in [0.215, 0.300], v_top in [0.76, 0.91]
                // Unity UV: v_unity = 1 - v_top in [0.09, 0.24]
                int barkHits = 0;
                for (int i = 0; i < idxs.Count; i++)
                {
                    Vector2 uv = uvs[idxs[i]];
                    float u = uv.x - Mathf.Floor(uv.x);
                    float vUnity = uv.y - Mathf.Floor(uv.y);
                    float vTop = 1f - vUnity;
                    if (u >= 0.215f && u <= 0.300f && vTop >= 0.76f && vTop <= 0.91f)
                        barkHits++;
                }

                if ((float)barkHits / idxs.Count < 0.40f) continue;

                float minY = float.MaxValue;
                float maxY = float.MinValue;
                var pts = new List<Vector3>(idxs.Count);
                for (int i = 0; i < idxs.Count; i++)
                {
                    Vector3 p = toChunk.MultiplyPoint3x4(verts[idxs[i]]);
                    pts.Add(p);
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }

                float dy = maxY - minY;
                if (dy < 1.8f) continue;

                // Sample lower trunk slice to get accurate core center & radius without canopy flare
                float sliceLo = minY + 0.15f;
                float sliceHi = Mathf.Min(maxY, minY + 2.0f);
                var lowPts = new List<Vector3>();
                for (int i = 0; i < pts.Count; i++)
                {
                    if (pts[i].y >= sliceLo && pts[i].y <= sliceHi)
                        lowPts.Add(pts[i]);
                }
                if (lowPts.Count < 3) lowPts = pts;

                float cx = 0f, cz = 0f;
                for (int i = 0; i < lowPts.Count; i++) { cx += lowPts[i].x; cz += lowPts[i].z; }
                cx /= lowPts.Count;
                cz /= lowPts.Count;

                var dists = new List<float>(lowPts.Count);
                for (int i = 0; i < lowPts.Count; i++)
                {
                    float dx = lowPts[i].x - cx;
                    float dz = lowPts[i].z - cz;
                    dists.Add(Mathf.Sqrt(dx * dx + dz * dz));
                }
                dists.Sort();
                float rad = dists[Mathf.Clamp((int)(dists.Count * 0.65f), 0, dists.Count - 1)];

                if (rad < 0.08f || rad > 1.5f) continue;

                float clampedRad = Mathf.Clamp(rad, 0.14f, 1.05f);
                float colHeight = Mathf.Clamp(Mathf.Min(dy, 5.2f), clampedRad * 2f + 0.4f, 5.2f);
                outList.Add(new TrunkCapsuleSpec
                {
                    CenterLocalToChunk = new Vector3(cx, minY + colHeight * 0.5f, cz),
                    Radius = clampedRad,
                    Height = colHeight
                });
            }
        }

        private static List<TrunkCapsuleSpec> FilterGroundLevelTrunks(List<TrunkCapsuleSpec> all)
        {
            var kept = new List<TrunkCapsuleSpec>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i];
                float aMinY = a.CenterLocalToChunk.y - a.Height * 0.5f;
                bool isStackedBranch = false;

                for (int j = 0; j < all.Count; j++)
                {
                    if (i == j) continue;
                    var b = all[j];
                    float bMinY = b.CenterLocalToChunk.y - b.Height * 0.5f;
                    if (bMinY < aMinY - 1.2f)
                    {
                        float dx = a.CenterLocalToChunk.x - b.CenterLocalToChunk.x;
                        float dz = a.CenterLocalToChunk.z - b.CenterLocalToChunk.z;
                        if (dx * dx + dz * dz < 1.5f * 1.5f)
                        {
                            isStackedBranch = true;
                            break;
                        }
                    }
                }

                if (!isStackedBranch)
                    kept.Add(a);
            }
            return kept;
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

            // Global Ocean Water Plane around coast/island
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

            var smGo = new GameObject("SettingsManager");
            var sm = smGo.AddComponent<SettingsManager>();
            sm.BindReferences(dn, wr);

            // Clone TestTrack's polished OverdriveUI and wire to REAL OpenWorld_Map.png bounds!
            BuildOpenWorldUI(scene, car, input, sm, mapSpr,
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
