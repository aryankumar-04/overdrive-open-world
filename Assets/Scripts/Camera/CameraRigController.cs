using UnityEngine;
using Overdrive.Car;
using Overdrive.Input;

namespace Overdrive.CameraSystem
{
    public enum CameraViewMode
    {
        Chase = 0,
        Interior = 1
    }

    /// <summary>
    /// Phase 2 camera system:
    /// - Chase camera: smooth follow, SphereCast collision avoidance, speed FOV boost, hysteresis reverse swing.
    /// - Interior camera: driver eye view, smooth steering wheel rotation, low-res rear-view screen rendered ONLY when reversing.
    /// </summary>
    public class CameraRigController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private Camera mainCamera;

        [Header("Chase Camera")]
        [SerializeField] private Vector3 chaseOffset = new Vector3(0f, 2.25f, -6.1f);
        [SerializeField] private Vector3 chaseLookOffset = new Vector3(0f, 1.02f, 2.2f);
        [SerializeField] private float chaseFollowSmoothTime = 0.08f;
        [SerializeField] private float chaseRotationSpeed = 8.5f;
        [SerializeField] private float collisionRadius = 0.35f;
        [SerializeField] private float minWallDistance = 1.6f;
        [SerializeField] private float minHeightAboveGround = 0.65f;
        [SerializeField] private LayerMask collisionMask = ~0;

        [Header("Dynamic FOV")]
        [SerializeField] private float baseFov = 60f;
        [SerializeField] private float maxSpeedFov = 76f;
        [SerializeField] private float fovSpeedRefKmh = 300f;
        [SerializeField] private float interiorFov = 64f;

        [Header("Reverse View Hysteresis (No Flicker)")]
        [SerializeField] private float reverseEnterSpeedKmh = -3.0f;
        [SerializeField] private float reverseEnterDelay = 0.35f;
        [SerializeField] private float reverseExitSpeedKmh = 1.0f;
        [SerializeField] private float reverseExitDelay = 0.25f;
        [SerializeField] private float reverseSwingSpeed = 4.5f;

        [Header("Interior Camera & Steering Wheel")]
        [SerializeField] private Transform interiorMount;
        [SerializeField] private Transform steeringWheelVisual;
        [SerializeField] private float maxSteeringWheelDeg = 270f;
        [SerializeField] private float steeringWheelSmooth = 14f;

        [Header("Interior Low-Res Rear-View Screen (Only Rendered When Needed)")]
        [SerializeField] private Camera rearViewCamera;
        [SerializeField] private GameObject rearViewScreenObject;
        [SerializeField] private int rearViewWidth = 256;
        [SerializeField] private int rearViewHeight = 128;

        public CameraViewMode CurrentMode { get; private set; } = CameraViewMode.Chase;
        public bool IsSustainedReversing { get; private set; }

        private Vector3 _chaseVelocity;
        private float _reverseBlend;      // 0 = normal forward chase, 1 = swung behind looking rear
        private float _reverseTimer;
        private float _forwardTimer;
        private float _currentSwAngle;
        private float _currentFov;
        private RenderTexture _rearViewRT;
        private Collider[] _carColliders;

        private void Awake()
        {
            if (mainCamera == null) mainCamera = GetComponent<Camera>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();

            if (car != null)
                _carColliders = car.GetComponentsInChildren<Collider>(true);

            _currentFov = baseFov;
            SetupRearViewRT();
            SetRearViewActive(false);

            // Snap chase camera cleanly behind car on Awake so frame 1 never starts underground or far away!
            if (car != null)
            {
                Vector3 flatFwd = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                Quaternion flatRot = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
                transform.position = car.transform.position + flatRot * chaseOffset;
                transform.LookAt(car.transform.position + flatRot * chaseLookOffset, Vector3.up);
            }
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnCameraToggle += ToggleCameraMode;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnCameraToggle -= ToggleCameraMode;
        }

        private void OnDestroy()
        {
            if (_rearViewRT != null)
            {
                if (rearViewCamera != null) rearViewCamera.targetTexture = null;
                _rearViewRT.Release();
                Destroy(_rearViewRT);
                _rearViewRT = null;
            }
        }

        private void SetupRearViewRT()
        {
            if (rearViewCamera == null || rearViewScreenObject == null) return;
            _rearViewRT = new RenderTexture(rearViewWidth, rearViewHeight, 16, RenderTextureFormat.Default)
            {
                name = "RearView_LowRes_RT",
                filterMode = FilterMode.Bilinear,
                antiAliasing = 1
            };
            _rearViewRT.Create();
            rearViewCamera.targetTexture = _rearViewRT;
            rearViewCamera.enabled = false;

            var rend = rearViewScreenObject.GetComponent<Renderer>();
            if (rend != null)
            {
                var mat = rend.material;
                mat.SetTexture("_BaseMap", _rearViewRT);
                mat.SetTexture("_EmissionMap", _rearViewRT);
                mat.SetColor("_EmissionColor", Color.white * 0.9f);
                mat.EnableKeyword("_EMISSION");
            }
        }

        public void ToggleCameraMode()
        {
            CurrentMode = CurrentMode == CameraViewMode.Chase ? CameraViewMode.Interior : CameraViewMode.Chase;
            _chaseVelocity = Vector3.zero;
        }

        public void SetCameraMode(CameraViewMode mode)
        {
            CurrentMode = mode;
            _chaseVelocity = Vector3.zero;
        }

