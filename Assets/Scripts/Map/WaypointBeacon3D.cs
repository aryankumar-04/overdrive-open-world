using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Car;

namespace Overdrive.Map
{
    /// <summary>
    /// Renders a subtle translucent purple light beacon in the 3D world at the active waypoint (zero collision).
    /// Fades smoothly as the car approaches and displays a crisp screen-space floating diamond + distance badge.
    /// Zero extra cameras or realtime lights (stays fast on Low/Medium/High).
    /// </summary>
    public class WaypointBeacon3D : MonoBehaviour
    {
        [SerializeField] private WaypointManager waypointManager;
        [SerializeField] private CarController car;
        [SerializeField] private Camera mainCamera;

        [Header("Beacon Visuals")]
        [SerializeField] private float pillarRadius = 2.6f;
        [SerializeField] private float pillarHeight = 140f;
        [SerializeField] private float groundRingRadius = 6.5f;
        [SerializeField] private Color beaconColor = new Color(0.68f, 0.24f, 1.0f, 0.30f);
        [SerializeField] private float fadeStartDistance = 75f;
        [SerializeField] private float fadeEndDistance = 12f;

        [Header("Optional Floating Screen-Space Badge")]
        [SerializeField] private RectTransform hudBadgeRoot;
        [SerializeField] private TMP_Text hudDistanceText;
        [SerializeField] private CanvasGroup hudBadgeGroup;

        private GameObject _beaconRoot;
        private Renderer _pillarRenderer;
        private Renderer _ringRenderer;
        private Material _pillarMat;
        private Material _ringMat;
        private MaterialPropertyBlock _mpb;
        private Vector3 _beaconWorldPos;
        private bool _active;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            if (waypointManager == null) waypointManager = FindAnyObjectByType<WaypointManager>();
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (mainCamera == null) mainCamera = Camera.main;
            _mpb = new MaterialPropertyBlock();

            BuildBeaconGeometry();
            SetBeaconVisible(false);
        }

        private void OnEnable()
        {
            if (waypointManager != null)
                waypointManager.OnWaypointChanged += RefreshFromWaypoint;
        }

        private void OnDisable()
        {
            if (waypointManager != null)
                waypointManager.OnWaypointChanged -= RefreshFromWaypoint;
        }

        private void OnDestroy()
        {
            if (_pillarMat != null) Destroy(_pillarMat);
            if (_ringMat != null) Destroy(_ringMat);
        }

