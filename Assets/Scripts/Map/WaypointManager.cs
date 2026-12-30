using System;
using System.Collections.Generic;
using UnityEngine;
using Overdrive.Car;

namespace Overdrive.Map
{
    /// <summary>
    /// Manages the single active waypoint, A* road-following route, live distance readout,
    /// periodic off-route recalculation (never every frame), and auto-removal on arrival (~15 m).
    /// </summary>
    public class WaypointManager : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private MapRoadGraphSO roadGraph;

        [Header("Routing Settings")]
        [SerializeField] private float arrivalRadiusMeters = 15f;
        [SerializeField] private float offRouteRecalcThresholdMeters = 28f;
        [SerializeField] private float checkIntervalSeconds = 0.25f;
        [SerializeField] private float recalcCooldownSeconds = 1.0f;
        [SerializeField] private float offRoadNoticeThresholdMeters = 10f;

        public MapRoadGraphSO RoadGraph => roadGraph;
        public bool HasWaypoint { get; private set; }
        public Vector2 WaypointWorldXZ { get; private set; }
        public Vector2 SnappedRoadEndXZ { get; private set; }
        public bool IsOffRoad { get; private set; }
        public float OffRoadDistanceMeters { get; private set; }
        public float RemainingDistanceMeters { get; private set; }
        public int CurrentSegmentIndex { get; private set; }

        /// <summary>Active route polyline in world XZ coordinates (index 0..Count-1).</summary>
        public List<Vector2> RoutePointsXZ { get; } = new List<Vector2>(256);

        /// <summary>Trimmed live route starting at the car's current position along the path.</summary>
        public List<Vector2> RemainingRouteXZ { get; } = new List<Vector2>(256);

        public event Action OnWaypointChanged;
        public event Action OnRouteUpdated;

