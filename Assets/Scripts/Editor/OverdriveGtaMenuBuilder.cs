using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Overdrive.Audio;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Replaces the old PauseMenuController inside OpenWorld.unity with a full-screen,
    /// solid opaque dark-grey GTA V-style pause menu (original Overdrive flat design):
    ///   Top-left "OVERDRIVE", horizontal tab bar (MAP | SETTINGS | CONTROLS | GAME),
    ///   left list + right details/options panel, embedded existing FullMapUI on MAP tab,
    ///   bottom contextual key hints bar.
    /// Removes Credits UI, Test Track Mode button, and old pause menu completely.
    /// Does NOT alter car physics, lights, audio behavior, camera, graphics values, or map data.
    /// </summary>
    public static class OverdriveGtaMenuBuilder
    {
        private const string OpenWorldScenePath = "Assets/Scenes/OpenWorld.unity";

        // Flat modern dark-grey palette (100% opaque to fully hide game behind menu)
        private static readonly Color BgOpaque = new Color(0.075f, 0.082f, 0.098f, 1.0f);     // #131519 solid dark grey
        private static readonly Color HeaderBg = new Color(0.055f, 0.060f, 0.072f, 1.0f);     // #0E0F12
        private static readonly Color PanelBg = new Color(0.098f, 0.106f, 0.125f, 1.0f);      // #191B20
        private static readonly Color RowIdleBg = new Color(0.118f, 0.128f, 0.153f, 1.0f);    // #1E2127
        private static readonly Color DividerCol = new Color(0.20f, 0.22f, 0.26f, 1.0f);
        private static readonly Color AccentRed = new Color(0.90f, 0.23f, 0.21f, 1.0f);       // Overdrive red
        private static readonly Color TextBright = new Color(0.96f, 0.97f, 0.99f, 1.0f);
        private static readonly Color TextMuted = new Color(0.64f, 0.68f, 0.75f, 1.0f);

        private static Font _font;

        [MenuItem("Overdrive/Build GTA Pause Menu (OpenWorld)")]
        public static void BuildMenu()
        {
            try
            {
                AssetDatabase.Refresh();
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

                var scene = EditorSceneManager.OpenScene(OpenWorldScenePath, OpenSceneMode.Single);
                var canvasGo = GameObject.Find("OverdriveUI");
                if (canvasGo == null)
                    throw new InvalidOperationException("OverdriveUI canvas not found in OpenWorld.unity!");

                var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
                var input = car != null ? car.GetComponent<CarInputReader>() : null;
                var settings = UnityEngine.Object.FindAnyObjectByType<SettingsManager>();
                var uiSound = UnityEngine.Object.FindAnyObjectByType<UISoundPlayer>();
                var fullMap = canvasGo.GetComponentInChildren<FullMapUI>(true);
                if (fullMap == null)
                    throw new InvalidOperationException("FullMapUI not found in OpenWorld.unity! Run Build GTA Map first.");

                // Remove old pause menu controller(s) completely
                var oldPause = canvasGo.transform.Find("PauseMenuController");
                if (oldPause != null) UnityEngine.Object.DestroyImmediate(oldPause.gameObject);
                var oldGtaMenu = canvasGo.transform.Find("GtaPauseMenuController");
                if (oldGtaMenu != null) UnityEngine.Object.DestroyImmediate(oldGtaMenu.gameObject);

                // Detach FullMapOverlay temporarily so we can embed it cleanly inside the MAP tab!
                var fmOverlay = FindChild(fullMap.transform, "FullMapOverlay");
                if (fmOverlay == null)
                    throw new InvalidOperationException("FullMapOverlay not found under FullMapUI!");

                // Ensure FullMapController stays active inside canvas so its Update/events work cleanly
                fullMap.gameObject.SetActive(true);

                // Create new root controller (placed right after HUD so it renders on top of Minimap/Speedo/FPS)
                var ctrlRt = CreateRect("GtaPauseMenuController", canvasGo.transform);
                Stretch(ctrlRt);
                var menu = ctrlRt.gameObject.AddComponent<GtaPauseMenuUI>();

                // Solid opaque full-screen root overlay (game MUST NOT be visible behind it!)
                var rootRt = CreateRect("GtaPauseMenuOverlay", ctrlRt);
                Stretch(rootRt);
                var rootImg = rootRt.gameObject.AddComponent<Image>();
                rootImg.color = BgOpaque;
                rootImg.raycastTarget = true;
                var rootCg = rootRt.gameObject.AddComponent<CanvasGroup>();
                rootCg.alpha = 1f;

                // Keep FullMapController cleanly under root? No — keep FullMapController on canvas and move ONLY FullMapOverlay into MapTabContent!
                // Wait: ensure FullMapUI has a reference to its moved FullMapOverlay (object reference stays valid!).

                // 1. TOP HEADER BAR ("OVERDRIVE" top-left + subtle divider + tab bar)
                var topHeader = CreateRect("TopHeader", rootRt);
                topHeader.anchorMin = new Vector2(0f, 1f);
                topHeader.anchorMax = new Vector2(1f, 1f);
                topHeader.pivot = new Vector2(0.5f, 1f);
                topHeader.anchoredPosition = Vector2.zero;
                topHeader.sizeDelta = new Vector2(0f, 118f);
                topHeader.gameObject.AddComponent<Image>().color = HeaderBg;

                var brandTxt = CreateText("BrandTitle", topHeader, "OVERDRIVE", 30, TextAnchor.MiddleLeft, TextBright, FontStyle.Bold);
                brandTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
                brandTxt.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                brandTxt.rectTransform.pivot = new Vector2(0f, 1f);
                brandTxt.rectTransform.anchoredPosition = new Vector2(44f, -14f);
                brandTxt.rectTransform.sizeDelta = new Vector2(520f, 44f);

                var tagTxt = CreateText("ModeLabel", topHeader, "OPEN WORLD", 14, TextAnchor.MiddleRight, TextMuted, FontStyle.Bold);
                tagTxt.rectTransform.anchorMin = new Vector2(1f, 1f);
                tagTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
                tagTxt.rectTransform.pivot = new Vector2(1f, 1f);
                tagTxt.rectTransform.anchoredPosition = new Vector2(-44f, -24f);
                tagTxt.rectTransform.sizeDelta = new Vector2(220f, 24f);

                // Horizontal Tab Bar (MAP | SETTINGS | CONTROLS | GAME)
                var tabBar = CreateRect("TabBar", topHeader);
                tabBar.anchorMin = new Vector2(0f, 0f);
                tabBar.anchorMax = new Vector2(1f, 0f);
                tabBar.pivot = new Vector2(0.5f, 0f);
                tabBar.anchoredPosition = Vector2.zero;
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
                var tabLbls = new Text[4];
                for (int i = 0; i < 4; i++)
                {
                    var tRt = CreateRect($"Tab_{tabNames[i]}", tabBar);
                    tRt.sizeDelta = new Vector2(190f, 52f);
                    var tImg = tRt.gameObject.AddComponent<Image>();
                    tImg.color = new Color(0.10f, 0.11f, 0.13f, 1f);
                    var tBtn = tRt.gameObject.AddComponent<Button>();
                    tBtn.targetGraphic = tImg;
                    var cb = tBtn.colors;
                    cb.fadeDuration = 0.06f;
                    cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
                    cb.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
                    tBtn.colors = cb;

                    var tLbl = CreateText("Label", tRt, tabNames[i], 16, TextAnchor.MiddleCenter, TextMuted, FontStyle.Bold);
                    Stretch(tLbl.rectTransform);

                    var uLine = CreateRect("Underline", tRt);
                    uLine.anchorMin = new Vector2(0f, 0f);
                    uLine.anchorMax = new Vector2(1f, 0f);
                    uLine.pivot = new Vector2(0.5f, 0f);
                    uLine.sizeDelta = new Vector2(0f, 4f);
                    var uImg = uLine.gameObject.AddComponent<Image>();
                    uImg.color = i == 0 ? AccentRed : new Color(1f, 1f, 1f, 0f);
                    uImg.raycastTarget = false;

                    tabBtns[i] = tBtn;
                    tabBgs[i] = tImg;
                    tabLines[i] = uImg;
                    tabLbls[i] = tLbl;
                }

                // Hairline divider under tabs
                var topLine = CreateRect("TopDivider", rootRt);
                topLine.anchorMin = new Vector2(0f, 1f);
                topLine.anchorMax = new Vector2(1f, 1f);
                topLine.pivot = new Vector2(0.5f, 1f);
                topLine.anchoredPosition = new Vector2(0f, -118f);
                topLine.sizeDelta = new Vector2(0f, 2f);
                topLine.gameObject.AddComponent<Image>().color = DividerCol;

                // 2. BOTTOM KEY HINTS BAR
                var bottomBar = CreateRect("BottomKeyHintsBar", rootRt);
                bottomBar.anchorMin = new Vector2(0f, 0f);
                bottomBar.anchorMax = new Vector2(1f, 0f);
                bottomBar.pivot = new Vector2(0.5f, 0f);
                bottomBar.sizeDelta = new Vector2(0f, 48f);
                bottomBar.gameObject.AddComponent<Image>().color = HeaderBg;

                var botLine = CreateRect("BottomDivider", rootRt);
                botLine.anchorMin = new Vector2(0f, 0f);
                botLine.anchorMax = new Vector2(1f, 0f);
                botLine.pivot = new Vector2(0.5f, 0f);
                botLine.anchoredPosition = new Vector2(0f, 48f);
                botLine.sizeDelta = new Vector2(0f, 1f);
                botLine.gameObject.AddComponent<Image>().color = DividerCol;

                var keyHintsTxt = CreateText("KeyHintsText", bottomBar,
                    "← / → or Q / E: Switch Tab    •    ↑ / ↓: Select    •    Enter: Open    •    Backspace: Back    •    Esc: Resume",
                    14, TextAnchor.MiddleCenter, TextMuted, FontStyle.Bold);
                Stretch(keyHintsTxt.rectTransform);
                keyHintsTxt.resizeTextForBestFit = true;
                keyHintsTxt.resizeTextMinSize = 10;
                keyHintsTxt.resizeTextMaxSize = 14;

                // 3. MIDDLE CONTENT HOST (fades smoothly on tab change!)
                var contentHost = CreateRect("ContentHost", rootRt);
                contentHost.anchorMin = new Vector2(0f, 0f);
                contentHost.anchorMax = new Vector2(1f, 1f);
                contentHost.offsetMin = new Vector2(0f, 49f);   // above bottom bar
                contentHost.offsetMax = new Vector2(0f, -120f); // below top bar
                var tabCg = contentHost.gameObject.AddComponent<CanvasGroup>();
                tabCg.alpha = 1f;

                // 3A. MAP TAB CONTENT (embeds existing FullMapOverlay cleanly!)
                var mapTab = CreateRect("MapTabContent", contentHost);
                Stretch(mapTab);

                fmOverlay.SetParent(mapTab, false);
                var fmRt = fmOverlay as RectTransform;
                Stretch(fmRt);

                // Cleanly hide FullMapOverlay's old header & old bottom controls bar so zero duplicate bars!
                var oldMapHeader = fmOverlay.Find("HeaderBar");
                if (oldMapHeader != null) oldMapHeader.gameObject.SetActive(false);
                var oldMapControls = fmOverlay.Find("ControlsBar");
                if (oldMapControls != null) oldMapControls.gameObject.SetActive(false);

                // Expand MapViewport to fill the entire MAP tab area
                var mapVp = fmOverlay.Find("MapViewport") as RectTransform;
                if (mapVp != null)
                {
                    mapVp.anchorMin = Vector2.zero;
                    mapVp.anchorMax = Vector2.one;
                    mapVp.offsetMin = Vector2.zero;
                    mapVp.offsetMax = Vector2.zero;
                }

                // Re-home RouteDistanceBadge into top-right of MapViewport so active waypoint distance stays clearly visible!
                var distBadge = oldMapHeader != null ? oldMapHeader.Find("RouteDistanceBadge") as RectTransform : null;
                if (distBadge != null && mapVp != null)
                {
                    distBadge.SetParent(mapVp, false);
                    distBadge.anchorMin = new Vector2(1f, 1f);
                    distBadge.anchorMax = new Vector2(1f, 1f);
                    distBadge.pivot = new Vector2(1f, 1f);
                    distBadge.anchoredPosition = new Vector2(-20f, -18f);
                }

                fmOverlay.gameObject.SetActive(false);

                // 3B. SPLIT TAB CONTENT (Left List 32% | Right Details/Options 68%)
                var splitTab = CreateRect("SplitTabContent", contentHost);
                Stretch(splitTab);

                // Left list column
                var leftCol = CreateRect("LeftListColumn", splitTab);
                leftCol.anchorMin = new Vector2(0f, 0f);
                leftCol.anchorMax = new Vector2(0.32f, 1f);
                leftCol.offsetMin = new Vector2(44f, 38f);
                leftCol.offsetMax = new Vector2(-12f, -38f);
                leftCol.gameObject.AddComponent<Image>().color = PanelBg;

                var leftVlg = leftCol.gameObject.AddComponent<VerticalLayoutGroup>();
                leftVlg.padding = new RectOffset(14, 14, 16, 16);
                leftVlg.spacing = 8f;
                leftVlg.childControlWidth = true;
                leftVlg.childControlHeight = false;
                leftVlg.childForceExpandWidth = true;

                var leftBtns = new Button[4];
                var leftBgs = new Image[4];
                var leftAccents = new Image[4];
                var leftLbls = new Text[4];
                for (int i = 0; i < 4; i++)
                {
                    var (b, bg, acc, lbl) = CreateListRow(leftCol, $"LeftItem_{i}", $"ITEM {i + 1}");
                    leftBtns[i] = b;
                    leftBgs[i] = bg;
                    leftAccents[i] = acc;
                    leftLbls[i] = lbl;
                }

                // Right details / options panel
                var rightCol = CreateRect("RightPanel", splitTab);
                rightCol.anchorMin = new Vector2(0.32f, 0f);
                rightCol.anchorMax = new Vector2(1f, 1f);
                rightCol.offsetMin = new Vector2(12f, 38f);
                rightCol.offsetMax = new Vector2(-44f, -38f);
                rightCol.gameObject.AddComponent<Image>().color = PanelBg;

                var rightTitle = CreateText("RightTitle", rightCol, "SECTION", 28, TextAnchor.MiddleLeft, TextBright, FontStyle.Bold);
                rightTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
                rightTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
                rightTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
                rightTitle.rectTransform.anchoredPosition = new Vector2(0f, -24f);
                rightTitle.rectTransform.offsetMin = new Vector2(36f, -66f);
                rightTitle.rectTransform.offsetMax = new Vector2(-36f, -24f);

                var rightSub = CreateText("RightSubtitle", rightCol, "Subtitle text", 15, TextAnchor.MiddleLeft, TextMuted, FontStyle.Normal);
                rightSub.rectTransform.anchorMin = new Vector2(0f, 1f);
                rightSub.rectTransform.anchorMax = new Vector2(1f, 1f);
                rightSub.rectTransform.pivot = new Vector2(0.5f, 1f);
                rightSub.rectTransform.offsetMin = new Vector2(36f, -94f);
                rightSub.rectTransform.offsetMax = new Vector2(-36f, -66f);

                var rDiv = CreateRect("HeaderDivider", rightCol);
                rDiv.anchorMin = new Vector2(0f, 1f);
                rDiv.anchorMax = new Vector2(1f, 1f);
                rDiv.offsetMin = new Vector2(36f, -108f);
                rDiv.offsetMax = new Vector2(-36f, -106f);
                rDiv.gameObject.AddComponent<Image>().color = DividerCol;

                var rightBody = CreateRect("RightBodyArea", rightCol);
                rightBody.anchorMin = new Vector2(0f, 0f);
                rightBody.anchorMax = new Vector2(1f, 1f);
                rightBody.offsetMin = new Vector2(36f, 32f);
                rightBody.offsetMax = new Vector2(-36f, -128f);

                // ---- RIGHT VIEW 1: SETTINGS -> GRAPHICS ----
                var gfxPanel = CreateRect("SettingsGraphicsPanel", rightBody);
                Stretch(gfxPanel);
                var gfxRow = CreateOptionRowShell(gfxPanel, "PresetRow", 0f, 64f, out var gfxRowBg, out var gfxRowAcc);
                var gfxLbl = CreateText("Label", gfxRow, "Quality Preset", 18, TextAnchor.MiddleLeft, TextBright, FontStyle.Bold);
                gfxLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                gfxLbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
                gfxLbl.rectTransform.offsetMin = new Vector2(22f, 0f);
                gfxLbl.rectTransform.offsetMax = Vector2.zero;

                var gfxVal = CreateText("ValueText", gfxRow, "MEDIUM", 18, TextAnchor.MiddleCenter, TextBright, FontStyle.Bold);
                gfxVal.rectTransform.anchorMin = new Vector2(0.55f, 0f);
                gfxVal.rectTransform.anchorMax = new Vector2(0.90f, 1f);
                gfxVal.rectTransform.offsetMin = Vector2.zero;
                gfxVal.rectTransform.offsetMax = Vector2.zero;

                var gfxPrev = CreateMiniArrowBtn(gfxRow, "BtnPrev", "<", new Vector2(0.50f, 0.5f));
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(gfxPrev.onClick, menu.OnCycleGraphicsClicked, -1);
                var gfxNext = CreateMiniArrowBtn(gfxRow, "BtnNext", ">", new Vector2(0.94f, 0.5f));
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(gfxNext.onClick, menu.OnCycleGraphicsClicked, 1);

                // Direct quick-select preset buttons
                var pBar = CreateRect("QuickPresetButtons", gfxPanel);
                pBar.anchorMin = new Vector2(0f, 1f);
                pBar.anchorMax = new Vector2(1f, 1f);
                pBar.pivot = new Vector2(0.5f, 1f);
                pBar.anchoredPosition = new Vector2(0f, -86f);
                pBar.sizeDelta = new Vector2(0f, 48f);
                var pHlg = pBar.gameObject.AddComponent<HorizontalLayoutGroup>();
                pHlg.spacing = 12f;
                pHlg.childControlWidth = true;
                pHlg.childControlHeight = true;
                pHlg.childForceExpandWidth = true;
                pHlg.childForceExpandHeight = true;

                string[] pNames = { "LOW", "MEDIUM", "HIGH" };
                var pBtns = new Button[3];
                var pBgs = new Image[3];
                for (int i = 0; i < 3; i++)
                {
                    var brt = CreateRect($"PresetBtn_{pNames[i]}", pBar);
                    var bImg = brt.gameObject.AddComponent<Image>();
                    bImg.color = RowIdleBg;
                    var b = brt.gameObject.AddComponent<Button>();
                    b.targetGraphic = bImg;
                    var txt = CreateText("Label", brt, pNames[i], 15, TextAnchor.MiddleCenter, TextBright, FontStyle.Bold);
                    Stretch(txt.rectTransform);
                    pBtns[i] = b;
                    pBgs[i] = bImg;
                }

                var gfxDesc = CreateText("PresetDesc", gfxPanel, "Balanced quality & smoothness.", 15, TextAnchor.UpperLeft, TextMuted, FontStyle.Normal);
                gfxDesc.rectTransform.anchorMin = new Vector2(0f, 1f);
                gfxDesc.rectTransform.anchorMax = new Vector2(1f, 1f);
                gfxDesc.rectTransform.pivot = new Vector2(0.5f, 1f);
                gfxDesc.rectTransform.anchoredPosition = new Vector2(0f, -158f);
                gfxDesc.rectTransform.sizeDelta = new Vector2(0f, 64f);

                // ---- RIGHT VIEW 2: SETTINGS -> AUDIO ----
                var audPanel = CreateRect("SettingsAudioPanel", rightBody);
                Stretch(audPanel);
                string[] audNames = { "Master Volume", "Engine Volume", "Effects Volume", "Ambient Volume" };
                var audSliders = new Slider[4];
                var audVals = new Text[4];
                var audRowBgs = new Image[4];
                var audRowAccs = new Image[4];
                for (int i = 0; i < 4; i++)
                {
                    var row = CreateOptionRowShell(audPanel, $"AudioRow_{i}", -i * 76f, 62f, out audRowBgs[i], out audRowAccs[i]);
                    var lbl = CreateText("Label", row, audNames[i], 17, TextAnchor.MiddleLeft, TextBright, FontStyle.Bold);
                    lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                    lbl.rectTransform.anchorMax = new Vector2(0.36f, 1f);
                    lbl.rectTransform.offsetMin = new Vector2(22f, 0f);
                    lbl.rectTransform.offsetMax = Vector2.zero;

                    audSliders[i] = CreateFlatSlider(row, "Slider", 0.38f, 0.85f);
                    audVals[i] = CreateText("Pct", row, "85%", 16, TextAnchor.MiddleRight, TextBright, FontStyle.Bold);
                    audVals[i].rectTransform.anchorMin = new Vector2(0.86f, 0f);
                    audVals[i].rectTransform.anchorMax = new Vector2(1f, 1f);
                    audVals[i].rectTransform.offsetMin = Vector2.zero;
                    audVals[i].rectTransform.offsetMax = new Vector2(-20f, 0f);
                }

                // ---- RIGHT VIEW 3: SETTINGS -> GAMEPLAY ----
                var gpPanel = CreateRect("SettingsGameplayPanel", rightBody);
                Stretch(gpPanel);
                var gpRowBgs = new Image[2];
                var gpRowAccs = new Image[2];

                var todRow = CreateOptionRowShell(gpPanel, "TimeOfDayRow", 0f, 64f, out gpRowBgs[0], out gpRowAccs[0]);
                var todLbl = CreateText("Label", todRow, "Time of Day", 18, TextAnchor.MiddleLeft, TextBright, FontStyle.Bold);
                todLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                todLbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
                todLbl.rectTransform.offsetMin = new Vector2(22f, 0f);
                todLbl.rectTransform.offsetMax = Vector2.zero;
                var todBtn = CreateRowCycleButton(todRow, "CycleTodBtn", "AUTO CYCLE", out var todValTxt);
                UnityEditor.Events.UnityEventTools.AddPersistentListener(todBtn.onClick, menu.OnCycleTimeOfDayClicked);

                var roadRow = CreateOptionRowShell(gpPanel, "RoadSurfaceRow", -78f, 64f, out gpRowBgs[1], out gpRowAccs[1]);
                var roadLbl = CreateText("Label", roadRow, "Road Surface", 18, TextAnchor.MiddleLeft, TextBright, FontStyle.Bold);
                roadLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                roadLbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
                roadLbl.rectTransform.offsetMin = new Vector2(22f, 0f);
                roadLbl.rectTransform.offsetMax = Vector2.zero;
                var roadBtn = CreateRowCycleButton(roadRow, "ToggleRoadBtn", "DRY", out var roadValTxt);
                UnityEditor.Events.UnityEventTools.AddPersistentListener(roadBtn.onClick, menu.OnToggleRoadSurfaceClicked);

                // ---- RIGHT VIEW 4: CONTROLS (Read-only key binding table, up to 8 rows) ----
                var ctrlPanel = CreateRect("ControlsReadOnlyPanel", rightBody);
                Stretch(ctrlPanel);
                var ctrlVlg = ctrlPanel.gameObject.AddComponent<VerticalLayoutGroup>();
                ctrlVlg.spacing = 10f;
                ctrlVlg.childControlWidth = true;
                ctrlVlg.childControlHeight = false;
                ctrlVlg.childForceExpandWidth = true;

                const int maxCtrlRows = 8;
                var ctrlRowGos = new GameObject[maxCtrlRows];
                var ctrlKeys = new Text[maxCtrlRows];
                var ctrlActions = new Text[maxCtrlRows];
                for (int i = 0; i < maxCtrlRows; i++)
                {
                    var r = CreateRect($"CtrlRow_{i}", ctrlPanel);
                    r.sizeDelta = new Vector2(0f, 52f);
                    r.gameObject.AddComponent<Image>().color = RowIdleBg;

                    var kBox = CreateRect("KeyBox", r);
                    kBox.anchorMin = new Vector2(0f, 0f);
                    kBox.anchorMax = new Vector2(0.38f, 1f);
                    kBox.offsetMin = new Vector2(18f, 6f);
                    kBox.offsetMax = new Vector2(-8f, -6f);
                    var kTxt = CreateText("KeyText", kBox, "KEY", 15, TextAnchor.MiddleLeft, AccentRed, FontStyle.Bold);
                    Stretch(kTxt.rectTransform);

                    var aTxt = CreateText("ActionText", r, "Action", 16, TextAnchor.MiddleLeft, TextBright, FontStyle.Normal);
                    aTxt.rectTransform.anchorMin = new Vector2(0.40f, 0f);
                    aTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
                    aTxt.rectTransform.offsetMin = Vector2.zero;
                    aTxt.rectTransform.offsetMax = new Vector2(-18f, 0f);

                    ctrlRowGos[i] = r.gameObject;
                    ctrlKeys[i] = kTxt;
                    ctrlActions[i] = aTxt;
                }

                // ---- RIGHT VIEW 5: GAME INFO ----
                var gameInfoPanel = CreateRect("GameActionInfoPanel", rightBody);
                Stretch(gameInfoPanel);
                var infoBody = CreateText("InfoBody", gameInfoPanel, "Select an option.", 17, TextAnchor.UpperLeft, TextMuted, FontStyle.Normal);
                Stretch(infoBody.rectTransform);

                // ---- RIGHT VIEW 6: CONFIRMATION ("Are you sure?") ----
                var confirmPanel = CreateRect("ConfirmPanel", rightBody);
                Stretch(confirmPanel);
                var confirmPrompt = CreateText("PromptText", confirmPanel, "Are you sure?", 21, TextAnchor.UpperLeft, TextBright, FontStyle.Bold);
                confirmPrompt.rectTransform.anchorMin = new Vector2(0f, 1f);
                confirmPrompt.rectTransform.anchorMax = new Vector2(1f, 1f);
                confirmPrompt.rectTransform.pivot = new Vector2(0.5f, 1f);
                confirmPrompt.rectTransform.anchoredPosition = new Vector2(0f, -8f);
                confirmPrompt.rectTransform.sizeDelta = new Vector2(0f, 120f);

                var cBtnRow = CreateRect("ConfirmButtons", confirmPanel);
                cBtnRow.anchorMin = new Vector2(0f, 1f);
                cBtnRow.anchorMax = new Vector2(0f, 1f);
                cBtnRow.pivot = new Vector2(0f, 1f);
                cBtnRow.anchoredPosition = new Vector2(0f, -150f);
                cBtnRow.sizeDelta = new Vector2(440f, 54f);
                var cHlg = cBtnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
                cHlg.spacing = 16f;
                cHlg.childControlWidth = true;
                cHlg.childControlHeight = true;
                cHlg.childForceExpandWidth = true;

                var yesRt = CreateRect("Btn_Confirm", cBtnRow);
                var yesBg = yesRt.gameObject.AddComponent<Image>();
                yesBg.color = AccentRed;
                var yesBtn = yesRt.gameObject.AddComponent<Button>();
                yesBtn.targetGraphic = yesBg;
                var yesLbl = CreateText("Label", yesRt, "CONFIRM", 16, TextAnchor.MiddleCenter, TextBright, FontStyle.Bold);
                Stretch(yesLbl.rectTransform);

                var noRt = CreateRect("Btn_Cancel", cBtnRow);
                var noBg = noRt.gameObject.AddComponent<Image>();
                noBg.color = RowIdleBg;
                var noBtn = noRt.gameObject.AddComponent<Button>();
                noBtn.targetGraphic = noBg;
                var noLbl = CreateText("Label", noRt, "CANCEL", 16, TextAnchor.MiddleCenter, TextBright, FontStyle.Bold);
                Stretch(noLbl.rectTransform);

                // ---- WIRE ALL SERIALIZED FIELDS ----
                var so = new SerializedObject(menu);
                so.FindProperty("car").objectReferenceValue = car;
                so.FindProperty("inputReader").objectReferenceValue = input;
                so.FindProperty("settings").objectReferenceValue = settings;
                so.FindProperty("fullMap").objectReferenceValue = fullMap;
                so.FindProperty("uiSound").objectReferenceValue = uiSound;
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
                SetObjArray(so, "leftItemAccents", leftAccents);
                SetObjArray(so, "leftItemLabels", leftLbls);

                so.FindProperty("rightTitleText").objectReferenceValue = rightTitle;
                so.FindProperty("rightSubtitleText").objectReferenceValue = rightSub;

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
                so.FindProperty("controlsRowsContainer").objectReferenceValue = ctrlPanel;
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

                so.FindProperty("keyHintsText").objectReferenceValue = keyHintsTxt;
                so.ApplyModifiedPropertiesWithoutUndo();

                // Re-wire FullMapUI -> GtaPauseMenuUI (embeddedInPauseMenu = true)
                var fmSo = new SerializedObject(fullMap);
                fmSo.FindProperty("pauseMenu").objectReferenceValue = menu;
                fmSo.FindProperty("embeddedInPauseMenu").boolValue = true;
                fmSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fullMap);

                // Re-wire CursorLockController -> GtaPauseMenuUI
                var cursorCtrl = UnityEngine.Object.FindAnyObjectByType<CursorLockController>();
                if (cursorCtrl != null)
                {
                    cursorCtrl.BindReferences(menu, fullMap);
                    EditorUtility.SetDirty(cursorCtrl);
                }

                // Start hidden in scene
                rootRt.gameObject.SetActive(false);

                // Ensure FPS counter stays on top of everything? No — keep FpsCounterUI right above menu if user toggles F3!
                var fps = canvasGo.transform.Find("FpsCounter");
                if (fps != null) fps.SetAsLastSibling();

                EditorSceneManager.SaveScene(scene, OpenWorldScenePath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] GTA V-style Pause Menu built and wired cleanly in OpenWorld.unity!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] GTA Pause Menu build failed: " + ex);
                throw;
            }
        }

        // ======================== HELPERS ========================

        private static (Button, Image, Image, Text) CreateListRow(Transform parent, string name, string label)
        {
            var rt = CreateRect(name, parent);
            rt.sizeDelta = new Vector2(0f, 58f);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = RowIdleBg;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            var cb = btn.colors;
            cb.fadeDuration = 0.06f;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            btn.colors = cb;

            var accent = CreateRect("AccentBar", rt);
            accent.anchorMin = new Vector2(0f, 0f);
            accent.anchorMax = new Vector2(0f, 1f);
            accent.pivot = new Vector2(0f, 0.5f);
            accent.sizeDelta = new Vector2(5f, 0f);
            var accImg = accent.gameObject.AddComponent<Image>();
            accImg.color = new Color(1f, 1f, 1f, 0f);
            accImg.raycastTarget = false;

            var txt = CreateText("Label", rt, label, 17, TextAnchor.MiddleLeft, TextMuted, FontStyle.Bold);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(24f, 0f);
            txt.rectTransform.offsetMax = new Vector2(-14f, 0f);

            return (btn, bg, accImg, txt);
        }

        private static RectTransform CreateOptionRowShell(Transform parent, string name, float yTop, float height, out Image bg, out Image accent)
        {
            var row = CreateRect(name, parent);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, yTop);
            row.sizeDelta = new Vector2(0f, height);
            bg = row.gameObject.AddComponent<Image>();
            bg.color = RowIdleBg;

            var acc = CreateRect("AccentBar", row);
            acc.anchorMin = new Vector2(0f, 0f);
            acc.anchorMax = new Vector2(0f, 1f);
            acc.pivot = new Vector2(0f, 0.5f);
            acc.sizeDelta = new Vector2(5f, 0f);
            accent = acc.gameObject.AddComponent<Image>();
            accent.color = new Color(1f, 1f, 1f, 0f);
            accent.raycastTarget = false;
            return row;
        }

        private static Button CreateMiniArrowBtn(Transform parent, string name, string glyph, Vector2 anchorPos)
        {
            var rt = CreateRect(name, parent);
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(36f, 36f);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.18f, 0.20f, 0.24f, 1f);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var txt = CreateText("Text", rt, glyph, 18, TextAnchor.MiddleCenter, TextBright, FontStyle.Bold);
            Stretch(txt.rectTransform);
            return btn;
        }

        private static Button CreateRowCycleButton(Transform parent, string name, string initialText, out Text valTxt)
        {
            var rt = CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.52f, 0.16f);
            rt.anchorMax = new Vector2(0.97f, 0.84f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.18f, 0.20f, 0.24f, 1f);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            var l = CreateText("LeftGlyph", rt, "<", 16, TextAnchor.MiddleLeft, TextMuted, FontStyle.Bold);
            l.rectTransform.anchorMin = Vector2.zero; l.rectTransform.anchorMax = new Vector2(0.15f, 1f);
            l.rectTransform.offsetMin = new Vector2(12f, 0f); l.rectTransform.offsetMax = Vector2.zero;

            var r = CreateText("RightGlyph", rt, ">", 16, TextAnchor.MiddleRight, TextMuted, FontStyle.Bold);
            r.rectTransform.anchorMin = new Vector2(0.85f, 0f); r.rectTransform.anchorMax = Vector2.one;
            r.rectTransform.offsetMin = Vector2.zero; r.rectTransform.offsetMax = new Vector2(-12f, 0f);

            valTxt = CreateText("ValueText", rt, initialText, 16, TextAnchor.MiddleCenter, TextBright, FontStyle.Bold);
            Stretch(valTxt.rectTransform);
            return btn;
        }

        private static Slider CreateFlatSlider(Transform parent, string name, float xMin, float xMax)
        {
            var sRt = CreateRect(name, parent);
            sRt.anchorMin = new Vector2(xMin, 0.22f);
            sRt.anchorMax = new Vector2(xMax, 0.78f);
            sRt.offsetMin = Vector2.zero;
            sRt.offsetMax = Vector2.zero;

            var bg = CreateRect("Background", sRt);
            bg.anchorMin = new Vector2(0f, 0.36f);
            bg.anchorMax = new Vector2(1f, 0.64f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;
            bg.gameObject.AddComponent<Image>().color = new Color(0.24f, 0.27f, 0.32f, 1f);

            var fillArea = CreateRect("Fill Area", sRt);
            fillArea.anchorMin = new Vector2(0f, 0.36f);
            fillArea.anchorMax = new Vector2(1f, 0.64f);
            fillArea.offsetMin = Vector2.zero;
            fillArea.offsetMax = Vector2.zero;

            var fill = CreateRect("Fill", fillArea);
            Stretch(fill);
            fill.gameObject.AddComponent<Image>().color = AccentRed;

            var handleArea = CreateRect("Handle Slide Area", sRt);
            Stretch(handleArea);
            var handle = CreateRect("Handle", handleArea);
            handle.sizeDelta = new Vector2(16f, 0f);
            var handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.color = TextBright;

            var slider = sRt.gameObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.85f;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImg;
            return slider;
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
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Text CreateText(string name, Transform parent, string text, int size, TextAnchor align, Color color, FontStyle style)
        {
            var rt = CreateRect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.raycastTarget = false;
            return t;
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
