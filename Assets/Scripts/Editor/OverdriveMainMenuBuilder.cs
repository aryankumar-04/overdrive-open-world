using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Audio;
using Overdrive.CameraSystem;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.Map;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Upgrades Overdrive UI in OpenWorld.unity:
    /// 1. Removes ABS/ESP/TCS pills from Speedometer (physics unchanged) & keeps headlight icon.
    /// 2. Switches all UI text to crisp TextMeshPro SDF (LiberationSans SDF, SIL OFL 1.1) + uncompressed map icons.
    /// 3. Fixes VerticalLayoutGroup childForceExpandHeight gap bug on menus & legend.
    /// 4. Hides FPS counter while any menu/loading screen is open.
    /// 5. Adds GameSaveManager, GTA V-style MainMenuUI, LoadingScreenUI, GameFlowManager, and Pause Menu "Main Menu" item.
    /// Does NOT touch car physics, lights, audio behavior, camera, graphics values, or map models.
    /// </summary>
    public static class OverdriveMainMenuBuilder
    {
        private const string OpenWorldScenePath = "Assets/Scenes/OpenWorld.unity";
        private const string TmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string IconsDir = "Assets/Textures/UI/MapIcons";

        private static readonly Color BgOpaque = new Color(0.075f, 0.082f, 0.098f, 1.0f);
        private static readonly Color HeaderBg = new Color(0.055f, 0.060f, 0.072f, 1.0f);
        private static readonly Color PanelBg = new Color(0.098f, 0.106f, 0.125f, 1.0f);
        private static readonly Color RowIdleBg = new Color(0.118f, 0.128f, 0.153f, 1f);
        private static readonly Color DividerCol = new Color(0.20f, 0.22f, 0.26f, 1f);
        private static readonly Color AccentRed = new Color(0.90f, 0.23f, 0.21f, 1f);
        private static readonly Color TextBright = new Color(0.96f, 0.97f, 0.99f, 1f);
        private static readonly Color TextMuted = new Color(0.64f, 0.68f, 0.75f, 1f);

        private static TMP_FontAsset _tmpFont;

        [MenuItem("Overdrive/Build Main Menu, Loading Screen & Sharp TMP UI")]
        public static void BuildAll()
        {
            try
            {
                // 1. Set all map icons to Uncompressed RGBA32 (no DXT blur!)
                SetMapIconsUncompressed();

                // 2. Load SIL OFL 1.1 LiberationSans SDF font
                _tmpFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
                if (_tmpFont == null)
                    throw new FileNotFoundException($"Missing TMP font at {TmpFontPath}. Ensure TMP Essential Resources are imported.");

                var scene = EditorSceneManager.OpenScene(OpenWorldScenePath, OpenSceneMode.Single);
                var canvasGo = GameObject.Find("OverdriveUI");
                if (canvasGo == null)
                    throw new InvalidOperationException("OverdriveUI canvas not found in OpenWorld.unity!");

                // Ensure CanvasScaler stays crisp native ScaleWithScreenSize (1920x1080, match=0.5)
                var scaler = canvasGo.GetComponent<CanvasScaler>();
                if (scaler != null)
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    scaler.matchWidthOrHeight = 0.5f;
                    EditorUtility.SetDirty(scaler);
                }

                var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
                var input = car != null ? car.GetComponent<CarInputReader>() : null;
                var camRig = UnityEngine.Object.FindAnyObjectByType<CameraRigController>();
                var streamer = UnityEngine.Object.FindAnyObjectByType<ChunkStreamer>();
                var dayNight = UnityEngine.Object.FindAnyObjectByType<EnvironmentDayNight>();
                var wm = UnityEngine.Object.FindAnyObjectByType<WaypointManager>();
                var beacon = UnityEngine.Object.FindAnyObjectByType<WaypointBeacon3D>();
                var settings = UnityEngine.Object.FindAnyObjectByType<SettingsManager>();
                var uiSound = UnityEngine.Object.FindAnyObjectByType<UISoundPlayer>();
                var fps = UnityEngine.Object.FindAnyObjectByType<FpsCounterUI>();
                var fullMap = canvasGo.GetComponentInChildren<FullMapUI>(true);
                var minimap = canvasGo.GetComponentInChildren<MinimapUI>(true);

                // Clean up previous GameFlow / Save / MainMenu / Loading objects if re-running
                DestroyIfExists("GameFlowSystems");
                DestroyChildIfExists(canvasGo.transform, "MainMenuController");
                DestroyChildIfExists(canvasGo.transform, "LoadingScreenController");

                // Save Manager & Flow Manager
                var sysGo = new GameObject("GameFlowSystems");
                var saveMgr = sysGo.AddComponent<GameSaveManager>();
                saveMgr.Bind(car, dayNight, wm);
                var gameFlow = sysGo.AddComponent<GameFlowManager>();

                // 3. Clean Speedometer (remove ABS/ESP/TCS pills completely, upgrade text to TMP!)
                var speedoGo = UpgradeSpeedometer(canvasGo.transform, car);

                // 4. Upgrade Minimap & Beacon HUD Badge texts to TMP
                var minimapGo = UpgradeMinimapTexts(canvasGo.transform, minimap);
                var beaconBadgeGo = UpgradeBeaconBadgeText(canvasGo.transform, beacon);

                // 5. Preserve FullMapOverlay before replacing GtaPauseMenuController
                Transform fmOverlay = fullMap != null ? FindChild(canvasGo.transform, "FullMapOverlay") : null;
                if (fmOverlay != null)
                {
                    fmOverlay.SetParent(fullMap.transform, false);
                    UpgradeFullMapTexts(fmOverlay, fullMap);
                }

                // 6. Rebuild GtaPauseMenuController with crisp TMP SDF, tight spacing & MAIN MENU item
                var pauseMenu = BuildSharpGtaPauseMenu(canvasGo.transform, car, input, settings, fullMap, uiSound, saveMgr, gameFlow, fmOverlay);

                // 7. Build MainMenuController (GTA V-inspired opaque dark-grey startup menu)
                var mainMenu = BuildMainMenu(canvasGo.transform, gameFlow, pauseMenu, uiSound);

                // 8. Build LoadingScreenController (opaque loading screen, progress bar, tips, error UI)
                var loadingScreen = BuildLoadingScreen(canvasGo.transform, gameFlow);

                // Wire GameFlowManager
                var hudList = new List<GameObject>();
                if (speedoGo != null) hudList.Add(speedoGo);
                if (minimapGo != null) hudList.Add(minimapGo);
                if (beaconBadgeGo != null) hudList.Add(beaconBadgeGo);
                gameFlow.Bind(car, input, camRig, streamer, dayNight, wm, settings, saveMgr, mainMenu, loadingScreen, pauseMenu, hudList.ToArray());
                EditorUtility.SetDirty(gameFlow);

                // Wire CursorLockController
                var cursorCtrl = UnityEngine.Object.FindAnyObjectByType<CursorLockController>();
                if (cursorCtrl != null)
                {
                    cursorCtrl.BindReferences(pauseMenu, fullMap, gameFlow);
                    EditorUtility.SetDirty(cursorCtrl);
                }

                // Wire FpsCounterUI so it hides cleanly whenever Pause/Map/MainMenu/Loading is open
                if (fps != null)
                {
                    fps.BindFlow(pauseMenu, gameFlow);
                    EditorUtility.SetDirty(fps);
                }

                // Sibling stacking order: HUD -> PauseMenu -> MainMenu -> LoadingScreen -> FpsCounter
                pauseMenu.transform.SetAsLastSibling();
                mainMenu.transform.SetAsLastSibling();
                loadingScreen.transform.SetAsLastSibling();
                if (fps != null && fps.transform.parent == canvasGo.transform)
                    fps.transform.SetAsLastSibling();

                EditorSceneManager.SaveScene(scene, OpenWorldScenePath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Main Menu, Loading Screen, Speedometer cleanup, and crisp TMP UI built & saved in OpenWorld.unity!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Main Menu builder failed: " + ex);
                throw;
            }
        }

        private static void SetMapIconsUncompressed()
        {
            if (!Directory.Exists(IconsDir)) return;
            foreach (var f in Directory.GetFiles(IconsDir, "*.png"))
            {
                string p = f.Replace('\\', '/');
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.maxTextureSize = 256;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
        }

        private static GameObject UpgradeSpeedometer(Transform canvasRoot, CarController car)
        {
            var sp = canvasRoot.GetComponentInChildren<SpeedometerUI>(true);
            if (sp == null) return null;

            Transform spRoot = sp.transform;
            // Remove ABS, ESP, TCS pills completely (assists remain 100% active in CarController physics!)
            DestroyChildIfExists(spRoot, "ABS_Pill");
            DestroyChildIfExists(spRoot, "ESP_Pill");
            DestroyChildIfExists(spRoot, "TCS_Pill");

            var needle = spRoot.Find("SpeedNeedle") as RectTransform;
            var speedTmp = ReplaceWithTmp(spRoot.Find("DigitalSpeed"), 42, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            var gearTmp = ReplaceWithTmp(spRoot.Find("GearText"), 34, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            ReplaceWithTmp(spRoot.Find("SpeedUnit"), 13, FontStyles.Bold, TextAlignmentOptions.Center, TextMuted);

            sp.Bind(car, needle, speedTmp, gearTmp);
            EditorUtility.SetDirty(sp);
            return spRoot.gameObject;
        }

        private static GameObject UpgradeMinimapTexts(Transform canvasRoot, MinimapUI minimap)
        {
            if (minimap == null) return null;
            Transform mmRoot = minimap.transform;
            ReplaceWithTmp(mmRoot.Find("MapHint"), 14, FontStyles.Bold, TextAlignmentOptions.Center, TextMuted);

            var distPill = mmRoot.Find("MinimapDistPill");
            TMP_Text distTmp = null;
            if (distPill != null)
                distTmp = ReplaceWithTmp(distPill.Find("Text"), 14, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);

            if (distTmp != null)
            {
                var so = new SerializedObject(minimap);
                so.FindProperty("distancePillText").objectReferenceValue = distTmp;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(minimap);
            }
            return mmRoot.gameObject;
        }

        private static GameObject UpgradeBeaconBadgeText(Transform canvasRoot, WaypointBeacon3D beacon)
        {
            var badge = canvasRoot.Find("BeaconHudBadge");
            if (badge == null) return null;
            var distPill = badge.Find("DistPill");
            TMP_Text distTmp = null;
            if (distPill != null)
                distTmp = ReplaceWithTmp(distPill.Find("Text"), 13, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            if (beacon != null && distTmp != null)
            {
                var so = new SerializedObject(beacon);
                so.FindProperty("hudDistanceText").objectReferenceValue = distTmp;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(beacon);
            }
            return badge.gameObject;
        }

        private static void UpgradeFullMapTexts(Transform fmOverlay, FullMapUI fullMap)
        {
            // Upgrade RouteDistanceBadge
            var badge = FindChild(fmOverlay, "RouteDistanceBadge");
            if (badge != null)
            {
                var tmp = ReplaceWithTmp(badge.Find("Text"), 15, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
                var so = new SerializedObject(fullMap);
                so.FindProperty("distanceBadgeText").objectReferenceValue = tmp;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fullMap);
            }

            // Upgrade NorthBadge
            var north = FindChild(fmOverlay, "NorthBadge");
            if (north != null) ReplaceWithTmp(north.Find("Text"), 20, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);

            // Upgrade all Landmark labels
            var lmLayer = FindChild(fmOverlay, "LandmarksLayer");
            if (lmLayer != null)
            {
                for (int i = 0; i < lmLayer.childCount; i++)
                {
                    var lbl = lmLayer.GetChild(i).Find("Label");
                    if (lbl != null) ReplaceWithTmp(lbl.Find("Text"), 12, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
                }
            }

            // Upgrade MapLegend & fix childForceExpandHeight = false!
            var legend = FindChild(fmOverlay, "MapLegend");
            if (legend != null)
            {
                var vlg = legend.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.childForceExpandHeight = false;
                    vlg.childAlignment = TextAnchor.UpperLeft;
                }
                ReplaceWithTmp(legend.Find("LegendTitle"), 13, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextMuted);
                for (int i = 0; i < legend.childCount; i++)
                {
                    var ch = legend.GetChild(i);
                    if (ch.name.StartsWith("Row_"))
                        ReplaceWithTmp(ch.Find("Text"), 13, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextBright);
                }
            }
        }

        private static GtaPauseMenuUI BuildSharpGtaPauseMenu(
            Transform canvasRoot,
            CarController car,
            CarInputReader input,
            SettingsManager settings,
            FullMapUI fullMap,
            UISoundPlayer uiSound,
            GameSaveManager saveMgr,
            GameFlowManager gameFlow,
            Transform fmOverlay)
        {
            DestroyChildIfExists(canvasRoot, "GtaPauseMenuController");

            var ctrlRt = CreateRect("GtaPauseMenuController", canvasRoot);
            Stretch(ctrlRt);
            var menu = ctrlRt.gameObject.AddComponent<GtaPauseMenuUI>();

            var rootRt = CreateRect("GtaPauseMenuOverlay", ctrlRt);
            Stretch(rootRt);
            rootRt.gameObject.AddComponent<Image>().color = BgOpaque;
            var rootCg = rootRt.gameObject.AddComponent<CanvasGroup>();
            rootCg.alpha = 1f;

            // TOP HEADER
            var topHeader = CreateRect("TopHeader", rootRt);
            topHeader.anchorMin = new Vector2(0f, 1f);
            topHeader.anchorMax = new Vector2(1f, 1f);
            topHeader.pivot = new Vector2(0.5f, 1f);
            topHeader.sizeDelta = new Vector2(0f, 118f);
            topHeader.gameObject.AddComponent<Image>().color = HeaderBg;

            var brand = CreateTmp("BrandTitle", topHeader, "OVERDRIVE", 30, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            brand.rectTransform.anchorMin = new Vector2(0f, 1f);
            brand.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            brand.rectTransform.pivot = new Vector2(0f, 1f);
            brand.rectTransform.anchoredPosition = new Vector2(44f, -14f);
            brand.rectTransform.sizeDelta = new Vector2(520f, 44f);

            var modeTag = CreateTmp("ModeLabel", topHeader, "OPEN WORLD", 14, FontStyles.Bold, TextAlignmentOptions.MidlineRight, TextMuted);
            modeTag.rectTransform.anchorMin = new Vector2(1f, 1f);
            modeTag.rectTransform.anchorMax = new Vector2(1f, 1f);
            modeTag.rectTransform.pivot = new Vector2(1f, 1f);
            modeTag.rectTransform.anchoredPosition = new Vector2(-44f, -24f);
            modeTag.rectTransform.sizeDelta = new Vector2(220f, 24f);

            // TAB BAR
            var tabBar = CreateRect("TabBar", topHeader);
            tabBar.anchorMin = new Vector2(0f, 0f);
            tabBar.anchorMax = new Vector2(1f, 0f);
            tabBar.pivot = new Vector2(0.5f, 0f);
            tabBar.sizeDelta = new Vector2(0f, 52f);
            var hlg = tabBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(44, 44, 0, 0);
            hlg.spacing = 6f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            string[] tabNames = { "MAP", "SETTINGS", "CONTROLS", "GAME" };
            var tabBtns = new Button[4];
            var tabBgs = new Image[4];
            var tabLines = new Image[4];
            var tabLbls = new TMP_Text[4];
            for (int i = 0; i < 4; i++)
            {
                var tRt = CreateRect($"Tab_{tabNames[i]}", tabBar);
                tRt.sizeDelta = new Vector2(190f, 52f);
                var tImg = tRt.gameObject.AddComponent<Image>();
                tImg.color = new Color(0.10f, 0.11f, 0.13f, 1f);
                var tBtn = tRt.gameObject.AddComponent<Button>();
                tBtn.targetGraphic = tImg;

                var tLbl = CreateTmp("Label", tRt, tabNames[i], 16, FontStyles.Bold, TextAlignmentOptions.Center, TextMuted);
                Stretch(tLbl.rectTransform);

                var uLine = CreateRect("Underline", tRt);
                uLine.anchorMin = new Vector2(0f, 0f);
                uLine.anchorMax = new Vector2(1f, 0f);
                uLine.pivot = new Vector2(0.5f, 0f);
                uLine.sizeDelta = new Vector2(0f, 4f);
                var uImg = uLine.gameObject.AddComponent<Image>();
                uImg.color = new Color(1f, 1f, 1f, 0f);
                uImg.raycastTarget = false;

                tabBtns[i] = tBtn; tabBgs[i] = tImg; tabLines[i] = uImg; tabLbls[i] = tLbl;
            }

            CreateDivider(rootRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -118f), 2f);

            // BOTTOM KEY HINTS BAR
            var bottomBar = CreateRect("BottomKeyHintsBar", rootRt);
            bottomBar.anchorMin = new Vector2(0f, 0f);
            bottomBar.anchorMax = new Vector2(1f, 0f);
            bottomBar.pivot = new Vector2(0.5f, 0f);
            bottomBar.sizeDelta = new Vector2(0f, 48f);
            bottomBar.gameObject.AddComponent<Image>().color = HeaderBg;
            CreateDivider(rootRt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 48f), 1f);

            var keyHints = CreateTmp("KeyHintsText", bottomBar,
                "← / → or Q / E: Switch Tab    •    ↑ / ↓: Select    •    Enter: Open    •    Backspace: Back    •    Esc: Resume",
                14, FontStyles.Bold, TextAlignmentOptions.Center, TextMuted);
            Stretch(keyHints.rectTransform);
            keyHints.enableAutoSizing = true;
            keyHints.fontSizeMin = 10;
            keyHints.fontSizeMax = 14;

            // MIDDLE HOST
            var contentHost = CreateRect("ContentHost", rootRt);
            contentHost.anchorMin = Vector2.zero;
            contentHost.anchorMax = Vector2.one;
            contentHost.offsetMin = new Vector2(0f, 49f);
            contentHost.offsetMax = new Vector2(0f, -120f);
            var tabCg = contentHost.gameObject.AddComponent<CanvasGroup>();
            tabCg.alpha = 1f;

            // MAP TAB
            var mapTab = CreateRect("MapTabContent", contentHost);
            Stretch(mapTab);
            if (fmOverlay != null)
            {
                fmOverlay.SetParent(mapTab, false);
                Stretch(fmOverlay as RectTransform);
                fmOverlay.gameObject.SetActive(false);
            }

            // SPLIT TAB (Left List 32% | Right Panel 68%)
            var splitTab = CreateRect("SplitTabContent", contentHost);
            Stretch(splitTab);

            var leftCol = CreateRect("LeftListColumn", splitTab);
            leftCol.anchorMin = new Vector2(0f, 0f);
            leftCol.anchorMax = new Vector2(0.32f, 1f);
            leftCol.offsetMin = new Vector2(44f, 38f);
            leftCol.offsetMax = new Vector2(-12f, -38f);
            leftCol.gameObject.AddComponent<Image>().color = PanelBg;

            var leftVlg = leftCol.gameObject.AddComponent<VerticalLayoutGroup>();
            leftVlg.padding = new RectOffset(14, 14, 16, 16);
            leftVlg.spacing = 8f;
            leftVlg.childAlignment = TextAnchor.UpperLeft;
            leftVlg.childControlWidth = true;
            leftVlg.childControlHeight = false;
            leftVlg.childForceExpandWidth = true;
            leftVlg.childForceExpandHeight = false; // FIX: eliminates giant empty vertical gaps!

            var leftBtns = new Button[4];
            var leftBgs = new Image[4];
            var leftAccs = new Image[4];
            var leftLbls = new TMP_Text[4];
            for (int i = 0; i < 4; i++)
            {
                var (b, bg, acc, lbl) = CreateListRow(leftCol, $"LeftItem_{i}", $"ITEM {i + 1}");
                leftBtns[i] = b; leftBgs[i] = bg; leftAccs[i] = acc; leftLbls[i] = lbl;
            }

            var rightCol = CreateRect("RightPanel", splitTab);
            rightCol.anchorMin = new Vector2(0.32f, 0f);
            rightCol.anchorMax = new Vector2(1f, 1f);
            rightCol.offsetMin = new Vector2(12f, 38f);
            rightCol.offsetMax = new Vector2(-44f, -38f);
            rightCol.gameObject.AddComponent<Image>().color = PanelBg;

            var rTitle = CreateTmp("RightTitle", rightCol, "SECTION", 28, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            rTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            rTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            rTitle.rectTransform.offsetMin = new Vector2(36f, -68f);
            rTitle.rectTransform.offsetMax = new Vector2(-36f, -24f);

            var rSub = CreateTmp("RightSubtitle", rightCol, "Subtitle", 15, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMuted);
            rSub.rectTransform.anchorMin = new Vector2(0f, 1f);
            rSub.rectTransform.anchorMax = new Vector2(1f, 1f);
            rSub.rectTransform.offsetMin = new Vector2(36f, -96f);
            rSub.rectTransform.offsetMax = new Vector2(-36f, -68f);

            var rDiv = CreateRect("HeaderDivider", rightCol);
            rDiv.anchorMin = new Vector2(0f, 1f);
            rDiv.anchorMax = new Vector2(1f, 1f);
            rDiv.offsetMin = new Vector2(36f, -108f);
            rDiv.offsetMax = new Vector2(-36f, -106f);
            rDiv.gameObject.AddComponent<Image>().color = DividerCol;

            var rightBody = CreateRect("RightBodyArea", rightCol);
            rightBody.anchorMin = Vector2.zero;
            rightBody.anchorMax = Vector2.one;
            rightBody.offsetMin = new Vector2(36f, 32f);
            rightBody.offsetMax = new Vector2(-36f, -128f);

            // Settings -> Graphics
            var gfxPanel = CreateRect("SettingsGraphicsPanel", rightBody);
            Stretch(gfxPanel);
            var gfxRow = CreateOptionRowShell(gfxPanel, "PresetRow", 0f, 64f, out var gfxRowBg, out var gfxRowAcc);
            var gfxLbl = CreateTmp("Label", gfxRow, "Quality Preset", 18, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            gfxLbl.rectTransform.anchorMin = Vector2.zero; gfxLbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
            gfxLbl.rectTransform.offsetMin = new Vector2(22f, 0f); gfxLbl.rectTransform.offsetMax = Vector2.zero;
            var gfxVal = CreateTmp("ValueText", gfxRow, "MEDIUM", 18, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            gfxVal.rectTransform.anchorMin = new Vector2(0.55f, 0f); gfxVal.rectTransform.anchorMax = new Vector2(0.90f, 1f);
            gfxVal.rectTransform.offsetMin = Vector2.zero; gfxVal.rectTransform.offsetMax = Vector2.zero;

            var gfxPrev = CreateMiniArrowBtn(gfxRow, "BtnPrev", "<", new Vector2(0.50f, 0.5f));
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(gfxPrev.onClick, menu.OnCycleGraphicsClicked, -1);
            var gfxNext = CreateMiniArrowBtn(gfxRow, "BtnNext", ">", new Vector2(0.94f, 0.5f));
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(gfxNext.onClick, menu.OnCycleGraphicsClicked, 1);

            var pBar = CreateRect("QuickPresetButtons", gfxPanel);
            pBar.anchorMin = new Vector2(0f, 1f); pBar.anchorMax = new Vector2(1f, 1f);
            pBar.pivot = new Vector2(0.5f, 1f); pBar.anchoredPosition = new Vector2(0f, -82f);
            pBar.sizeDelta = new Vector2(0f, 48f);
            var pHlg = pBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            pHlg.spacing = 12f; pHlg.childControlWidth = true; pHlg.childControlHeight = true;
            pHlg.childForceExpandWidth = true; pHlg.childForceExpandHeight = true;

            string[] pNames = { "LOW", "MEDIUM", "HIGH" };
            var pBtns = new Button[3]; var pBgs = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var brt = CreateRect($"PresetBtn_{pNames[i]}", pBar);
                var bImg = brt.gameObject.AddComponent<Image>(); bImg.color = RowIdleBg;
                var b = brt.gameObject.AddComponent<Button>(); b.targetGraphic = bImg;
                var txt = CreateTmp("Label", brt, pNames[i], 15, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
                Stretch(txt.rectTransform);
                pBtns[i] = b; pBgs[i] = bImg;
            }
            var gfxDesc = CreateTmp("PresetDesc", gfxPanel, "Balanced quality & smoothness.", 15, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMuted);
            gfxDesc.rectTransform.anchorMin = new Vector2(0f, 1f); gfxDesc.rectTransform.anchorMax = new Vector2(1f, 1f);
            gfxDesc.rectTransform.pivot = new Vector2(0.5f, 1f); gfxDesc.rectTransform.anchoredPosition = new Vector2(0f, -150f);
            gfxDesc.rectTransform.sizeDelta = new Vector2(0f, 64f);

            // Settings -> Audio
            var audPanel = CreateRect("SettingsAudioPanel", rightBody);
            Stretch(audPanel);
            string[] audNames = { "Master Volume", "Engine Volume", "Effects Volume", "Ambient Volume" };
            var audSliders = new Slider[4]; var audVals = new TMP_Text[4];
            var audRowBgs = new Image[4]; var audRowAccs = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var row = CreateOptionRowShell(audPanel, $"AudioRow_{i}", -i * 72f, 60f, out audRowBgs[i], out audRowAccs[i]);
                var lbl = CreateTmp("Label", row, audNames[i], 17, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
                lbl.rectTransform.anchorMin = Vector2.zero; lbl.rectTransform.anchorMax = new Vector2(0.36f, 1f);
                lbl.rectTransform.offsetMin = new Vector2(22f, 0f); lbl.rectTransform.offsetMax = Vector2.zero;
                audSliders[i] = CreateFlatSlider(row, "Slider", 0.38f, 0.85f);
                audVals[i] = CreateTmp("Pct", row, "85%", 16, FontStyles.Bold, TextAlignmentOptions.MidlineRight, TextBright);
                audVals[i].rectTransform.anchorMin = new Vector2(0.86f, 0f); audVals[i].rectTransform.anchorMax = Vector2.one;
                audVals[i].rectTransform.offsetMin = Vector2.zero; audVals[i].rectTransform.offsetMax = new Vector2(-20f, 0f);
            }

            // Settings -> Gameplay
            var gpPanel = CreateRect("SettingsGameplayPanel", rightBody);
            Stretch(gpPanel);
            var gpRowBgs = new Image[2]; var gpRowAccs = new Image[2];
            var todRow = CreateOptionRowShell(gpPanel, "TimeOfDayRow", 0f, 62f, out gpRowBgs[0], out gpRowAccs[0]);
            var todLbl = CreateTmp("Label", todRow, "Time of Day", 18, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            todLbl.rectTransform.anchorMin = Vector2.zero; todLbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
            todLbl.rectTransform.offsetMin = new Vector2(22f, 0f); todLbl.rectTransform.offsetMax = Vector2.zero;
            var todBtn = CreateRowCycleButton(todRow, "CycleTodBtn", "AUTO CYCLE", out var todValTxt);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(todBtn.onClick, menu.OnCycleTimeOfDayClicked);

            var roadRow = CreateOptionRowShell(gpPanel, "RoadSurfaceRow", -74f, 62f, out gpRowBgs[1], out gpRowAccs[1]);
            var roadLbl = CreateTmp("Label", roadRow, "Road Surface", 18, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            roadLbl.rectTransform.anchorMin = Vector2.zero; roadLbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
            roadLbl.rectTransform.offsetMin = new Vector2(22f, 0f); roadLbl.rectTransform.offsetMax = Vector2.zero;
            var roadBtn = CreateRowCycleButton(roadRow, "ToggleRoadBtn", "DRY", out var roadValTxt);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(roadBtn.onClick, menu.OnToggleRoadSurfaceClicked);

            // Controls Read-only Table (FIX: childForceExpandHeight = false!)
            var ctrlPanel = CreateRect("ControlsReadOnlyPanel", rightBody);
            Stretch(ctrlPanel);
            var ctrlVlg = ctrlPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            ctrlVlg.spacing = 8f;
            ctrlVlg.childAlignment = TextAnchor.UpperLeft;
            ctrlVlg.childControlWidth = true;
            ctrlVlg.childControlHeight = false;
            ctrlVlg.childForceExpandWidth = true;
            ctrlVlg.childForceExpandHeight = false;

            const int maxCtrlRows = 8;
            var ctrlRowGos = new GameObject[maxCtrlRows];
            var ctrlKeys = new TMP_Text[maxCtrlRows];
            var ctrlActions = new TMP_Text[maxCtrlRows];
            for (int i = 0; i < maxCtrlRows; i++)
            {
                var r = CreateRect($"CtrlRow_{i}", ctrlPanel);
                r.sizeDelta = new Vector2(0f, 50f);
                r.gameObject.AddComponent<Image>().color = RowIdleBg;
                var kTxt = CreateTmp("KeyText", r, "KEY", 15, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, AccentRed);
                kTxt.rectTransform.anchorMin = Vector2.zero; kTxt.rectTransform.anchorMax = new Vector2(0.38f, 1f);
                kTxt.rectTransform.offsetMin = new Vector2(18f, 0f); kTxt.rectTransform.offsetMax = new Vector2(-8f, 0f);
                var aTxt = CreateTmp("ActionText", r, "Action", 16, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextBright);
                aTxt.rectTransform.anchorMin = new Vector2(0.40f, 0f); aTxt.rectTransform.anchorMax = Vector2.one;
                aTxt.rectTransform.offsetMin = Vector2.zero; aTxt.rectTransform.offsetMax = new Vector2(-18f, 0f);
                ctrlRowGos[i] = r.gameObject; ctrlKeys[i] = kTxt; ctrlActions[i] = aTxt;
            }

            // Game Info Panel
            var gameInfoPanel = CreateRect("GameActionInfoPanel", rightBody);
            Stretch(gameInfoPanel);
            var infoBody = CreateTmp("InfoBody", gameInfoPanel, "Select an option.", 17, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMuted);
            Stretch(infoBody.rectTransform);

            // Confirm Panel
            var confirmPanel = CreateRect("ConfirmPanel", rightBody);
            Stretch(confirmPanel);
            var confirmPrompt = CreateTmp("PromptText", confirmPanel, "Are you sure?", 21, FontStyles.Bold, TextAlignmentOptions.TopLeft, TextBright);
            confirmPrompt.rectTransform.anchorMin = new Vector2(0f, 1f); confirmPrompt.rectTransform.anchorMax = new Vector2(1f, 1f);
            confirmPrompt.rectTransform.pivot = new Vector2(0.5f, 1f); confirmPrompt.rectTransform.anchoredPosition = new Vector2(0f, -8f);
            confirmPrompt.rectTransform.sizeDelta = new Vector2(0f, 130f);

            var (yesBtn, yesBg, noBtn, noBg) = CreateConfirmButtons(confirmPanel, new Vector2(0f, -152f));

            // Wire Serialized Fields
            var so = new SerializedObject(menu);
            so.FindProperty("car").objectReferenceValue = car;
            so.FindProperty("inputReader").objectReferenceValue = input;
            so.FindProperty("settings").objectReferenceValue = settings;
            so.FindProperty("fullMap").objectReferenceValue = fullMap;
            so.FindProperty("uiSound").objectReferenceValue = uiSound;
            so.FindProperty("saveManager").objectReferenceValue = saveMgr;
            so.FindProperty("gameFlow").objectReferenceValue = gameFlow;
            so.FindProperty("rootPanel").objectReferenceValue = rootRt.gameObject;
            so.FindProperty("rootCanvasGroup").objectReferenceValue = rootCg;
            so.FindProperty("tabContentCanvasGroup").objectReferenceValue = tabCg;
            SetObjArray(so, "tabButtons", tabBtns);
            SetObjArray(so, "tabBackgrounds", tabBgs);
            SetObjArray(so, "tabUnderlines", tabLines);
            SetObjArray(so, "tabLabels", tabLbls);
            so.FindProperty("mapTabContent").objectReferenceValue = mapTab.gameObject;
            so.FindProperty("splitTabContent").objectReferenceValue = splitTab.gameObject;
            SetObjArray(so, "leftItemButtons", leftBtns);
            SetObjArray(so, "leftItemBgs", leftBgs);
            SetObjArray(so, "leftItemAccents", leftAccs);
            SetObjArray(so, "leftItemLabels", leftLbls);
            so.FindProperty("rightTitleText").objectReferenceValue = rTitle;
            so.FindProperty("rightSubtitleText").objectReferenceValue = rSub;
            so.FindProperty("settingsGraphicsPanel").objectReferenceValue = gfxPanel.gameObject;
            so.FindProperty("graphicsPresetValueText").objectReferenceValue = gfxVal;
            so.FindProperty("graphicsDescText").objectReferenceValue = gfxDesc;
            SetObjArray(so, "graphicsRowBgs", new[] { gfxRowBg });
            SetObjArray(so, "graphicsRowAccents", new[] { gfxRowAcc });
            SetObjArray(so, "graphicsPresetButtons", pBtns);
            SetObjArray(so, "graphicsPresetButtonBgs", pBgs);
            so.FindProperty("settingsAudioPanel").objectReferenceValue = audPanel.gameObject;
            SetObjArray(so, "audioSliders", audSliders);
            SetObjArray(so, "audioValueTexts", audVals);
            SetObjArray(so, "audioRowBgs", audRowBgs);
            SetObjArray(so, "audioRowAccents", audRowAccs);
            so.FindProperty("settingsGameplayPanel").objectReferenceValue = gpPanel.gameObject;
            so.FindProperty("timeOfDayValueText").objectReferenceValue = todValTxt;
            so.FindProperty("roadSurfaceValueText").objectReferenceValue = roadValTxt;
            SetObjArray(so, "gameplayRowBgs", gpRowBgs);
            SetObjArray(so, "gameplayRowAccents", gpRowAccs);
            so.FindProperty("controlsReadOnlyPanel").objectReferenceValue = ctrlPanel.gameObject;
            SetObjArray(so, "controlRowObjects", ctrlRowGos);
            SetObjArray(so, "controlKeyTexts", ctrlKeys);
            SetObjArray(so, "controlActionTexts", ctrlActions);
            so.FindProperty("gameActionInfoPanel").objectReferenceValue = gameInfoPanel.gameObject;
            so.FindProperty("gameInfoBodyText").objectReferenceValue = infoBody;
            so.FindProperty("confirmPanel").objectReferenceValue = confirmPanel.gameObject;
            so.FindProperty("confirmPromptText").objectReferenceValue = confirmPrompt;
            so.FindProperty("confirmYesButton").objectReferenceValue = yesBtn;
            so.FindProperty("confirmCancelButton").objectReferenceValue = noBtn;
            so.FindProperty("confirmYesBg").objectReferenceValue = yesBg;
            so.FindProperty("confirmCancelBg").objectReferenceValue = noBg;
            so.FindProperty("keyHintsText").objectReferenceValue = keyHints;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (fullMap != null)
            {
                var fmso = new SerializedObject(fullMap);
                fmso.FindProperty("pauseMenu").objectReferenceValue = menu;
                fmso.FindProperty("embeddedInPauseMenu").boolValue = true;
                fmso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fullMap);
            }

            rootRt.gameObject.SetActive(false);
            EditorUtility.SetDirty(menu);
            return menu;
        }

        private static MainMenuUI BuildMainMenu(Transform canvasRoot, GameFlowManager gameFlow, GtaPauseMenuUI pauseMenu, UISoundPlayer uiSound)
        {
            var ctrl = CreateRect("MainMenuController", canvasRoot);
            Stretch(ctrl);
            var mm = ctrl.gameObject.AddComponent<MainMenuUI>();

            var root = CreateRect("MainMenuOverlay", ctrl);
            Stretch(root);
            root.gameObject.AddComponent<Image>().color = BgOpaque;
            var cg = root.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 1f;

            // Top bar matching Pause Menu
            var header = CreateRect("TopHeader", root);
            header.anchorMin = new Vector2(0f, 1f); header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f); header.sizeDelta = new Vector2(0f, 96f);
            header.gameObject.AddComponent<Image>().color = HeaderBg;
            var brand = CreateTmp("BrandTitle", header, "OVERDRIVE", 36, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            brand.rectTransform.anchorMin = Vector2.zero; brand.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            brand.rectTransform.offsetMin = new Vector2(56f, 0f); brand.rectTransform.offsetMax = Vector2.zero;
            var sub = CreateTmp("Subtitle", header, "OPEN WORLD DRIVING", 14, FontStyles.Bold, TextAlignmentOptions.MidlineRight, TextMuted);
            sub.rectTransform.anchorMin = new Vector2(0.6f, 0f); sub.rectTransform.anchorMax = Vector2.one;
            sub.rectTransform.offsetMin = Vector2.zero; sub.rectTransform.offsetMax = new Vector2(-56f, 0f);
            CreateDivider(root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -96f), 2f);

            // Split layout (left list + right info / confirm)
            var leftCol = CreateRect("LeftListColumn", root);
            leftCol.anchorMin = new Vector2(0f, 0f); leftCol.anchorMax = new Vector2(0.32f, 1f);
            leftCol.offsetMin = new Vector2(56f, 96f); leftCol.offsetMax = new Vector2(-12f, -138f);
            leftCol.gameObject.AddComponent<Image>().color = PanelBg;

            var vlg = leftCol.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 18, 18);
            vlg.spacing = 8f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            string[] labels = { "CONTINUE", "NEW GAME", "SETTINGS", "CONTROLS", "QUIT" };
            var btns = new Button[5]; var bgs = new Image[5]; var accs = new Image[5]; var lbls = new TMP_Text[5];
            for (int i = 0; i < 5; i++)
            {
                var (b, bg, acc, l) = CreateListRow(leftCol, $"MainOpt_{labels[i]}", labels[i], 60f);
                btns[i] = b; bgs[i] = bg; accs[i] = acc; lbls[i] = l;
            }

            var rightCol = CreateRect("RightPanel", root);
            rightCol.anchorMin = new Vector2(0.32f, 0f); rightCol.anchorMax = new Vector2(1f, 1f);
            rightCol.offsetMin = new Vector2(12f, 96f); rightCol.offsetMax = new Vector2(-56f, -138f);
            rightCol.gameObject.AddComponent<Image>().color = PanelBg;

            var infoTitle = CreateTmp("InfoTitle", rightCol, "OVERDRIVE", 30, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextBright);
            infoTitle.rectTransform.anchorMin = new Vector2(0f, 1f); infoTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            infoTitle.rectTransform.offsetMin = new Vector2(40f, -72f); infoTitle.rectTransform.offsetMax = new Vector2(-40f, -26f);

            var rDiv = CreateRect("Divider", rightCol);
            rDiv.anchorMin = new Vector2(0f, 1f); rDiv.anchorMax = new Vector2(1f, 1f);
            rDiv.offsetMin = new Vector2(40f, -84f); rDiv.offsetMax = new Vector2(-40f, -82f);
            rDiv.gameObject.AddComponent<Image>().color = DividerCol;

            var infoBody = CreateTmp("InfoBody", rightCol, "Start driving.", 17, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMuted);
            infoBody.rectTransform.anchorMin = Vector2.zero; infoBody.rectTransform.anchorMax = Vector2.one;
            infoBody.rectTransform.offsetMin = new Vector2(40f, 40f); infoBody.rectTransform.offsetMax = new Vector2(-40f, -108f);

            var confirmPanel = CreateRect("ConfirmPanel", rightCol);
            confirmPanel.anchorMin = Vector2.zero; confirmPanel.anchorMax = Vector2.one;
            confirmPanel.offsetMin = new Vector2(40f, 40f); confirmPanel.offsetMax = new Vector2(-40f, -108f);
            var confirmPrompt = CreateTmp("PromptText", confirmPanel, "Are you sure?", 20, FontStyles.Bold, TextAlignmentOptions.TopLeft, TextBright);
            confirmPrompt.rectTransform.anchorMin = new Vector2(0f, 1f); confirmPrompt.rectTransform.anchorMax = new Vector2(1f, 1f);
            confirmPrompt.rectTransform.pivot = new Vector2(0.5f, 1f); confirmPrompt.rectTransform.sizeDelta = new Vector2(0f, 150f);
            var (yesBtn, yesBg, noBtn, noBg) = CreateConfirmButtons(confirmPanel, new Vector2(0f, -168f));
            confirmPanel.gameObject.SetActive(false);

            // Bottom hints
            var bot = CreateRect("BottomKeyHintsBar", root);
            bot.anchorMin = new Vector2(0f, 0f); bot.anchorMax = new Vector2(1f, 0f);
            bot.pivot = new Vector2(0.5f, 0f); bot.sizeDelta = new Vector2(0f, 48f);
            bot.gameObject.AddComponent<Image>().color = HeaderBg;
            CreateDivider(root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 48f), 1f);
            var hints = CreateTmp("KeyHintsText", bot, "↑ / ↓: Select    •    Enter: Confirm    •    Mouse: Click", 14, FontStyles.Bold, TextAlignmentOptions.Center, TextMuted);
            Stretch(hints.rectTransform);

            var so = new SerializedObject(mm);
            so.FindProperty("gameFlow").objectReferenceValue = gameFlow;
            so.FindProperty("pauseMenu").objectReferenceValue = pauseMenu;
            so.FindProperty("uiSound").objectReferenceValue = uiSound;
            so.FindProperty("rootPanel").objectReferenceValue = root.gameObject;
            so.FindProperty("rootCanvasGroup").objectReferenceValue = cg;
            SetObjArray(so, "optionButtons", btns);
            SetObjArray(so, "optionBgs", bgs);
            SetObjArray(so, "optionAccents", accs);
            SetObjArray(so, "optionLabels", lbls);
            so.FindProperty("infoTitleText").objectReferenceValue = infoTitle;
            so.FindProperty("infoBodyText").objectReferenceValue = infoBody;
            so.FindProperty("confirmPanel").objectReferenceValue = confirmPanel.gameObject;
            so.FindProperty("confirmPromptText").objectReferenceValue = confirmPrompt;
            so.FindProperty("confirmYesButton").objectReferenceValue = yesBtn;
            so.FindProperty("confirmCancelButton").objectReferenceValue = noBtn;
            so.FindProperty("confirmYesBg").objectReferenceValue = yesBg;
            so.FindProperty("confirmCancelBg").objectReferenceValue = noBg;
            so.FindProperty("keyHintsText").objectReferenceValue = hints;
            so.ApplyModifiedPropertiesWithoutUndo();

            root.gameObject.SetActive(true);
            EditorUtility.SetDirty(mm);
            return mm;
        }

        private static LoadingScreenUI BuildLoadingScreen(Transform canvasRoot, GameFlowManager gameFlow)
        {
            var ctrl = CreateRect("LoadingScreenController", canvasRoot);
            Stretch(ctrl);
            var ls = ctrl.gameObject.AddComponent<LoadingScreenUI>();

            var root = CreateRect("LoadingScreenOverlay", ctrl);
            Stretch(root);
            root.gameObject.AddComponent<Image>().color = BgOpaque;
            var cg = root.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 1f;

            var brand = CreateTmp("Brand", root, "OVERDRIVE", 44, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            brand.rectTransform.anchorMin = new Vector2(0.5f, 0.62f); brand.rectTransform.anchorMax = new Vector2(0.5f, 0.62f);
            brand.rectTransform.sizeDelta = new Vector2(600f, 64f);

            var title = CreateTmp("Title", root, "LOADING WORLD", 18, FontStyles.Bold, TextAlignmentOptions.Center, AccentRed);
            title.rectTransform.anchorMin = new Vector2(0.5f, 0.54f); title.rectTransform.anchorMax = new Vector2(0.5f, 0.54f);
            title.rectTransform.sizeDelta = new Vector2(600f, 30f);

            // Progress bar track
            var track = CreateRect("ProgressTrack", root);
            track.anchorMin = new Vector2(0.5f, 0.44f); track.anchorMax = new Vector2(0.5f, 0.44f);
            track.sizeDelta = new Vector2(680f, 10f);
            track.gameObject.AddComponent<Image>().color = new Color(0.18f, 0.20f, 0.24f, 1f);

            var fill = CreateRect("ProgressFill", track);
            Stretch(fill);
            var fillImg = fill.gameObject.AddComponent<Image>();
            fillImg.color = AccentRed;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillAmount = 0f;

            var status = CreateTmp("Status", root, "Preparing...", 15, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMuted);
            status.rectTransform.anchorMin = new Vector2(0.5f, 0.44f); status.rectTransform.anchorMax = new Vector2(0.5f, 0.44f);
            status.rectTransform.anchoredPosition = new Vector2(-60f, -28f); status.rectTransform.sizeDelta = new Vector2(560f, 26f);

            var pct = CreateTmp("Percent", root, "0%", 15, FontStyles.Bold, TextAlignmentOptions.MidlineRight, TextBright);
            pct.rectTransform.anchorMin = new Vector2(0.5f, 0.44f); pct.rectTransform.anchorMax = new Vector2(0.5f, 0.44f);
            pct.rectTransform.anchoredPosition = new Vector2(280f, -28f); pct.rectTransform.sizeDelta = new Vector2(120f, 26f);

            var tip = CreateTmp("TipText", root, "TIP: Press M to open the map.", 16, FontStyles.Italic, TextAlignmentOptions.Center, TextMuted);
            tip.rectTransform.anchorMin = new Vector2(0.5f, 0.16f); tip.rectTransform.anchorMax = new Vector2(0.5f, 0.16f);
            tip.rectTransform.sizeDelta = new Vector2(900f, 44f);

            // Error fallback group
            var errGroup = CreateRect("ErrorGroup", root);
            errGroup.anchorMin = new Vector2(0.5f, 0.28f); errGroup.anchorMax = new Vector2(0.5f, 0.28f);
            errGroup.sizeDelta = new Vector2(680f, 120f);
            var errMsg = CreateTmp("ErrorMsg", errGroup, "Loading failed.", 16, FontStyles.Bold, TextAlignmentOptions.Center, new Color(1f, 0.45f, 0.45f, 1f));
            errMsg.rectTransform.anchorMin = new Vector2(0f, 0.48f); errMsg.rectTransform.anchorMax = Vector2.one;
            errMsg.rectTransform.offsetMin = Vector2.zero; errMsg.rectTransform.offsetMax = Vector2.zero;
            var errBtnRt = CreateRect("ReturnBtn", errGroup);
            errBtnRt.anchorMin = new Vector2(0.5f, 0f); errBtnRt.anchorMax = new Vector2(0.5f, 0f);
            errBtnRt.pivot = new Vector2(0.5f, 0f); errBtnRt.sizeDelta = new Vector2(260f, 46f);
            var errBtnBg = errBtnRt.gameObject.AddComponent<Image>(); errBtnBg.color = AccentRed;
            var errBtn = errBtnRt.gameObject.AddComponent<Button>(); errBtn.targetGraphic = errBtnBg;
            var errBtnLbl = CreateTmp("Label", errBtnRt, "RETURN TO MAIN MENU", 14, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            Stretch(errBtnLbl.rectTransform);
            errGroup.gameObject.SetActive(false);

            var so = new SerializedObject(ls);
            so.FindProperty("gameFlow").objectReferenceValue = gameFlow;
            so.FindProperty("rootPanel").objectReferenceValue = root.gameObject;
            so.FindProperty("rootCanvasGroup").objectReferenceValue = cg;
            so.FindProperty("titleText").objectReferenceValue = title;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.FindProperty("percentText").objectReferenceValue = pct;
            so.FindProperty("tipText").objectReferenceValue = tip;
            so.FindProperty("progressFill").objectReferenceValue = fillImg;
            so.FindProperty("errorGroup").objectReferenceValue = errGroup.gameObject;
            so.FindProperty("errorMessageText").objectReferenceValue = errMsg;
            so.FindProperty("errorReturnButton").objectReferenceValue = errBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            root.gameObject.SetActive(false);
            EditorUtility.SetDirty(ls);
            return ls;
        }

        // ======================== HELPERS ========================

        private static TMP_Text ReplaceWithTmp(Transform tr, float size, FontStyles style, TextAlignmentOptions align, Color color)
        {
            if (tr == null) return null;
            string existingText = "";
            var oldTxt = tr.GetComponent<Text>();
            if (oldTxt != null)
            {
                existingText = oldTxt.text;
                UnityEngine.Object.DestroyImmediate(oldTxt);
            }
            var tmp = tr.GetComponent<TextMeshProUGUI>();
            if (tmp == null) tmp = tr.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = _tmpFont;
            tmp.text = existingText;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            EditorUtility.SetDirty(tmp);
            return tmp;
        }

        private static TMP_Text CreateTmp(string name, Transform parent, string text, float size, FontStyles style, TextAlignmentOptions align, Color color)
        {
            var rt = CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = _tmpFont;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        private static (Button, Image, Image, TMP_Text) CreateListRow(Transform parent, string name, string label, float height = 56f)
        {
            var rt = CreateRect(name, parent);
            rt.sizeDelta = new Vector2(0f, height);
            var bg = rt.gameObject.AddComponent<Image>(); bg.color = RowIdleBg;
            var btn = rt.gameObject.AddComponent<Button>(); btn.targetGraphic = bg;
            var acc = CreateRect("AccentBar", rt);
            acc.anchorMin = new Vector2(0f, 0f); acc.anchorMax = new Vector2(0f, 1f);
            acc.pivot = new Vector2(0f, 0.5f); acc.sizeDelta = new Vector2(5f, 0f);
            var accImg = acc.gameObject.AddComponent<Image>(); accImg.color = new Color(1f, 1f, 1f, 0f); accImg.raycastTarget = false;
            var txt = CreateTmp("Label", rt, label, 17, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextMuted);
            txt.rectTransform.anchorMin = Vector2.zero; txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(24f, 0f); txt.rectTransform.offsetMax = new Vector2(-14f, 0f);
            return (btn, bg, accImg, txt);
        }

        private static (Button, Image, Button, Image) CreateConfirmButtons(Transform parent, Vector2 pos)
        {
            var row = CreateRect("ConfirmButtons", parent);
            row.anchorMin = new Vector2(0f, 1f); row.anchorMax = new Vector2(0f, 1f);
            row.pivot = new Vector2(0f, 1f); row.anchoredPosition = pos;
            row.sizeDelta = new Vector2(440f, 52f);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f; hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            var yRt = CreateRect("Btn_Confirm", row);
            var yBg = yRt.gameObject.AddComponent<Image>(); yBg.color = AccentRed;
            var yBtn = yRt.gameObject.AddComponent<Button>(); yBtn.targetGraphic = yBg;
            var yLbl = CreateTmp("Label", yRt, "CONFIRM", 16, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            Stretch(yLbl.rectTransform);

            var nRt = CreateRect("Btn_Cancel", row);
            var nBg = nRt.gameObject.AddComponent<Image>(); nBg.color = RowIdleBg;
            var nBtn = nRt.gameObject.AddComponent<Button>(); nBtn.targetGraphic = nBg;
            var nLbl = CreateTmp("Label", nRt, "CANCEL", 16, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            Stretch(nLbl.rectTransform);
            return (yBtn, yBg, nBtn, nBg);
        }

        private static RectTransform CreateOptionRowShell(Transform parent, string name, float yTop, float height, out Image bg, out Image accent)
        {
            var row = CreateRect(name, parent);
            row.anchorMin = new Vector2(0f, 1f); row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f); row.anchoredPosition = new Vector2(0f, yTop);
            row.sizeDelta = new Vector2(0f, height);
            bg = row.gameObject.AddComponent<Image>(); bg.color = RowIdleBg;
            var acc = CreateRect("AccentBar", row);
            acc.anchorMin = new Vector2(0f, 0f); acc.anchorMax = new Vector2(0f, 1f);
            acc.pivot = new Vector2(0f, 0.5f); acc.sizeDelta = new Vector2(5f, 0f);
            accent = acc.gameObject.AddComponent<Image>(); accent.color = new Color(1f, 1f, 1f, 0f); accent.raycastTarget = false;
            return row;
        }

        private static Button CreateMiniArrowBtn(Transform parent, string name, string glyph, Vector2 anchorPos)
        {
            var rt = CreateRect(name, parent);
            rt.anchorMin = anchorPos; rt.anchorMax = anchorPos;
            rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(36f, 36f);
            var img = rt.gameObject.AddComponent<Image>(); img.color = new Color(0.18f, 0.20f, 0.24f, 1f);
            var btn = rt.gameObject.AddComponent<Button>(); btn.targetGraphic = img;
            var txt = CreateTmp("Text", rt, glyph, 18, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            Stretch(txt.rectTransform);
            return btn;
        }

        private static Button CreateRowCycleButton(Transform parent, string name, string initialText, out TMP_Text valTxt)
        {
            var rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.52f, 0.16f); rt.anchorMax = new Vector2(0.97f, 0.84f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var img = rt.gameObject.AddComponent<Image>(); img.color = new Color(0.18f, 0.20f, 0.24f, 1f);
            var btn = rt.gameObject.AddComponent<Button>(); btn.targetGraphic = img;
            var l = CreateTmp("LeftGlyph", rt, "<", 16, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextMuted);
            l.rectTransform.anchorMin = Vector2.zero; l.rectTransform.anchorMax = new Vector2(0.15f, 1f);
            l.rectTransform.offsetMin = new Vector2(12f, 0f); l.rectTransform.offsetMax = Vector2.zero;
            var r = CreateTmp("RightGlyph", rt, ">", 16, FontStyles.Bold, TextAlignmentOptions.MidlineRight, TextMuted);
            r.rectTransform.anchorMin = new Vector2(0.85f, 0f); r.rectTransform.anchorMax = Vector2.one;
            r.rectTransform.offsetMin = Vector2.zero; r.rectTransform.offsetMax = new Vector2(-12f, 0f);
            valTxt = CreateTmp("ValueText", rt, initialText, 16, FontStyles.Bold, TextAlignmentOptions.Center, TextBright);
            Stretch(valTxt.rectTransform);
            return btn;
        }

        private static Slider CreateFlatSlider(Transform parent, string name, float xMin, float xMax)
        {
            var sRt = CreateRect(name, parent);
            sRt.anchorMin = new Vector2(xMin, 0.22f); sRt.anchorMax = new Vector2(xMax, 0.78f);
            sRt.offsetMin = Vector2.zero; sRt.offsetMax = Vector2.zero;
            var bg = CreateRect("Background", sRt);
            bg.anchorMin = new Vector2(0f, 0.36f); bg.anchorMax = new Vector2(1f, 0.64f);
            bg.offsetMin = Vector2.zero; bg.offsetMax = Vector2.zero;
            bg.gameObject.AddComponent<Image>().color = new Color(0.24f, 0.27f, 0.32f, 1f);
            var fillArea = CreateRect("Fill Area", sRt);
            fillArea.anchorMin = new Vector2(0f, 0.36f); fillArea.anchorMax = new Vector2(1f, 0.64f);
            fillArea.offsetMin = Vector2.zero; fillArea.offsetMax = Vector2.zero;
            var fill = CreateRect("Fill", fillArea); Stretch(fill);
            fill.gameObject.AddComponent<Image>().color = AccentRed;
            var handleArea = CreateRect("Handle Slide Area", sRt); Stretch(handleArea);
            var handle = CreateRect("Handle", handleArea); handle.sizeDelta = new Vector2(16f, 0f);
            var handleImg = handle.gameObject.AddComponent<Image>(); handleImg.color = TextBright;
            var slider = sRt.gameObject.AddComponent<Slider>();
            slider.minValue = 0f; slider.maxValue = 1f; slider.value = 0.85f;
            slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handleImg;
            return slider;
        }

        private static void CreateDivider(Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, float h)
        {
            var d = CreateRect("Divider", parent);
            d.anchorMin = aMin; d.anchorMax = aMax;
            d.pivot = new Vector2(0.5f, aMin.y);
            d.anchoredPosition = pos;
            d.sizeDelta = new Vector2(0f, h);
            d.gameObject.AddComponent<Image>().color = DividerCol;
        }

        private static void SetObjArray<T>(SerializedObject so, string propName, T[] arr) where T : UnityEngine.Object
        {
            var p = so.FindProperty(propName);
            p.arraySize = arr.Length;
            for (int i = 0; i < arr.Length; i++)
                p.GetArrayElementAtIndex(i).objectReferenceValue = arr[i];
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
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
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

        private static void DestroyIfExists(string name)
        {
            var go = GameObject.Find(name);
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }

        private static void DestroyChildIfExists(Transform parent, string name)
        {
            var ch = parent.Find(name);
            if (ch != null) UnityEngine.Object.DestroyImmediate(ch.gameObject);
        }
    }
}
