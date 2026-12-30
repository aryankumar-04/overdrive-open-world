using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Car;
using Overdrive.Map;

namespace Overdrive.UI
{
    /// <summary>
    /// Bottom-left circular minimap using a pre-rendered top-down texture (no second live camera).
    /// Rotates with car heading so the fixed orange arrow always points up (direction of travel).
    /// Also draws the active purple road-following route and waypoint icon (clamped onto the circle rim when outside).
    /// </summary>
    public class MinimapUI : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private RectTransform rotatePivot;
        [SerializeField] private RectTransform mapImageRect;

        [Header("Waypoint & Route Overlays (Optional)")]
        [SerializeField] private WaypointManager waypointManager;
        [SerializeField] private RouteGraphic routeGraphic;
        [SerializeField] private RectTransform waypointIconRect;
        [SerializeField] private GameObject distancePillRoot;
        [SerializeField] private TMP_Text distancePillText;
        [SerializeField] private float edgeClampRadiusPx = 104f;

        [Header("World Bounds Matching Pre-Rendered Map Texture (Square 1:1)")]
        [SerializeField] private Vector2 worldMinXZ = new Vector2(-1120f, -1260f);
        [SerializeField] private Vector2 worldMaxXZ = new Vector2(1680f, 1540f);

        private readonly List<Vector2> _routeLocalPts = new List<Vector2>(256);

        private void Start()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (waypointManager == null) waypointManager = FindAnyObjectByType<WaypointManager>();
        }

        private void LateUpdate()
        {
            if (car == null || rotatePivot == null || mapImageRect == null) return;

            Vector3 pos = car.transform.position;
            float u = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, pos.x);
            float v = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, pos.z);

            Vector2 size = mapImageRect.sizeDelta;
            // Shift map opposite to car UV offset so player remains dead-center under the fixed arrow.
            float offsetX = (0.5f - u) * size.x;
            float offsetY = (0.5f - v) * size.y;
            mapImageRect.anchoredPosition = new Vector2(offsetX, offsetY);

            // Heading-up rotation: car turning right (+Y yaw) rotates map CCW (+Z) so ahead stays UP.
            float yaw = car.transform.eulerAngles.y;
            rotatePivot.localRotation = Quaternion.Euler(0f, 0f, yaw);

            UpdateWaypointAndRoute(size, yaw);
        }

        private void UpdateWaypointAndRoute(Vector2 mapSize, float carYawDeg)
        {
            bool hasWp = waypointManager != null && waypointManager.HasWaypoint;

            if (distancePillRoot != null)
            {
                distancePillRoot.SetActive(hasWp);
                if (hasWp && distancePillText != null)
                    distancePillText.text = WaypointManager.FormatDistance(waypointManager.RemainingDistanceMeters);
            }

            if (routeGraphic != null)
            {
                if (!hasWp || waypointManager.RemainingRouteXZ.Count < 2)
                {
                    routeGraphic.Clear();
                }
                else
                {
                    _routeLocalPts.Clear();
                    var src = waypointManager.RemainingRouteXZ;
                    for (int i = 0; i < src.Count; i++)
                    {
                        float ru = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, src[i].x);
                        float rv = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, src[i].y);
                        _routeLocalPts.Add(new Vector2((ru - 0.5f) * mapSize.x, (rv - 0.5f) * mapSize.y));
                    }

                    bool hasTail = waypointManager.IsOffRoad;
                    Vector2 tailA = Vector2.zero, tailB = Vector2.zero;
                    if (hasTail)
                    {
                        float au = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, waypointManager.SnappedRoadEndXZ.x);
                        float av = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, waypointManager.SnappedRoadEndXZ.y);
                        float bu = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, waypointManager.WaypointWorldXZ.x);
                        float bv = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, waypointManager.WaypointWorldXZ.y);
                        tailA = new Vector2((au - 0.5f) * mapSize.x, (av - 0.5f) * mapSize.y);
                        tailB = new Vector2((bu - 0.5f) * mapSize.x, (bv - 0.5f) * mapSize.y);
                    }
                    routeGraphic.SetPoints(_routeLocalPts, hasTail, tailA, tailB);
                }
            }

            if (waypointIconRect != null)
            {
                waypointIconRect.gameObject.SetActive(hasWp);
                if (hasWp)
                {
                    Vector2 carXZ = new Vector2(car.transform.position.x, car.transform.position.z);
                    Vector2 deltaWorld = waypointManager.WaypointWorldXZ - carXZ;
                    float spanX = Mathf.Max(1f, worldMaxXZ.x - worldMinXZ.x);
                    float spanZ = Mathf.Max(1f, worldMaxXZ.y - worldMinXZ.y);

                    // Unrotated minimap offset from center in UI pixels
                    Vector2 offsetUnrot = new Vector2(
                        deltaWorld.x / spanX * mapSize.x,
                        deltaWorld.y / spanZ * mapSize.y);

                    // Rotate into heading-up minimap space (CCW by +carYawDeg)
                    float rad = carYawDeg * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(rad);
                    float sin = Mathf.Sin(rad);
                    Vector2 offsetRot = new Vector2(
                        offsetUnrot.x * cos - offsetUnrot.y * sin,
                        offsetUnrot.x * sin + offsetUnrot.y * cos);

                    // Keep icon strictly on the circular edge in the exact direction when outside the minimap
                    if (offsetRot.magnitude > edgeClampRadiusPx)
                        offsetRot = offsetRot.normalized * edgeClampRadiusPx;

                    waypointIconRect.anchoredPosition = offsetRot;
                }
            }
        }

        public void SetWorldBounds(Vector2 minXZ, Vector2 maxXZ)
        {
            worldMinXZ = minXZ;
            worldMaxXZ = maxXZ;
        }

        public void Bind(CarController targetCar, RectTransform pivot, RectTransform mapRect)
        {
            car = targetCar;
            rotatePivot = pivot;
            mapImageRect = mapRect;
        }

        public void BindWaypointOverlays(
            WaypointManager wm,
            RouteGraphic route,
            RectTransform wpIcon,
            GameObject distRoot,
            TMP_Text distText,
            float clampRadius = 104f)
        {
            waypointManager = wm;
            routeGraphic = route;
            waypointIconRect = wpIcon;
            distancePillRoot = distRoot;
            distancePillText = distText;
            edgeClampRadiusPx = clampRadius;
        }
    }
}
