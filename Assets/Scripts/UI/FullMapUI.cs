using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Map;

namespace Overdrive.UI
{
    /// <summary>
    /// Full-screen north-up interactive map (M / Esc to close, pauses game & unlocks cursor).
    /// Supports:
    /// - High-res tiled map (4x4 2048px tiles = 8192x8192) with crisp trilinear zoom at every level
    /// - Smooth zoom toward mouse pointer (mouse wheel) with min/max limits
    /// - Left-mouse drag pan + WASD/Arrow pan + C recenter on car (without switching car camera)
    /// - Strict clamping so the viewport never leaves the map area
    /// - Right-click / Enter single waypoint placement & removal, with A* road-following purple route
    /// - Constant screen-size landmark icons/names, small legend, route distance badge & controls bar
    /// </summary>
    public class FullMapUI : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private GtaPauseMenuUI pauseMenu;
        [SerializeField] private WaypointManager waypointManager;
        [SerializeField] private MapRoadGraphSO roadGraph;

        [Header("UI Hierarchy")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private RectTransform viewportRect;
        [SerializeField] private RectTransform mapAreaRect;
        [SerializeField] private RectTransform playerArrowRect;
        [SerializeField] private RouteGraphic routeGraphic;
        [SerializeField] private RectTransform waypointPinRect;
        [SerializeField] private RectTransform landmarksContainer;
        [SerializeField] private RectTransform crosshairRect;
        [SerializeField] private GameObject distanceBadgeRoot;
        [SerializeField] private TMP_Text distanceBadgeText;

        [Header("World Bounds Matching Map Texture (Synced From RoadGraph If Assigned)")]
        [SerializeField] private Vector2 worldMinXZ = new Vector2(-1120f, -1260f);
        [SerializeField] private Vector2 worldMaxXZ = new Vector2(1680f, 1540f);

        [Header("Pan & Zoom Tuning")]
        [SerializeField] private float minZoom = 1.0f;
        [SerializeField] private float maxZoom = 10.0f;
        [SerializeField] private float zoomStepFactor = 1.22f;
        [SerializeField] private float zoomSmoothSpeed = 14f;
        [SerializeField] private float keyPanSpeedScreenPx = 780f;
        [SerializeField] private float waypointRemoveClickPx = 28f;

        [Header("Constant Screen-Size Marker Settings")]
        [SerializeField] private float baseArrowSize = 30f;
        [SerializeField] private float baseWaypointSize = 36f;
        [SerializeField] private float baseLandmarkIconSize = 26f;

        [Header("Embedded Mode (Controlled by GtaPauseMenuUI MAP tab)")]
        [SerializeField] private bool embeddedInPauseMenu = true;

        public bool IsOpen { get; private set; }

        private float _currentZoom = 1.0f;
        private float _targetZoom = 1.0f;
        private Vector2 _currentCenterUV = new Vector2(0.5f, 0.5f);
        private Vector2 _targetCenterUV = new Vector2(0.5f, 0.5f);
        private Vector2 _zoomFocusScreenLocal;
        private Vector2 _zoomFocusWorldUV;
        private bool _hasZoomFocus;

        private bool _isDragging;
        private Vector2 _lastMouseScreenPos;

        private Canvas _rootCanvas;
        private Camera _uiCamera;
        private readonly List<Vector2> _routeLocalPts = new List<Vector2>(256);
        private readonly List<LandmarkEntry> _landmarkItems = new List<LandmarkEntry>(16);

        private struct LandmarkEntry
        {
            public RectTransform Rect;
            public Vector2 UV;
            public GameObject LabelGO;
        }

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();
            if (waypointManager == null) waypointManager = FindAnyObjectByType<WaypointManager>();
            if (roadGraph == null && waypointManager != null) roadGraph = waypointManager.RoadGraph;

            if (roadGraph != null)
            {
                worldMinXZ = roadGraph.WorldMinXZ;
                worldMaxXZ = roadGraph.WorldMaxXZ;
            }

            _rootCanvas = GetComponentInParent<Canvas>();
            if (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                _uiCamera = _rootCanvas.worldCamera;

            CacheExistingLandmarks();

            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            if (inputReader != null && !embeddedInPauseMenu)
                inputReader.OnMapToggle += ToggleMap;
            if (waypointManager != null)
            {
                waypointManager.OnWaypointChanged += RefreshWaypointVisuals;
                waypointManager.OnRouteUpdated += RefreshRouteGraphic;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null && !embeddedInPauseMenu)
                inputReader.OnMapToggle -= ToggleMap;
            if (waypointManager != null)
            {
                waypointManager.OnWaypointChanged -= RefreshWaypointVisuals;
                waypointManager.OnRouteUpdated -= RefreshRouteGraphic;
            }
            if (!embeddedInPauseMenu && inputReader != null && IsOpen)
                inputReader.SetGameplayBlocked(false);
        }

        public void ToggleMap()
        {
            if (embeddedInPauseMenu && pauseMenu != null)
            {
                if (pauseMenu.IsOpen && pauseMenu.ActiveTab == PauseTab.Map) pauseMenu.CloseMenu();
                else pauseMenu.OpenMenu(PauseTab.Map);
                return;
            }
            if (pauseMenu != null && pauseMenu.IsPaused) return;
            SetOpen(!IsOpen);
        }

        /// <summary>
        /// Activates or hides the interactive map when embedded inside GtaPauseMenuUI's MAP tab
        /// (does not alter Time.timeScale, AudioListener.pause, or GameplayInputBlocked).
        /// </summary>
        public void SetEmbeddedActive(bool active)
        {
            embeddedInPauseMenu = true;
            IsOpen = active;
            if (panelRoot != null) panelRoot.SetActive(active);
            _isDragging = false;
            _hasZoomFocus = false;

            if (active)
            {
                Canvas.ForceUpdateCanvases();
                _currentZoom = _targetZoom = Mathf.Clamp(2.2f, minZoom, maxZoom);
                if (viewportRect == null) _currentZoom = _targetZoom = 1.0f;
                CenterOnCar(instant: true);
                ApplyTransformAndClamp();
                if (waypointManager != null && waypointManager.HasWaypoint)
                    waypointManager.RecalculateRoute();
                RefreshAllMarkers();
            }
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (panelRoot != null) panelRoot.SetActive(open);
            Time.timeScale = open ? 0f : 1f;
            AudioListener.pause = open;

            if (inputReader != null)
                inputReader.SetGameplayBlocked(open);

            _isDragging = false;
            _hasZoomFocus = false;

            if (open)
            {
                Canvas.ForceUpdateCanvases();
                // Open centered cleanly on the car at a comfortable street-readable zoom
                _currentZoom = _targetZoom = Mathf.Clamp(2.2f, minZoom, maxZoom);
                if (viewportRect == null) _currentZoom = _targetZoom = 1.0f;
                CenterOnCar(instant: true);
                ApplyTransformAndClamp();
                if (waypointManager != null && waypointManager.HasWaypoint)
                    waypointManager.RecalculateRoute();
                RefreshAllMarkers();
            }
        }

        private void Update()
        {
            if (!IsOpen) return;

            float dt = Time.unscaledDeltaTime;
            HandleInput(dt);
            UpdateSmoothCamera(dt);
            ApplyTransformAndClamp();
            RefreshAllMarkers();
        }

        private void HandleInput(float dt)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            // Recenter on car with C (camera hotkey is suppressed by inputReader.GameplayInputBlocked)
            if (kb != null && kb.cKey.wasPressedThisFrame)
            {
                _hasZoomFocus = false;
                CenterOnCar(instant: false);
            }

            // Set/remove waypoint at screen center crosshair with Enter
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            {
                ToggleWaypointAtWorldXZ(UVToWorld(_currentCenterUV));
            }

            // Keyboard panning (WASD + Arrow keys)
            if (kb != null)
            {
                Vector2 panDir = Vector2.zero;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) panDir.x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) panDir.x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) panDir.y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) panDir.y += 1f;

                if (panDir.sqrMagnitude > 0.01f)
                {
                    _hasZoomFocus = false;
                    float baseSize = GetBaseMapSize();
                    float mapDisplaySize = baseSize * _currentZoom;
                    Vector2 deltaUV = panDir.normalized * (keyPanSpeedScreenPx * dt / Mathf.Max(1f, mapDisplaySize));
                    _targetCenterUV += deltaUV;
                    _currentCenterUV = _targetCenterUV;
                }
            }

            if (mouse == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            bool insideViewport = IsPointerInViewport(mousePos);

            // Left-mouse drag pan
            if (mouse.leftButton.wasPressedThisFrame && insideViewport)
            {
                _isDragging = true;
                _lastMouseScreenPos = mousePos;
                _hasZoomFocus = false;
            }
            if (!mouse.leftButton.isPressed)
            {
                _isDragging = false;
            }
            if (_isDragging)
            {
                Vector2 screenDelta = mousePos - _lastMouseScreenPos;
                _lastMouseScreenPos = mousePos;
                float scaleFactor = _rootCanvas != null ? _rootCanvas.scaleFactor : 1f;
                float mapDisplaySize = GetBaseMapSize() * _currentZoom;
                if (mapDisplaySize > 1f)
                {
                    Vector2 deltaUV = -(screenDelta / Mathf.Max(0.01f, scaleFactor)) / mapDisplaySize;
                    _targetCenterUV += deltaUV;
                    _currentCenterUV = _targetCenterUV;
                }
            }

            // Smooth zoom toward mouse pointer (mouse wheel)
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f && insideViewport)
            {
                float step = scrollY > 0f ? zoomStepFactor : (1f / zoomStepFactor);
                float nextZoom = Mathf.Clamp(_targetZoom * step, minZoom, maxZoom);
                if (!Mathf.Approximately(nextZoom, _targetZoom) && viewportRect != null)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(viewportRect, mousePos, _uiCamera, out Vector2 localPtr);
                    _zoomFocusScreenLocal = localPtr;
                    _zoomFocusWorldUV = ScreenLocalToUV(localPtr, _currentZoom, _currentCenterUV);
                    _targetZoom = nextZoom;
                    _hasZoomFocus = true;
                }
            }

            // Right-click waypoint placement / removal
            if (mouse.rightButton.wasPressedThisFrame && insideViewport && waypointManager != null)
            {
                Vector2 clickedUV = ScreenPointToUV(mousePos);
                if (clickedUV.x >= 0f && clickedUV.x <= 1f && clickedUV.y >= 0f && clickedUV.y <= 1f)
                {
                    Vector2 clickedWorld = UVToWorld(clickedUV);
                    float mapDisplaySize = GetBaseMapSize() * _currentZoom;
                    float worldSpan = Mathf.Max(1f, worldMaxXZ.x - worldMinXZ.x);
                    float removeRadiusWorld = (waypointRemoveClickPx / Mathf.Max(1f, mapDisplaySize)) * worldSpan;
                    ToggleWaypointAtWorldXZ(clickedWorld, removeRadiusWorld);
                }
            }
        }

        private void ToggleWaypointAtWorldXZ(Vector2 worldXZ, float customRemoveRadius = -1f)
        {
            if (waypointManager == null) return;
            float radius = customRemoveRadius > 0f ? customRemoveRadius : 55f;
            waypointManager.ToggleOrSetWaypoint(worldXZ, radius);
            RefreshWaypointVisuals();
            RefreshRouteGraphic();
        }

        private void UpdateSmoothCamera(float dt)
        {
            float t = 1f - Mathf.Exp(-zoomSmoothSpeed * dt);
            float prevZoom = _currentZoom;
            _currentZoom = Mathf.Lerp(_currentZoom, _targetZoom, t);

            if (_hasZoomFocus)
            {
                // Keep the exact world point under the mouse cursor fixed as zoom smoothly interpolates!
                float baseSize = GetBaseMapSize();
                float displaySize = baseSize * _currentZoom;
                if (displaySize > 1f)
                {
                    _currentCenterUV = _zoomFocusWorldUV - (_zoomFocusScreenLocal / displaySize);
                    _targetCenterUV = _currentCenterUV;
                }
                if (Mathf.Abs(_currentZoom - _targetZoom) < 0.002f)
                {
                    _currentZoom = _targetZoom;
                    _hasZoomFocus = false;
                }
            }
            else
            {
                _currentCenterUV = Vector2.Lerp(_currentCenterUV, _targetCenterUV, t);
            }

            // Force re-sync route line width when zoom changes
            if (!Mathf.Approximately(prevZoom, _currentZoom) && routeGraphic != null)
                RefreshRouteGraphic();
        }

        private void ApplyTransformAndClamp()
        {
            if (mapAreaRect == null) return;

            float baseSize = GetBaseMapSize();
            Vector2 vpSize = viewportRect != null ? viewportRect.rect.size : mapAreaRect.rect.size;

            // Enforce minZoom large enough that viewport never shows empty void past the map edges
            float minFillZoom = Mathf.Max(vpSize.x / Mathf.Max(1f, baseSize), vpSize.y / Mathf.Max(1f, baseSize));
            float effectiveMin = Mathf.Max(minZoom, minFillZoom);
            _targetZoom = Mathf.Clamp(_targetZoom, effectiveMin, maxZoom);
            _currentZoom = Mathf.Clamp(_currentZoom, effectiveMin, maxZoom);

            float displaySize = baseSize * _currentZoom;

            // Clamp center UV strictly so view cannot leave the map area
            float halfViewU = Mathf.Min(0.5f, (vpSize.x * 0.5f) / Mathf.Max(1f, displaySize));
            float halfViewV = Mathf.Min(0.5f, (vpSize.y * 0.5f) / Mathf.Max(1f, displaySize));

            _targetCenterUV.x = Mathf.Clamp(_targetCenterUV.x, halfViewU, 1f - halfViewU);
            _targetCenterUV.y = Mathf.Clamp(_targetCenterUV.y, halfViewV, 1f - halfViewV);
            _currentCenterUV.x = Mathf.Clamp(_currentCenterUV.x, halfViewU, 1f - halfViewU);
            _currentCenterUV.y = Mathf.Clamp(_currentCenterUV.y, halfViewV, 1f - halfViewV);

            // Position the square map container (whose pivot is 0.5, 0.5)
            mapAreaRect.sizeDelta = new Vector2(baseSize, baseSize);
            mapAreaRect.localScale = new Vector3(_currentZoom, _currentZoom, 1f);
            Vector2 offsetLocal = new Vector2(
                (0.5f - _currentCenterUV.x) * displaySize,
                (0.5f - _currentCenterUV.y) * displaySize);
            mapAreaRect.anchoredPosition = offsetLocal;
        }

        private void CenterOnCar(bool instant)
        {
            if (car == null) return;
            Vector2 uv = WorldToUV(new Vector2(car.transform.position.x, car.transform.position.z));
            _targetCenterUV = uv;
            if (instant) _currentCenterUV = uv;
        }

        private void RefreshAllMarkers()
        {
            UpdateArrow();
            UpdateLandmarkSizesAndPositions();
            RefreshWaypointVisuals();
            RefreshRouteGraphic();
        }

        private void UpdateArrow()
        {
            if (car == null || mapAreaRect == null || playerArrowRect == null) return;
            Vector2 uv = WorldToUV(new Vector2(car.transform.position.x, car.transform.position.z));
            float baseSize = GetBaseMapSize();
            playerArrowRect.anchoredPosition = new Vector2((uv.x - 0.5f) * baseSize, (uv.y - 0.5f) * baseSize);
            // Constant screen size regardless of zoom level
            float invScale = 1f / Mathf.Max(0.01f, _currentZoom);
            playerArrowRect.sizeDelta = new Vector2(baseArrowSize, baseArrowSize);
            playerArrowRect.localScale = new Vector3(invScale, invScale, 1f);
            // North-up map: car yaw right (+Y) rotates arrow clockwise (-Z)
            playerArrowRect.localRotation = Quaternion.Euler(0f, 0f, -car.transform.eulerAngles.y);
        }

        private void UpdateLandmarkSizesAndPositions()
        {
            float baseSize = GetBaseMapSize();
            float invScale = 1f / Mathf.Max(0.01f, _currentZoom);
            bool showNames = _currentZoom >= 1.35f;

            for (int i = 0; i < _landmarkItems.Count; i++)
            {
                var item = _landmarkItems[i];
                if (item.Rect == null) continue;
                item.Rect.anchoredPosition = new Vector2((item.UV.x - 0.5f) * baseSize, (item.UV.y - 0.5f) * baseSize);
                item.Rect.sizeDelta = new Vector2(baseLandmarkIconSize, baseLandmarkIconSize);
                item.Rect.localScale = new Vector3(invScale, invScale, 1f);
                if (item.LabelGO != null && item.LabelGO.activeSelf != showNames)
                    item.LabelGO.SetActive(showNames);
            }
        }

        private void RefreshWaypointVisuals()
        {
            bool hasWp = waypointManager != null && waypointManager.HasWaypoint;
            if (waypointPinRect != null)
            {
                waypointPinRect.gameObject.SetActive(hasWp);
                if (hasWp)
                {
                    Vector2 uv = WorldToUV(waypointManager.WaypointWorldXZ);
                    float baseSize = GetBaseMapSize();
                    waypointPinRect.anchoredPosition = new Vector2((uv.x - 0.5f) * baseSize, (uv.y - 0.5f) * baseSize);
                    float invScale = 1f / Mathf.Max(0.01f, _currentZoom);
                    waypointPinRect.sizeDelta = new Vector2(baseWaypointSize, baseWaypointSize);
                    waypointPinRect.localScale = new Vector3(invScale, invScale, 1f);
                }
            }

            if (distanceBadgeRoot != null)
            {
                distanceBadgeRoot.SetActive(hasWp);
                if (hasWp && distanceBadgeText != null)
                {
                    string distStr = WaypointManager.FormatDistance(waypointManager.RemainingDistanceMeters);
                    distanceBadgeText.text = waypointManager.IsOffRoad
                        ? $"WAYPOINT  •  {distStr}  (nearest road)"
                        : $"WAYPOINT  •  {distStr}";
                }
            }
        }

        private void RefreshRouteGraphic()
        {
            if (routeGraphic == null) return;
            if (waypointManager == null || !waypointManager.HasWaypoint || waypointManager.RemainingRouteXZ.Count < 2)
            {
                routeGraphic.Clear();
                return;
            }

            float baseSize = GetBaseMapSize();
            float invScale = 1f / Mathf.Max(0.01f, _currentZoom);
            // Constant crisp screen-space line width across all zoom levels
            routeGraphic.SetLineWidth(5.5f * invScale, 2.2f * invScale);

            _routeLocalPts.Clear();
            var src = waypointManager.RemainingRouteXZ;
            for (int i = 0; i < src.Count; i++)
            {
                Vector2 uv = WorldToUV(src[i]);
                _routeLocalPts.Add(new Vector2((uv.x - 0.5f) * baseSize, (uv.y - 0.5f) * baseSize));
            }

            bool hasTail = waypointManager.IsOffRoad;
            Vector2 tailA = Vector2.zero, tailB = Vector2.zero;
            if (hasTail)
            {
                Vector2 uvA = WorldToUV(waypointManager.SnappedRoadEndXZ);
                Vector2 uvB = WorldToUV(waypointManager.WaypointWorldXZ);
                tailA = new Vector2((uvA.x - 0.5f) * baseSize, (uvA.y - 0.5f) * baseSize);
                tailB = new Vector2((uvB.x - 0.5f) * baseSize, (uvB.y - 0.5f) * baseSize);
            }
            routeGraphic.SetPoints(_routeLocalPts, hasTail, tailA, tailB);
        }

        private void CacheExistingLandmarks()
        {
            _landmarkItems.Clear();
            if (landmarksContainer == null || roadGraph == null || roadGraph.Landmarks == null) return;
            for (int i = 0; i < landmarksContainer.childCount && i < roadGraph.Landmarks.Length; i++)
            {
                var rt = landmarksContainer.GetChild(i) as RectTransform;
                if (rt == null) continue;
                var lbl = rt.Find("Label");
                _landmarkItems.Add(new LandmarkEntry
                {
                    Rect = rt,
                    UV = WorldToUV(roadGraph.Landmarks[i].worldXZ),
                    LabelGO = lbl != null ? lbl.gameObject : null
                });
            }
        }

        private float GetBaseMapSize()
        {
            if (viewportRect != null)
            {
                Vector2 sz = viewportRect.rect.size;
                float m = Mathf.Max(sz.x, sz.y);
                return m > 10f ? m : 1080f;
            }
            if (mapAreaRect != null)
            {
                Vector2 sz = mapAreaRect.rect.size;
                return Mathf.Max(10f, Mathf.Max(sz.x, sz.y));
            }
            return 1080f;
        }

        private bool IsPointerInViewport(Vector2 screenPos)
        {
            if (viewportRect == null) return true;
            return RectTransformUtility.RectangleContainsScreenPoint(viewportRect, screenPos, _uiCamera);
        }

        private Vector2 ScreenPointToUV(Vector2 screenPos)
        {
            RectTransform target = viewportRect != null ? viewportRect : mapAreaRect;
            if (target == null) return new Vector2(0.5f, 0.5f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(target, screenPos, _uiCamera, out Vector2 localPt);
            return ScreenLocalToUV(localPt, _currentZoom, _currentCenterUV);
        }

        private Vector2 ScreenLocalToUV(Vector2 viewportLocalPt, float zoom, Vector2 centerUV)
        {
            float displaySize = GetBaseMapSize() * zoom;
            if (displaySize < 1f) return centerUV;
            return centerUV + viewportLocalPt / displaySize;
        }

        private Vector2 WorldToUV(Vector2 worldXZ)
        {
            return new Vector2(
                Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, worldXZ.x),
                Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, worldXZ.y));
        }

        private Vector2 UVToWorld(Vector2 uv)
        {
            return new Vector2(
                Mathf.Lerp(worldMinXZ.x, worldMaxXZ.x, uv.x),
                Mathf.Lerp(worldMinXZ.y, worldMaxXZ.y, uv.y));
        }

        public void Bind(CarController targetCar, CarInputReader input, GtaPauseMenuUI pause, GameObject root, RectTransform area, RectTransform arrow)
        {
            car = targetCar;
            inputReader = input;
            pauseMenu = pause;
            panelRoot = root;
            mapAreaRect = area;
            playerArrowRect = arrow;
        }

        public void BindGtaMap(
            CarController targetCar,
            CarInputReader input,
            GtaPauseMenuUI pause,
            WaypointManager wm,
            MapRoadGraphSO graph,
            GameObject root,
            RectTransform viewport,
            RectTransform area,
            RectTransform arrow,
            RouteGraphic route,
            RectTransform wpPin,
            RectTransform landmarks,
            RectTransform crosshair,
            GameObject distRoot,
            TMP_Text distText)
        {
            car = targetCar;
            inputReader = input;
            pauseMenu = pause;
            waypointManager = wm;
            roadGraph = graph;
            panelRoot = root;
            viewportRect = viewport;
            mapAreaRect = area;
            playerArrowRect = arrow;
            routeGraphic = route;
            waypointPinRect = wpPin;
            landmarksContainer = landmarks;
            crosshairRect = crosshair;
            distanceBadgeRoot = distRoot;
            distanceBadgeText = distText;

            if (graph != null)
            {
                worldMinXZ = graph.WorldMinXZ;
                worldMaxXZ = graph.WorldMaxXZ;
            }
        }
    }
}