        private void BuildBeaconGeometry()
        {
            _beaconRoot = new GameObject("WaypointBeacon3D_Visual");
            _beaconRoot.transform.SetParent(transform, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Transparent");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            _pillarMat = CreateTransparentMaterial(sh, beaconColor);
            _ringMat = CreateTransparentMaterial(sh, new Color(beaconColor.r, beaconColor.g, beaconColor.b, 0.55f));

            // Tall translucent light column (NO collider!)
            var pillar = new GameObject("BeaconPillar");
            pillar.transform.SetParent(_beaconRoot.transform, false);
            var pmf = pillar.AddComponent<MeshFilter>();
            pmf.sharedMesh = BuildOpenCylinderMesh(pillarRadius, pillarHeight, 24);
            _pillarRenderer = pillar.AddComponent<MeshRenderer>();
            _pillarRenderer.sharedMaterial = _pillarMat;
            _pillarRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _pillarRenderer.receiveShadows = false;
            _pillarRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;

            // Ground ring (NO collider!)
            var ring = new GameObject("BeaconGroundRing");
            ring.transform.SetParent(_beaconRoot.transform, false);
            var rmf = ring.AddComponent<MeshFilter>();
            rmf.sharedMesh = BuildGroundRingMesh(groundRingRadius * 0.78f, groundRingRadius, 32);
            _ringRenderer = ring.AddComponent<MeshRenderer>();
            _ringRenderer.sharedMaterial = _ringMat;
            _ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ringRenderer.receiveShadows = false;
            _ringRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        }

        private static Material CreateTransparentMaterial(Shader sh, Color col)
        {
            var m = new Material(sh);
            m.renderQueue = 3000;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, col);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, col);
            return m;
        }

        private void RefreshFromWaypoint()
        {
            if (waypointManager == null || !waypointManager.HasWaypoint)
            {
                SetBeaconVisible(false);
                return;
            }

            Vector2 destXZ = waypointManager.WaypointWorldXZ;
            float groundY = car != null ? car.transform.position.y : 0f;
            // Single downward raycast (if chunk is currently loaded) to seat ring cleanly on the ground
            if (Physics.Raycast(new Vector3(destXZ.x, 120f, destXZ.y), Vector3.down, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                groundY = hit.point.y;

            _beaconWorldPos = new Vector3(destXZ.x, groundY + 0.12f, destXZ.y);
            _beaconRoot.transform.position = _beaconWorldPos;
            SetBeaconVisible(true);
        }

        private void SetBeaconVisible(bool visible)
        {
            _active = visible;
            if (_beaconRoot != null) _beaconRoot.SetActive(visible);
            if (hudBadgeRoot != null) hudBadgeRoot.gameObject.SetActive(visible);
            if (!visible && hudDistanceText != null) hudDistanceText.text = string.Empty;
        }

        public void ForceRefreshVisibility() => RefreshFromWaypoint();

        private void LateUpdate()
        {
            if (!_active || waypointManager == null || !waypointManager.HasWaypoint)
            {
                if (_beaconRoot != null && _beaconRoot.activeSelf) _beaconRoot.SetActive(false);
                if (hudBadgeRoot != null && hudBadgeRoot.gameObject.activeSelf) hudBadgeRoot.gameObject.SetActive(false);
                return;
            }
            if (mainCamera == null) mainCamera = Camera.main;

            float dist = waypointManager.RemainingDistanceMeters;
            float directDist = car != null
                ? Vector2.Distance(new Vector2(car.transform.position.x, car.transform.position.z), waypointManager.WaypointWorldXZ)
                : dist;

            // Smooth fade when approaching the beacon so it stays subtle and never obscures the road
            float proximityFade = Mathf.Clamp01(Mathf.InverseLerp(fadeEndDistance, fadeStartDistance, directDist));
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 2.4f);
            float pillarAlpha = beaconColor.a * proximityFade * pulse;
            float ringAlpha = 0.55f * Mathf.Clamp01(Mathf.InverseLerp(6f, 26f, directDist)) * pulse;

            // Apply via MaterialPropertyBlock (zero material cloning/GC)
            Color pCol = new Color(beaconColor.r, beaconColor.g, beaconColor.b, pillarAlpha);
            _mpb.SetColor(BaseColorId, pCol);
            _mpb.SetColor(ColorId, pCol);
            _pillarRenderer.SetPropertyBlock(_mpb);

            Color rCol = new Color(beaconColor.r, beaconColor.g, beaconColor.b, ringAlpha);
            _mpb.SetColor(BaseColorId, rCol);
            _mpb.SetColor(ColorId, rCol);
            _ringRenderer.SetPropertyBlock(_mpb);

            // Subtle breathing scale on ground ring
            float ringScale = 0.94f + 0.12f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.0f));
            _ringRenderer.transform.localScale = new Vector3(ringScale, 1f, ringScale);

            // Update floating screen-space badge (hidden when Full Map is paused/covering screen)
            if (hudBadgeRoot != null && mainCamera != null)
            {
                bool hideInMap = Time.timeScale <= 0f;
                Vector3 markerWorld = _beaconWorldPos + Vector3.up * 8.5f;
                Vector3 sp = mainCamera.WorldToScreenPoint(markerWorld);
                bool inFront = sp.z > 0.5f &&
                               sp.x >= 40f && sp.x <= Screen.width - 40f &&
                               sp.y >= 40f && sp.y <= Screen.height - 40f;

                bool showBadge = !hideInMap && inFront && proximityFade > 0.05f;
                hudBadgeRoot.gameObject.SetActive(showBadge);
                if (showBadge)
                {
                    hudBadgeRoot.position = new Vector3(sp.x, sp.y, 0f);
                    if (hudDistanceText != null)
                        hudDistanceText.text = WaypointManager.FormatDistance(dist);
                    if (hudBadgeGroup != null)
                        hudBadgeGroup.alpha = Mathf.Clamp01(proximityFade * 1.25f);
                }
            }
        }

        private static Mesh BuildOpenCylinderMesh(float radius, float height, int segments)
        {
            var verts = new Vector3[(segments + 1) * 2];
            var colors = new Color[(segments + 1) * 2];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * radius;
                float cz = Mathf.Sin(a) * radius;

                verts[i * 2] = new Vector3(cx, 0f, cz);
                verts[i * 2 + 1] = new Vector3(cx, height, cz);
                colors[i * 2] = new Color(1f, 1f, 1f, 1f);
                colors[i * 2 + 1] = new Color(1f, 1f, 1f, 0f);
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2;
                int t0 = b0 + 1;
                int b1 = b0 + 2;
                int t1 = b0 + 3;
                tris[ti++] = b0; tris[ti++] = t0; tris[ti++] = b1;
                tris[ti++] = b1; tris[ti++] = t0; tris[ti++] = t1;
            }

            var mesh = new Mesh { name = "BeaconPillarMesh" };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildGroundRingMesh(float innerR, float outerR, int segments)
        {
            var verts = new Vector3[(segments + 1) * 2];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                verts[i * 2] = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int i0 = i * 2;
                int o0 = i0 + 1;
                int i1 = i0 + 2;
                int o1 = i0 + 3;
                tris[ti++] = i0; tris[ti++] = o0; tris[ti++] = i1;
                tris[ti++] = i1; tris[ti++] = o0; tris[ti++] = o1;
            }

            var mesh = new Mesh { name = "BeaconGroundRingMesh" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Bind(WaypointManager wm, CarController targetCar, Camera cam, RectTransform badge, TMP_Text distText, CanvasGroup badgeGroup)
        {
            waypointManager = wm;
            car = targetCar;
            mainCamera = cam;
            hudBadgeRoot = badge;
            hudDistanceText = distText;
            hudBadgeGroup = badgeGroup;
        }
    }
}
