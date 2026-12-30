using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using Overdrive.Car;
using Overdrive.CameraSystem;
using Overdrive.Input;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Non-destructive Phase 1 builder.
    /// Never modifies Assets/Models/car.glb, map.glb, or their .meta files.
    /// </summary>
    public static class OverdrivePhase1Builder
    {
        private const string CarGlbPath = "Assets/Models/car.glb";
        private const string ControlsPath = "Assets/Settings/OverdriveControls.inputactions";
        private const string CarSoDir = "Assets/ScriptableObjects/Car";
        private const string CarMeshOutDir = "Assets/Models/WorkingCopies/CarMeshes";
        private const string CarMatOutDir = "Assets/Materials/Car";
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";

        [MenuItem("Overdrive/Rebuild Car Prefab (Phase 1)")]
        public static void BuildPhase1()
        {
            try
            {
                EnsureFolders();

                // 1. Create / update ScriptableObjects
                var spec = CreateOrLoadSpec();
                var grips = CreateOrLoadSurfaceGrips();
                var brand = CreateOrLoadBrandConfig();
                var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);

                // 2. Build non-destructive RS6 Avant GT prefab from car.glb copy
                BuildCarPrefab(spec, grips, brand, controls);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Car prefab rebuilt (TestTrack scene permanently removed).");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Phase 1 build failed: " + ex);
                throw;
            }
        }

        private static void EnsureFolders()
        {
            string[] folders =
            {
                CarSoDir, CarMeshOutDir, CarMatOutDir,
                "Assets/Prefabs/Car", "Assets/Scenes"
            };
            foreach (var f in folders)
            {
                if (!Directory.Exists(f)) Directory.CreateDirectory(f);
            }
        }

        private static CarSpecSO CreateOrLoadSpec()
        {
            string path = $"{CarSoDir}/RS6AvantGT_Spec.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CarSpecSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CarSpecSO>();
                asset.TorqueCurve = CarSpecSO.DefaultTorqueCurve();
                AssetDatabase.CreateAsset(asset, path);
            }
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static SurfaceGripProfileSO CreateOrLoadSurfaceGrips()
        {
            string path = $"{CarSoDir}/SurfaceGrips.asset";
            var asset = AssetDatabase.LoadAssetAtPath<SurfaceGripProfileSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<SurfaceGripProfileSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static CarBrandConfigSO CreateOrLoadBrandConfig()
        {
            string path = $"{CarSoDir}/CarBrandConfig.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CarBrandConfigSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CarBrandConfigSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static GameObject BuildCarPrefab(
            CarSpecSO spec,
            SurfaceGripProfileSO grips,
            CarBrandConfigSO brand,
            InputActionAsset controls)
        {
            var glbAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CarGlbPath);
            if (glbAsset == null)
                throw new FileNotFoundException($"Could not load {CarGlbPath}. Make sure glTFast has imported it.");

            // Create clean temporary scene to assemble prefab without mutating current open scene
            var tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(tempScene);

            try
            {
                var carRoot = new GameObject("RS6AvantGT");
                var visualRoot = new GameObject("Visuals");
                visualRoot.transform.SetParent(carRoot.transform, false);

                var modelInstance = (GameObject)PrefabUtility.InstantiatePrefab(glbAsset);
                // Unpack completely so we never alter the source GLB asset
                PrefabUtility.UnpackPrefabInstance(modelInstance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                modelInstance.transform.SetParent(visualRoot.transform, false);

                // Auto-detect the 0.01 cm->m scale bug found in Phase 0
                Bounds rawBounds = ComputeWorldBounds(modelInstance);
                float scaleFix = Mathf.Max(rawBounds.size.x, rawBounds.size.z) < 0.5f ? 100f : 1f;
                visualRoot.transform.localScale = Vector3.one * scaleFix;

                // Align lowest wheel/body point precisely to Y = 0
                Bounds scaledBounds = ComputeWorldBounds(modelInstance);
                visualRoot.transform.localPosition = new Vector3(
                    -scaledBounds.center.x,
                    -scaledBounds.min.y,
                    -scaledBounds.center.z
                );

                // Compute final car body bounds for logging and colliders
                Bounds finalBounds = ComputeWorldBounds(visualRoot);
                Debug.Log($"[Overdrive] car.glb scaled x{scaleFix} -> Size: {finalBounds.size:F3} m | Min: {finalBounds.min:F3} | Max: {finalBounds.max:F3}");

                // Clone materials into Assets/Materials/Car/ so we can tune glass/paint/culling safely
                var matCache = new Dictionary<Material, Material>();
                RemapMaterialsRecursively(modelInstance, matCache);

                // Combine the 4 wheels (564 nodes -> 4 meshes) and 4 calipers (400 nodes -> 4 meshes)
                var wheelNames = new[] { "3DWheel Front L", "3DWheel Front R", "3DWheel Rear L", "3DWheel Rear R" };
                var wheelOutNames = new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
                var caliperNames = new[] { "Calliper Front L_02", "Calliper Front R_03", "Calliper Rear L_04", "Calliper Rear R_05" };
                var caliperOutNames = new[] { "Caliper_FL", "Caliper_FR", "Caliper_RL", "Caliper_RR" };

                var wheelsHolder = new GameObject("WheelsVisual");
                wheelsHolder.transform.SetParent(carRoot.transform, false);
                var calipersHolder = new GameObject("CalipersVisual");
                calipersHolder.transform.SetParent(carRoot.transform, false);
                var wcHolder = new GameObject("WheelColliders");
                wcHolder.transform.SetParent(carRoot.transform, false);

                var wheelVisuals = new Transform[4];
                var caliperVisuals = new Transform[4];
                var wheelColliders = new WheelCollider[4];
                var wheelCenters = new Vector3[4];

                // Fallback coordinates matching Phase 0 measured car.glb x100 if node names ever vary
                Vector3[] fallbackCenters =
                {
                    new Vector3(-0.826f, 0.367f,  1.537f),
                    new Vector3( 0.826f, 0.367f,  1.537f),
                    new Vector3(-0.816f, 0.367f, -1.391f),
                    new Vector3( 0.816f, 0.367f, -1.391f)
                };

                for (int i = 0; i < 4; i++)
                {
                    Transform srcWheel = FindDeepChild(modelInstance.transform, wheelNames[i]);
                    Vector3 center = fallbackCenters[i];
                    if (srcWheel != null)
                    {
                        Bounds wheelBounds = ComputeWorldBounds(srcWheel.gameObject);
                        center = carRoot.transform.InverseTransformPoint(wheelBounds.center);
                        var wObj = CombineGroupIntoSingleObject(srcWheel, carRoot.transform, center, wheelOutNames[i], wheelsHolder.transform, matCache);
                        wheelVisuals[i] = wObj.transform;
                        srcWheel.gameObject.SetActive(false);
                        Debug.Log($"[Overdrive] Combined {wheelOutNames[i]} at {center:F3} m (diaY={wheelBounds.size.y:F3} m)");
                    }
                    else
                    {
                        Debug.LogWarning($"[Overdrive] Could not find node '{wheelNames[i]}' — using fallback position.");
                        var wObj = new GameObject(wheelOutNames[i]);
                        wObj.transform.SetParent(wheelsHolder.transform, false);
                        wObj.transform.localPosition = center;
                        wheelVisuals[i] = wObj.transform;
                    }
                    wheelCenters[i] = center;

                    // Caliper (pivots at wheel center so steering matches knuckle cleanly)
                    Transform srcCal = FindDeepChild(modelInstance.transform, caliperNames[i]);
                    if (srcCal != null)
                    {
                        var cObj = CombineGroupIntoSingleObject(srcCal, carRoot.transform, center, caliperOutNames[i], calipersHolder.transform, matCache);
                        caliperVisuals[i] = cObj.transform;
                        srcCal.gameObject.SetActive(false);
                    }
                    else
                    {
                        var cObj = new GameObject(caliperOutNames[i]);
                        cObj.transform.SetParent(calipersHolder.transform, false);
                        cObj.transform.localPosition = center;
                        caliperVisuals[i] = cObj.transform;
                    }

                    // WheelCollider positioned slightly above axle center so suspension targetPosition=0.50 rests right at tire height
                    var wcObj = new GameObject($"WC_{wheelOutNames[i]}");
                    wcObj.transform.SetParent(wcHolder.transform, false);
                    wcObj.transform.localPosition = new Vector3(
                        center.x,
                        center.y + spec.SuspensionDistance * spec.SuspensionTargetPosition,
                        center.z
                    );
                    var wc = wcObj.AddComponent<WheelCollider>();
                    wc.radius = spec.WheelRadius;
                    wc.mass = spec.WheelMass;
                    wc.suspensionDistance = spec.SuspensionDistance;
                    wheelColliders[i] = wc;
                }

                // Compound BoxColliders for chassis (smooth ground clearance so chassis never drags/snags!)
                var colHolder = new GameObject("Colliders");
                colHolder.transform.SetParent(carRoot.transform, false);

                var lowerCol = colHolder.AddComponent<BoxCollider>();
                lowerCol.center = new Vector3(0f, 0.62f, 0.04f);
                lowerCol.size = new Vector3(1.88f, 0.56f, 4.82f);

                var cabinObj = new GameObject("CabinCollider");
                cabinObj.transform.SetParent(colHolder.transform, false);
                var cabinCol = cabinObj.AddComponent<BoxCollider>();
                cabinCol.center = new Vector3(0f, 1.15f, -0.35f);
                cabinCol.size = new Vector3(1.56f, 0.54f, 2.75f);

                // Physics Rigidbody + Scripts
                var rb = carRoot.AddComponent<Rigidbody>();
                rb.mass = spec.MassKg;
                rb.centerOfMass = spec.CenterOfMassOffset;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

                var inputReader = carRoot.AddComponent<CarInputReader>();
                if (controls != null)
                {
                    inputReader.SetActionsAsset(controls);
                }

                var controller = carRoot.AddComponent<CarController>();
                var so = new SerializedObject(controller);
                so.FindProperty("spec").objectReferenceValue = spec;
                so.FindProperty("surfaceGrips").objectReferenceValue = grips;
                so.FindProperty("brandConfig").objectReferenceValue = brand;
                so.FindProperty("inputReader").objectReferenceValue = inputReader;
                so.FindProperty("wheelFL").objectReferenceValue = wheelColliders[0];
                so.FindProperty("wheelFR").objectReferenceValue = wheelColliders[1];
                so.FindProperty("wheelRL").objectReferenceValue = wheelColliders[2];
                so.FindProperty("wheelRR").objectReferenceValue = wheelColliders[3];
                so.FindProperty("visualWheelFL").objectReferenceValue = wheelVisuals[0];
                so.FindProperty("visualWheelFR").objectReferenceValue = wheelVisuals[1];
                so.FindProperty("visualWheelRL").objectReferenceValue = wheelVisuals[2];
                so.FindProperty("visualWheelRR").objectReferenceValue = wheelVisuals[3];
                so.FindProperty("visualCaliperFL").objectReferenceValue = caliperVisuals[0];
                so.FindProperty("visualCaliperFR").objectReferenceValue = caliperVisuals[1];
                so.FindProperty("visualCaliperRL").objectReferenceValue = caliperVisuals[2];
                so.FindProperty("visualCaliperRR").objectReferenceValue = caliperVisuals[3];
                so.ApplyModifiedPropertiesWithoutUndo();

                // Save prefab
                var prefab = PrefabUtility.SaveAsPrefabAsset(carRoot, CarPrefabPath);
                float wb = Mathf.Abs(wheelCenters[0].z - wheelCenters[2].z);
                Debug.Log($"[Overdrive] Saved {CarPrefabPath} | Measured wheelbase = {wb:F4} m | Wheels combined & ready.");
                return prefab;
            }
            finally
            {
                EditorSceneManager.CloseScene(tempScene, true);
            }
        }

        private static GameObject CombineGroupIntoSingleObject(
            Transform srcGroup,
            Transform carRoot,
            Vector3 pivotLocalToCar,
            string outName,
            Transform parent,
            Dictionary<Material, Material> matCache)
        {
            var renderers = srcGroup.GetComponentsInChildren<MeshRenderer>(true);
            var byMat = new Dictionary<Material, List<CombineInstance>>();
            Matrix4x4 toPivot = Matrix4x4.Translate(-pivotLocalToCar) * carRoot.worldToLocalMatrix;

            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                var sharedMats = r.sharedMaterials;
                int subCount = Mathf.Min(mesh.subMeshCount, sharedMats.Length);
                for (int s = 0; s < subCount; s++)
                {
                    var mat = sharedMats[s];
                    if (mat == null) continue;
                    if (matCache.TryGetValue(mat, out var cloned)) mat = cloned;

                    if (!byMat.TryGetValue(mat, out var list))
                    {
                        list = new List<CombineInstance>();
                        byMat[mat] = list;
                    }
                    list.Add(new CombineInstance
                    {
                        mesh = mesh,
                        subMeshIndex = s,
                        transform = toPivot * mf.transform.localToWorldMatrix
                    });
                }
            }

            // Combine each material bucket into one submesh, then combine submeshes into one Mesh asset
            var finalMats = new List<Material>();
            var subMeshCombines = new List<CombineInstance>();
            var tempMeshes = new List<Mesh>();

            foreach (var kv in byMat)
            {
                var sub = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                sub.CombineMeshes(kv.Value.ToArray(), true, true);
                tempMeshes.Add(sub);
                finalMats.Add(kv.Key);
                subMeshCombines.Add(new CombineInstance { mesh = sub, subMeshIndex = 0, transform = Matrix4x4.identity });
            }

            var finalMesh = new Mesh { name = outName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            finalMesh.CombineMeshes(subMeshCombines.ToArray(), false, false);
            finalMesh.RecalculateBounds();

            foreach (var t in tempMeshes) UnityEngine.Object.DestroyImmediate(t);

            string meshPath = $"{CarMeshOutDir}/{outName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(finalMesh, meshPath);

            var go = new GameObject(outName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pivotLocalToCar;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var outMf = go.AddComponent<MeshFilter>();
            outMf.sharedMesh = finalMesh;
            var outMr = go.AddComponent<MeshRenderer>();
            outMr.sharedMaterials = finalMats.ToArray();
            return go;
        }

        private static void RemapMaterialsRecursively(GameObject root, Dictionary<Material, Material> cache)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (!cache.TryGetValue(m, out var copy))
                    {
                        string safeName = SanitizeFileName(m.name);
                        string path = $"{CarMatOutDir}/{safeName}.mat";
                        copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (copy == null)
                        {
                            copy = new Material(m);
                            copy.name = safeName;

                            // Optimize double-sided opaque materials (keep two-sided on glass/badges only)
                            string lower = safeName.ToLowerInvariant();
                            bool isGlass = lower.Contains("window") || lower.Contains("glass");
                            bool isBadge = lower.Contains("badge") || lower.Contains("plate");
                            if (!isGlass && !isBadge && copy.HasProperty("_Cull"))
                            {
                                copy.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
                            }
                            if (isGlass && copy.HasProperty("_BaseColor"))
                            {
                                var c = copy.GetColor("_BaseColor");
                                c.a = lower.Contains("red_glass") ? 0.65f : 0.32f;
                                copy.SetColor("_BaseColor", c);
                            }
                            AssetDatabase.CreateAsset(copy, path);
                        }
                        cache[m] = copy;
                    }
                    mats[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(':', '_').Replace(' ', '_');
        }

        private static Bounds ComputeWorldBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in renderers)
            {
                if (!hasBounds) { bounds = r.bounds; hasBounds = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindDeepChild(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        // TestTrack scene builder intentionally removed; OpenWorld.unity is the sole scene.

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, SurfaceType surface, bool addCollider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!addCollider)
            {
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            else
            {
                go.AddComponent<SurfaceTag>().SurfaceType = surface;
            }
            return go;
        }

        private static Texture2D CreateGridTexture(string path, Color fill, Color line, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x < 4 || y < 4 || x > size - 5 || y > size - 5;
                    bool mid = Mathf.Abs(x - size / 2) < 2 || Mathf.Abs(y - size / 2) < 2;
                    pixels[y * size + x] = (border || mid) ? line : fill;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreateUrpMat(string path, Texture2D tex, float smoothness, Vector2 tiling)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetTextureScale("_BaseMap", tiling);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateSolidUrpMat(string path, Color color, float smoothness)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