        private void LateUpdate()
        {
            if (car == null || mainCamera == null) return;
            float dt = Time.deltaTime;
            var state = car.State;

            // 1. Update sustained-reverse state with hysteresis (prevents flickering!)
            bool wantsReverse = state.Mode == DriveMode.Reverse && state.ForwardSpeedKmh <= reverseEnterSpeedKmh;
            bool wantsForward = state.Mode == DriveMode.Drive || state.ForwardSpeedKmh >= reverseExitSpeedKmh;

            if (wantsReverse)
            {
                _forwardTimer = 0f;
                _reverseTimer += dt;
                if (_reverseTimer >= reverseEnterDelay)
                    IsSustainedReversing = true;
            }
            else if (wantsForward)
            {
                _reverseTimer = 0f;
                _forwardTimer += dt;
                if (_forwardTimer >= reverseExitDelay)
                    IsSustainedReversing = false;
            }

            // 2. Rotate visual steering wheel smoothly around its shaft axis (local Z inside tilted pivot)
            if (steeringWheelVisual != null)
            {
                float targetAngle = -state.SteerInput * maxSteeringWheelDeg;
                _currentSwAngle = Mathf.Lerp(_currentSwAngle, targetAngle, 1f - Mathf.Exp(-steeringWheelSmooth * dt));
                steeringWheelVisual.localRotation = Quaternion.Euler(0f, 0f, _currentSwAngle);
            }

            // 3. Apply active camera view
            if (CurrentMode == CameraViewMode.Interior && interiorMount != null)
            {
                transform.SetPositionAndRotation(interiorMount.position, interiorMount.rotation);
                _currentFov = Mathf.Lerp(_currentFov, interiorFov, 1f - Mathf.Exp(-8f * dt));
                mainCamera.fieldOfView = _currentFov;

                // Rear-view screen active & rendering ONLY when inside cockpit AND reversing!
                SetRearViewActive(IsSustainedReversing);
            }
            else
            {
                SetRearViewActive(false);
                UpdateChaseCamera(dt, state.SpeedKmh);
            }
        }

        private void UpdateChaseCamera(float dt, float speedKmh)
        {
            float targetRevBlend = IsSustainedReversing ? 1f : 0f;
            _reverseBlend = Mathf.MoveTowards(_reverseBlend, targetRevBlend, reverseSwingSpeed * dt);

            Vector3 flatForward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            Quaternion flatRot = Quaternion.LookRotation(flatForward.normalized, Vector3.up);

            // Smoothly swing yaw 180 deg around car when reversing
            float swingYaw = Mathf.SmoothStep(0f, 180f, _reverseBlend);
            Quaternion orbitRot = flatRot * Quaternion.Euler(0f, swingYaw, 0f);

            Vector3 pivot = car.transform.position + Vector3.up * 1.15f;
            Vector3 desiredPos = car.transform.position + orbitRot * chaseOffset;

            // SphereCast collision avoidance (ignores car's own colliders!)
            Vector3 dir = desiredPos - pivot;
            float dist = dir.magnitude;
            if (dist > 0.1f)
            {
                var hits = Physics.SphereCastAll(pivot, collisionRadius, dir.normalized, dist, collisionMask, QueryTriggerInteraction.Ignore);
                float nearest = dist;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (IsOwnCollider(hits[i].collider)) continue;
                    if (hits[i].distance < nearest) nearest = hits[i].distance;
                }
                if (nearest < dist)
                {
                    float clamped = Mathf.Max(minWallDistance, nearest - 0.15f);
                    desiredPos = pivot + dir.normalized * clamped;
                }
            }

            // Clamp above ground below camera
            if (Physics.Raycast(desiredPos + Vector3.up * 2f, Vector3.down, out RaycastHit gHit, 4f, collisionMask, QueryTriggerInteraction.Ignore))
            {
                if (!IsOwnCollider(gHit.collider))
                    desiredPos.y = Mathf.Max(desiredPos.y, gHit.point.y + minHeightAboveGround);
            }
            desiredPos.y = Mathf.Max(desiredPos.y, car.transform.position.y + minHeightAboveGround);

            transform.position = Vector3.SmoothDamp(transform.position, desiredPos, ref _chaseVelocity, chaseFollowSmoothTime);

            Vector3 lookTarget = car.transform.position + orbitRot * chaseLookOffset;
            Quaternion desiredRot = Quaternion.LookRotation(lookTarget - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, 1f - Mathf.Exp(-chaseRotationSpeed * dt));

            // Speed-based FOV boost
            float speedNorm = Mathf.Clamp01(speedKmh / Mathf.Max(1f, fovSpeedRefKmh));
            float targetFov = Mathf.Lerp(baseFov, maxSpeedFov, speedNorm);
            _currentFov = Mathf.Lerp(_currentFov, targetFov, 1f - Mathf.Exp(-5f * dt));
            mainCamera.fieldOfView = _currentFov;
        }

        private void SetRearViewActive(bool active)
        {
            if (rearViewCamera != null && rearViewCamera.enabled != active)
                rearViewCamera.enabled = active;
            if (rearViewScreenObject != null && rearViewScreenObject.activeSelf != active)
                rearViewScreenObject.SetActive(active);
        }

        private bool IsOwnCollider(Collider col)
        {
            if (_carColliders == null || col == null) return false;
            for (int i = 0; i < _carColliders.Length; i++)
                if (_carColliders[i] == col) return true;
            return false;
        }

        public void SetReferences(
            CarController targetCar,
            CarInputReader input,
            Transform eyeMount,
            Transform swVisual,
            Camera rvCam,
            GameObject rvScreen)
        {
            car = targetCar;
            inputReader = input;
            interiorMount = eyeMount;
            steeringWheelVisual = swVisual;
            rearViewCamera = rvCam;
            rearViewScreenObject = rvScreen;
            if (car != null) _carColliders = car.GetComponentsInChildren<Collider>(true);
        }
    }
}
