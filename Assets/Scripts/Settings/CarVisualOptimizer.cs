using UnityEngine;
using UnityEngine.Rendering;
using Overdrive.CameraSystem;

namespace Overdrive.Settings
{
    /// <summary>
    /// Optimizes car rendering cost cleanly with ZERO placeholder boxes and ZERO probe square edges:
    /// 1. Permanently hides the unseen 28.8k-tri engine bay on all presets.
    /// 2. Always shows the REAL interior in Chase, Free, and Interior views — uses lightweight
    ///    decimated interior meshes in external Chase/Free view and instantly swaps to the full
    ///    crisp interior meshes in Interior cockpit view (C).
    /// 3. Switches between sharp High/Med exterior meshes and a clean Low-LOD exterior (&lt;100k tris).
    /// 4. Drives a smart, amortized ReflectionProbe positioned clear above the roof with a wide
    ///    world-enclosing size (no 18x18 m box edge on roads/sidewalks, no self-occluding black cabin capture).
    /// </summary>
    public class CarVisualOptimizer : MonoBehaviour
    {
        [Header("Camera Reference")]
        [SerializeField] private CameraRigController cameraRig;

        [Header("Hidden Unseen Engine Bay (Always OFF)")]
        [SerializeField] private GameObject[] alwaysHiddenEngineObjects;

        [Header("Real Interior LOD Swap (Always Visible — Full Detail in Cockpit View)")]
        [SerializeField] private MeshFilter[] interiorLodTargets;
        [SerializeField] private Mesh[] interiorHighMeshes;
        [SerializeField] private Mesh[] interiorLowMeshes;

        [Header("Low-Preset Exterior LOD Switching (<100k tris on Low)")]
        [SerializeField] private MeshFilter[] lodMeshTargets;
        [SerializeField] private Mesh[] highDetailMeshes;
        [SerializeField] private Mesh[] lowDetailMeshes;

        [Header("Car Grounding Contact AO Quad (Active on ALL Presets)")]
        [SerializeField] private GameObject contactAoQuad;

        [Header("Amortized Car Reflection Probe")]
        [SerializeField] private ReflectionProbe carProbe;
        [SerializeField] private float highProbeInterval = 0.40f;
        [SerializeField] private float highProbeMoveDist = 12f;
        [SerializeField] private float medProbeInterval = 0.85f;
        [SerializeField] private float medProbeMoveDist = 25f;

        private GraphicsPreset _preset = GraphicsPreset.Medium;
        private bool _lastInteriorFull;
        private float _probeTimer;
        private Vector3 _lastProbePos;
        private bool _probeHasRenderedOnce;

        private void Awake()
        {
            if (cameraRig == null) cameraRig = FindAnyObjectByType<CameraRigController>();
            SetActiveArray(alwaysHiddenEngineObjects, false);
            if (contactAoQuad != null) contactAoQuad.SetActive(true);
            ApplyInteriorDetail(IsInteriorMode(), force: true);
        }

        private void Start()
        {
            _lastProbePos = transform.position;
            TriggerProbeRenderIfAllowed();
        }

        public void ApplyPreset(GraphicsPreset preset)
        {
            _preset = preset;
            SetActiveArray(alwaysHiddenEngineObjects, false);
            if (contactAoQuad != null) contactAoQuad.SetActive(true);

            // Switch exterior mesh detail (Low uses <100k tri LOD copy; Med/High keep sharp full exterior)
            bool useLow = (preset == GraphicsPreset.Low);
            SwapMeshArray(lodMeshTargets, highDetailMeshes, lowDetailMeshes, useLow);

            // Configure amortized ReflectionProbe (raised clear above roof + world-spanning bounds so ZERO box edge!)
            if (carProbe != null)
            {
                if (preset == GraphicsPreset.Low)
                {
                    carProbe.enabled = false;
                }
                else
                {
                    carProbe.enabled = true;
                    carProbe.mode = ReflectionProbeMode.Realtime;
                    carProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                    carProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                    carProbe.resolution = (preset == GraphicsPreset.High) ? 256 : 128;
                    carProbe.farClipPlane = (preset == GraphicsPreset.High) ? 260f : 180f;
                    carProbe.nearClipPlane = 2.5f; // Clip out the car body/roof completely!
                    carProbe.size = new Vector3(4000f, 1000f, 4000f); // Encloses visible world -> zero square edge!
                    carProbe.boxProjection = false;
                    carProbe.blendDistance = 0f;
                    _probeTimer = 0f;
                    _probeHasRenderedOnce = false;
                    TriggerProbeRenderIfAllowed();
                }
            }

            ApplyInteriorDetail(IsInteriorMode(), force: true);
        }

