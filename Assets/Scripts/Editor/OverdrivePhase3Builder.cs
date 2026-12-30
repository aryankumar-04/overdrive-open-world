using System;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Builds Phase 3 UI in TestTrack.unity:
    /// - Bottom-right dark circular speedometer (0-320 km/h, red speed needle, digital km/h, gear, ABS/ESP/TCS)
    /// - Bottom-left circular rotating minimap (pre-rendered placeholder texture, zero extra camera)
    /// - M full map overlay (pauses game)
    /// - Esc pause menu (Resume, Restart, Graphics, Volume, Controls, Day/Night, Dry/Wet, Test Mode, Credits, Quit)
    /// - CanvasScaler configured for 16:9, 16:10, 21:9, and 4:3
    /// </summary>
    public static class OverdrivePhase3Builder
    {
        private const string TestTrackScenePath = "Assets/Scenes/TestTrack.unity";
        private const string UiTexDir = "Assets/Textures/UI";
        private const string MapTexPath = "Assets/Textures/Minimap/TestTrack_PlaceholderMap.png";

        private static readonly Color PanelDark = new Color(0.06f, 0.07f, 0.09f, 0.94f);
        private static readonly Color SubPanelDark = new Color(0.10f, 0.12f, 0.15f, 0.97f);
        private static readonly Color BtnColor = new Color(0.16f, 0.19f, 0.24f, 0.95f);
        private static readonly Color BtnAccent = new Color(0.86f, 0.24f, 0.20f, 0.95f);
        private static readonly Color TextLight = new Color(0.94f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.66f, 0.72f, 0.78f, 1f);

        private static Font _uiFont;

        [MenuItem("Overdrive/Build Phase 3 (UI, Minimap, Full Map & Pause Menu)")]
        public static void BuildPhase3()
        {
            try
            {
                AssetDatabase.Refresh();
                _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_uiFont == null) _uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

                var dialSpr = ConfigureSprite($"{UiTexDir}/SpeedoDial.png");
                var needleSpr = ConfigureSprite($"{UiTexDir}/SpeedoNeedle.png");
                var maskSpr = ConfigureSprite($"{UiTexDir}/CircleMask.png");
                var ringSpr = ConfigureSprite($"{UiTexDir}/CircleRing.png");
                var arrowSpr = ConfigureSprite($"{UiTexDir}/PlayerArrow.png");
                var mapSpr = ConfigureSprite(MapTexPath);

                var scene = EditorSceneManager.OpenScene(TestTrackScenePath, OpenSceneMode.Single);

                // Clean up previous Phase 2 debug bar & any previous Phase 3 UI
                DestroyIfExists("Phase2DebugBar");
                DestroyIfExists("OverdriveUI");
                DestroyIfExists("SettingsManager");

                var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
                var input = car != null ? car.GetComponent<CarInputReader>() : null;
                var dayNight = UnityEngine.Object.FindAnyObjectByType<EnvironmentDayNight>();
                var wetRoad = UnityEngine.Object.FindAnyObjectByType<WetRoadController>();
                var testHud = UnityEngine.Object.FindAnyObjectByType<TestModeHUD>();

                // SettingsManager
                var smGo = new GameObject("SettingsManager");
                var sm = smGo.AddComponent<SettingsManager>();
                sm.BindReferences(dayNight, wetRoad, testHud);

                // Root Canvas (scales cleanly at 16:9, 16:10, 21:9, 4:3)
                var canvasGo = new GameObject("OverdriveUI");
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 10;

                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                canvasGo.AddComponent<GraphicRaycaster>();

                // 1. Bottom-Left Circular Minimap
                BuildMinimap(canvasGo.transform, car, maskSpr, ringSpr, arrowSpr, mapSpr);

                // 2. Bottom-Right Circular Speedometer
                BuildSpeedometer(canvasGo.transform, car, dialSpr, needleSpr);

                // 3. Full-Screen Map Overlay (M)
                var fullMap = BuildFullMap(canvasGo.transform, car, input, mapSpr, arrowSpr);

                // 4. Pause Menu Overlay (Esc)
                var pauseMenu = BuildPauseMenu(canvasGo.transform, car, input, sm, fullMap, testHud);

                // Cross-wire PauseMenu into FullMapUI
                var fmso = new SerializedObject(fullMap);
                fmso.FindProperty("pauseMenu").objectReferenceValue = pauseMenu;
                fmso.ApplyModifiedPropertiesWithoutUndo();

                EditorSceneManager.SaveScene(scene, TestTrackScenePath);
                AssetDatabase.SaveAssets();
                Debug.Log("[Overdrive] Phase 3 UI built and saved in TestTrack.unity!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Phase 3 build failed: " + ex);
                throw;
            }
        }

        private static void BuildMinimap(Transform parent, CarController car, Sprite maskSpr, Sprite ringSpr, Sprite arrowSpr, Sprite mapSpr)
        {
            var root = CreateRect("MinimapPanel", parent);
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(0f, 0f);
            root.pivot = new Vector2(0f, 0f);
            root.anchoredPosition = new Vector2(36f, 36f);
            root.sizeDelta = new Vector2(240f, 240f);

            // Circular mask container
            var maskGo = CreateRect("CircleMask", root);
            Stretch(maskGo);
            var maskImg = maskGo.gameObject.AddComponent<Image>();
            maskImg.sprite = maskSpr;
            maskImg.color = new Color(0.11f, 0.13f, 0.15f, 1f);
            var mask = maskGo.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            // Rotating pivot centered inside circle
            var rotatePivot = CreateRect("RotatePivot", maskGo);
            rotatePivot.anchorMin = new Vector2(0.5f, 0.5f);
            rotatePivot.anchorMax = new Vector2(0.5f, 0.5f);
            rotatePivot.pivot = new Vector2(0.5f, 0.5f);
            rotatePivot.anchoredPosition = Vector2.zero;
            rotatePivot.sizeDelta = Vector2.zero;

            // Large zoomed map image (4000m world mapped to 2800px -> crisp street-level zoom!)
            var mapRect = CreateRect("MapImage", rotatePivot);
            mapRect.anchorMin = new Vector2(0.5f, 0.5f);
            mapRect.anchorMax = new Vector2(0.5f, 0.5f);
            mapRect.pivot = new Vector2(0.5f, 0.5f);
            mapRect.sizeDelta = new Vector2(2600f, 2600f);
            var mapImg = mapRect.gameObject.AddComponent<Image>();
            mapImg.sprite = mapSpr;
            mapImg.raycastTarget = false;

            // Fixed orange player arrow pointing UP
            var arrowRect = CreateRect("PlayerArrow", root);
            arrowRect.anchorMin = new Vector2(0.5f, 0.5f);
            arrowRect.anchorMax = new Vector2(0.5f, 0.5f);
            arrowRect.pivot = new Vector2(0.5f, 0.5f);
            arrowRect.sizeDelta = new Vector2(30f, 30f);
            var arrowImg = arrowRect.gameObject.AddComponent<Image>();
            arrowImg.sprite = arrowSpr;
            arrowImg.raycastTarget = false;

            // Crisp border ring
            var ringRect = CreateRect("BorderRing", root);
            Stretch(ringRect);
            var ringImg = ringRect.gameObject.AddComponent<Image>();
            ringImg.sprite = ringSpr;
            ringImg.raycastTarget = false;

            // Subtle hint below-right inside edge
            var hint = CreateText("MapHint", root, "M  MAP", 14, TextAnchor.MiddleCenter, TextMuted, FontStyle.Bold);
            hint.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            hint.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            hint.rectTransform.pivot = new Vector2(0.5f, 1f);
            hint.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            hint.rectTransform.sizeDelta = new Vector2(120f, 22f);

            var minimap = root.gameObject.AddComponent<MinimapUI>();
            minimap.Bind(car, rotatePivot, mapRect);
        }

        private static void BuildSpeedometer(Transform parent, CarController car, Sprite dialSpr, Sprite needleSpr)
        {
            var root = CreateRect("SpeedometerPanel", parent);
            root.anchorMin = new Vector2(1f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(1f, 0f);
            root.anchoredPosition = new Vector2(-36f, 36f);
            root.sizeDelta = new Vector2(276f, 276f);

            // Dial background
            var dialRect = CreateRect("DialFace", root);
            Stretch(dialRect);
            var dialImg = dialRect.gameObject.AddComponent<Image>();
            dialImg.sprite = dialSpr;
            dialImg.raycastTarget = false;

            // Smooth red speed needle
            var needleRect = CreateRect("SpeedNeedle", root);
            Stretch(needleRect);
            needleRect.pivot = new Vector2(0.5f, 0.5f);
            var needleImg = needleRect.gameObject.AddComponent<Image>();
            needleImg.sprite = needleSpr;
            needleImg.raycastTarget = false;

            // Center Gear Text (D1-D8 / N / R)
            var gearTxt = CreateText("GearText", root, "D1", 34, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            gearTxt.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            gearTxt.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            gearTxt.rectTransform.anchoredPosition = new Vector2(0f, 5f);
            gearTxt.rectTransform.sizeDelta = new Vector2(72f, 48f);

            // Digital km/h readout
            var speedTxt = CreateText("DigitalSpeed", root, "0", 42, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            speedTxt.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            speedTxt.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            speedTxt.rectTransform.anchoredPosition = new Vector2(0f, -56f);
            speedTxt.rectTransform.sizeDelta = new Vector2(140f, 52f);

            var unitTxt = CreateText("SpeedUnit", root, "KM/H", 13, TextAnchor.MiddleCenter, TextMuted, FontStyle.Bold);
            unitTxt.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            unitTxt.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            unitTxt.rectTransform.anchoredPosition = new Vector2(0f, -84f);
            unitTxt.rectTransform.sizeDelta = new Vector2(80f, 20f);

            // ABS / ESP / TCS indicator pills positioned in the empty bottom wedge (never overlapped by needle 0-320!)
            var (absBg, absT) = CreatePill("ABS_Pill", root, new Vector2(-46f, -110f), new Vector2(40f, 18f), "ABS");
            var (espBg, espT) = CreatePill("ESP_Pill", root, new Vector2(  0f, -110f), new Vector2(40f, 18f), "ESP");
            var (tcsBg, tcsT) = CreatePill("TCS_Pill", root, new Vector2( 46f, -110f), new Vector2(40f, 18f), "TCS");

            var speedo = root.gameObject.AddComponent<SpeedometerUI>();
            speedo.Bind(car, needleRect, speedTxt, gearTxt, absBg, absT, espBg, espT, tcsBg, tcsT);
        }

        private static FullMapUI BuildFullMap(Transform parent, CarController car, CarInputReader input, Sprite mapSpr, Sprite arrowSpr)
        {
            var holder = CreateRect("FullMapController", parent);
            Stretch(holder);

            var overlay = CreateRect("FullMapOverlay", holder);
            Stretch(overlay);
            var bg = overlay.gameObject.AddComponent<Image>();
            bg.color = new Color(0.03f, 0.04f, 0.06f, 0.92f);

            var title = CreateText("FullMapTitle", overlay, "MAP  (M / Esc to Close)", 26, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            title.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -26f);
            title.rectTransform.sizeDelta = new Vector2(600f, 44f);

            // Square map frame fits all aspect ratios cleanly (4:3, 16:10, 16:9, 21:9)
            var frame = CreateRect("MapFrame", overlay);
            frame.anchorMin = new Vector2(0.5f, 0.5f);
            frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = new Vector2(0f, -12f);
            frame.sizeDelta = new Vector2(820f, 820f);
            var frameImg = frame.gameObject.AddComponent<Image>();
            frameImg.sprite = mapSpr;

            var arrow = CreateRect("PlayerArrow", frame);
            arrow.anchorMin = new Vector2(0.5f, 0.5f);
            arrow.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.sizeDelta = new Vector2(32f, 32f);
            var arrowImg = arrow.gameObject.AddComponent<Image>();
            arrowImg.sprite = arrowSpr;
            arrowImg.raycastTarget = false;

            var fullMap = holder.gameObject.AddComponent<FullMapUI>();
            fullMap.Bind(car, input, null, overlay.gameObject, frame, arrow);
            overlay.gameObject.SetActive(false);
            return fullMap;
        }

        private static PauseMenuUI BuildPauseMenu(
            Transform parent,
            CarController car,
            CarInputReader input,
            SettingsManager sm,
            FullMapUI fullMap,
            TestModeHUD testHud)
        {
            var controller = CreateRect("PauseMenuController", parent);
            Stretch(controller);
            var pause = controller.gameObject.AddComponent<PauseMenuUI>();

            var overlay = CreateRect("PauseOverlay", controller);
            Stretch(overlay);
            var dim = overlay.gameObject.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.03f, 0.05f, 0.78f);

            // Left menu column
            var menuBox = CreateRect("MenuColumn", overlay);
            menuBox.anchorMin = new Vector2(0.5f, 0.5f);
            menuBox.anchorMax = new Vector2(0.5f, 0.5f);
            menuBox.pivot = new Vector2(0.5f, 0.5f);
            menuBox.anchoredPosition = new Vector2(-220f, 0f);
            menuBox.sizeDelta = new Vector2(340f, 760f);
            menuBox.gameObject.AddComponent<Image>().color = PanelDark;

            var vlg = menuBox.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 22, 22);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var hdr = CreateText("Title", menuBox, "OVERDRIVE  —  PAUSED", 22, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            hdr.rectTransform.sizeDelta = new Vector2(0f, 44f);

            CreateButton(menuBox, "Resume", BtnAccent, pause.OnResumeClicked);
            CreateButton(menuBox, "Restart", BtnColor, pause.OnRestartClicked);
            CreateButton(menuBox, "Graphics", BtnColor, pause.OnGraphicsClicked);
            CreateButton(menuBox, "Volume", BtnColor, pause.OnVolumeClicked);
            CreateButton(menuBox, "Controls", BtnColor, pause.OnControlsClicked);
            var (_, dnTxt) = CreateButton(menuBox, "Time: DAY", BtnColor, pause.OnDayNightClicked);
            var (_, dwTxt) = CreateButton(menuBox, "Road: DRY", BtnColor, pause.OnDryWetClicked);
            var (_, tmTxt) = CreateButton(menuBox, "Test Mode: ON", BtnColor, pause.OnTestModeClicked);
            CreateButton(menuBox, "Credits", BtnColor, pause.OnCreditsClicked);
            CreateButton(menuBox, "Quit", BtnColor, pause.OnQuitClicked);

            // Right sub-panel area
            var subAnchor = new Vector2(220f, 0f);

            // Graphics Sub-Panel
            var gfxPanel = CreateSubPanel(overlay, "GraphicsPanel", subAnchor, new Vector2(460f, 340f), "GRAPHICS PRESET");
            var gfxStatus = CreateText("Status", gfxPanel, "Current Preset: Medium", 18, TextAnchor.MiddleCenter, TextMuted, FontStyle.Normal);
            gfxStatus.rectTransform.sizeDelta = new Vector2(0f, 34f);
            CreateButton(gfxPanel, "Low  (Target B: 720p 30 FPS)", BtnColor, pause.OnSetGraphicsLow);
            CreateButton(gfxPanel, "Medium  (Target A: 1080p 60 FPS)", BtnColor, pause.OnSetGraphicsMedium);
            CreateButton(gfxPanel, "High", BtnColor, pause.OnSetGraphicsHigh);
            gfxPanel.gameObject.SetActive(false);

            // Volume Sub-Panel
            var volPanel = CreateSubPanel(overlay, "VolumePanel", subAnchor, new Vector2(460f, 420f), "VOLUME");
            var sMaster = CreateSliderRow(volPanel, "Master", pause.OnVolumeSliderChanged);
            var sEngine = CreateSliderRow(volPanel, "Engine", pause.OnVolumeSliderChanged);
            var sEffects = CreateSliderRow(volPanel, "Effects", pause.OnVolumeSliderChanged);
            var sAmbient = CreateSliderRow(volPanel, "Ambient", pause.OnVolumeSliderChanged);
            var volNote = CreateText("Note", volPanel, "Audio channels connect in Phase 5.", 14, TextAnchor.MiddleCenter, TextMuted, FontStyle.Italic);
            volNote.rectTransform.sizeDelta = new Vector2(0f, 26f);
            volPanel.gameObject.SetActive(false);

            // Controls Sub-Panel
            var ctrlPanel = CreateSubPanel(overlay, "ControlsPanel", subAnchor, new Vector2(460f, 460f), "CONTROLS");
            var ctrlBody = CreateText("ControlsText", ctrlPanel,
                "W  /  Up       —  Accelerate\n" +
                "S  /  Down     —  Brake (hold when stopped: Reverse)\n" +
                "A / D          —  Steer Left / Right\n" +
                "Space          —  Handbrake\n" +
                "L              —  Headlights Toggle\n" +
                "F (hold)       —  High Beam\n" +
                "C              —  Change Camera (Chase / Interior)\n" +
                "M              —  Full Map (Pauses Game)\n" +
                "Esc            —  Pause Menu\n" +
                "R              —  Reset Car (Test Mode)",
                17, TextAnchor.UpperLeft, TextLight, FontStyle.Normal);
            ctrlBody.rectTransform.sizeDelta = new Vector2(0f, 340f);
            ctrlPanel.gameObject.SetActive(false);

            // Credits Sub-Panel
            var credPanel = CreateSubPanel(overlay, "CreditsPanel", subAnchor, new Vector2(520f, 480f), "CREDITS & LICENCES");
            var credBody = CreateText("CreditsText", credPanel,
                "<b>2024 Audi RS6 Avant GT (car.glb)</b>\n" +
                "Author: Ddiaz Design (Sketchfab)\n" +
                "Licence: CC-BY-NC-SA-4.0 (Non-Commercial, ShareAlike)\n\n" +
                "<b>World Map (map.glb — not yet integrated)</b>\n" +
                "Author: amogusstrikesback2 (Sketchfab)\n" +
                "Licence: CC-BY-NC-ND-4.0 (Pending Phase 4 decision)\n\n" +
                "<b>Audio (Freesound)</b>\n" +
                "To be added in Phase 5 (CC0 / CC BY only).\n\n" +
                "<i>Note: Check Audi trademark rules before public release.</i>",
                16, TextAnchor.UpperLeft, TextLight, FontStyle.Normal);
            credBody.supportRichText = true;
            credBody.rectTransform.sizeDelta = new Vector2(0f, 350f);
            credPanel.gameObject.SetActive(false);

            // Wire serialized references
            var so = new SerializedObject(pause);
            so.FindProperty("car").objectReferenceValue = car;
            so.FindProperty("inputReader").objectReferenceValue = input;
            so.FindProperty("settings").objectReferenceValue = sm;
            so.FindProperty("fullMap").objectReferenceValue = fullMap;
            so.FindProperty("testModeHud").objectReferenceValue = testHud;
            so.FindProperty("rootPanel").objectReferenceValue = overlay.gameObject;
            so.FindProperty("graphicsPanel").objectReferenceValue = gfxPanel.gameObject;
            so.FindProperty("volumePanel").objectReferenceValue = volPanel.gameObject;
            so.FindProperty("controlsPanel").objectReferenceValue = ctrlPanel.gameObject;
            so.FindProperty("creditsPanel").objectReferenceValue = credPanel.gameObject;
            so.FindProperty("dayNightLabel").objectReferenceValue = dnTxt;
            so.FindProperty("dryWetLabel").objectReferenceValue = dwTxt;
            so.FindProperty("testModeLabel").objectReferenceValue = tmTxt;
            so.FindProperty("graphicsStatusLabel").objectReferenceValue = gfxStatus;
            so.FindProperty("masterSlider").objectReferenceValue = sMaster;
            so.FindProperty("engineSlider").objectReferenceValue = sEngine;
            so.FindProperty("effectsSlider").objectReferenceValue = sEffects;
            so.FindProperty("ambientSlider").objectReferenceValue = sAmbient;
            so.ApplyModifiedPropertiesWithoutUndo();

            overlay.gameObject.SetActive(false);
            return pause;
        }

        // ======================== HELPERS ========================

        private static RectTransform CreateSubPanel(Transform parent, string name, Vector2 pos, Vector2 size, string title)
        {
            var rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.gameObject.AddComponent<Image>().color = SubPanelDark;

            var vlg = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(26, 26, 22, 22);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var hdr = CreateText("Header", rt, title, 21, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            hdr.rectTransform.sizeDelta = new Vector2(0f, 38f);
            return rt;
        }

        private static (Button, Text) CreateButton(Transform parent, string label, Color bg, UnityEngine.Events.UnityAction onClick)
        {
            var rt = CreateRect("Btn_" + label.Replace(" ", "_"), parent);
            rt.sizeDelta = new Vector2(0f, 52f);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = bg;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            UnityEventTools.AddPersistentListener(btn.onClick, onClick);

            var txt = CreateText("Label", rt, label, 19, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            Stretch(txt.rectTransform);
            return (btn, txt);
        }

        private static Slider CreateSliderRow(Transform parent, string label, UnityEngine.Events.UnityAction<float> onChanged)
        {
            var row = CreateRect("Row_" + label, parent);
            row.sizeDelta = new Vector2(0f, 54f);

            var lbl = CreateText("Label", row, label, 17, TextAnchor.MiddleLeft, TextLight, FontStyle.Bold);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            lbl.rectTransform.anchorMax = new Vector2(0.32f, 1f);
            lbl.rectTransform.offsetMin = Vector2.zero;
            lbl.rectTransform.offsetMax = Vector2.zero;

            var sliderGo = CreateRect("Slider", row);
            sliderGo.anchorMin = new Vector2(0.34f, 0.25f);
            sliderGo.anchorMax = new Vector2(1f, 0.75f);
            sliderGo.offsetMin = Vector2.zero;
            sliderGo.offsetMax = Vector2.zero;

            var bg = CreateRect("Background", sliderGo);
            bg.anchorMin = new Vector2(0f, 0.3f);
            bg.anchorMax = new Vector2(1f, 0.7f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;
            bg.gameObject.AddComponent<Image>().color = new Color(0.22f, 0.25f, 0.30f, 1f);

            var fillArea = CreateRect("Fill Area", sliderGo);
            fillArea.anchorMin = new Vector2(0f, 0.3f);
            fillArea.anchorMax = new Vector2(1f, 0.7f);
            fillArea.offsetMin = Vector2.zero;
            fillArea.offsetMax = Vector2.zero;

            var fill = CreateRect("Fill", fillArea);
            Stretch(fill);
            fill.gameObject.AddComponent<Image>().color = BtnAccent;

            var handleArea = CreateRect("Handle Slide Area", sliderGo);
            Stretch(handleArea);
            var handle = CreateRect("Handle", handleArea);
            handle.sizeDelta = new Vector2(20f, 0f);
            var handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.color = Color.white;

            var slider = sliderGo.gameObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.8f;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImg;
            UnityEventTools.AddPersistentListener(slider.onValueChanged, onChanged);

            return slider;
        }

        private static (Image, Text) CreatePill(string name, Transform parent, Vector2 pos, Vector2 size, string label)
        {
            var rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.10f, 0.12f, 0.15f, 0.55f);
            img.raycastTarget = false;
            var txt = CreateText("Label", rt, label, 11, TextAnchor.MiddleCenter, new Color(0.35f, 0.39f, 0.45f, 0.65f), FontStyle.Bold);
            Stretch(txt.rectTransform);
            return (img, txt);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Text CreateText(string name, Transform parent, string text, int size, TextAnchor align, Color color, FontStyle style)
        {
            var rt = CreateRect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _uiFont;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.raycastTarget = false;
            return t;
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

        private static void DestroyIfExists(string name)
        {
            var go = GameObject.Find(name);
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
