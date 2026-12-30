using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Overdrive.Car;
using Overdrive.CameraSystem;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Non-destructive Phase 2 builder.
    /// Updates RS6AvantGT.prefab (using Blender-split working copies in Assets/Models/WorkingCopies/CarSplit/)
    /// and wires cameras, steering wheel, lights, Day/Night, and Dry/Wet in TestTrack.unity.
    /// Never modifies original Assets/Models/car.glb, map.glb, or their .meta files.
    /// </summary>
    public static class OverdrivePhase2Builder
    {
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";
        private const string TestTrackScenePath = "Assets/Scenes/TestTrack.unity";
        private const string SplitDir = "Assets/Models/WorkingCopies/CarSplit";
        private const string CarMatDir = "Assets/Materials/Car";

        private static readonly Vector3 SwPivotLocalInCar = new Vector3(-0.380f, 0.896f, 0.456f);
        private const float SwColumnTiltDeg = 21.66f;

        [MenuItem("Overdrive/Apply Phase 2 (Split Car, Lights, Cameras)")]
        public static void ApplyPhase2()
        {
            try
            {
                // 1. Force import check on split GLBs
                AssetDatabase.Refresh();
                var swAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SplitDir}/SteeringWheel.glb");
                var intAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SplitDir}/InteriorNoWheel.glb");
                var lfAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SplitDir}/Lights_Front.glb");
                var lrAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SplitDir}/Lights_Rear.glb");

                if (swAsset == null || intAsset == null || lfAsset == null || lrAsset == null)
                    throw new FileNotFoundException($"Missing split GLB assets in {SplitDir}. Ensure glTFast imported all 4 files.");

                // 2. Edit RS6AvantGT.prefab safely
                UpdateCarPrefab(swAsset, intAsset, lfAsset, lrAsset);

                // 3. Wire TestTrack scene
                UpdateTestTrackScene();

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Phase 2 applied successfully!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Phase 2 build failed: " + ex);
                throw;
            }
        }

        private static void UpdateCarPrefab(
            GameObject swAsset,
            GameObject intAsset,
            GameObject lfAsset,
            GameObject lrAsset)
        {
            var root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            try
            {
                // Clean up any previous Phase 2 generated container so rebuilding is idempotent
                var oldPhase2 = root.transform.Find("Phase2Parts");
                if (oldPhase2 != null) UnityEngine.Object.DestroyImmediate(oldPhase2.gameObject);
                var oldLights = root.transform.Find("CarLightsRig");
                if (oldLights != null) UnityEngine.Object.DestroyImmediate(oldLights.gameObject);
                var oldCamMounts = root.transform.Find("CameraMounts");
                if (oldCamMounts != null) UnityEngine.Object.DestroyImmediate(oldCamMounts.gameObject);
                var oldCtrl = root.GetComponent<CarLightsController>();
                if (oldCtrl != null) UnityEngine.Object.DestroyImmediate(oldCtrl);

                // Compute exact offset from the original car's Interior mesh so our Blender-split parts align to 0.000 m!
                Vector3 alignOffset = Vector3.zero;
                Material interiorMat = FindMaterial("InteriorA_Material1");
                Material lightMat = FindMaterial("LightA_Material1");

                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string nm = r.name;
                    if (nm.Contains("Kit1_Interior_Geo_lodA") && !nm.Contains("emis"))
                    {
                        Bounds origB = r.bounds;
                        alignOffset = new Vector3(0f, origB.min.y - 0.245f, 0f);
                        // Grab exact existing interior material copy
                        if (r.sharedMaterial != null && r.sharedMaterial.name.Contains("InteriorA"))
                            interiorMat = r.sharedMaterial;
                        r.gameObject.SetActive(false);
                        Debug.Log($"[Overdrive] Disabled merged interior '{nm}' (bounds ctr={origB.center:F3}, minY={origB.min.y:F3})");
                    }
                    else if (nm.Contains("Kit1_Light_Geo_lodA"))
                    {
                        if (r.sharedMaterial != null && r.sharedMaterial.name.Contains("LightA"))
                            lightMat = r.sharedMaterial;
                        r.gameObject.SetActive(false);
                        Debug.Log($"[Overdrive] Disabled merged lights '{nm}'");
                    }
                }

                // Compute exact Visuals vertical alignment (remember Phase 1 shifted Visuals so tire bottoms = y=0)
                var visuals = root.transform.Find("Visuals");
                Vector3 visualsShift = visuals != null ? visuals.localPosition : Vector3.zero;
                Debug.Log($"[Overdrive] Car Visuals shift = {visualsShift:F4}");

                // Container for split parts
                var p2 = new GameObject("Phase2Parts");
                p2.transform.SetParent(root.transform, false);
                p2.transform.localPosition = visualsShift;

                // Instantiate InteriorNoWheel
                var intGo = InstantiateUnpacked(intAsset, p2.transform, "InteriorNoWheel", interiorMat);
                intGo.transform.localPosition = Vector3.zero;

                // Instantiate SteeringWheel inside a column-tilted pivot so local Z rotation spins cleanly along the shaft!
                var swPivot = new GameObject("SteeringWheelPivot");
                swPivot.transform.SetParent(p2.transform, false);
                swPivot.transform.localPosition = SwPivotLocalInCar;
                swPivot.transform.localRotation = Quaternion.Euler(SwColumnTiltDeg, 0f, 0f);

                var swSpinner = new GameObject("SteeringWheelSpinner");
                swSpinner.transform.SetParent(swPivot.transform, false);
                swSpinner.transform.localPosition = Vector3.zero;
                swSpinner.transform.localRotation = Quaternion.identity;

                var swMesh = InstantiateUnpacked(swAsset, swSpinner.transform, "SteeringWheelMesh", interiorMat);
                // Counter-rotate child mesh so at steer=0 it sits flush with dashboard geometry
                swMesh.transform.localPosition = Vector3.zero;
                swMesh.transform.localRotation = Quaternion.Inverse(swPivot.transform.localRotation);

                // Instantiate Lights_Front & Lights_Rear (static housing geometry)
                InstantiateUnpacked(lfAsset, p2.transform, "Lights_Front", lightMat);
                InstantiateUnpacked(lrAsset, p2.transform, "Lights_Rear", lightMat);

                // ======================== CAR LIGHTS RIG ========================
                var lightsRig = new GameObject("CarLightsRig");
                lightsRig.transform.SetParent(root.transform, false);

                // Real URP Spot Lights (no shadows for Target B performance!)
                var lowL = CreateSpotLight("LowBeam_L", lightsRig.transform, new Vector3(-0.72f, 0.67f, 2.24f), Quaternion.Euler(7f, 0f, 0f), 65f, 58f, new Color(0.96f, 0.98f, 1.0f), 40f);
                var lowR = CreateSpotLight("LowBeam_R", lightsRig.transform, new Vector3( 0.72f, 0.67f, 2.24f), Quaternion.Euler(7f, 0f, 0f), 65f, 58f, new Color(0.96f, 0.98f, 1.0f), 40f);
                var highL = CreateSpotLight("HighBeam_L", lightsRig.transform, new Vector3(-0.68f, 0.69f, 2.26f), Quaternion.Euler(2f, 0f, 0f), 175f, 46f, new Color(1.0f, 0.99f, 0.95f), 90f);
                var highR = CreateSpotLight("HighBeam_R", lightsRig.transform, new Vector3( 0.68f, 0.69f, 2.26f), Quaternion.Euler(2f, 0f, 0f), 175f, 46f, new Color(1.0f, 0.99f, 0.95f), 90f);

                var brGlowL = CreatePointLight("BrakeGlow_L", lightsRig.transform, new Vector3(-0.66f, 0.88f, -2.42f), 3.6f, new Color(1f, 0.08f, 0.04f), 12f);
                var brGlowR = CreatePointLight("BrakeGlow_R", lightsRig.transform, new Vector3( 0.66f, 0.88f, -2.42f), 3.6f, new Color(1f, 0.08f, 0.04f), 12f);
                var revSpot = CreateSpotLight("ReverseSpot", lightsRig.transform, new Vector3(0f, 0.82f, -2.46f), Quaternion.Euler(8f, 180f, 0f), 18f, 75f, Color.white, 22f);

                // Emissive lens material (URP Lit with emission enabled)
                var emMat = GetOrCreateEmissiveMat($"{CarMatDir}/CarLens_Emissive.mat");

                var hlStripL = CreateLensStrip("HeadLens_L", lightsRig.transform, new Vector3(-0.67f, 0.665f, 2.13f) + visualsShift, Quaternion.Euler(0f, -22f, 0f), new Vector3(0.24f, 0.032f, 0.025f), emMat);
                var hlStripR = CreateLensStrip("HeadLens_R", lightsRig.transform, new Vector3( 0.67f, 0.665f, 2.13f) + visualsShift, Quaternion.Euler(0f,  22f, 0f), new Vector3(0.24f, 0.032f, 0.025f), emMat);

                var tlStripL = CreateLensStrip("TailLens_L", lightsRig.transform, new Vector3(-0.60f, 0.855f, -2.25f) + visualsShift, Quaternion.Euler(0f,  18f, 0f), new Vector3(0.28f, 0.026f, 0.020f), emMat);
                var tlStripR = CreateLensStrip("TailLens_R", lightsRig.transform, new Vector3( 0.60f, 0.855f, -2.25f) + visualsShift, Quaternion.Euler(0f, -18f, 0f), new Vector3(0.28f, 0.026f, 0.020f), emMat);

                var brStripL = CreateLensStrip("BrakeLens_L", lightsRig.transform, new Vector3(-0.60f, 0.888f, -2.24f) + visualsShift, Quaternion.Euler(0f,  18f, 0f), new Vector3(0.28f, 0.028f, 0.020f), emMat);
                var brStripR = CreateLensStrip("BrakeLens_R", lightsRig.transform, new Vector3( 0.60f, 0.888f, -2.24f) + visualsShift, Quaternion.Euler(0f, -18f, 0f), new Vector3(0.28f, 0.028f, 0.020f), emMat);
                var brCenter = CreateLensStrip("BrakeLens_Center", lightsRig.transform, new Vector3(0f, 1.315f, -2.02f) + visualsShift, Quaternion.identity, new Vector3(0.42f, 0.022f, 0.022f), emMat);

                var rvStripL = CreateLensStrip("ReverseLens_L", lightsRig.transform, new Vector3(-0.44f, 0.845f, -2.31f) + visualsShift, Quaternion.Euler(0f,  10f, 0f), new Vector3(0.14f, 0.020f, 0.020f), emMat);
                var rvStripR = CreateLensStrip("ReverseLens_R", lightsRig.transform, new Vector3( 0.44f, 0.845f, -2.31f) + visualsShift, Quaternion.Euler(0f, -10f, 0f), new Vector3(0.14f, 0.020f, 0.020f), emMat);

                var lightsCtrl = root.AddComponent<CarLightsController>();
                var lso = new SerializedObject(lightsCtrl);
                lso.FindProperty("car").objectReferenceValue = root.GetComponent<CarController>();
                lso.FindProperty("inputReader").objectReferenceValue = root.GetComponent<CarInputReader>();
                SetArray(lso.FindProperty("lowBeamLights"), lowL, lowR);
                SetArray(lso.FindProperty("highBeamLights"), highL, highR);
                SetArray(lso.FindProperty("brakeGlowLights"), brGlowL, brGlowR);
                SetArray(lso.FindProperty("reverseLights"), revSpot);
                SetArray(lso.FindProperty("headlightEmissives"), hlStripL, hlStripR);
                SetArray(lso.FindProperty("tailEmissives"), tlStripL, tlStripR);
                SetArray(lso.FindProperty("brakeEmissives"), brStripL, brStripR, brCenter);
                SetArray(lso.FindProperty("reverseEmissives"), rvStripL, rvStripR);
                lso.ApplyModifiedPropertiesWithoutUndo();

                // ======================== INTERIOR & REAR-VIEW MOUNTS ========================
                var camMounts = new GameObject("CameraMounts");
                camMounts.transform.SetParent(root.transform, false);

                // Driver eye position (LHD at x = -0.380 m, looking slightly down over steering wheel & hood)
                var eyeMount = new GameObject("InteriorCameraMount");
                eyeMount.transform.SetParent(camMounts.transform, false);
                eyeMount.transform.localPosition = new Vector3(-0.380f, 1.145f, 0.03f) + visualsShift;
                eyeMount.transform.localRotation = Quaternion.Euler(6.5f, 0f, 0f);

                // Rear-facing low-res camera at rear trunk (disabled until reversing in Interior view!)
                var rvCamGo = new GameObject("RearViewCamera");
                rvCamGo.transform.SetParent(camMounts.transform, false);
                rvCamGo.transform.localPosition = new Vector3(0f, 1.02f, -2.52f) + visualsShift;
                rvCamGo.transform.localRotation = Quaternion.Euler(6f, 180f, 0f);
                var rvCam = rvCamGo.AddComponent<Camera>();
                rvCam.fieldOfView = 72f;
                rvCam.nearClipPlane = 0.25f;
                rvCam.farClipPlane = 180f;
                rvCam.enabled = false;

                // Interior rear-view screen quad fitted right onto the cockpit rear-view mirror housing
                var rvScreen = GameObject.CreatePrimitive(PrimitiveType.Quad);
                rvScreen.name = "RearViewScreen";
                rvScreen.transform.SetParent(camMounts.transform, false);
                rvScreen.transform.localPosition = new Vector3(0.0f, 1.258f, 0.432f) + visualsShift;
                // Quad faces -Z (toward driver inside cockpit)
                rvScreen.transform.localRotation = Quaternion.Euler(6f, 180f, 0f);
                rvScreen.transform.localScale = new Vector3(0.20f, 0.068f, 1f);
                UnityEngine.Object.DestroyImmediate(rvScreen.GetComponent<Collider>());
                var rvRend = rvScreen.GetComponent<Renderer>();
                rvRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rvRend.receiveShadows = false;
                rvRend.sharedMaterial = GetOrCreateEmissiveMat($"{CarMatDir}/RearViewScreen.mat");
                rvScreen.SetActive(false);

                // Save updated prefab
                PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
                Debug.Log($"[Overdrive] Updated {CarPrefabPath} with SteeringWheelPivot, split lights, interior eye mount, and RearViewScreen.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void UpdateTestTrackScene()
        {
            var scene = EditorSceneManager.OpenScene(TestTrackScenePath, OpenSceneMode.Single);
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var input = car != null ? car.GetComponent<CarInputReader>() : null;
            var lights = car != null ? car.GetComponent<CarLightsController>() : null;

            // Remove old Phase 2 system holder if re-running
            var oldSys = GameObject.Find("EnvironmentSystems");
            if (oldSys != null) UnityEngine.Object.DestroyImmediate(oldSys);
            var oldBar = GameObject.Find("Phase2DebugBar");
            if (oldBar != null) UnityEngine.Object.DestroyImmediate(oldBar);

            var mainCamGo = Camera.main != null ? Camera.main.gameObject : GameObject.Find("Main Camera");
            if (mainCamGo != null && car != null)
            {
                var oldChase = mainCamGo.GetComponent<BasicChaseCamera>();
                if (oldChase != null) UnityEngine.Object.DestroyImmediate(oldChase);

                var rig = mainCamGo.GetComponent<CameraRigController>();
                if (rig == null) rig = mainCamGo.AddComponent<CameraRigController>();

                var eyeMount = FindChildByName(car.transform, "InteriorCameraMount");
                var swSpinner = FindChildByName(car.transform, "SteeringWheelSpinner");
                var rvCamTr = FindChildByName(car.transform, "RearViewCamera");
                var rvScreenTr = FindChildByName(car.transform, "RearViewScreen");

                rig.SetReferences(
                    car,
                    input,
                    eyeMount,
                    swSpinner,
                    rvCamTr != null ? rvCamTr.GetComponent<Camera>() : null,
                    rvScreenTr != null ? rvScreenTr.gameObject : null
                );
            }

            // EnvironmentSystems: Day/Night + Dry/Wet
            var envGo = new GameObject("EnvironmentSystems");
            var dayNight = envGo.AddComponent<EnvironmentDayNight>();
            var wetRoad = envGo.AddComponent<WetRoadController>();

            var asphaltMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/TestTrack/Asphalt.mat");
            var skidMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/TestTrack/SkidPad.mat");
            var wso = new SerializedObject(wetRoad);
            wso.FindProperty("car").objectReferenceValue = car;
            var roadArr = wso.FindProperty("roadMaterials");
            var matList = new List<Material>();
            if (asphaltMat != null) matList.Add(asphaltMat);
            if (skidMat != null) matList.Add(skidMat);
            roadArr.arraySize = matList.Count;
            for (int i = 0; i < matList.Count; i++)
                roadArr.GetArrayElementAtIndex(i).objectReferenceValue = matList[i];
            wso.ApplyModifiedPropertiesWithoutUndo();

            // Minimal Phase 2 control bar (Day/Night, Dry/Wet, Lights, Camera, M/Esc hints)
            var barGo = new GameObject("Phase2DebugBar");
            var bar = barGo.AddComponent<Phase2DebugBar>();
            var bso = new SerializedObject(bar);
            bso.FindProperty("inputReader").objectReferenceValue = input;
            bso.FindProperty("lights").objectReferenceValue = lights;
            bso.FindProperty("cameraRig").objectReferenceValue = mainCamGo != null ? mainCamGo.GetComponent<CameraRigController>() : null;
            bso.FindProperty("dayNight").objectReferenceValue = dayNight;
            bso.FindProperty("wetRoad").objectReferenceValue = wetRoad;
            bso.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, TestTrackScenePath);
            Debug.Log($"[Overdrive] Updated {TestTrackScenePath} with CameraRigController, Day/Night, Dry/Wet, and Phase2DebugBar.");
        }

        private static GameObject InstantiateUnpacked(GameObject glbAsset, Transform parent, string name, Material overrideMat)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(glbAsset);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            if (overrideMat != null)
            {
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterial = overrideMat;
                }
            }
            return go;
        }

        private static Light CreateSpotLight(string name, Transform parent, Vector3 pos, Quaternion rot, float range, float angle, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.5f;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        private static Light CreatePointLight(string name, Transform parent, Vector3 pos, float range, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        private static Renderer CreateLensStrip(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        private static Material GetOrCreateEmissiveMat(string path)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", Color.black);
                mat.SetFloat("_Smoothness", 0.9f);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
                AssetDatabase.CreateAsset(mat, path);
            }
            return mat;
        }

        private static Material FindMaterial(string contains)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { CarMatDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.Contains(contains))
                    return AssetDatabase.LoadAssetAtPath<Material>(p);
            }
            return null;
        }

        private static void SetArray<T>(SerializedProperty prop, params T[] items) where T : UnityEngine.Object
        {
            prop.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        private static Transform FindChildByName(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChildByName(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