        private void LateUpdate()
        {
            bool interiorFullNow = IsInteriorMode();
            if (interiorFullNow != _lastInteriorFull)
                ApplyInteriorDetail(interiorFullNow, force: false);

            // Amortized ReflectionProbe update (never every frame!)
            if (carProbe == null || !carProbe.enabled || _preset == GraphicsPreset.Low) return;
            float dt = Time.unscaledDeltaTime;
            _probeTimer += dt;

            float interval = (_preset == GraphicsPreset.High) ? highProbeInterval : medProbeInterval;
            float moveDist = (_preset == GraphicsPreset.High) ? highProbeMoveDist : medProbeMoveDist;

            bool movedEnough = (transform.position - _lastProbePos).sqrMagnitude >= (moveDist * moveDist);
            if (!_probeHasRenderedOnce || (_probeTimer >= interval && movedEnough) || _probeTimer >= interval * 2.5f)
                TriggerProbeRenderIfAllowed();
        }

        private void TriggerProbeRenderIfAllowed()
        {
            if (carProbe == null || !carProbe.enabled || _preset == GraphicsPreset.Low) return;
            if (!Application.isPlaying) return;
            _probeTimer = 0f;
            _lastProbePos = transform.position;
            _probeHasRenderedOnce = true;
            carProbe.RenderProbe();
        }

        private bool IsInteriorMode()
        {
            return cameraRig != null && cameraRig.CurrentMode == CameraViewMode.Interior;
        }

        private void ApplyInteriorDetail(bool fullDetail, bool force)
        {
            if (!force && fullDetail == _lastInteriorFull) return;
            _lastInteriorFull = fullDetail;
            SwapMeshArray(interiorLodTargets, interiorHighMeshes, interiorLowMeshes, useLow: !fullDetail);
        }

        private static void SwapMeshArray(MeshFilter[] targets, Mesh[] highs, Mesh[] lows, bool useLow)
        {
            if (targets == null || highs == null || lows == null) return;
            int count = Mathf.Min(targets.Length, Mathf.Min(highs.Length, lows.Length));
            for (int i = 0; i < count; i++)
            {
                var mf = targets[i];
                if (mf == null) continue;
                var target = useLow ? lows[i] : highs[i];
                if (target != null && mf.sharedMesh != target)
                    mf.sharedMesh = target;
            }
        }

        private static void SetActiveArray(GameObject[] objs, bool active)
        {
            if (objs == null) return;
            for (int i = 0; i < objs.Length; i++)
            {
                if (objs[i] != null && objs[i].activeSelf != active)
                    objs[i].SetActive(active);
            }
        }

        public void BindReferences(GameObject[] engineObjs, GameObject aoQuad, ReflectionProbe probe)
        {
            alwaysHiddenEngineObjects = engineObjs;
            contactAoQuad = aoQuad;
            carProbe = probe;
        }

        public void BindInteriorLodMeshes(MeshFilter[] targets, Mesh[] highMeshes, Mesh[] lowMeshes)
        {
            interiorLodTargets = targets;
            interiorHighMeshes = highMeshes;
            interiorLowMeshes = lowMeshes;
        }

        public void BindLodMeshes(MeshFilter[] targets, Mesh[] highMeshes, Mesh[] lowMeshes)
        {
            lodMeshTargets = targets;
            highDetailMeshes = highMeshes;
            lowDetailMeshes = lowMeshes;
        }
    }
}