        private float _checkTimer;
        private float _cooldownTimer;

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
        }

        private void Update()
        {
            if (!HasWaypoint || car == null) return;

            if (_cooldownTimer > 0f)
                _cooldownTimer -= Time.unscaledDeltaTime;

            // Pause-safe: skip arrival/off-route driving checks while paused
            if (Time.timeScale <= 0f) return;

            _checkTimer += Time.deltaTime;
            if (_checkTimer >= checkIntervalSeconds)
            {
                _checkTimer = 0f;
                EvaluateCarProgress();
            }
        }

        public void SetWaypoint(Vector2 worldXZ)
        {
            HasWaypoint = true;
            WaypointWorldXZ = worldXZ;
            RecalculateRoute();
            OnWaypointChanged?.Invoke();
        }

        public void RemoveWaypoint()
        {
            if (!HasWaypoint) return;
            HasWaypoint = false;
            IsOffRoad = false;
            OffRoadDistanceMeters = 0f;
            RemainingDistanceMeters = 0f;
            CurrentSegmentIndex = 0;
            RoutePointsXZ.Clear();
            RemainingRouteXZ.Clear();
            OnWaypointChanged?.Invoke();
            OnRouteUpdated?.Invoke();
        }

        public void ToggleOrSetWaypoint(Vector2 worldXZ, float removeRadiusMeters)
        {
            if (HasWaypoint && Vector2.Distance(worldXZ, WaypointWorldXZ) <= removeRadiusMeters)
            {
                RemoveWaypoint();
                return;
            }
            SetWaypoint(worldXZ);
        }

        public void RecalculateRoute()
        {
            if (!HasWaypoint || car == null || roadGraph == null)
            {
                RoutePointsXZ.Clear();
                RemainingRouteXZ.Clear();
                RemainingDistanceMeters = HasWaypoint && car != null
                    ? Vector2.Distance(GetCarXZ(), WaypointWorldXZ)
                    : 0f;
                OnRouteUpdated?.Invoke();
                return;
            }

            Vector2 carXZ = GetCarXZ();
            bool ok = roadGraph.TryComputeRoute(
                carXZ,
                WaypointWorldXZ,
                RoutePointsXZ,
                out Vector2 snappedEnd,
                out float endSnapDist,
                out float length);

            SnappedRoadEndXZ = snappedEnd;
            OffRoadDistanceMeters = endSnapDist;
            IsOffRoad = endSnapDist > offRoadNoticeThresholdMeters;
            CurrentSegmentIndex = 0;

            if (ok)
            {
                RemainingDistanceMeters = length + (IsOffRoad ? endSnapDist : 0f);
                RebuildRemainingPolyline(carXZ, 0, RoutePointsXZ.Count > 0 ? RoutePointsXZ[0] : carXZ);
            }
            else
            {
                RoutePointsXZ.Clear();
                RemainingRouteXZ.Clear();
                RemainingDistanceMeters = Vector2.Distance(carXZ, WaypointWorldXZ);
            }

            _cooldownTimer = recalcCooldownSeconds;
            OnRouteUpdated?.Invoke();
        }

        private void EvaluateCarProgress()
        {
            Vector2 carXZ = GetCarXZ();

            // Arrival check against destination pin (or nearest road target when destination is off-road)
            float distToPin = Vector2.Distance(carXZ, WaypointWorldXZ);
            float distToRoadEnd = Vector2.Distance(carXZ, SnappedRoadEndXZ);
            if (distToPin <= arrivalRadiusMeters || (IsOffRoad && distToRoadEnd <= arrivalRadiusMeters))
            {
                RemoveWaypoint();
                return;
            }

            if (RoutePointsXZ.Count < 2)
            {
                if (_cooldownTimer <= 0f)
                    RecalculateRoute();
                return;
            }

            // Find closest segment ahead (with small lookback so reversing slightly works smoothly)
            int startSeg = Mathf.Max(0, CurrentSegmentIndex - 3);
            int endSeg = Mathf.Min(RoutePointsXZ.Count - 2, CurrentSegmentIndex + 24);
            float bestDistSq = float.MaxValue;
            int bestSeg = CurrentSegmentIndex;
            Vector2 bestProj = RoutePointsXZ[Mathf.Clamp(CurrentSegmentIndex, 0, RoutePointsXZ.Count - 1)];

            for (int i = startSeg; i <= endSeg; i++)
            {
                Vector2 a = RoutePointsXZ[i];
                Vector2 b = RoutePointsXZ[i + 1];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-4f ? Mathf.Clamp01(Vector2.Dot(carXZ - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float d2 = (carXZ - proj).sqrMagnitude;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestSeg = i;
                    bestProj = proj;
                }
            }

            float distFromRoute = Mathf.Sqrt(bestDistSq);
            if (distFromRoute > offRouteRecalcThresholdMeters && _cooldownTimer <= 0f)
            {
                RecalculateRoute();
                return;
            }

            CurrentSegmentIndex = bestSeg;
            RebuildRemainingPolyline(carXZ, bestSeg, bestProj);
            OnRouteUpdated?.Invoke();
        }

        private void RebuildRemainingPolyline(Vector2 carXZ, int segIndex, Vector2 projOnSeg)
        {
            RemainingRouteXZ.Clear();
            if (RoutePointsXZ.Count < 2) return;

            RemainingRouteXZ.Add(carXZ);
            if ((projOnSeg - carXZ).sqrMagnitude > 4f)
                RemainingRouteXZ.Add(projOnSeg);

            int nextIdx = Mathf.Clamp(segIndex + 1, 0, RoutePointsXZ.Count - 1);
            for (int i = nextIdx; i < RoutePointsXZ.Count; i++)
            {
                Vector2 pt = RoutePointsXZ[i];
                if ((pt - RemainingRouteXZ[RemainingRouteXZ.Count - 1]).sqrMagnitude > 0.25f)
                    RemainingRouteXZ.Add(pt);
            }

            float rem = 0f;
            for (int i = 0; i < RemainingRouteXZ.Count - 1; i++)
                rem += Vector2.Distance(RemainingRouteXZ[i], RemainingRouteXZ[i + 1]);
            RemainingDistanceMeters = rem + (IsOffRoad ? OffRoadDistanceMeters : 0f);
        }

        public Vector2 GetCarXZ()
        {
            if (car == null) return Vector2.zero;
            Vector3 p = car.transform.position;
            return new Vector2(p.x, p.z);
        }

        public static string FormatDistance(float meters)
        {
            if (meters >= 1000f)
                return $"{meters * 0.001f:0.00} km";
            return $"{Mathf.Max(0, Mathf.RoundToInt(meters))} m";
        }

        public void Bind(CarController targetCar, MapRoadGraphSO graph)
        {
            car = targetCar;
            roadGraph = graph;
        }
    }
}
