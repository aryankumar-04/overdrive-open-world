using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Map;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Wires the GTA V-inspired map, tiled 8K texture, connected road graph, A* waypoints,
    /// landmark icons, legend, controls bar, minimap route/edge-clamp, and 3D purple beacon into OpenWorld.unity.
    /// Does NOT touch TestTrack.unity, car physics, audio, lights, camera, graphics, or original GLB models.
    /// </summary>
    public static class OverdriveGtaMapBuilder
    {
        private const string OpenWorldScenePath = "Assets/Scenes/OpenWorld.unity";
        private const string TilesDir = "Assets/Textures/Minimap/OpenWorldTiles";
        private const string MinimapTexPath = "Assets/Textures/Minimap/OpenWorld_Map_HD.png";
        private const string IconsDir = "Assets/Textures/UI/MapIcons";
        private const string GraphJsonPath = "Assets/Models/WorkingCopies/MapSplit/roads_graph.json";
        private const string GraphSoPath = "Assets/ScriptableObjects/Map/OpenWorld_RoadGraph.asset";

        private static readonly Color PanelDark = new Color(0.05f, 0.06f, 0.09f, 0.88f);
        private static readonly Color BorderAccent = new Color(0.68f, 0.28f, 1.0f, 0.65f);
        private static readonly Color TextLight = new Color(0.95f, 0.97f, 1.0f, 1f);
        private static readonly Color TextMuted = new Color(0.72f, 0.77f, 0.85f, 1f);
        private static readonly Color PurpleRoute = new Color(0.72f, 0.28f, 1.0f, 1f);
        private static readonly Color PurpleOutline = new Color(0.10f, 0.03f, 0.18f, 0.92f);

        private static Font _uiFont;

        [Serializable]
        private class RawNode
        {
            public float x;
            public float z;
            public float w;
            public int firstEdge;
            public int edgeCount;
        }

        [Serializable]
        private class RawEdge
        {
            public int to;
            public float len;
            public float cost;
        }

        [Serializable]
        private class RawGraph
        {
            public float worldMinX;
            public float worldMinZ;
            public float worldMaxX;
            public float worldMaxZ;
            public int tileGridSize;
            public RawNode[] nodes;
            public RawEdge[] edges;
        }

        [MenuItem("Overdrive/Build GTA Map & Waypoint System (OpenWorld)")]
        public static void BuildGtaMap()
        {
            try
            {
                AssetDatabase.Refresh();
                _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_uiFont == null) _uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

                // 1. Import/update RoadGraph ScriptableObject (gitignored)
                var graphSo = BuildRoadGraphAsset();

                // 2. Configure high-res tiled map sprites (mipmap ON, trilinear, clamp)
                var minimapSpr = ConfigureMapSprite(MinimapTexPath, maxSize: 2048, mipmaps: true);
                int grid = Mathf.Max(1, graphSo.TileGridSize);
                var tileSprites = new Sprite[grid, grid];
                for (int r = 0; r < grid; r++)
                {
                    for (int c = 0; c < grid; c++)
                    {
                        string tp = $"{TilesDir}/tile_{r}_{c}.png";
                        tileSprites[r, c] = ConfigureMapSprite(tp, maxSize: 2048, mipmaps: true);
                    }
                }

                // 3. Configure original procedural map icons
                var iconSprites = new Dictionary<MapLandmarkType, Sprite>
                {
                    [MapLandmarkType.Stadium] = ConfigureUiIcon($"{IconsDir}/Icon_Stadium.png"),
                    [MapLandmarkType.Park]    = ConfigureUiIcon($"{IconsDir}/Icon_Park.png"),
                    [MapLandmarkType.Port]    = ConfigureUiIcon($"{IconsDir}/Icon_Port.png"),
                    [MapLandmarkType.Lake]    = ConfigureUiIcon($"{IconsDir}/Icon_Lake.png"),
                    [MapLandmarkType.Plaza]   = ConfigureUiIcon($"{IconsDir}/Icon_Plaza.png"),
                    [MapLandmarkType.Hills]   = ConfigureUiIcon($"{IconsDir}/Icon_Hills.png"),
                    [MapLandmarkType.Sports]  = ConfigureUiIcon($"{IconsDir}/Icon_Sports.png"),
                    [MapLandmarkType.Island]  = ConfigureUiIcon($"{IconsDir}/Icon_Island.png"),
                };
                var sprWaypointPin = ConfigureUiIcon($"{IconsDir}/Icon_Waypoint.png");
                var sprWaypointMini = ConfigureUiIcon($"{IconsDir}/Icon_WaypointMini.png");
                var sprCrosshair = ConfigureUiIcon($"{IconsDir}/Icon_Crosshair.png");
                var sprPlayerArrow = ConfigureUiIcon($"{IconsDir}/Icon_PlayerArrow.png");

                // 4. Open OpenWorld.unity & wire components cleanly
                var scene = EditorSceneManager.OpenScene(OpenWorldScenePath, OpenSceneMode.Single);

                var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
                var input = car != null ? car.GetComponent<CarInputReader>() : null;
                var pauseMenu = UnityEngine.Object.FindAnyObjectByType<GtaPauseMenuUI>();
                var mainCam = Camera.main;
                var canvasGo = GameObject.Find("OverdriveUI");
                if (canvasGo == null)
                    throw new InvalidOperationException("OverdriveUI canvas not found in OpenWorld.unity!");

                // Clean up previous GTA map objects if re-running builder
                DestroyIfExists("WaypointSystem");
                DestroyChildIfExists(canvasGo.transform, "BeaconHudBadge");

                // WaypointManager + WaypointBeacon3D
                var wpSysGo = new GameObject("WaypointSystem");
                var wm = wpSysGo.AddComponent<WaypointManager>();
                wm.Bind(car, graphSo);
                var beacon = wpSysGo.AddComponent<WaypointBeacon3D>();

                // Floating screen-space badge for the 3D beacon (hidden when paused/map open)
                var (badgeRoot, badgeText, badgeGroup) = BuildBeaconHudBadge(canvasGo.transform, sprWaypointMini);
                beacon.Bind(wm, car, mainCam, badgeRoot, badgeText, badgeGroup);

                // Upgrade Minimap
                UpgradeMinimap(canvasGo.transform, car, wm, graphSo, minimapSpr, sprWaypointMini, sprPlayerArrow);

                // Upgrade Full Map
                var fullMap = UpgradeFullMap(
                    canvasGo.transform, car, input, pauseMenu, wm, graphSo,
                    tileSprites, iconSprites, sprWaypointPin, sprCrosshair, sprPlayerArrow);

                // Keep CursorLockController synced with FullMapUI & PauseMenuUI
                var cursorCtrl = UnityEngine.Object.FindAnyObjectByType<CursorLockController>();
                if (cursorCtrl != null)
                {
                    cursorCtrl.BindReferences(pauseMenu, fullMap);
                    EditorUtility.SetDirty(cursorCtrl);
                }

                EditorSceneManager.SaveScene(scene, OpenWorldScenePath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"[Overdrive] GTA Map system built cleanly in OpenWorld.unity! Graph: {graphSo.Nodes.Length} nodes, {graphSo.Edges.Length / 2} edges, {graphSo.Landmarks.Length} landmarks.");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] GTA Map build failed: " + ex);
                throw;
            }
        }

        private static MapRoadGraphSO BuildRoadGraphAsset()
        {
            if (!File.Exists(GraphJsonPath))
                throw new FileNotFoundException($"Missing {GraphJsonPath}. Run generate_gta_map.py first.");

            var raw = JsonUtility.FromJson<RawGraph>(File.ReadAllText(GraphJsonPath));
            var so = AssetDatabase.LoadAssetAtPath<MapRoadGraphSO>(GraphSoPath);
            if (so == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(GraphSoPath));
                so = ScriptableObject.CreateInstance<MapRoadGraphSO>();
                AssetDatabase.CreateAsset(so, GraphSoPath);
            }

            so.WorldMinXZ = new Vector2(raw.worldMinX, raw.worldMinZ);
            so.WorldMaxXZ = new Vector2(raw.worldMaxX, raw.worldMaxZ);
            so.TileGridSize = raw.tileGridSize > 0 ? raw.tileGridSize : 4;

            so.Nodes = new MapRoadNode[raw.nodes.Length];
            for (int i = 0; i < raw.nodes.Length; i++)
            {
                so.Nodes[i] = new MapRoadNode
                {
                    x = raw.nodes[i].x,
                    z = raw.nodes[i].z,
                    width = raw.nodes[i].w,
                    firstEdge = raw.nodes[i].firstEdge,
                    edgeCount = raw.nodes[i].edgeCount
                };
            }

            so.Edges = new MapRoadEdge[raw.edges.Length];
            for (int i = 0; i < raw.edges.Length; i++)
            {
                so.Edges[i] = new MapRoadEdge
                {
                    to = raw.edges[i].to,
                    length = raw.edges[i].len,
                    cost = raw.edges[i].cost
                };
            }

            // Real landmarks verified against verify_map_grid.png (Unity XZ meters)
            so.Landmarks = new[]
            {
                new MapLandmark { name = "Westside Stadium",  type = MapLandmarkType.Stadium, worldXZ = new Vector2(-510f,    15f) },
                new MapLandmark { name = "Central Lake",      type = MapLandmarkType.Lake,    worldXZ = new Vector2( 290f,   112f) },
                new MapLandmark { name = "Harbor Port",       type = MapLandmarkType.Port,    worldXZ = new Vector2(-365f,  -625f) },
                new MapLandmark { name = "Downtown Plaza",    type = MapLandmarkType.Plaza,   worldXZ = new Vector2( -30f,    48f) },
                new MapLandmark { name = "Botanic Park",      type = MapLandmarkType.Park,    worldXZ = new Vector2(-175f,    48f) },
                new MapLandmark { name = "North Fountain",    type = MapLandmarkType.Park,    worldXZ = new Vector2( -55f,   385f) },
                new MapLandmark { name = "North Marina",      type = MapLandmarkType.Port,    worldXZ = new Vector2( 620f,   690f) },
                new MapLandmark { name = "West Hills",        type = MapLandmarkType.Hills,   worldXZ = new Vector2(-760f,   320f) },
                new MapLandmark { name = "North Cape",        type = MapLandmarkType.Hills,   worldXZ = new Vector2( 360f,  1080f) },
                new MapLandmark { name = "Emerald Island",    type = MapLandmarkType.Island,  worldXZ = new Vector2(1070f,   480f) },
                new MapLandmark { name = "Eastbay Isle",      type = MapLandmarkType.Island,  worldXZ = new Vector2(1230f,  -560f) },
            };

            EditorUtility.SetDirty(so);
            return so;
        }

        private static (RectTransform, TMP_Text, CanvasGroup) BuildBeaconHudBadge(Transform canvasRoot, Sprite wpMiniSpr)
        {
            var root = CreateRect("BeaconHudBadge", canvasRoot);
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(90f, 54f);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            var icon = CreateRect("Diamond", root);
            icon.anchorMin = new Vector2(0.5f, 1f);
            icon.anchorMax = new Vector2(0.5f, 1f);
            icon.pivot = new Vector2(0.5f, 1f);
            icon.anchoredPosition = Vector2.zero;
            icon.sizeDelta = new Vector2(26f, 26f);
            var iconImg = icon.gameObject.AddComponent<Image>();
            iconImg.sprite = wpMiniSpr;
            iconImg.raycastTarget = false;

            var pill = CreateRect("DistPill", root);
            pill.anchorMin = new Vector2(0.5f, 0f);
            pill.anchorMax = new Vector2(0.5f, 0f);
            pill.pivot = new Vector2(0.5f, 0f);
            pill.anchoredPosition = Vector2.zero;
            pill.sizeDelta = new Vector2(82f, 22f);
            var pillImg = pill.gameObject.AddComponent<Image>();
            pillImg.color = new Color(0.06f, 0.04f, 0.12f, 0.85f);
            pillImg.raycastTarget = false;

            var txt = CreateText("Text", pill, "0 m", 13, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            Stretch(txt.rectTransform);

            root.gameObject.SetActive(false);
            return (root, txt, group);
        }

        private static void UpgradeMinimap(
            Transform canvasRoot,
            CarController car,
            WaypointManager wm,
            MapRoadGraphSO graphSo,
            Sprite minimapSpr,
            Sprite wpMiniSpr,
            Sprite playerArrowSpr)
        {
            var mm = canvasRoot.GetComponentInChildren<MinimapUI>(true);
            if (mm == null) return;

            var mmRoot = mm.transform as RectTransform;
            var mapImgT = FindChild(mmRoot, "MapImage") as RectTransform;
            var pivotT = FindChild(mmRoot, "RotatePivot") as RectTransform;
            var arrowT = FindChild(mmRoot, "PlayerArrow");

            if (mapImgT != null)
            {
                mapImgT.sizeDelta = new Vector2(2400f, 2400f);
                var img = mapImgT.GetComponent<Image>();
                if (img != null && minimapSpr != null)
                {
                    img.sprite = minimapSpr;
                    img.color = Color.white;
                }

                // Clean old route graphic if re-running
                DestroyChildIfExists(mapImgT, "MinimapRoute");

                var routeRt = CreateRect("MinimapRoute", mapImgT);
                routeRt.anchorMin = new Vector2(0.5f, 0.5f);
                routeRt.anchorMax = new Vector2(0.5f, 0.5f);
                routeRt.pivot = new Vector2(0.5f, 0.5f);
                routeRt.anchoredPosition = Vector2.zero;
                routeRt.sizeDelta = Vector2.zero;
                var rg = routeRt.gameObject.AddComponent<RouteGraphic>();
                rg.raycastTarget = false;
                rg.SetStyle(6.5f, 2.2f, PurpleRoute, PurpleOutline);

                // Ensure player arrow uses our crisp high-contrast arrow
                if (arrowT != null && playerArrowSpr != null)
                {
                    var aImg = arrowT.GetComponent<Image>();
                    if (aImg != null) aImg.sprite = playerArrowSpr;
                }

                // Clean old minimap waypoint overlays if re-running
                DestroyChildIfExists(mmRoot, "MinimapWaypointIcon");
                DestroyChildIfExists(mmRoot, "MinimapDistPill");

                // Waypoint icon OUTSIDE CircleMask so edge-clamped icon is never clipped off!
                var wpRt = CreateRect("MinimapWaypointIcon", mmRoot);
                wpRt.anchorMin = new Vector2(0.5f, 0.5f);
                wpRt.anchorMax = new Vector2(0.5f, 0.5f);
                wpRt.pivot = new Vector2(0.5f, 0.5f);
                wpRt.sizeDelta = new Vector2(22f, 22f);
                var wpImg = wpRt.gameObject.AddComponent<Image>();
                wpImg.sprite = wpMiniSpr;
                wpImg.raycastTarget = false;
                wpRt.gameObject.SetActive(false);

                // Compact purple distance pill right above top edge of minimap
                var distRoot = CreateRect("MinimapDistPill", mmRoot);
                distRoot.anchorMin = new Vector2(0.5f, 1f);
                distRoot.anchorMax = new Vector2(0.5f, 1f);
                distRoot.pivot = new Vector2(0.5f, 0f);
                distRoot.anchoredPosition = new Vector2(0f, 8f);
                distRoot.sizeDelta = new Vector2(104f, 24f);
                var distBg = distRoot.gameObject.AddComponent<Image>();
                distBg.color = new Color(0.08f, 0.04f, 0.14f, 0.90f);
                distBg.raycastTarget = false;
                var outline = distRoot.gameObject.AddComponent<Outline>();
                outline.effectColor = BorderAccent;
                outline.effectDistance = new Vector2(1f, -1f);
                var distTxt = CreateText("Text", distRoot, "0 m", 14, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
                Stretch(distTxt.rectTransform);
                distRoot.gameObject.SetActive(false);

                // Position minimap waypoint icon cleanly right under border ring? No, above ring so crisp!
                var ring = FindChild(mmRoot, "BorderRing");
                if (ring != null) wpRt.SetSiblingIndex(ring.GetSiblingIndex() + 1);

                mm.Bind(car, pivotT, mapImgT);
                mm.SetWorldBounds(graphSo.WorldMinXZ, graphSo.WorldMaxXZ);
                mm.BindWaypointOverlays(wm, rg, wpRt, distRoot.gameObject, distTxt, 112f);
                EditorUtility.SetDirty(mm);
            }
        }

        private static FullMapUI UpgradeFullMap(
            Transform canvasRoot,
            CarController car,
            CarInputReader input,
            GtaPauseMenuUI pauseMenu,
            WaypointManager wm,
            MapRoadGraphSO graphSo,
            Sprite[,] tileSprites,
            Dictionary<MapLandmarkType, Sprite> iconSprites,
            Sprite wpPinSpr,
            Sprite crosshairSpr,
            Sprite playerArrowSpr)
        {
            var oldCtrl = canvasRoot.GetComponentInChildren<FullMapUI>(true);
            int siblingIdx = oldCtrl != null ? oldCtrl.transform.GetSiblingIndex() : canvasRoot.childCount;
            if (oldCtrl != null) UnityEngine.Object.DestroyImmediate(oldCtrl.gameObject);

            var holder = CreateRect("FullMapController", canvasRoot);
            Stretch(holder);
            holder.SetSiblingIndex(siblingIdx);
            var fullMap = holder.gameObject.AddComponent<FullMapUI>();

            var overlay = CreateRect("FullMapOverlay", holder);
            Stretch(overlay);
            var bg = overlay.gameObject.AddComponent<Image>();
            bg.color = new Color(0.03f, 0.05f, 0.08f, 1f);

            // Clipped full-screen map viewport (leaves slim header & bottom controls bar clear)
            var viewport = CreateRect("MapViewport", overlay);
            viewport.anchorMin = new Vector2(0f, 0f);
            viewport.anchorMax = new Vector2(1f, 1f);
            viewport.offsetMin = new Vector2(0f, 48f);   // bottom controls bar
            viewport.offsetMax = new Vector2(0f, -54f);  // top header strip
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0.09f, 0.16f, 0.24f, 1f); // deep ocean fallback
            vpImg.raycastTarget = true;

            // Zoomable/pannable square map container
            var mapArea = CreateRect("MapArea", viewport);
            mapArea.anchorMin = new Vector2(0.5f, 0.5f);
            mapArea.anchorMax = new Vector2(0.5f, 0.5f);
            mapArea.pivot = new Vector2(0.5f, 0.5f);
            mapArea.sizeDelta = new Vector2(1920f, 1920f);

            // 4x4 high-res tile grid (tile_0_0 = NW top-left)
            int grid = tileSprites.GetLength(0);
            float cell = 1f / grid;
            var tilesHolder = CreateRect("Tiles", mapArea);
            Stretch(tilesHolder);
            for (int r = 0; r < grid; r++)
            {
                for (int c = 0; c < grid; c++)
                {
                    var tr = CreateRect($"Tile_{r}_{c}", tilesHolder);
                    tr.anchorMin = new Vector2(c * cell, 1f - (r + 1) * cell);
                    tr.anchorMax = new Vector2((c + 1) * cell, 1f - r * cell);
                    tr.offsetMin = Vector2.zero;
                    tr.offsetMax = Vector2.zero;
                    var ti = tr.gameObject.AddComponent<Image>();
                    ti.sprite = tileSprites[r, c];
                    ti.raycastTarget = false;
                }
            }

            // Purple route polyline layer (batched single mesh)
            var routeRt = CreateRect("RouteLayer", mapArea);
            routeRt.anchorMin = new Vector2(0.5f, 0.5f);
            routeRt.anchorMax = new Vector2(0.5f, 0.5f);
            routeRt.pivot = new Vector2(0.5f, 0.5f);
            routeRt.anchoredPosition = Vector2.zero;
            routeRt.sizeDelta = Vector2.zero;
            var routeGraphic = routeRt.gameObject.AddComponent<RouteGraphic>();
            routeGraphic.raycastTarget = false;
            routeGraphic.SetStyle(5.5f, 2.2f, PurpleRoute, PurpleOutline);

            // Landmark icons & labels (scaled inversely by zoom inside FullMapUI!)
            var landmarksRt = CreateRect("LandmarksLayer", mapArea);
            Stretch(landmarksRt);
            for (int i = 0; i < graphSo.Landmarks.Length; i++)
            {
                var lm = graphSo.Landmarks[i];
                var item = CreateRect($"LM_{lm.name.Replace(" ", "_")}", landmarksRt);
                item.anchorMin = new Vector2(0.5f, 0.5f);
                item.anchorMax = new Vector2(0.5f, 0.5f);
                item.pivot = new Vector2(0.5f, 0.5f);
                item.sizeDelta = new Vector2(28f, 28f);

                var ico = CreateRect("Icon", item);
                Stretch(ico);
                var icoImg = ico.gameObject.AddComponent<Image>();
                if (iconSprites.TryGetValue(lm.type, out var spr)) icoImg.sprite = spr;
                icoImg.raycastTarget = false;

                var lblBg = CreateRect("Label", item);
                lblBg.anchorMin = new Vector2(0.5f, 0f);
                lblBg.anchorMax = new Vector2(0.5f, 0f);
                lblBg.pivot = new Vector2(0.5f, 1f);
                lblBg.anchoredPosition = new Vector2(0f, -3f);
                lblBg.sizeDelta = new Vector2(148f, 20f);
                var lBgImg = lblBg.gameObject.AddComponent<Image>();
                lBgImg.color = new Color(0.03f, 0.04f, 0.07f, 0.80f);
                lBgImg.raycastTarget = false;
                var lTxt = CreateText("Text", lblBg, lm.name, 12, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
                Stretch(lTxt.rectTransform);
            }

            // Waypoint Pin (pivot at bottom tip so point sits directly on destination!)
            var wpPin = CreateRect("WaypointPin", mapArea);
            wpPin.anchorMin = new Vector2(0.5f, 0.5f);
            wpPin.anchorMax = new Vector2(0.5f, 0.5f);
            wpPin.pivot = new Vector2(0.5f, 0.0f);
            wpPin.sizeDelta = new Vector2(36f, 36f);
            var wpPinImg = wpPin.gameObject.AddComponent<Image>();
            wpPinImg.sprite = wpPinSpr;
            wpPinImg.raycastTarget = false;
            wpPin.gameObject.SetActive(false);

            // Player Car Arrow (constant screen size, rotates with car heading)
            var arrow = CreateRect("PlayerArrow", mapArea);
            arrow.anchorMin = new Vector2(0.5f, 0.5f);
            arrow.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.sizeDelta = new Vector2(30f, 30f);
            var arrowImg = arrow.gameObject.AddComponent<Image>();
            arrowImg.sprite = playerArrowSpr;
            arrowImg.raycastTarget = false;

            // Subtle Center Crosshair (for Enter waypoint placement)
            var crosshair = CreateRect("CenterCrosshair", viewport);
            crosshair.anchorMin = new Vector2(0.5f, 0.5f);
            crosshair.anchorMax = new Vector2(0.5f, 0.5f);
            crosshair.pivot = new Vector2(0.5f, 0.5f);
            crosshair.sizeDelta = new Vector2(28f, 28f);
            var chImg = crosshair.gameObject.AddComponent<Image>();
            chImg.sprite = crosshairSpr;
            chImg.color = new Color(1f, 1f, 1f, 0.65f);
            chImg.raycastTarget = false;

            // Compass North Badge (top-left of viewport)
            var north = CreateRect("NorthBadge", viewport);
            north.anchorMin = new Vector2(0f, 1f);
            north.anchorMax = new Vector2(0f, 1f);
            north.pivot = new Vector2(0f, 1f);
            north.anchoredPosition = new Vector2(20f, -18f);
            north.sizeDelta = new Vector2(44f, 44f);
            var nBg = north.gameObject.AddComponent<Image>();
            nBg.color = PanelDark;
            nBg.raycastTarget = false;
            var nTxt = CreateText("Text", north, "N", 20, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            Stretch(nTxt.rectTransform);

            // Top Header Strip
            var header = CreateRect("HeaderBar", overlay);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(0f, 54f);
            header.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.05f, 0.08f, 0.96f);

            var title = CreateText("Title", header, "OVERDRIVE  —  CITY MAP", 21, TextAnchor.MiddleLeft, TextLight, FontStyle.Bold);
            title.rectTransform.anchorMin = new Vector2(0f, 0f);
            title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            title.rectTransform.offsetMin = new Vector2(24f, 0f);
            title.rectTransform.offsetMax = Vector2.zero;

            // Active Waypoint Route Distance Badge (top-right inside header)
            var distRoot = CreateRect("RouteDistanceBadge", header);
            distRoot.anchorMin = new Vector2(1f, 0.5f);
            distRoot.anchorMax = new Vector2(1f, 0.5f);
            distRoot.pivot = new Vector2(1f, 0.5f);
            distRoot.anchoredPosition = new Vector2(-24f, 0f);
            distRoot.sizeDelta = new Vector2(310f, 34f);
            var dBg = distRoot.gameObject.AddComponent<Image>();
            dBg.color = new Color(0.16f, 0.07f, 0.28f, 0.95f);
            var dOutline = distRoot.gameObject.AddComponent<Outline>();
            dOutline.effectColor = BorderAccent;
            dOutline.effectDistance = new Vector2(1f, -1f);
            var distTxt = CreateText("Text", distRoot, "WAYPOINT  •  0 m", 15, TextAnchor.MiddleCenter, TextLight, FontStyle.Bold);
            Stretch(distTxt.rectTransform);
            distRoot.gameObject.SetActive(false);

            // Compact Legend Card (bottom-right of viewport)
            BuildLegend(viewport, iconSprites, sprPlayerArrow: playerArrowSpr, sprWaypoint: wpPinSpr);

            // Bottom Controls Strip
            var controlsBar = CreateRect("ControlsBar", overlay);
            controlsBar.anchorMin = new Vector2(0f, 0f);
            controlsBar.anchorMax = new Vector2(1f, 0f);
            controlsBar.pivot = new Vector2(0.5f, 0f);
            controlsBar.sizeDelta = new Vector2(0f, 48f);
            controlsBar.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.05f, 0.08f, 0.96f);

            var ctrlTxt = CreateText(
                "ControlsText",
                controlsBar,
                "Drag / WASD / Arrows: Pan    •    Scroll: Zoom    •    Right-Click / Enter: Set or Remove Waypoint    •    C: Center on Car    •    M / Esc: Close",
                15,
                TextAnchor.MiddleCenter,
                TextMuted,
                FontStyle.Bold);
            Stretch(ctrlTxt.rectTransform);

            // Bind everything into FullMapUI
            fullMap.BindGtaMap(
                car, input, pauseMenu, wm, graphSo,
                overlay.gameObject, viewport, mapArea, arrow,
                routeGraphic, wpPin, landmarksRt, crosshair,
                distRoot.gameObject, distTxt);

            // Cross-wire FullMapUI into PauseMenuUI
            if (pauseMenu != null)
            {
                var pmso = new SerializedObject(pauseMenu);
                pmso.FindProperty("fullMap").objectReferenceValue = fullMap;
                pmso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pauseMenu);
            }

            overlay.gameObject.SetActive(false);
            EditorUtility.SetDirty(fullMap);
            return fullMap;
        }

        private static void BuildLegend(
            Transform parent,
            Dictionary<MapLandmarkType, Sprite> icons,
            Sprite sprPlayerArrow,
            Sprite sprWaypoint)
        {
            var box = CreateRect("MapLegend", parent);
            box.anchorMin = new Vector2(1f, 0f);
            box.anchorMax = new Vector2(1f, 0f);
            box.pivot = new Vector2(1f, 0f);
            box.anchoredPosition = new Vector2(-18f, 18f);
            box.sizeDelta = new Vector2(196f, 290f);
            var bg = box.gameObject.AddComponent<Image>();
            bg.color = PanelDark;
            var ol = box.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(1f, 1f, 1f, 0.14f);
            ol.effectDistance = new Vector2(1f, -1f);

            var vlg = box.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 10, 10);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var hdr = CreateText("LegendTitle", box, "LEGEND", 13, TextAnchor.MiddleLeft, TextMuted, FontStyle.Bold);
            hdr.rectTransform.sizeDelta = new Vector2(0f, 20f);

            AddLegendRow(box, sprPlayerArrow, "Your Car");
            AddLegendRow(box, sprWaypoint, "Waypoint");
            AddLegendSwatchRow(box, PurpleRoute, "GPS Route");
            AddLegendRow(box, icons[MapLandmarkType.Stadium], "Stadium");
            AddLegendRow(box, icons[MapLandmarkType.Park], "Park / Fountain");
            AddLegendRow(box, icons[MapLandmarkType.Port], "Port / Marina");
            AddLegendRow(box, icons[MapLandmarkType.Lake], "Lake");
            AddLegendRow(box, icons[MapLandmarkType.Plaza], "Plaza");
            AddLegendRow(box, icons[MapLandmarkType.Hills], "Hills / Overlook");
            AddLegendRow(box, icons[MapLandmarkType.Island], "Island District");
        }

        private static void AddLegendRow(Transform parent, Sprite icon, string label)
        {
            var row = CreateRect("Row_" + label, parent);
            row.sizeDelta = new Vector2(0f, 18f);

            var ico = CreateRect("Icon", row);
            ico.anchorMin = new Vector2(0f, 0.5f);
            ico.anchorMax = new Vector2(0f, 0.5f);
            ico.pivot = new Vector2(0f, 0.5f);
            ico.anchoredPosition = Vector2.zero;
            ico.sizeDelta = new Vector2(16f, 16f);
            var iImg = ico.gameObject.AddComponent<Image>();
            iImg.sprite = icon;
            iImg.raycastTarget = false;

            var txt = CreateText("Text", row, label, 13, TextAnchor.MiddleLeft, TextLight, FontStyle.Normal);
            txt.rectTransform.anchorMin = new Vector2(0f, 0f);
            txt.rectTransform.anchorMax = new Vector2(1f, 1f);
            txt.rectTransform.offsetMin = new Vector2(24f, 0f);
            txt.rectTransform.offsetMax = Vector2.zero;
        }

        private static void AddLegendSwatchRow(Transform parent, Color color, string label)
        {
            var row = CreateRect("Row_" + label, parent);
            row.sizeDelta = new Vector2(0f, 18f);

            var swatch = CreateRect("Swatch", row);
            swatch.anchorMin = new Vector2(0f, 0.5f);
            swatch.anchorMax = new Vector2(0f, 0.5f);
            swatch.pivot = new Vector2(0f, 0.5f);
            swatch.anchoredPosition = new Vector2(0f, 0f);
            swatch.sizeDelta = new Vector2(16f, 5f);
            var sImg = swatch.gameObject.AddComponent<Image>();
            sImg.color = color;
            sImg.raycastTarget = false;

            var txt = CreateText("Text", row, label, 13, TextAnchor.MiddleLeft, TextLight, FontStyle.Normal);
            txt.rectTransform.anchorMin = new Vector2(0f, 0f);
            txt.rectTransform.anchorMax = new Vector2(1f, 1f);
            txt.rectTransform.offsetMin = new Vector2(24f, 0f);
            txt.rectTransform.offsetMax = Vector2.zero;
        }

        // ======================== HELPERS ========================

        private static Sprite ConfigureMapSprite(string path, int maxSize, bool mipmaps)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.maxTextureSize = maxSize;
                ti.mipmapEnabled = mipmaps;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 4;
                ti.alphaIsTransparency = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static Sprite ConfigureUiIcon(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.maxTextureSize = 128;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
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

        private static TMP_Text CreateText(string name, Transform parent, string text, int size, TextAnchor align, Color color, FontStyle style)
        {
            var rt = CreateRect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var tmpFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (tmpFont != null) t.font = tmpFont;
            t.text = text;
            t.fontSize = size;
            t.alignment = align switch
            {
                TextAnchor.MiddleLeft => TextAlignmentOptions.MidlineLeft,
                TextAnchor.MiddleRight => TextAlignmentOptions.MidlineRight,
                TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
                _ => TextAlignmentOptions.Center
            };
            t.color = color;
            t.fontStyle = style == FontStyle.Bold ? FontStyles.Bold : (style == FontStyle.Italic ? FontStyles.Italic : FontStyles.Normal);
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

        private static void DestroyIfExists(string name)
        {
            var go = GameObject.Find(name);
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }

        private static void DestroyChildIfExists(Transform parent, string name)
        {
            var child = parent.Find(name);
            if (child != null) UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
    }
}
