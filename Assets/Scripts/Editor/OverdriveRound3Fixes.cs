using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Applies Round 3 fixes:
    /// 1. Centralizes mouse pointer locking in CursorLockController (both OpenWorld & TestTrack).
    /// 2. Enables _EMISSION keyword on CarLens_Emissive.mat (root cause of vanished brake/tail lights!),
    ///    positions rear/centre lamp strips flush against glass, tones down ReverseSpot so it never floods walls,
    ///    and tightens Bloom scatter for crisp deep-red halos.
    /// 3. Updates Day/Night start time to 07:00 morning (Auto Cycle), Always Day = 11:00, Always Night = 22:00,
    ///    and updates the Pause Menu button label to Time of Day.
    /// Never touches Assets/Models/car.glb or Assets/Models/map.glb.
    /// </summary>
    public static class OverdriveRound3Fixes
    {
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";
        private const string LensMatPath = "Assets/Materials/Car/CarLens_Emissive.mat";
        private const string BeamMatPath = "Assets/Materials/Graphics/HeadlightBeamCone.mat";
        private const string DayNightCfgPath = "Assets/ScriptableObjects/Graphics/DefaultDayNightConfig.asset";
        private const string OpenWorldPath = "Assets/Scenes/OpenWorld.unity";
        private const string TestTrackPath = "Assets/Scenes/TestTrack.unity";

        [MenuItem("Overdrive/Apply Round 3 Fixes (Cursor, Brake Lights, Time of Day)")]
        public static void ApplyAll()
        {
            try
            {
                // 1. CRITICAL FIX: Enable _EMISSION keyword on CarLens_Emissive.mat!
                FixLensEmissiveMaterial();

                // 2. Slightly tighten volumetric cone near fade so beams originate cleanly at front lamps
                FixHeadlightBeamMaterial();

                // 3. Tighten Bloom halo scatter on High & Medium Global Volume profiles
                TuneBloomHalo("Assets/Settings/Volumes/Overdrive_Volume_High.asset", threshold: 1.35f, intensity: 0.25f, scatter: 0.42f);
                TuneBloomHalo("Assets/Settings/Volumes/Overdrive_Volume_Med.asset", threshold: 1.40f, intensity: 0.19f, scatter: 0.38f);

                // 4. Update DefaultDayNightConfig.asset (Start 07:00 morning, Always Day 11:00, Always Night 22:00)
                UpdateDayNightConfig();

                // 5. Fix RS6AvantGT.prefab rear lenses, ReverseSpot wall flood, and CarLightsController tuning
                UpdateCarPrefab();

                // 6. Wire CursorLockController & update Time of Day button + 07:00 preview in both scenes
                if (File.Exists(TestTrackPath))
                    UpdateScene(TestTrackPath);
                if (File.Exists(OpenWorldPath))
                    UpdateScene(OpenWorldPath);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Round 3 fixes applied cleanly (OpenWorld.unity open & saved).");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Round 3 fixes failed: " + ex);
                throw;
            }
        }

        private static void FixLensEmissiveMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(LensMatPath);
            if (mat == null) return;
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            mat.SetColor("_BaseColor", new Color(0.25f, 0.02f, 0.02f, 1f));
            mat.SetColor("_EmissionColor", Color.black);
            mat.SetFloat("_Smoothness", 0.90f);
            mat.SetFloat("_Cull", (float)CullMode.Back);
            EditorUtility.SetDirty(mat);
            Debug.Log("[Overdrive] Enabled _EMISSION keyword on CarLens_Emissive.mat");
        }

        private static void FixHeadlightBeamMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BeamMatPath);
            if (mat == null) return;
            if (mat.HasProperty("_NearFade")) mat.SetFloat("_NearFade", 0.04f);
            EditorUtility.SetDirty(mat);
        }

        private static void TuneBloomHalo(string path, float threshold, float intensity, float scatter)
        {
            var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (prof == null) return;
            if (prof.TryGet<Bloom>(out var b))
            {
                b.threshold.Override(threshold);
                b.intensity.Override(intensity);
                b.scatter.Override(scatter);
                EditorUtility.SetDirty(prof);
            }
        }

        private static void UpdateDayNightConfig()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<DayNightConfigSO>(DayNightCfgPath);
            if (cfg == null) return;
            cfg.CycleLengthMinutes = 20f;
            cfg.StartTimeHours = 7.0f;
            cfg.ToggleDayHour = 11.0f;
            cfg.ToggleNightHour = 22.0f;
            EditorUtility.SetDirty(cfg);
        }

        private static void UpdateCarPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            try
            {
                var lr = root.transform.Find("CarLightsRig");
                if (lr != null)
                {
                    // Rear lens strips positioned flush/visible right along the sculpted RS6 Avant GT lamps
                    ConfigureLens(lr.Find("TailLens_L"),       new Vector3(-0.60f, 0.858f, -2.275f), new Vector3(0.28f, 0.026f, 0.024f));
                    ConfigureLens(lr.Find("TailLens_R"),       new Vector3( 0.60f, 0.858f, -2.275f), new Vector3(0.28f, 0.026f, 0.024f));
                    ConfigureLens(lr.Find("BrakeLens_L"),      new Vector3(-0.60f, 0.892f, -2.265f), new Vector3(0.28f, 0.030f, 0.024f));
                    ConfigureLens(lr.Find("BrakeLens_R"),      new Vector3( 0.60f, 0.892f, -2.265f), new Vector3(0.28f, 0.030f, 0.024f));
                    ConfigureLens(lr.Find("BrakeLens_Center"), new Vector3( 0.00f, 1.318f, -2.038f), new Vector3(0.44f, 0.024f, 0.024f));
                    ConfigureLens(lr.Find("ReverseLens_L"),    new Vector3(-0.44f, 0.848f, -2.325f), new Vector3(0.14f, 0.022f, 0.022f));
                    ConfigureLens(lr.Find("ReverseLens_R"),    new Vector3( 0.44f, 0.848f, -2.325f), new Vector3(0.14f, 0.022f, 0.022f));

                    // Rear red spill spots (~2 m behind bumper, never washing white body)
                    ConfigureRearSpill(lr.Find("BrakeGlow_L"), new Vector3(-0.66f, 0.78f, -2.44f));
                    ConfigureRearSpill(lr.Find("BrakeGlow_R"), new Vector3( 0.66f, 0.78f, -2.44f));

                    // Small, soft downward reverse light (ONLY in R — never floods walls!)
                    var rev = lr.Find("ReverseSpot");
                    if (rev != null)
                    {
                        rev.localPosition = new Vector3(0f, 0.76f, -2.46f);
                        rev.localRotation = Quaternion.Euler(32f, 180f, 0f);
                        var l = rev.GetComponent<Light>();
                        if (l != null)
                        {
                            l.type = LightType.Spot;
                            l.range = 4.0f;
                            l.spotAngle = 55f;
                            l.innerSpotAngle = 25f;
                            l.intensity = 3.5f;
                            l.color = new Color(0.95f, 0.96f, 1f, 1f);
                            l.shadows = LightShadows.None;
                        }
                    }

                    // Ensure headlight volumetric cones start right at front lamps
                    SetLocalPos(lr.Find("LowBeamCone_L"),  new Vector3(-0.68f, 0.66f, 2.26f));
                    SetLocalPos(lr.Find("LowBeamCone_R"),  new Vector3( 0.68f, 0.66f, 2.26f));
                    SetLocalPos(lr.Find("HighBeamCone_L"), new Vector3(-0.64f, 0.68f, 2.26f));
                    SetLocalPos(lr.Find("HighBeamCone_R"), new Vector3( 0.64f, 0.68f, 2.26f));
                }

                // Sync CarLightsController serialized values cleanly
                var lc = root.GetComponent<CarLightsController>();
                if (lc != null)
                {
                    var so = new SerializedObject(lc);
                    SetFloat(so, "tailSpillIntensityNight", 0.85f);
                    SetFloat(so, "brakeSpillIntensityNight", 2.65f);
                    SetFloat(so, "brakeSpillIntensityDay", 0.25f);
                    SetFloat(so, "reverseLightIntensity", 3.5f);
                    SetFloat(so, "tailEmissionNight", 0.90f);
                    SetFloat(so, "tailEmissionDay", 0.65f);
                    SetFloat(so, "brakeEmissionNight", 2.85f);
                    SetFloat(so, "brakeEmissionDay", 2.35f);
                    var colP = so.FindProperty("deepRedTint");
                    if (colP != null) colP.colorValue = new Color(1.0f, 0.012f, 0.008f, 1f);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void ConfigureLens(Transform t, Vector3 pos, Vector3 scale)
        {
            if (t == null) return;
            t.localPosition = pos;
            t.localScale = scale;
            var r = t.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private static void ConfigureRearSpill(Transform t, Vector3 pos)
        {
            if (t == null) return;
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(26f, 180f, 0f);
            var l = t.GetComponent<Light>();
            if (l == null) return;
            l.type = LightType.Spot;
            l.range = 2.6f;
            l.spotAngle = 70f;
            l.innerSpotAngle = 35f;
            l.intensity = 2.65f;
            l.color = new Color(1.0f, 0.012f, 0.008f, 1f);
            l.shadows = LightShadows.None;
        }

        private static void UpdateScene(string scenePath)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // 1. Add/wire single centralized CursorLockController
            var pauseMenu = UnityEngine.Object.FindAnyObjectByType<PauseMenuUI>();
            var fullMap = UnityEngine.Object.FindAnyObjectByType<FullMapUI>();
            var cursorCtrl = UnityEngine.Object.FindAnyObjectByType<CursorLockController>();
            if (cursorCtrl == null)
            {
                var go = new GameObject("CursorLockController");
                cursorCtrl = go.AddComponent<CursorLockController>();
            }
            cursorCtrl.BindReferences(pauseMenu, fullMap);
            EditorUtility.SetDirty(cursorCtrl);

            // 2. Rename Day/Night button in Pause Menu to Time of Day (Auto Cycle default)
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t == null || !t.gameObject.scene.isLoaded) continue;
                if (t.name.StartsWith("Btn_Time"))
                {
                    t.name = "Btn_Time_Of_Day";
                    var lbl = t.GetComponentInChildren<Text>(true);
                    if (lbl != null)
                    {
                        lbl.text = "Time of Day: Auto Cycle";
                        lbl.resizeTextForBestFit = true;
                        lbl.resizeTextMinSize = 11;
                        lbl.resizeTextMaxSize = lbl.fontSize;
                        EditorUtility.SetDirty(lbl);
                    }
                    EditorUtility.SetDirty(t.gameObject);
                }
            }

            // 3. Apply 07:00 morning preview immediately in Editor!
            var dn = UnityEngine.Object.FindAnyObjectByType<EnvironmentDayNight>();
            if (dn != null)
            {
                dn.ApplyEditorPreview();
                EditorUtility.SetDirty(dn);
            }

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void SetLocalPos(Transform t, Vector3 pos)
        {
            if (t != null) t.localPosition = pos;
        }

        private static void SetFloat(SerializedObject so, string prop, float val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.floatValue = val;
        }
    }
}
