using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using TMPro;
using Overdrive.Audio;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Step 2 of the OVERDRIVE UI Redesign:
    /// Builds the isolated 3D Garage display stage (red Audi RS6 Avant clone, zero physics/scripts),
    /// adds PlayerProfileManager + singleton MenuMusicPlayer, rebuilds Main Menu, Pause Menu (2 tabs: MAP/SETTINGS),
    /// Controls/Confirm/Rename/Toast popups, restyles Loading Screen and Driving HUD fonts/colors only,
    /// preserves FullMapUI completely, and saves OpenWorld.unity.
    /// </summary>
    public static class OverdriveUIRedesignScene
    {
        private const int MenuGarageLayer = 12;
        private const string MenuGarageLayerName = "MenuGarage";

        [MenuItem("Overdrive/UI Redesign/2. Build Garage Car & Redesign OpenWorld UI")]
        public static void RunAll()
        {
            EnsureMenuGarageLayer();

            var font = OverdriveUIRedesignAssets.LoadTitanFont();
            var outlineMat = OverdriveUIRedesignAssets.LoadOutlineMat();
            var thinMat = OverdriveUIRedesignAssets.LoadThinMat();
            var inkMat = OverdriveUIRedesignAssets.LoadInkMat();
            if (font == null)
            {
                Debug.LogError("[Overdrive] TitanOne SDF not found. Run Step 1 first.");
                return;
            }

            var uiRoot = GameObject.Find("OverdriveUI");
            if (uiRoot == null)
            {
                Debug.LogError("[Overdrive] OverdriveUI Canvas not found in active scene.");
                return;
            }

            // Ensure CanvasScaler matches DESIGN.md
            var scaler = uiRoot.GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }

            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var inputReader = UnityEngine.Object.FindAnyObjectByType<CarInputReader>();
            var settings = UnityEngine.Object.FindAnyObjectByType<SettingsManager>();
            var saveManager = UnityEngine.Object.FindAnyObjectByType<GameSaveManager>();
            var gameFlow = UnityEngine.Object.FindAnyObjectByType<GameFlowManager>();
            var uiSound = UnityEngine.Object.FindAnyObjectByType<UISoundPlayer>();
            var fullMap = UnityEngine.Object.FindAnyObjectByType<FullMapUI>();
            var mainMenu = UnityEngine.Object.FindAnyObjectByType<MainMenuUI>();
            var pauseMenu = UnityEngine.Object.FindAnyObjectByType<GtaPauseMenuUI>();
            var loadingScreen = UnityEngine.Object.FindAnyObjectByType<LoadingScreenUI>();

            var profileMgr = EnsurePlayerProfileManager();
            var musicPlayer = EnsureMenuMusicPlayer(settings);

            // 1. Build isolated 3D red Audi garage stage
            var (stageRoot, carPivot, garageCam, garageRT) = BuildGarageStage();

            // 2. Rescue FullMapOverlay before replacing Pause Menu visuals
            Transform fullMapOverlay = RescueFullMapOverlay(fullMap, uiRoot.transform);

            // 3. Rebuild Pause Menu (2 tabs: MAP + SETTINGS, no gear button, 5 audio sliders, no Wet/Dry)
            if (pauseMenu != null)
                RebuildPauseMenu(pauseMenu, car, inputReader, settings, fullMap, fullMapOverlay, uiSound, saveManager, gameFlow, musicPlayer, profileMgr, font, outlineMat, thinMat, inkMat);

            // 4. Rebuild Main Menu (match menu.png + settings.png)
            if (mainMenu != null)
                RebuildMainMenu(mainMenu, gameFlow, settings, uiSound, profileMgr, inputReader, stageRoot, carPivot, garageCam, garageRT, font, outlineMat, thinMat, inkMat);

            // 5. Restyle Loading Screen
            if (loadingScreen != null)
                RestyleLoadingScreen(loadingScreen, font, outlineMat, thinMat);

            // 6. Restyle Driving HUD (fonts & colors ONLY — zero position/anchor/size changes)
            RestyleDrivingHudFontsAndColors(uiRoot.transform, font, outlineMat, thinMat);

            // 7. Wire GameFlowManager music reference
            if (gameFlow != null)
            {
                var gso = new SerializedObject(gameFlow);
                var mp = gso.FindProperty("menuMusic");
                if (mp != null) mp.objectReferenceValue = musicPlayer;
                gso.ApplyModifiedPropertiesWithoutUndo();
            }

            // Ensure clean initial active state (Main Menu visible, Pause & Loading hidden)
            if (uiRoot.transform.Find("GtaPauseMenuController/GtaPauseMenuOverlay") is Transform po) po.gameObject.SetActive(false);
            if (uiRoot.transform.Find("LoadingScreenController/LoadingScreenOverlay") is Transform lo) lo.gameObject.SetActive(false);
            if (uiRoot.transform.Find("MainMenuController/MainMenuOverlay") is Transform mo) mo.gameObject.SetActive(true);

            // Put MainMenuController cleanly after HUD and PauseMenu so ordering is crisp
            if (mainMenu != null) mainMenu.transform.SetAsLastSibling();
            if (loadingScreen != null) loadingScreen.transform.SetAsLastSibling();

            // Force road dry on WetRoadController reference too (without editing WetRoadController.cs)
            var wr = UnityEngine.Object.FindAnyObjectByType<Overdrive.Lights.WetRoadController>();
            if (wr != null)
            {
                var wso = new SerializedObject(wr);
                var sw = wso.FindProperty("startWet");
                if (sw != null) sw.boolValue = false;
                wso.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[Overdrive] UI Redesign Step 2 completed & OpenWorld.unity saved.");
        }

        private static void EnsureMenuGarageLayer()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            if (layers != null && MenuGarageLayer < layers.arraySize)
            {
                var slot = layers.GetArrayElementAtIndex(MenuGarageLayer);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = MenuGarageLayerName;
                    tm.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static PlayerProfileManager EnsurePlayerProfileManager()
        {
            var existing = UnityEngine.Object.FindAnyObjectByType<PlayerProfileManager>();
            if (existing != null) return existing;
            var host = GameObject.Find("GameFlowSystems") ?? new GameObject("GameFlowSystems");
            return host.AddComponent<PlayerProfileManager>();
        }

        private static MenuMusicPlayer EnsureMenuMusicPlayer(SettingsManager settings)
        {
            var existing = UnityEngine.Object.FindAnyObjectByType<MenuMusicPlayer>();
            GameObject go = existing != null ? existing.gameObject : new GameObject("MenuMusicPlayer");
            if (existing == null) existing = go.AddComponent<MenuMusicPlayer>();

            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/music.wav");
            var so = new SerializedObject(existing);
            so.FindProperty("musicClip").objectReferenceValue = clip;
            so.FindProperty("settings").objectReferenceValue = settings;
            so.FindProperty("fadeDurationSeconds").floatValue = 0.5f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return existing;
        }

        private static (GameObject stage, Transform pivot, Camera cam, RenderTexture rt) BuildGarageStage()
        {
            var old = GameObject.Find("GarageDisplayStage");
            if (old != null) UnityEngine.Object.DestroyImmediate(old);

            var stage = new GameObject("GarageDisplayStage");
            stage.transform.position = new Vector3(0f, -500f, 0f);

            var pivot = new GameObject("CarPivot").transform;
            pivot.SetParent(stage.transform, false);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.Euler(0f, -34f, 0f);

            var carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Car/RS6AvantGT.prefab");
            var shadowMat = AssetDatabase.LoadAssetAtPath<Material>(OverdriveUIRedesignAssets.ContactShadowMatPath);

            if (carPrefab != null)
            {
                var carClone = PrefabUtility.InstantiatePrefab(carPrefab) as GameObject;
                PrefabUtility.UnpackPrefabInstance(carClone, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                carClone.name = "DisplayAudi_RS6";
                carClone.transform.SetParent(pivot, false);
                carClone.transform.localPosition = Vector3.zero;
                carClone.transform.localRotation = Quaternion.identity;

                // Strip ALL gameplay/physics/audio/camera/probe scripts
                var monos = carClone.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = monos.Length - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(monos[i]);
                foreach (var rb in carClone.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(rb);
                foreach (var col in carClone.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(col);
                foreach (var wc in carClone.GetComponentsInChildren<WheelCollider>(true)) UnityEngine.Object.DestroyImmediate(wc);
                foreach (var rp in carClone.GetComponentsInChildren<ReflectionProbe>(true)) UnityEngine.Object.DestroyImmediate(rp);
                foreach (var l in carClone.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l);

                // Delete non-visual / light-beam children
                string[] removeChildren = { "WheelColliders", "Colliders", "CarLightsRig", "CameraMounts", "Car_ContactAO", "CarReflectionProbe" };
                foreach (string childName in removeChildren)
                {
                    var t = carClone.transform.Find(childName);
                    if (t != null) UnityEngine.Object.DestroyImmediate(t.gameObject);
                }

                // Ground car cleanly while preserving ALL original GLB materials, textures, wheels, rims, and colors!
                Bounds b = new Bounds();
                bool init = false;
                foreach (var r in carClone.GetComponentsInChildren<Renderer>(true))
                {
                    if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds);
                }
                if (init)
                {
                    Vector3 offset = new Vector3(-b.center.x, stage.transform.position.y - b.min.y, -b.center.z);
                    carClone.transform.position += offset;
                }
            }

            // Soft contact shadow directly beneath the car (rotates with car!)
            var shadowQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            shadowQuad.name = "ContactShadow";
            UnityEngine.Object.DestroyImmediate(shadowQuad.GetComponent<Collider>());
            shadowQuad.transform.SetParent(pivot, false);
            shadowQuad.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            shadowQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shadowQuad.transform.localScale = new Vector3(3.3f, 6.4f, 1f);
            if (shadowMat != null) shadowQuad.GetComponent<MeshRenderer>().sharedMaterial = shadowMat;

            // Dedicated balanced studio lights culled STRICTLY to MenuGarage layer
            CreateStudioLight(stage.transform, "StudioKeyLight", LightType.Directional, new Color(1f, 0.97f, 0.93f), 1.15f, Quaternion.Euler(48f, -42f, 0f));
            CreateStudioLight(stage.transform, "StudioFillLight", LightType.Directional, new Color(0.84f, 0.92f, 1f), 0.45f, Quaternion.Euler(20f, 130f, 0f));
            CreateStudioLight(stage.transform, "StudioRimLight", LightType.Directional, Color.white, 0.55f, Quaternion.Euler(32f, 200f, 0f));

            // Dedicated transparent-clear fixed garage camera
            var rt = OverdriveUIRedesignAssets.CreateGarageRenderTexture();
            var camGO = new GameObject("GarageCamera");
            camGO.transform.SetParent(stage.transform, false);
            camGO.transform.localPosition = new Vector3(0f, 1.38f, 7.65f);
            camGO.transform.LookAt(stage.transform.position + new Vector3(0f, 0.52f, 0f));

            var cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << MenuGarageLayer;
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 40f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;

            var uacd = camGO.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = false;
            uacd.antialiasing = AntialiasingMode.None;
            uacd.requiresColorOption = CameraOverrideOption.Off;
            uacd.requiresDepthOption = CameraOverrideOption.Off;

            SetLayerRecursive(stage, MenuGarageLayer);
            return (stage, pivot, cam, rt);
        }

        private static void CreateStudioLight(Transform parent, string name, LightType type, Color color, float intensity, Quaternion rot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = rot;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.cullingMask = 1 << MenuGarageLayer;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
                SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
        }

        private static Transform RescueFullMapOverlay(FullMapUI fullMap, Transform safeParent)
        {
            if (fullMap == null) return null;
            var so = new SerializedObject(fullMap);
            var panelObj = so.FindProperty("panelRoot")?.objectReferenceValue as GameObject;
            if (panelObj != null)
            {
                panelObj.transform.SetParent(safeParent, false);
                panelObj.SetActive(false);
                return panelObj.transform;
            }
            return null;
        }

        private static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        private static GameObject SpawnPrefab(string name, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{OverdriveUIRedesignAssets.PrefabsDir}/{name}.prefab");
            if (prefab == null)
            {
                Debug.LogError("[Overdrive] Missing prefab: " + name);
                return new GameObject(name, typeof(RectTransform));
            }
            var inst = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            inst.name = name;
            return inst;
        }

        private static BackdropBlurOverlay CreateBackdropBlur(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            OverdriveUIRedesignAssets.Stretch(go.GetComponent<RectTransform>());

            var blurGO = new GameObject("BlurredCapture", typeof(RectTransform), typeof(RawImage));
            blurGO.transform.SetParent(go.transform, false);
            OverdriveUIRedesignAssets.Stretch(blurGO.GetComponent<RectTransform>());
            var raw = blurGO.GetComponent<RawImage>();
            raw.color = Color.white;
            raw.raycastTarget = true;
            raw.enabled = false;

            var tintGO = new GameObject("DarkenTint", typeof(RectTransform), typeof(Image));
            tintGO.transform.SetParent(go.transform, false);
            OverdriveUIRedesignAssets.Stretch(tintGO.GetComponent<RectTransform>());
            var tint = tintGO.GetComponent<Image>();
            tint.color = new Color(0.075f, 0.118f, 0.243f, 0.44f);
            tint.raycastTarget = true;

            var overlay = go.AddComponent<BackdropBlurOverlay>();
            overlay.Bind(raw, tint);
            go.SetActive(false);
            return overlay;
        }

        private static (TopBarController ctrl, Button gearBtn) BuildTopBar(
            Transform parent, PlayerProfileManager profile, bool showGear,
            ProfileRenamePopup rename, ComingSoonToast toast)
        {
            var barGO = new GameObject("TopBar", typeof(RectTransform));
            barGO.transform.SetParent(parent, false);
            var brt = barGO.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0, 1);
            brt.anchorMax = new Vector2(1, 1);
            brt.pivot = new Vector2(0.5f, 1);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(0, 118);

            // Top-left: ONE joined continuous frame flush with top & left edges
            var joined = SpawnPrefab("TopPanel_Joined", barGO.transform);
            var jrt = joined.GetComponent<RectTransform>();
            jrt.anchorMin = new Vector2(0, 1);
            jrt.anchorMax = new Vector2(0, 1);
            jrt.pivot = new Vector2(0, 1);
            jrt.anchoredPosition = Vector2.zero;
            jrt.sizeDelta = new Vector2(950, 118);

            // Top-right: Gear button (Main Menu only, 24px from right, centered at y = -52) + overdrive_name.png logo (32px gap)
            Button gearBtn = null;
            float wordmarkRightOffset = 24f;
            if (showGear)
            {
                var gearGO = SpawnPrefab("Btn_Icon_Gear", barGO.transform);
                var grt = gearGO.GetComponent<RectTransform>();
                grt.anchorMin = new Vector2(1, 1);
                grt.anchorMax = new Vector2(1, 1);
                grt.pivot = new Vector2(1, 0.5f);
                grt.anchoredPosition = new Vector2(-24, -52);
                grt.sizeDelta = new Vector2(72, 72);
                gearBtn = gearGO.GetComponent<Button>();
                wordmarkRightOffset = 128f; // 24 margin + 72 gear + 32 gap
            }

            var wm = SpawnPrefab("Overdrive_Wordmark", barGO.transform);
            var wrt = wm.GetComponent<RectTransform>();
            var wmImg = wm.GetComponent<Image>();
            float aspect = (wmImg != null && wmImg.sprite != null && wmImg.sprite.rect.height > 0.01f)
                ? (wmImg.sprite.rect.width / wmImg.sprite.rect.height) : 5.016f;
            wrt.anchorMin = new Vector2(1, 1);
            wrt.anchorMax = new Vector2(1, 1);
            wrt.pivot = new Vector2(1, 0.5f);
            wrt.anchoredPosition = new Vector2(-wordmarkRightOffset, -52);
            wrt.sizeDelta = new Vector2(400, Mathf.Round(400f / aspect));

            var topBar = barGO.AddComponent<TopBarController>();
            topBar.Bind(
                profile,
                joined.transform.Find("ProfileButton")?.GetComponent<Button>(),
                joined.transform.Find("PlayerName")?.GetComponent<TMP_Text>(),
                joined.transform.Find("PlayerID")?.GetComponent<TMP_Text>(),
                joined.transform.Find("XPValue")?.GetComponent<TMP_Text>(),
                joined.transform.Find("DiamondValue")?.GetComponent<TMP_Text>(),
                joined.transform.Find("XPPlusBtn")?.GetComponent<Button>(),
                joined.transform.Find("DiamondPlusBtn")?.GetComponent<Button>(),
                rename, toast, gearBtn);

            return (topBar, gearBtn);
        }

        private static SettingsCardsController BuildThreeSettingsCards(
            Transform parent, SettingsManager settings, TMP_FontAsset font, Material outlineMat, Material thinMat, float topY, float cardWidth)
        {
            // Card 1: GRAPHICS (Stepped slider Low/Medium/High)
            var gfxCard = SpawnPrefab("UI_Card", parent);
            gfxCard.name = "Card_Graphics";
            PlaceCard(gfxCard.GetComponent<RectTransform>(), topY, new Vector2(cardWidth, 134));
            gfxCard.transform.Find("Icon").GetComponent<Image>().sprite = OverdriveUIRedesignAssets.LoadSprite("icon_monitor");
            gfxCard.transform.Find("Title").GetComponent<TMP_Text>().text = "GRAPHICS";

            var qLbl = OverdriveUIRedesignAssets.MakeTMP(gfxCard.transform, "QualityLabel", "QUALITY", 26, font, outlineMat, TextAlignmentOptions.Right);
            SetRightPos(qLbl.rectTransform, 580, 12, new Vector2(180, 40));

            var stepSliderGO = SpawnPrefab("UI_SteppedSlider", gfxCard.transform);
            SetRightPos(stepSliderGO.GetComponent<RectTransform>(), 40, 2, new Vector2(520, 72));
            var gfxSlider = stepSliderGO.transform.Find("Slider").GetComponent<Slider>();
            var gfxLabels = new TMP_Text[]
            {
                stepSliderGO.transform.Find("StepLabel_0")?.GetComponent<TMP_Text>(),
                stepSliderGO.transform.Find("StepLabel_1")?.GetComponent<TMP_Text>(),
                stepSliderGO.transform.Find("StepLabel_2")?.GetComponent<TMP_Text>()
            };

            // Card 2: AUDIO (5 sliders: Master, Music, Engine, Effects, Ambient)
            var audCard = SpawnPrefab("UI_Card", parent);
            audCard.name = "Card_Audio";
            PlaceCard(audCard.GetComponent<RectTransform>(), topY - 215f, new Vector2(cardWidth, 268));
            audCard.transform.Find("Icon").GetComponent<Image>().sprite = OverdriveUIRedesignAssets.LoadSprite("icon_speaker");
            audCard.transform.Find("Title").GetComponent<TMP_Text>().text = "AUDIO";

            string[] rowNames = { "MASTER VOLUME", "MUSIC VOLUME", "ENGINE VOLUME", "EFFECTS VOLUME", "AMBIENT VOLUME" };
            var sliders = new Slider[5];
            var percents = new TMP_Text[5];
            for (int i = 0; i < 5; i++)
            {
                float ry = 88f - i * 44f;
                var lbl = OverdriveUIRedesignAssets.MakeTMP(audCard.transform, $"AudioLabel_{i}", rowNames[i], 22, font, outlineMat, TextAlignmentOptions.Right);
                SetRightPos(lbl.rectTransform, 566, ry, new Vector2(260, 34));

                var sGO = SpawnPrefab("UI_Slider", audCard.transform);
                SetRightPos(sGO.GetComponent<RectTransform>(), 34, ry, new Vector2(516, 38));
                sliders[i] = sGO.transform.Find("Slider").GetComponent<Slider>();
                percents[i] = sGO.transform.Find("Percent")?.GetComponent<TMP_Text>();
            }

            // Card 3: GAMEPLAY (Time of Day selector ONLY — no Road Wet/Dry!)
            var gpCard = SpawnPrefab("UI_Card", parent);
            gpCard.name = "Card_Gameplay";
            PlaceCard(gpCard.GetComponent<RectTransform>(), topY - 426f, new Vector2(cardWidth, 126));
            gpCard.transform.Find("Icon").GetComponent<Image>().sprite = OverdriveUIRedesignAssets.LoadSprite("icon_steering_wheel");
            gpCard.transform.Find("Title").GetComponent<TMP_Text>().text = "GAMEPLAY";

            var tLbl = OverdriveUIRedesignAssets.MakeTMP(gpCard.transform, "TimeLabel", "TIME OF DAY", 26, font, outlineMat, TextAlignmentOptions.Right);
            SetRightPos(tLbl.rectTransform, 560, 0, new Vector2(230, 42));

            var selGO = SpawnPrefab("UI_Selector", gpCard.transform);
            SetRightPos(selGO.GetComponent<RectTransform>(), 40, 0, new Vector2(490, 66));

            var ctrl = parent.gameObject.AddComponent<SettingsCardsController>();
            ctrl.Bind(
                settings,
                gfxSlider, gfxLabels,
                sliders, percents,
                selGO.transform.Find("PrevBtn")?.GetComponent<Button>(),
                selGO.transform.Find("NextBtn")?.GetComponent<Button>(),
                selGO.transform.Find("Value")?.GetComponent<TMP_Text>());
            return ctrl;
        }

        private static ControlsWindowUI BuildControlsWindow(
            Transform parent, CarInputReader inputReader, TMP_FontAsset font, Material outlineMat, Material inkMat)
        {
            var win = SpawnPrefab("UI_Window", parent);
            win.name = "ControlsWindow";
            var wrt = win.GetComponent<RectTransform>();
            wrt.sizeDelta = new Vector2(1260, 740);
            wrt.anchoredPosition = new Vector2(0, -34);
            win.transform.Find("HeaderBar/Title").GetComponent<TMP_Text>().text = "CONTROLS";

            var entries = UIControlsBinder.GetBindings(inputReader);
            var rows = new GameObject[entries.Count];
            var keys = new TMP_Text[entries.Count];
            var actions = new TMP_Text[entries.Count];

            // 2 clean columns inside a navy dark card
            var card = SpawnPrefab("UI_Card", win.transform);
            card.name = "ControlsCard";
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(1170, 500);
            crt.anchoredPosition = new Vector2(0, -10);
            card.transform.Find("Icon").gameObject.SetActive(false);
            card.transform.Find("Title").gameObject.SetActive(false);

            int perCol = Mathf.CeilToInt(entries.Count / 2f);
            for (int i = 0; i < entries.Count; i++)
            {
                int col = i / perCol;
                int row = i % perCol;
                var rGO = SpawnPrefab("UI_KeycapRow", card.transform);
                var rrt = rGO.GetComponent<RectTransform>();
                rrt.anchorMin = new Vector2(0, 1);
                rrt.anchorMax = new Vector2(0, 1);
                rrt.pivot = new Vector2(0, 1);
                rrt.anchoredPosition = new Vector2(36 + col * 560, -28 - row * 64);
                rrt.sizeDelta = new Vector2(540, 56);

                var kt = rGO.transform.Find("Keycap/KeyText").GetComponent<TMP_Text>();
                var at = rGO.transform.Find("ActionText").GetComponent<TMP_Text>();
                kt.text = entries[i].Keycaps;
                at.text = entries[i].ActionLabel;

                rows[i] = rGO;
                keys[i] = kt;
                actions[i] = at;
            }

            var backBtn = OverdriveUIRedesignAssets.CreateButtonObject("BackBtn", "btn_cyan", "icon_arrow_left", "BACK", new Vector2(260, 74), 30, false, font, outlineMat, win.transform);
            var brt = backBtn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0);
            brt.anchorMax = new Vector2(0.5f, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.anchoredPosition = new Vector2(0, 26);

            var comp = win.AddComponent<ControlsWindowUI>();
            comp.Bind(inputReader, win, win.transform.Find("CloseBtn")?.GetComponent<Button>(), backBtn.GetComponent<Button>(), rows, keys, actions);
            win.SetActive(false);
            return comp;
        }

        private static ProfileRenamePopup BuildRenamePopup(
            Transform parent, PlayerProfileManager profile, TMP_FontAsset font, Material outlineMat, Material thinMat, Material inkMat)
        {
            var win = SpawnPrefab("UI_Window", parent);
            win.name = "RenameProfilePopup";
            win.GetComponent<RectTransform>().sizeDelta = new Vector2(680, 350);
            win.transform.Find("HeaderBar/Title").GetComponent<TMP_Text>().text = "EDIT NAME";

            var inputGO = new GameObject("NameInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inputGO.transform.SetParent(win.transform, false);
            var irt = inputGO.GetComponent<RectTransform>();
            irt.sizeDelta = new Vector2(520, 72);
            irt.anchoredPosition = new Vector2(0, 22);
            var ibg = inputGO.GetComponent<Image>();
            ibg.sprite = OverdriveUIRedesignAssets.LoadSprite("keycap_white");
            ibg.type = Image.Type.Sliced;

            var ta = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            ta.transform.SetParent(inputGO.transform, false);
            OverdriveUIRedesignAssets.Stretch(ta.GetComponent<RectTransform>(), 20, 10, 20, 14);

            var itxt = OverdriveUIRedesignAssets.MakeTMP(ta.transform, "Text", "", 30, font, inkMat, TextAlignmentOptions.Center, OverdriveUIRedesignAssets.Ink);
            OverdriveUIRedesignAssets.Stretch(itxt.rectTransform);
            var ph = OverdriveUIRedesignAssets.MakeTMP(ta.transform, "Placeholder", "PLAYER", 28, font, null, TextAlignmentOptions.Center, new Color(0.14f, 0.15f, 0.32f, 0.45f));
            OverdriveUIRedesignAssets.Stretch(ph.rectTransform);

            var input = inputGO.GetComponent<TMP_InputField>();
            input.textViewport = ta.GetComponent<RectTransform>();
            input.textComponent = itxt;
            input.placeholder = ph;
            input.characterLimit = PlayerProfileManager.MaxNameLength;

            var err = OverdriveUIRedesignAssets.MakeTMP(win.transform, "ErrorText", "", 20, font, thinMat, TextAlignmentOptions.Center, OverdriveUIRedesignAssets.Pink);
            err.rectTransform.sizeDelta = new Vector2(520, 30);
            err.rectTransform.anchoredPosition = new Vector2(0, -34);

            var cancel = OverdriveUIRedesignAssets.CreateButtonObject("CancelBtn", "btn_navy", null, "CANCEL", new Vector2(220, 70), 28, false, font, outlineMat, win.transform);
            SetBottomCenter(cancel.GetComponent<RectTransform>(), -130, 28);
            var save = OverdriveUIRedesignAssets.CreateButtonObject("SaveBtn", "btn_yellow", "icon_check", "SAVE", new Vector2(240, 70), 28, true, font, outlineMat, win.transform);
            SetBottomCenter(save.GetComponent<RectTransform>(), 130, 28);

            var comp = win.AddComponent<ProfileRenamePopup>();
            comp.Bind(profile, win, input, err, save.GetComponent<Button>(), cancel.GetComponent<Button>(), win.transform.Find("CloseBtn")?.GetComponent<Button>());
            win.SetActive(false);
            return comp;
        }

        private static ComingSoonToast BuildComingSoonToast(Transform parent, TMP_FontAsset font, Material outlineMat)
        {
            var go = new GameObject("ComingSoonToast", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1);
            rt.anchorMax = new Vector2(0.5f, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -124);
            rt.sizeDelta = new Vector2(360, 72);

            var bg = go.GetComponent<Image>();
            bg.sprite = OverdriveUIRedesignAssets.LoadSprite("btn_navy");
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var txt = OverdriveUIRedesignAssets.MakeTMP(go.transform, "Text", "COMING SOON", 30, font, outlineMat);
            OverdriveUIRedesignAssets.Stretch(txt.rectTransform, 12, 6, 12, 12);

            var toast = go.AddComponent<ComingSoonToast>();
            toast.Bind(go, go.GetComponent<CanvasGroup>(), txt);
            go.SetActive(false);
            return toast;
        }

        private static void RebuildMainMenu(
            MainMenuUI mm, GameFlowManager flow, SettingsManager settings, UISoundPlayer snd,
            PlayerProfileManager profile, CarInputReader inputReader,
            GameObject stageRoot, Transform carPivot, Camera garageCam, RenderTexture garageRT,
            TMP_FontAsset font, Material outlineMat, Material thinMat, Material inkMat)
        {
            var overlay = mm.transform.Find("MainMenuOverlay")?.gameObject;
            if (overlay == null)
            {
                overlay = new GameObject("MainMenuOverlay", typeof(RectTransform), typeof(CanvasGroup));
                overlay.transform.SetParent(mm.transform, false);
                OverdriveUIRedesignAssets.Stretch(overlay.GetComponent<RectTransform>());
            }
            var cg = overlay.GetComponent<CanvasGroup>() ?? overlay.AddComponent<CanvasGroup>();
            ClearChildren(overlay.transform);

            // 1. Garage background.png (scaled with AspectRatioFitter EnvelopeParent — zero stretching!)
            var bgGO = new GameObject("GarageBackground", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            bgGO.transform.SetParent(overlay.transform, false);
            OverdriveUIRedesignAssets.Stretch(bgGO.GetComponent<RectTransform>());
            var bgImg = bgGO.GetComponent<Image>();
            bgImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Images/background.png");
            bgImg.color = Color.white;
            bgImg.raycastTarget = false;
            var bgFit = bgGO.GetComponent<AspectRatioFitter>();
            bgFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            bgFit.aspectRatio = 16f / 9f;

            // 2. Display-only 3D red Audi RenderTexture
            var carGO = new GameObject("GarageCarViewport", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            carGO.transform.SetParent(overlay.transform, false);
            OverdriveUIRedesignAssets.Stretch(carGO.GetComponent<RectTransform>());
            var raw = carGO.GetComponent<RawImage>();
            raw.texture = garageRT;
            raw.color = Color.white;
            raw.raycastTarget = false;
            var carFit = carGO.GetComponent<AspectRatioFitter>();
            carFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            carFit.aspectRatio = 16f / 9f;

            // 3. Invisible CarDragArea behind UI buttons & windows (UI clicks block dragging!)
            var dragGO = new GameObject("CarDragArea", typeof(RectTransform), typeof(Image), typeof(GarageCarDisplay));
            dragGO.transform.SetParent(overlay.transform, false);
            OverdriveUIRedesignAssets.Stretch(dragGO.GetComponent<RectTransform>());
            var dragImg = dragGO.GetComponent<Image>();
            dragImg.color = new Color(0, 0, 0, 0);
            dragImg.raycastTarget = true;
            var garageDisplay = dragGO.GetComponent<GarageCarDisplay>();
            garageDisplay.Bind(carPivot, garageCam, stageRoot, -34f);

            // 4. Bottom-center menu buttons (left to right: CONTROLS, NEW GAME, CONTINUE)
            var bottomGrp = new GameObject("BottomButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bottomGrp.transform.SetParent(overlay.transform, false);
            var bgrt = bottomGrp.GetComponent<RectTransform>();
            bgrt.anchorMin = new Vector2(0.5f, 0);
            bgrt.anchorMax = new Vector2(0.5f, 0);
            bgrt.pivot = new Vector2(0.5f, 0);
            bgrt.anchoredPosition = new Vector2(0, 42);
            bgrt.sizeDelta = new Vector2(1060, 100);
            var hlg = bottomGrp.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 28f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var ctrlBtnGO = SpawnPrefab("Btn_Secondary", bottomGrp.transform);
            ctrlBtnGO.name = "Btn_Controls";
            ctrlBtnGO.transform.localRotation = Quaternion.Euler(0, 0, 0);
            ctrlBtnGO.GetComponentInChildren<TMP_Text>().text = "CONTROLS";

            var newBtnGO = SpawnPrefab("Btn_New", bottomGrp.transform);
            newBtnGO.name = "Btn_NewGame";
            newBtnGO.GetComponentInChildren<TMP_Text>().text = "NEW GAME";

            var contBtnGO = SpawnPrefab("Btn_Primary", bottomGrp.transform);
            contBtnGO.name = "Btn_Continue";
            contBtnGO.GetComponentInChildren<TMP_Text>().text = "CONTINUE";

            WireHorizontalNav(new[]
            {
                ctrlBtnGO.GetComponent<Button>(),
                newBtnGO.GetComponent<Button>(),
                contBtnGO.GetComponent<Button>()
            });

            // 5. Backdrop Blur Overlay (sits between main menu/car and modals)
            var blur = CreateBackdropBlur(overlay.transform, "BackdropBlur");

            // 6. Top Bar (stays visible over Settings!)
            var toast = BuildComingSoonToast(overlay.transform, font, outlineMat);
            var renamePopup = BuildRenamePopup(overlay.transform, profile, font, outlineMat, thinMat, inkMat);
            var (topBar, gearBtn) = BuildTopBar(overlay.transform, profile, showGear: true, renamePopup, toast);

            // 7. Settings Window (matches settings.png — 1 window, 3 cards, 5 audio sliders, RESET + QUIT GAME)
            var setWin = SpawnPrefab("UI_Window", overlay.transform);
            setWin.name = "SettingsWindow";
            var swrt = setWin.GetComponent<RectTransform>();
            swrt.sizeDelta = new Vector2(1340, 816);
            swrt.anchoredPosition = new Vector2(0, -48);
            setWin.transform.Find("HeaderBar/Title").GetComponent<TMP_Text>().text = "SETTINGS";

            var cards = BuildThreeSettingsCards(setWin.transform, settings, font, outlineMat, thinMat, topY: 222f, cardWidth: 1240f);

            var resetBtn = OverdriveUIRedesignAssets.CreateButtonObject("ResetBtn", "btn_yellow", "icon_reset", "RESET", new Vector2(300, 82), 34, true, font, outlineMat, setWin.transform);
            SetBottomCenter(resetBtn.GetComponent<RectTransform>(), -175, 28);
            var quitBtn = OverdriveUIRedesignAssets.CreateButtonObject("QuitBtn", "btn_pink", "icon_power", "QUIT GAME", new Vector2(320, 82), 34, false, font, outlineMat, setWin.transform);
            SetBottomCenter(quitBtn.GetComponent<RectTransform>(), 175, 28);
            setWin.SetActive(false);

            // 8. Controls Window & Confirm Popup (always on top!)
            var ctrlWin = BuildControlsWindow(overlay.transform, inputReader, font, outlineMat, inkMat);
            var confirmGO = SpawnPrefab("UI_ConfirmPopup", overlay.transform);
            confirmGO.SetActive(false);
            var confirmPopup = confirmGO.GetComponent<UIConfirmPopup>();
            renamePopup.transform.SetAsLastSibling();
            confirmGO.transform.SetAsLastSibling();
            toast.transform.SetAsLastSibling();

            mm.Bind(
                flow, settings, snd, garageDisplay,
                overlay, cg, blur,
                topBar, gearBtn,
                bottomGrp, ctrlBtnGO.GetComponent<Button>(), newBtnGO.GetComponent<Button>(), contBtnGO.GetComponent<Button>(),
                setWin, setWin.transform.Find("CloseBtn")?.GetComponent<Button>(), cards, resetBtn.GetComponent<Button>(), quitBtn.GetComponent<Button>(),
                ctrlWin, confirmPopup, renamePopup);
        }

        private static void RebuildPauseMenu(
            GtaPauseMenuUI pm, CarController car, CarInputReader inputReader, SettingsManager settings,
            FullMapUI fullMap, Transform fullMapOverlay, UISoundPlayer snd, GameSaveManager saveMgr,
            GameFlowManager flow, MenuMusicPlayer music, PlayerProfileManager profile,
            TMP_FontAsset font, Material outlineMat, Material thinMat, Material inkMat)
        {
            var overlay = pm.transform.Find("GtaPauseMenuOverlay")?.gameObject;
            if (overlay == null)
            {
                overlay = new GameObject("GtaPauseMenuOverlay", typeof(RectTransform), typeof(CanvasGroup));
                overlay.transform.SetParent(pm.transform, false);
                OverdriveUIRedesignAssets.Stretch(overlay.GetComponent<RectTransform>());
            }
            var cg = overlay.GetComponent<CanvasGroup>() ?? overlay.AddComponent<CanvasGroup>();
            ClearChildren(overlay.transform);

            // 1. Blurred & darkened paused game background with safe outside-click catcher
            var blur = CreateBackdropBlur(overlay.transform, "BackdropBlur");
            var clickTint = blur.transform.Find("DarkenTint")?.gameObject;
            var clickCatcher = clickTint != null
                ? (clickTint.GetComponent<BackdropClickHandler>() ?? clickTint.AddComponent<BackdropClickHandler>())
                : null;

            // 2. Clean top with ONLY two centered tabs: MAP and SETTINGS (no profile/currency/wordmark/gear)
            var tabBar = new GameObject("TabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabBar.transform.SetParent(overlay.transform, false);
            var tbrt = tabBar.GetComponent<RectTransform>();
            tbrt.anchorMin = new Vector2(0.5f, 1);
            tbrt.anchorMax = new Vector2(0.5f, 1);
            tbrt.pivot = new Vector2(0.5f, 1);
            tbrt.anchoredPosition = new Vector2(0, -28);
            tbrt.sizeDelta = new Vector2(620, 76);
            var thlg = tabBar.GetComponent<HorizontalLayoutGroup>();
            thlg.childAlignment = TextAnchor.MiddleCenter;
            thlg.spacing = 28f;
            thlg.childControlWidth = false;
            thlg.childControlHeight = false;

            var mapTab = OverdriveUIRedesignAssets.CreateButtonObject("Tab_MAP", "btn_navy", "icon_map", "MAP", new Vector2(270, 74), 32, false, font, outlineMat, tabBar.transform);
            var setTab = OverdriveUIRedesignAssets.CreateButtonObject("Tab_SETTINGS", "btn_cyan", "icon_gear", "SETTINGS", new Vector2(300, 74), 32, false, font, outlineMat, tabBar.transform);

            // 3. MAP tab content (keeps FullMapOverlay & ALL map/waypoint/route logic intact!)
            var mapContent = new GameObject("MapTabContent", typeof(RectTransform));
            mapContent.transform.SetParent(overlay.transform, false);
            OverdriveUIRedesignAssets.Stretch(mapContent.GetComponent<RectTransform>(), 34, 30, 34, 124);
            var mapFrame = OverdriveUIRedesignAssets.MakeImg(mapContent.transform, "MapFrame", "window_navy", true);
            OverdriveUIRedesignAssets.Stretch(mapFrame.rectTransform);
            if (fullMapOverlay != null)
            {
                fullMapOverlay.SetParent(mapContent.transform, false);
                var fmrt = fullMapOverlay as RectTransform;
                if (fmrt != null) OverdriveUIRedesignAssets.Stretch(fmrt, 20, 20, 20, 20);
                // Restyle only TMP fonts & colors inside FullMapOverlay
                RestyleTmpSubtree(fullMapOverlay, font, outlineMat, thinMat);
            }
            mapContent.SetActive(false);

            // 4. SETTINGS tab content (1 non-scrolling window, same 3 cards + 5 evenly spaced action buttons)
            var setContent = new GameObject("SettingsTabContent", typeof(RectTransform));
            setContent.transform.SetParent(overlay.transform, false);
            OverdriveUIRedesignAssets.Stretch(setContent.GetComponent<RectTransform>());

            var setWin = SpawnPrefab("UI_Window", setContent.transform);
            setWin.name = "PauseSettingsWindow";
            var swrt = setWin.GetComponent<RectTransform>();
            swrt.sizeDelta = new Vector2(1540, 846);
            swrt.anchoredPosition = new Vector2(0, -48);
            setWin.transform.Find("HeaderBar/Title").GetComponent<TMP_Text>().text = "PAUSED — SETTINGS";
            var winClose = setWin.transform.Find("CloseBtn")?.GetComponent<Button>();
            // Wired at runtime inside GtaPauseMenuUI.WireButtons() (no fragile Edit-Mode AddListener!)

            var cards = BuildThreeSettingsCards(setWin.transform, settings, font, outlineMat, thinMat, topY: 230f, cardWidth: 1440f);

            // Bottom action buttons left-to-right: QUIT, CONTROLS, RESET, MAIN MENU, RESUME (only yellow, default focus)
            var btnRow = new GameObject("PauseActionButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(setWin.transform, false);
            var brt = btnRow.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0);
            brt.anchorMax = new Vector2(0.5f, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.anchoredPosition = new Vector2(0, 32);
            brt.sizeDelta = new Vector2(1440, 82);
            var bhlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            bhlg.childAlignment = TextAnchor.MiddleCenter;
            bhlg.spacing = 24f;
            bhlg.childControlWidth = false;
            bhlg.childControlHeight = false;
            bhlg.childForceExpandWidth = false;
            bhlg.childForceExpandHeight = false;

            var quit = OverdriveUIRedesignAssets.CreateButtonObject("Btn_QuitGame", "btn_pink", "icon_power", "QUIT", new Vector2(268, 78), 28, false, font, outlineMat, btnRow.transform);
            var ctrl = OverdriveUIRedesignAssets.CreateButtonObject("Btn_Controls", "btn_cyan", "icon_gamepad", "CONTROLS", new Vector2(268, 78), 26, false, font, outlineMat, btnRow.transform);
            var resetSet = OverdriveUIRedesignAssets.CreateButtonObject("Btn_ResetSettings", "btn_navy", "icon_reset", "RESET", new Vector2(268, 78), 28, false, font, outlineMat, btnRow.transform);
            var mainMenuBtn = OverdriveUIRedesignAssets.CreateButtonObject("Btn_MainMenu", "btn_cyan", "icon_home", "MAIN MENU", new Vector2(268, 78), 25, false, font, outlineMat, btnRow.transform);
            var resume = OverdriveUIRedesignAssets.CreateButtonObject("Btn_Resume", "btn_yellow", "icon_play", "RESUME", new Vector2(272, 82), 30, true, font, outlineMat, btnRow.transform);

            // Explicit Left/Right keyboard navigation matching exact visual order
            WireHorizontalNav(new[]
            {
                quit.GetComponent<Button>(),
                ctrl.GetComponent<Button>(),
                resetSet.GetComponent<Button>(),
                mainMenuBtn.GetComponent<Button>(),
                resume.GetComponent<Button>()
            });

            // 5. Controls Window & Confirm Popup (topmost)
            var ctrlWin = BuildControlsWindow(overlay.transform, inputReader, font, outlineMat, inkMat);
            var confirmGO = SpawnPrefab("UI_ConfirmPopup", overlay.transform);
            confirmGO.SetActive(false);
            confirmGO.transform.SetAsLastSibling();

            pm.BindRedesigned(
                inputReader, settings, fullMap,
                snd, saveMgr, flow, music,
                overlay, cg, blur, clickCatcher,
                mapTab.GetComponent<Button>(), setTab.GetComponent<Button>(),
                mapTab.transform.Find("Visual/Face")?.GetComponent<Image>(),
                setTab.transform.Find("Visual/Face")?.GetComponent<Image>(),
                OverdriveUIRedesignAssets.LoadSprite("btn_cyan"),
                OverdriveUIRedesignAssets.LoadSprite("btn_navy"),
                mapContent, setContent,
                cards,
                winClose, quit.GetComponent<Button>(), ctrl.GetComponent<Button>(), resetSet.GetComponent<Button>(),
                mainMenuBtn.GetComponent<Button>(), resume.GetComponent<Button>(),
                ctrlWin, confirmGO.GetComponent<UIConfirmPopup>());

            overlay.SetActive(false);
        }

        private static void WireHorizontalNav(Button[] buttons)
        {
            if (buttons == null || buttons.Length == 0) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnLeft = buttons[(i - 1 + buttons.Length) % buttons.Length];
                nav.selectOnRight = buttons[(i + 1) % buttons.Length];
                buttons[i].navigation = nav;
            }
        }

        private static void RestyleLoadingScreen(LoadingScreenUI ls, TMP_FontAsset font, Material outlineMat, Material thinMat)
        {
            var overlay = ls.transform.Find("LoadingScreenOverlay")?.gameObject;
            if (overlay == null) return;

            var bgImg = overlay.GetComponent<Image>();
            if (bgImg != null) bgImg.color = OverdriveUIRedesignAssets.NavyEdge;

            // Add subtle zigzag background if missing
            if (overlay.transform.Find("Zigzag") == null)
            {
                var zz = OverdriveUIRedesignAssets.MakeImg(overlay.transform, "Zigzag", "pattern_zigzag", false);
                zz.type = Image.Type.Tiled;
                zz.color = new Color(1, 1, 1, 0.45f);
                zz.raycastTarget = false;
                OverdriveUIRedesignAssets.Stretch(zz.rectTransform);
                zz.transform.SetAsFirstSibling();
            }

            // Replace plain brand text with OVERDRIVE wordmark look
            var brand = overlay.transform.Find("Brand")?.GetComponent<TMP_Text>();
            if (brand != null)
            {
                brand.font = font;
                brand.fontSharedMaterial = OverdriveUIRedesignAssets.LoadOverMat();
                brand.text = "<color=#72E1F9>OVER</color><color=#E94BA5>DRIVE</color>";
                brand.fontSize = 72;
                brand.color = Color.white;
            }

            var title = overlay.transform.Find("Title")?.GetComponent<TMP_Text>();
            if (title != null) { title.font = font; title.fontSharedMaterial = outlineMat; title.fontSize = 34; title.color = Color.white; }

            var status = overlay.transform.Find("Status")?.GetComponent<TMP_Text>();
            if (status != null) { status.font = font; status.fontSharedMaterial = thinMat; status.fontSize = 24; status.color = Color.white; }

            var pct = overlay.transform.Find("Percent")?.GetComponent<TMP_Text>();
            if (pct != null) { pct.font = font; pct.fontSharedMaterial = outlineMat; pct.fontSize = 26; pct.color = OverdriveUIRedesignAssets.Yellow; }

            var tip = overlay.transform.Find("TipText")?.GetComponent<TMP_Text>();
            if (tip != null) { tip.font = font; tip.fontSharedMaterial = thinMat; tip.fontSize = 22; tip.color = new Color(0.86f, 0.92f, 1f, 1f); }

            // Restyle progress track & fill to ink + cyan->pink gradient
            var track = overlay.transform.Find("ProgressTrack");
            if (track != null)
            {
                var trt = track.GetComponent<RectTransform>();
                trt.sizeDelta = new Vector2(740, 28);
                var tImg = track.GetComponent<Image>();
                if (tImg != null) { tImg.sprite = OverdriveUIRedesignAssets.LoadSprite("slider_track_ink"); tImg.type = Image.Type.Sliced; tImg.color = Color.white; }
                var fill = track.Find("Fill")?.GetComponent<Image>();
                if (fill != null)
                {
                    fill.sprite = OverdriveUIRedesignAssets.LoadSprite("slider_fill_gradient");
                    fill.color = Color.white;
                    fill.type = Image.Type.Filled;
                    fill.fillMethod = Image.FillMethod.Horizontal;
                    fill.fillOrigin = 0;
                }
            }

            // Restyle error group if present
            var errGrp = overlay.transform.Find("ErrorGroup");
            if (errGrp != null)
            {
                RestyleTmpSubtree(errGrp, font, outlineMat, thinMat);
                var btnImg = errGrp.GetComponentInChildren<Button>()?.GetComponent<Image>();
                if (btnImg != null)
                {
                    btnImg.sprite = OverdriveUIRedesignAssets.LoadSprite("btn_cyan");
                    btnImg.type = Image.Type.Sliced;
                    btnImg.color = Color.white;
                }
            }
        }

        private static void RestyleDrivingHudFontsAndColors(Transform uiRoot, TMP_FontAsset font, Material outlineMat, Material thinMat)
        {
            // Font & colors ONLY — zero position/size/anchor/behaviour edits!
            string[] hudNames = { "MinimapPanel", "SpeedometerPanel", "BeaconHudBadge" };
            foreach (string name in hudNames)
            {
                var t = uiRoot.Find(name);
                if (t != null) RestyleTmpSubtree(t, font, outlineMat, thinMat);
            }

            var borderRing = uiRoot.Find("MinimapPanel/BorderRing")?.GetComponent<Image>();
            if (borderRing != null) borderRing.color = OverdriveUIRedesignAssets.Cyan;

            var speedTxt = uiRoot.Find("SpeedometerPanel/DigitalSpeed")?.GetComponent<TMP_Text>();
            if (speedTxt != null) speedTxt.color = Color.white;

            var gearTxt = uiRoot.Find("SpeedometerPanel/GearText")?.GetComponent<TMP_Text>();
            if (gearTxt != null) gearTxt.color = OverdriveUIRedesignAssets.Yellow;
        }

        private static void RestyleTmpSubtree(Transform root, TMP_FontAsset font, Material outlineMat, Material thinMat)
        {
            foreach (var txt in root.GetComponentsInChildren<TMP_Text>(true))
            {
                txt.font = font;
                txt.fontSharedMaterial = txt.fontSize <= 22f ? thinMat : outlineMat;
                txt.color = Color.white;
            }
        }

        private static void PlaceCard(RectTransform rt, float y, Vector2 size)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0, y);
            rt.sizeDelta = size;
        }

        private static void SetRightPos(RectTransform rt, float rightOffset, float y, Vector2 size)
        {
            rt.anchorMin = new Vector2(1, 0.5f);
            rt.anchorMax = new Vector2(1, 0.5f);
            rt.pivot = new Vector2(1, 0.5f);
            rt.anchoredPosition = new Vector2(-rightOffset, y);
            rt.sizeDelta = size;
        }

        private static void SetBottomCenter(RectTransform rt, float x, float bottomY)
        {
            rt.anchorMin = new Vector2(0.5f, 0);
            rt.anchorMax = new Vector2(0.5f, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(x, bottomY);
        }
    }
}
