using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Overdrive.Car;
using Overdrive.Lights;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Applies the 4 targeted visual & lighting fixes:
    /// 1. Clean left/right tail & brake lights (rearward Spot lights with 0 daytime spill & 1.5-2 m night spill, deep red emissives).
    /// 2. L cycles OFF -> LOW -> HIGH -> OFF, F flashes High Beam, crisp Low/High icon near speedometer, updated Controls text.
    /// 3. Eliminates the 18x18 m square shadow around the car (raised world-enclosing ReflectionProbe + zero-alpha feathered ContactAO).
    /// 4. Removes DarkCabinShell placeholder box and shows the real sculpted interior (lightweight decimated LOD in Chase/Free, full detail in Cockpit C).
    /// Never touches Assets/Models/car.glb or Assets/Models/map.glb.
    /// </summary>
    public static class OverdriveVisualFixes
    {
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";
        private const string CarLodDir = "Assets/Models/WorkingCopies/CarLOD";
        private const string OpenWorldPath = "Assets/Scenes/OpenWorld.unity";
        private const string TestTrackPath = "Assets/Scenes/TestTrack.unity";
        private const string LowIconPath = "Assets/Textures/UI/Headlight_Low.png";
        private const string HighIconPath = "Assets/Textures/UI/Headlight_High.png";
        private const string ContactAoPath = "Assets/Textures/Graphics/Car_ContactAO.png";

        [MenuItem("Overdrive/Apply 4 Visual & Light Fixes")]
        public static void ApplyFixes()
        {
            try
            {
                AssetDatabase.Refresh();

                // 1. Reimport crisp UI headlight icons & feathered Contact AO texture
                var lowSpr = ImportUiSprite(LowIconPath);
                var highSpr = ImportUiSprite(HighIconPath);
                ImportContactAoTexture(ContactAoPath);

                // 2. Fix RS6AvantGT.prefab (all 4 issues!)
                UpdateCarPrefab();

                // 3. Apply UI headlight icon & updated Controls text to TestTrack.unity and OpenWorld.unity
                if (File.Exists(TestTrackPath))
                    UpdateScene(TestTrackPath, lowSpr, highSpr);
                if (File.Exists(OpenWorldPath))
                    UpdateScene(OpenWorldPath, lowSpr, highSpr);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Applied all 4 visual & lighting fixes cleanly (OpenWorld.unity open & saved).");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Visual fixes failed: " + ex);
                throw;
            }
        }

        private static Sprite ImportUiSprite(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.ignoreMipmapLimit = true;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 512;
                ti.filterMode = FilterMode.Bilinear;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void ImportContactAoTexture(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = true;
                ti.ignoreMipmapLimit = true;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
        }

        private static void UpdateCarPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            try
            {
                // ---- FIX 1 & 2: Rear tail/brake lights + narrower/longer High Beam ----
                var lr = root.transform.Find("CarLightsRig");
                if (lr != null)
                {
                    // Replace 360-deg Point lights (range 3.6, intensity 22) with tight rearward-downward Spot lights!
                    ConfigureRearSpillSpot(lr.Find("BrakeGlow_L"), new Vector3(-0.66f, 0.78f, -2.44f));
                    ConfigureRearSpillSpot(lr.Find("BrakeGlow_R"), new Vector3( 0.66f, 0.78f, -2.44f));

                    // Tuck TailLens/BrakeLens strips snugly onto the lamp housings (keep high center brake light!)
                    SetLocalPos(lr.Find("TailLens_L"),  new Vector3(-0.60f, 0.858f, -2.238f));
                    SetLocalPos(lr.Find("TailLens_R"),  new Vector3( 0.60f, 0.858f, -2.238f));
                    SetLocalPos(lr.Find("BrakeLens_L"), new Vector3(-0.60f, 0.890f, -2.228f));
                    SetLocalPos(lr.Find("BrakeLens_R"), new Vector3( 0.60f, 0.890f, -2.228f));
                    SetLocalPos(lr.Find("BrakeLens_Center"), new Vector3(0f, 1.318f, -2.012f));

                    // LowBeam_L/R: KEEP EXACTLY AS IS (user likes white low beam!)
                    // HighBeam_L/R: clearly longer & brighter down-road without washing out nearby side walls
                    ConfigureHighBeamSpot(lr.Find("HighBeam_L"), new Vector3(-0.68f, 0.69f, 2.26f), new Vector3(1.2f, 0f, 0f));
                    ConfigureHighBeamSpot(lr.Find("HighBeam_R"), new Vector3( 0.68f, 0.69f, 2.26f), new Vector3(1.2f, 0f, 0f));

                    // Longer, tighter HighBeamCone volumetric cones
                    SetConeScale(lr.Find("HighBeamCone_L"), new Vector3(1.35f, 1.00f, 26f));
                    SetConeScale(lr.Find("HighBeamCone_R"), new Vector3(1.35f, 1.00f, 26f));
                }

                // ---- FIX 3: Contact AO tucked snugly + ReflectionProbe raised & world-enclosing (zero square!) ----
                var ao = root.transform.Find("Car_ContactAO");
                if (ao != null)
                {
                    ao.localPosition = new Vector3(0f, 0.030f, 0f);
                    ao.localScale = new Vector3(2.22f, 4.92f, 1f);
                    ao.gameObject.SetActive(true);
                }

                var probeT = root.transform.Find("CarReflectionProbe");
                ReflectionProbe probe = null;
                if (probeT != null)
                {
                    probeT.localPosition = new Vector3(0f, 2.15f, 0f); // Clear above roof!
                    probe = probeT.GetComponent<ReflectionProbe>();
                    if (probe != null)
                    {
                        probe.nearClipPlane = 2.5f;                       // Clip out car body/roof completely!
                        probe.size = new Vector3(4000f, 1000f, 4000f);    // Encloses visible world -> zero box edge!
                        probe.boxProjection = false;
                        probe.blendDistance = 0f;
                        probe.clearFlags = ReflectionProbeClearFlags.Skybox;
                    }
                }

                // ---- FIX 4: Remove DarkCabinShell completely & restore real interior (lightweight LOD in exterior view!) ----
                var oldShell = root.transform.Find("DarkCabinShell");
                if (oldShell != null) UnityEngine.Object.DestroyImmediate(oldShell.gameObject);

                // Ensure RearViewScreen is strictly OFF by default (only CameraRigController turns it on in Interior+Reversing)
                var rvScreen = FindChildRecursive(root.transform, "RearViewScreen");
                if (rvScreen != null) rvScreen.gameObject.SetActive(false);

                // Ensure real interior GameObjects are active!
                var p2 = root.transform.Find("Phase2Parts");
                var intTargets = new List<MeshFilter>();
                var intHighs = new List<Mesh>();
                var intLows = new List<Mesh>();
                if (p2 != null)
                {
                    var intNw = p2.Find("InteriorNoWheel");
                    if (intNw != null)
                    {
                        intNw.gameObject.SetActive(true);
                        var mf = intNw.GetComponentInChildren<MeshFilter>(true);
                        var lowM = LoadRawObjAsMeshAsset($"{CarLodDir}/InteriorNoWheel_Low.obj");
                        if (mf != null && mf.sharedMesh != null && lowM != null)
                        {
                            intTargets.Add(mf);
                            intHighs.Add(mf.sharedMesh);
                            intLows.Add(lowM);
                        }
                    }

                    var swPivot = p2.Find("SteeringWheelPivot");
                    if (swPivot != null)
                    {
                        swPivot.gameObject.SetActive(true);
                        var mf = swPivot.GetComponentInChildren<MeshFilter>(true);
                        var lowM = LoadRawObjAsMeshAsset($"{CarLodDir}/SteeringWheel_Low.obj");
                        if (mf != null && mf.sharedMesh != null && lowM != null)
                        {
                            intTargets.Add(mf);
                            intHighs.Add(mf.sharedMesh);
                            intLows.Add(lowM);
                        }
                    }
                }
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.Contains("Kit1_InteriorTilling"))
                        t.gameObject.SetActive(true);
                }

                // Engine bay stays permanently hidden
                var engineList = new List<GameObject>();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.Contains("Kit1_Engine_Geo_lodA"))
                    {
                        t.gameObject.SetActive(false);
                        engineList.Add(t.gameObject);
                    }
                }

                // Rebind CarVisualOptimizer cleanly
                var opt = root.GetComponent<CarVisualOptimizer>();
                if (opt == null) opt = root.AddComponent<CarVisualOptimizer>();
                opt.BindReferences(engineList.ToArray(), ao != null ? ao.gameObject : null, probe);
                opt.BindInteriorLodMeshes(intTargets.ToArray(), intHighs.ToArray(), intLows.ToArray());

                // Reset CarLightsController serialized values to clean tuned defaults
                var lCtrl = root.GetComponent<CarLightsController>();
                if (lCtrl != null)
                {
                    var lso = new SerializedObject(lCtrl);
                    SetFloat(lso, "highBeamIntensityDay", 150f);
                    SetFloat(lso, "highBeamIntensityNight", 680f);
                    SetFloat(lso, "highBeamConeIntensity", 0.36f);
                    SetFloat(lso, "tailSpillIntensityNight", 0.55f);
                    SetFloat(lso, "brakeSpillIntensityNight", 1.65f);
                    SetFloat(lso, "reverseLightIntensity", 36f);
                    lso.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
                Debug.Log($"[Overdrive] Updated {CarPrefabPath}: rear spill spots fixed, DarkCabinShell deleted, Probe fixed, {intTargets.Count} real interior LOD pairs bound.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void ConfigureRearSpillSpot(Transform t, Vector3 pos)
        {
            if (t == null) return;
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(26f, 180f, 0f); // Aimed BACK and DOWN onto road, never at white car body!
            var l = t.GetComponent<Light>();
            if (l == null) return;
            l.type = LightType.Spot;
            l.range = 2.4f;
            l.spotAngle = 72f;
            l.innerSpotAngle = 36f;
            l.intensity = 1.65f;
            l.color = new Color(1.0f, 0.015f, 0.012f, 1f);
            l.shadows = LightShadows.None;
        }

        private static void ConfigureHighBeamSpot(Transform t, Vector3 pos, Vector3 euler)
        {
            if (t == null) return;
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(euler);
            var l = t.GetComponent<Light>();
            if (l == null) return;
            l.type = LightType.Spot;
            l.range = 195f;
            l.spotAngle = 36f;
            l.innerSpotAngle = 14f;
            l.intensity = 680f;
            l.color = new Color(1.0f, 0.99f, 0.95f, 1f);
            l.shadows = LightShadows.None;
        }

        private static void SetLocalPos(Transform t, Vector3 pos)
        {
            if (t != null) t.localPosition = pos;
        }

        private static void SetConeScale(Transform t, Vector3 scale)
        {
            if (t != null) t.localScale = scale;
        }

        private static void UpdateScene(string scenePath, Sprite lowSpr, Sprite highSpr)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var carLights = car != null ? car.GetComponent<CarLightsController>() : null;

            // Ensure prefab override for DarkCabinShell didn't linger in scene
            if (car != null)
            {
                var shell = car.transform.Find("DarkCabinShell");
                if (shell != null) UnityEngine.Object.DestroyImmediate(shell.gameObject);
                var rv = FindChildRecursive(car.transform, "RearViewScreen");
                if (rv != null) rv.gameObject.SetActive(false);
            }

            // 1. Add crisp small headlight icon near the speedometer
            var speedo = UnityEngine.Object.FindAnyObjectByType<SpeedometerUI>();
            if (speedo != null)
            {
                var existing = speedo.transform.Find("HeadlightIcon");
                GameObject iconGo;
                if (existing != null)
                {
                    iconGo = existing.gameObject;
                }
                else
                {
                    iconGo = new GameObject("HeadlightIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    iconGo.transform.SetParent(speedo.transform, false);
                }

                var rt = iconGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(22f, -20f);
                rt.sizeDelta = new Vector2(30f, 30f);

                var img = iconGo.GetComponent<Image>();
                img.sprite = lowSpr;
                img.preserveAspect = true;
                img.raycastTarget = false;
                img.color = new Color(0.17f, 0.90f, 0.41f, 0.96f);
                img.enabled = false; // Hidden when lights OFF

                speedo.BindHeadlightIndicator(carLights, img, lowSpr, highSpr);
                EditorUtility.SetDirty(speedo);
                EditorUtility.SetDirty(img);
            }

            // 2. Update ControlsText in Pause Menu
            var ctrlTxtGo = FindInLoadedScene("ControlsText");
            if (ctrlTxtGo != null)
            {
                var txt = ctrlTxtGo.GetComponent<Text>();
                if (txt != null && !string.IsNullOrEmpty(txt.text))
                {
                    string updated = txt.text
                        .Replace("L              —  Headlights Toggle", "L              —  Headlights (Off / Low / High)")
                        .Replace("F (hold)       —  High Beam", "F (hold)       —  High Beam Flash");
                    if (updated == txt.text && txt.text.Contains("Headlights"))
                    {
                        updated = updated.Replace("Headlights Toggle", "Headlights (Off / Low / High)");
                    }
                    txt.text = updated;
                    EditorUtility.SetDirty(txt);
                }
            }

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static GameObject FindInLoadedScene(string objName)
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t != null && t.name == objName && t.gameObject.scene.isLoaded)
                    return t.gameObject;
            }
            return null;
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var f = FindChildRecursive(parent.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        private static Mesh LoadRawObjAsMeshAsset(string objPath)
        {
            if (!File.Exists(objPath)) return null;
            string assetPath = Path.ChangeExtension(objPath, ".asset").Replace('\\', '/');
            var cached = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (cached != null) return cached;

            var srcPos = new List<Vector3>();
            var srcUv = new List<Vector2>();
            var srcNrm = new List<Vector3>();
            var outVerts = new List<Vector3>();
            var outUvs = new List<Vector2>();
            var outNrms = new List<Vector3>();
            var outTris = new List<int>();
            var cache = new Dictionary<string, int>();

            foreach (var rawLine in File.ReadLines(objPath))
            {
                if (rawLine.Length < 2) continue;
                if (rawLine.StartsWith("v "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 4) srcPos.Add(new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3])));
                }
                else if (rawLine.StartsWith("vt "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3) srcUv.Add(new Vector2(ParseF(p[1]), ParseF(p[2])));
                }
                else if (rawLine.StartsWith("vn "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 4) srcNrm.Add(new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3])));
                }
                else if (rawLine.StartsWith("f "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 4) continue;
                    int i0 = GetVert(p[1], srcPos, srcUv, srcNrm, outVerts, outUvs, outNrms, cache);
                    for (int i = 2; i < p.Length - 1; i++)
                    {
                        outTris.Add(i0);
                        outTris.Add(GetVert(p[i], srcPos, srcUv, srcNrm, outVerts, outUvs, outNrms, cache));
                        outTris.Add(GetVert(p[i + 1], srcPos, srcUv, srcNrm, outVerts, outUvs, outNrms, cache));
                    }
                }
            }

            if (outVerts.Count == 0 || outTris.Count == 0) return null;
            var mesh = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(objPath),
                indexFormat = outVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(outVerts);
            if (outUvs.Count == outVerts.Count && srcUv.Count > 0) mesh.SetUVs(0, outUvs);
            if (outNrms.Count == outVerts.Count && srcNrm.Count > 0) mesh.SetNormals(outNrms);
            else mesh.RecalculateNormals();
            mesh.SetTriangles(outTris, 0, true);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static float ParseF(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        private static int GetVert(
            string token,
            List<Vector3> srcPos, List<Vector2> srcUv, List<Vector3> srcNrm,
            List<Vector3> outVerts, List<Vector2> outUvs, List<Vector3> outNrms,
            Dictionary<string, int> cache)
        {
            if (cache.TryGetValue(token, out int existing)) return existing;
            var parts = token.Split('/');
            int vi = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) - 1;
            int ti = (parts.Length > 1 && parts[1].Length > 0) ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) - 1 : -1;
            int ni = (parts.Length > 2 && parts[2].Length > 0) ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) - 1 : -1;
            int idx = outVerts.Count;
            outVerts.Add(vi >= 0 && vi < srcPos.Count ? srcPos[vi] : Vector3.zero);
            outUvs.Add(ti >= 0 && ti < srcUv.Count ? srcUv[ti] : Vector2.zero);
            outNrms.Add(ni >= 0 && ni < srcNrm.Count ? srcNrm[ni] : Vector3.up);
            cache[token] = idx;
            return idx;
        }

        private static void SetFloat(SerializedObject so, string prop, float val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.floatValue = val;
        }
    }
}
