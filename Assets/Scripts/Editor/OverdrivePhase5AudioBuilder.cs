using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Overdrive.Audio;
using Overdrive.Car;
using Overdrive.Input;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Configures the 13 WAV files in Assets/Audio/, creates/updates DefaultAudioConfig.asset,
    /// wires CarAudioController on RS6AvantGT.prefab (shared across both scenes), cleans up old
    /// audio references/controllers, updates Credits/Controls/Volume texts, and leaves OpenWorld.unity open.
    /// </summary>
    public static class OverdrivePhase5AudioBuilder
    {
        private const string AudioRoot = "Assets/Audio";
        private const string ConfigDir = "Assets/ScriptableObjects/Audio";
        private const string ConfigPath = "Assets/ScriptableObjects/Audio/DefaultAudioConfig.asset";
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";
        private const string OpenWorldPath = "Assets/Scenes/OpenWorld.unity";
        private const string TestTrackPath = "Assets/Scenes/TestTrack.unity";

        private static readonly string CreditsBody =
            "OVERDRIVE — CREDITS & LICENCES\n\n" +
            "3D MODELS\n" +
            "• 2024 Audi RS6 Avant GT — Ddiaz Design (Sketchfab)\n" +
            "  CC-BY-NC-SA-4.0 (NonCommercial, ShareAlike)\n" +
            "• drive for speed - map — amogusstrikesback2 (Sketchfab)\n" +
            "  CC-BY-NC-ND-4.0 (Local/personal use only — NoDerivatives)\n\n" +
            "Note: Check Audi trademark rules before any public release.";

        private static readonly string ControlsBody =
            "W  /  Up       —  Accelerate\n" +
            "S  /  Down     —  Brake (hold when stopped: Reverse)\n" +
            "A / D          —  Steer Left / Right\n" +
            "Space          —  Handbrake\n" +
            "I              —  Engine Start / Stop\n" +
            "H (hold)       —  Horn\n" +
            "L              —  Headlights Toggle\n" +
            "F (hold)       —  High Beam\n" +
            "C              —  Change Camera (Chase / Free / Interior)\n" +
            "Mouse (Free)   —  Orbit Camera\n" +
            "M              —  Full Map (Pauses Game)\n" +
            "Esc            —  Pause Menu\n" +
            "R              —  Reset Car";

        [MenuItem("Overdrive/Wire New 13-WAV Audio Setup")]
        public static void WireNewAudioAll()
        {
            try
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                ConfigureAudioImporters();
                var config = CreateOrUpdateAudioConfig();
                WireCarPrefab(config);

                if (File.Exists(TestTrackPath))
                {
                    WireScene(TestTrackPath, config);
                }
                if (File.Exists(OpenWorldPath))
                {
                    WireScene(OpenWorldPath, config);
                }

                // Leave OpenWorld.unity open and saved as active scene.
                if (File.Exists(OpenWorldPath))
                {
                    EditorSceneManager.OpenScene(OpenWorldPath, OpenSceneMode.Single);
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                ValidateNoMissingAudioRefs();
                Debug.Log("[Overdrive] New 13-WAV audio setup wired across RS6AvantGT.prefab, TestTrack.unity, and OpenWorld.unity!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] New audio setup failed: " + ex);
                throw;
            }
        }

        private static void ConfigureAudioImporters()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioRoot });
            int count = 0;
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                // All 13 WAVs combined are only ~3.1 MB.
                // Using DecompressOnLoad + PCM guarantees zero decode latency, zero Vorbis loop-seam padding,
                // and supports non-destructive GetData() makeup gain on road_wind_noise.wav.
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.PCM;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = false;
                importer.loadInBackground = false;
                var iso = new SerializedObject(importer);
                var normProp = iso.FindProperty("m_Normalize");
                if (normProp != null)
                {
                    normProp.boolValue = false;
                    iso.ApplyModifiedPropertiesWithoutUndo();
                }
                importer.SaveAndReimport();
                count++;
            }
            Debug.Log($"[Overdrive] Configured AudioImporter (PCM, DecompressOnLoad, PreserveSampleRate) for {count} clip(s).");
        }

        private static AudioConfigSO CreateOrUpdateAudioConfig()
        {
            Directory.CreateDirectory(ConfigDir);
            var config = AssetDatabase.LoadAssetAtPath<AudioConfigSO>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<AudioConfigSO>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            config.buttonClickClip = LoadClip("button_click.wav");
            config.carBumpClip = LoadClip("car_bump.wav");
            config.carCrashClip = LoadClip("car_crash.wav");
            config.carHornClip = LoadClip("car_horn.wav");
            config.engineHighRpmClip = LoadClip("engine_high_rpm.wav");
            config.engineIdleClip = LoadClip("engine_idle.wav");
            config.engineLowRpmClip = LoadClip("engine_low_rpm.wav");
            config.engineStartClip = LoadClip("engine_start.wav");
            config.engineStopClip = LoadClip("engine_stop.wav");
            config.gearShiftClip = LoadClip("gear_shift.wav");
            config.reverseWhineClip = LoadClip("reverse_whine.wav");
            config.roadWindNoiseClip = LoadClip("road_wind_noise.wav");
            config.tireSkidClip = LoadClip("tire_skid.wav");

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return config;
        }

        private static AudioClip LoadClip(string fileName)
        {
            string path = $"{AudioRoot}/{fileName}";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null)
                throw new FileNotFoundException($"Missing required audio clip: {path}");
            return clip;
        }

        private static void WireCarPrefab(AudioConfigSO config)
        {
            var root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            try
            {
                var car = root.GetComponent<CarController>();
                var input = root.GetComponent<CarInputReader>();
                var audio = root.GetComponent<CarAudioController>();
                if (audio == null) audio = root.AddComponent<CarAudioController>();

                var so = new SerializedObject(audio);
                so.FindProperty("car").objectReferenceValue = car;
                so.FindProperty("inputReader").objectReferenceValue = input;
                so.FindProperty("config").objectReferenceValue = config;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
                Debug.Log($"[Overdrive] Wired CarAudioController onto {CarPrefabPath}.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void WireScene(string scenePath, AudioConfigSO config)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // 1. Remove obsolete AmbientAudioController GameObject if present.
            var oldAmb = GameObject.Find("AmbientAudioController");
            while (oldAmb != null)
            {
                UnityEngine.Object.DestroyImmediate(oldAmb);
                oldAmb = GameObject.Find("AmbientAudioController");
            }

            // 2. Clean up any duplicate scene-level CarAudioController added onto the car prefab instance.
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            if (car != null)
            {
                var audioComps = car.GetComponents<CarAudioController>();
                bool keptPrefabOne = false;
                foreach (var comp in audioComps)
                {
                    if (PrefabUtility.IsPartOfPrefabInstance(comp) && !PrefabUtility.IsAddedComponentOverride(comp))
                    {
                        keptPrefabOne = true;
                        var so = new SerializedObject(comp);
                        so.FindProperty("car").objectReferenceValue = car;
                        so.FindProperty("inputReader").objectReferenceValue = car.GetComponent<CarInputReader>();
                        so.FindProperty("config").objectReferenceValue = config;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(comp);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(comp);
                    }
                }
                if (!keptPrefabOne)
                {
                    var added = car.gameObject.AddComponent<CarAudioController>();
                    var so = new SerializedObject(added);
                    so.FindProperty("car").objectReferenceValue = car;
                    so.FindProperty("inputReader").objectReferenceValue = car.GetComponent<CarInputReader>();
                    so.FindProperty("config").objectReferenceValue = config;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(added);
                }
            }

            // 3. Wire UISoundPlayer to DefaultAudioConfig.asset.
            var uiSound = UnityEngine.Object.FindAnyObjectByType<UISoundPlayer>();
            if (uiSound != null)
            {
                var so = new SerializedObject(uiSound);
                so.FindProperty("config").objectReferenceValue = config;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(uiSound);
            }

            // 4. Update CreditsText (remove all old audio credits), ControlsText (add I & H), and Volume Note.
            var credObj = FindInactiveByName("CreditsText");
            if (credObj != null)
            {
                var txt = credObj.GetComponent<Text>();
                if (txt != null)
                {
                    txt.text = CreditsBody;
                    txt.fontSize = 15;
                    EditorUtility.SetDirty(txt);
                }
            }

            var ctrlObj = FindInactiveByName("ControlsText");
            if (ctrlObj != null)
            {
                var txt = ctrlObj.GetComponent<Text>();
                if (txt != null)
                {
                    txt.text = ControlsBody;
                    txt.fontSize = 15;
                    EditorUtility.SetDirty(txt);
                }
            }

            var volPanel = FindInactiveByName("VolumePanel");
            if (volPanel != null)
            {
                var noteTr = volPanel.transform.Find("Note");
                if (noteTr != null)
                {
                    var txt = noteTr.GetComponent<Text>();
                    if (txt != null)
                    {
                        txt.text = "Engine, Effects, and Ambient levels.";
                        EditorUtility.SetDirty(txt);
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log($"[Overdrive] Wired scene audio & UI texts: {scenePath}");
        }

        private static void ValidateNoMissingAudioRefs()
        {
            string[] paths = { OpenWorldPath, TestTrackPath };
            foreach (var p in paths)
            {
                if (!File.Exists(p)) continue;
                var scene = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
                foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                {
                    if (mb == null)
                    {
                        Debug.LogWarning($"[Overdrive] Missing MonoBehaviour script in {scene.name}");
                        continue;
                    }
                    if (mb is CarAudioController || mb is UISoundPlayer)
                    {
                        var so = new SerializedObject(mb);
                        var cfgProp = so.FindProperty("config");
                        if (cfgProp == null || cfgProp.objectReferenceValue == null)
                        {
                            Debug.LogError($"[Overdrive] Unassigned AudioConfigSO on {mb.GetType().Name} in {scene.name}");
                        }
                        else if (cfgProp.objectReferenceValue is AudioConfigSO cfg)
                        {
                            CheckClip(cfg.buttonClickClip, "buttonClickClip", scene.name);
                            CheckClip(cfg.carBumpClip, "carBumpClip", scene.name);
                            CheckClip(cfg.carCrashClip, "carCrashClip", scene.name);
                            CheckClip(cfg.carHornClip, "carHornClip", scene.name);
                            CheckClip(cfg.engineHighRpmClip, "engineHighRpmClip", scene.name);
                            CheckClip(cfg.engineIdleClip, "engineIdleClip", scene.name);
                            CheckClip(cfg.engineLowRpmClip, "engineLowRpmClip", scene.name);
                            CheckClip(cfg.engineStartClip, "engineStartClip", scene.name);
                            CheckClip(cfg.engineStopClip, "engineStopClip", scene.name);
                            CheckClip(cfg.gearShiftClip, "gearShiftClip", scene.name);
                            CheckClip(cfg.reverseWhineClip, "reverseWhineClip", scene.name);
                            CheckClip(cfg.roadWindNoiseClip, "roadWindNoiseClip", scene.name);
                            CheckClip(cfg.tireSkidClip, "tireSkidClip", scene.name);
                        }
                        if (mb is CarAudioController)
                        {
                            if (so.FindProperty("car")?.objectReferenceValue == null)
                                Debug.LogError($"[Overdrive] Unassigned car on CarAudioController in {scene.name}");
                            if (so.FindProperty("inputReader")?.objectReferenceValue == null)
                                Debug.LogError($"[Overdrive] Unassigned inputReader on CarAudioController in {scene.name}");
                        }
                    }
                }
            }
            if (File.Exists(OpenWorldPath))
                EditorSceneManager.OpenScene(OpenWorldPath, OpenSceneMode.Single);
        }

        private static void CheckClip(AudioClip clip, string fieldName, string sceneName)
        {
            if (clip == null)
                Debug.LogError($"[Overdrive] Missing AudioClip '{fieldName}' in AudioConfigSO ({sceneName})");
        }

        private static GameObject FindInactiveByName(string name)
        {
            foreach (var tr in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (tr != null && tr.gameObject.scene.IsValid() && tr.name == name)
                    return tr.gameObject;
            }
            return null;
        }
    }
}
