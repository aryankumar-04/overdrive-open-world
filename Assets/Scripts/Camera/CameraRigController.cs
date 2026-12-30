using UnityEngine;
using Overdrive.Car;
using Overdrive.Input;

namespace Overdrive.CameraSystem
{
    public enum CameraViewMode
    {
        Chase = 0,
        Free = 1,
        Interior = 2
    }

    /// <summary>
    /// Camera system with 3 views cycled by C:
    /// - Chase: smooth damped chase yaw, SphereCast collision avoidance, speed FOV boost, and hysteresis reverse swing.
    /// - Free: 360° mouse/gamepad orbit at fixed distance with cursor locking, idle auto-recenter while driving, reverse swing, SphereCast anti-clipping, and speed FOV.
    /// - Interior: fixed to the car with no shake/sway, smooth steering wheel = front wheel angle x steering ratio, low-res rear-view screen rendered ONLY when reversing.
    /// </summary>
    public class CameraRigController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CameraConfigSO config;

        [Header("Collision Layer Mask")]
        [SerializeField] private LayerMask collisionMask = ~0;

        [Header("Interior Camera & Steering Wheel")]
        [SerializeField] private Transform interiorMount;
        [SerializeField] private Transform steeringWheelVisual;

        [Header("Interior Low-Res Rear-View Screen (Only Rendered When Needed)")]
        [SerializeField] private Camera rearViewCamera;
        [SerializeField] private GameObject rearViewScreenObject;
        [SerializeField] private int rearViewWidth = 256;
        [SerializeField] private int rearViewHeight = 128;

        public CameraViewMode CurrentMode { get; private set; } = CameraViewMode.Chase;
        public bool IsSustainedReversing { get; private set; }
        public CameraConfigSO Config => config;

        private float _reverseBlend;      // 0 = normal forward chase, 1 = swung behind looking rear
        private float _reverseTimer;
        private float _forwardTimer;
        private float _currentSwAngle;
        private float _currentFov;

        private float _cameraYawDeg;
        private float _cameraYawVel;
        private float _smoothedCarY;
        private Vector3 _lastCarPos;
        private bool _hasInitializedPose;

        // Free View orbit state
        private float _freeYawDeg;
        private float _freePitchDeg;
        private float _freeTargetYawDeg;
        private float _freeTargetPitchDeg;
        private float _freeYawVel;
        private float _freePitchVel;
        private float _freeIdleTimer;
        private bool _freeIsRecentering;
        private bool _cursorLockedByFreeView;
        private int _skipLookFrames;

        private RenderTexture _rearViewRT;
        private Collider[] _carColliders;

        // Helpers that fall back safely if CameraConfigSO is unassigned
        private Vector3 ChaseOffset => config != null ? config.ChaseOffset : new Vector3(0f, 2.25f, -6.1f);
        private Vector3 ChaseLookOffset => config != null ? config.ChaseLookOffset : new Vector3(0f, 1.02f, 2.2f);
        private float VerticalFollowRate => config != null ? config.VerticalFollowRate : 10f;
        private float ChaseYawSmoothTime => config != null ? config.ChaseYawSmoothTime : 0.24f;
        private float ChaseMaxYawLagDeg => config != null ? config.ChaseMaxYawLagDeg : 24f;
        private float ChaseLookRotationRate => config != null ? config.ChaseLookRotationRate : 11f;
        private float ResetSnapDistance => config != null ? config.ResetSnapDistance : 15f;
        private float CollisionRadius => config != null ? config.CollisionRadius : 0.35f;
        private float MinWallDistance => config != null ? config.MinWallDistance : 1.6f;
        private float MinHeightAboveGround => config != null ? config.MinHeightAboveGround : 0.65f;
        private float BaseFov => config != null ? config.BaseFov : 60f;
        private float MaxSpeedFov => config != null ? config.MaxSpeedFov : 76f;
        private float FovSpeedRefKmh => config != null ? config.FovSpeedRefKmh : 300f;
        private float FovSmoothRate => config != null ? config.FovSmoothRate : 5f;
        private float InteriorFov => config != null ? config.InteriorFov : 64f;
        private float ReverseEnterSpeedKmh => config != null ? config.ReverseEnterSpeedKmh : -3.0f;
        private float ReverseEnterDelay => config != null ? config.ReverseEnterDelay : 0.35f;
        private float ReverseExitSpeedKmh => config != null ? config.ReverseExitSpeedKmh : 1.0f;
        private float ReverseExitDelay => config != null ? config.ReverseExitDelay : 0.25f;
        private float ReverseSwingSpeed => config != null ? config.ReverseSwingSpeed : 2.8f;
        private float SteeringWheelSmoothRate => config != null ? config.SteeringWheelSmoothRate : 16f;
        private float SteeringWheelMaxVisualDeg => config != null ? config.SteeringWheelMaxVisualDeg : 450f;
        private float FallbackSteeringRatio => config != null ? config.FallbackSteeringRatio : 15.8f;
        private float FreeOrbitDistance => config != null ? config.FreeOrbitDistance : 6.2f;
        private Vector3 FreePivotOffset => config != null ? config.FreePivotOffset : new Vector3(0f, 1.15f, 0f);
        private float FreeDefaultPitchDeg => config != null ? config.FreeDefaultPitchDeg : 10.2f;
        private float FreePitchMinDeg => config != null ? config.FreePitchMinDeg : 5f;
        private float FreePitchMaxDeg => config != null ? config.FreePitchMaxDeg : 65f;
        private float FreeMouseSensitivityX => config != null ? config.FreeMouseSensitivityX : 0.14f;
        private float FreeMouseSensitivityY => config != null ? config.FreeMouseSensitivityY : 0.11f;
        private float FreeGamepadSensitivityX => config != null ? config.FreeGamepadSensitivityX : 140f;
        private float FreeGamepadSensitivityY => config != null ? config.FreeGamepadSensitivityY : 100f;
        private bool FreeInvertY => config != null && config.FreeInvertY;
        private float FreeRotationSmoothTime => config != null ? config.FreeRotationSmoothTime : 0.055f;
        private float FreeMouseDeadzone => config != null ? config.FreeMouseDeadzone : 0.75f;
        private float FreeGamepadDeadzone => config != null ? config.FreeGamepadDeadzone : 0.12f;
        private float FreeRecenterSpeedThresholdKmh => config != null ? config.FreeRecenterSpeedThresholdKmh : 3.0f;
        private float FreeRecenterIdleDelay => config != null ? config.FreeRecenterIdleDelay : 2.0f;
        private float FreeRecenterSmoothTime => config != null ? config.FreeRecenterSmoothTime : 0.45f;

        private void Awake()
        {
            if (mainCamera == null) mainCamera = GetComponent<Camera>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();

            if (car != null)
                _carColliders = car.GetComponentsInChildren<Collider>(true);

            _currentFov = BaseFov;
            SetupRearViewRT();
            SetRearViewActive(false);

            SnapChaseCameraToCar();
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnCameraToggle += ToggleCameraMode;
            if (car != null)
                car.OnCarReset += SnapChaseCameraToCar;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnCameraToggle -= ToggleCameraMode;
            if (car != null)
                car.OnCarReset -= SnapChaseCameraToCar;
            UnlockCursor();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                UnlockCursor();
            else if (CurrentMode == CameraViewMode.Free && Time.timeScale > 0f)
                LockCursor();
        }

        private void OnApplicationQuit()
        {
            UnlockCursor();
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
            CameraViewMode next = CurrentMode switch
            {
                CameraViewMode.Chase => CameraViewMode.Free,
                CameraViewMode.Free => CameraViewMode.Interior,
                _ => CameraViewMode.Chase
            };
            SetCameraMode(next);
        }

        public void SetCameraMode(CameraViewMode mode)
        {
            if (CurrentMode == mode) return;
            CameraViewMode prev = CurrentMode;
            CurrentMode = mode;

            if (mode == CameraViewMode.Free)
            {
                if (prev == CameraViewMode.Chase)
                    CaptureCurrentPoseForFreeView();
                else
                    ResetFreeAnglesBehindCar();

                if (Time.timeScale > 0f)
                    LockCursor();
                else
                    UnlockCursor();
            }
            else
            {
                UnlockCursor();
                if (mode == CameraViewMode.Chase)
                    SnapChaseCameraToCar();
            }
        }

        private void CaptureCurrentPoseForFreeView()
        {
            if (car == null) return;
            Vector3 pivot = new Vector3(car.transform.position.x, _smoothedCarY, car.transform.position.z) + FreePivotOffset;
            Vector3 toPivot = pivot - transform.position;
            float horiz = new Vector2(toPivot.x, toPivot.z).magnitude;

            if (horiz > 0.05f)
            {
                _freeYawDeg = Mathf.Atan2(toPivot.x, toPivot.z) * Mathf.Rad2Deg;
                _freePitchDeg = Mathf.Clamp(Mathf.Atan2(-toPivot.y, horiz) * Mathf.Rad2Deg, FreePitchMinDeg, FreePitchMaxDeg);
            }
            else
            {
                Vector3 flatFwd = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                flatFwd.Normalize();
                _freeYawDeg = Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg;
                _freePitchDeg = Mathf.Clamp(FreeDefaultPitchDeg, FreePitchMinDeg, FreePitchMaxDeg);
            }

            _freeTargetYawDeg = _freeYawDeg;
            _freeTargetPitchDeg = _freePitchDeg;
            _freeYawVel = 0f;
            _freePitchVel = 0f;
            _freeIdleTimer = 0f;
            _freeIsRecentering = false;
            _skipLookFrames = 2;
        }

        private void ResetFreeAnglesBehindCar()
        {
            if (car == null) return;
            Vector3 flatFwd = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            _freeYawDeg = Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg;
            _freePitchDeg = Mathf.Clamp(FreeDefaultPitchDeg, FreePitchMinDeg, FreePitchMaxDeg);
            _freeTargetYawDeg = _freeYawDeg;
            _freeTargetPitchDeg = _freePitchDeg;
            _freeYawVel = 0f;
            _freePitchVel = 0f;
            _freeIdleTimer = 0f;
            _freeIsRecentering = false;
            _skipLookFrames = 2;
        }

        private void LockCursor()
        {
            if (Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                _skipLookFrames = 2;
            }
            _cursorLockedByFreeView = true;
        }

        private void UnlockCursor()
        {
            if (_cursorLockedByFreeView || CurrentMode == CameraViewMode.Free)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            _cursorLockedByFreeView = false;
        }

        private void Update()
        {
            // Keep cursor state immediately synchronized with Free View and pause state (Esc / M).
            bool shouldLock = CurrentMode == CameraViewMode.Free && Time.timeScale > 0f && Application.isFocused;
            if (shouldLock)
            {
                if (Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
                    LockCursor();
            }
            else if (_cursorLockedByFreeView)
            {
                UnlockCursor();
            }
        }

        public void SetConfig(CameraConfigSO newConfig)
        {
            config = newConfig;
        }

        public void SnapChaseCameraToCar()
        {
            if (car == null) return;
            Vector3 flatFwd = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            _cameraYawDeg = Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg;
            _cameraYawVel = 0f;
            _smoothedCarY = car.transform.position.y;
            _lastCarPos = car.transform.position;
            _reverseBlend = 0f;
            _reverseTimer = 0f;
            _forwardTimer = 0f;
            IsSustainedReversing = false;
            _hasInitializedPose = true;

            ResetFreeAnglesBehindCar();

            if (CurrentMode == CameraViewMode.Chase)
            {
                Quaternion flatRot = Quaternion.Euler(0f, _cameraYawDeg, 0f);
                transform.position = car.transform.position + flatRot * ChaseOffset;
                transform.LookAt(car.transform.position + flatRot * ChaseLookOffset, Vector3.up);
            }
            else if (CurrentMode == CameraViewMode.Free)
            {
                Vector3 pivot = new Vector3(car.transform.position.x, _smoothedCarY, car.transform.position.z) + FreePivotOffset;
                Quaternion orbitRot = Quaternion.Euler(_freePitchDeg, _freeYawDeg, 0f);
                transform.position = pivot + orbitRot * new Vector3(0f, 0f, -FreeOrbitDistance);
                transform.LookAt(pivot, Vector3.up);
            }
        }

        private void LateUpdate()
        {
            if (car == null || mainCamera == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var state = car.State;

            // Detect large teleport/respawn and snap cleanly so camera never sweeps across the world
            if (!_hasInitializedPose || (car.transform.position - _lastCarPos).sqrMagnitude > ResetSnapDistance * ResetSnapDistance)
            {
                SnapChaseCameraToCar();
            }
            _lastCarPos = car.transform.position;

            // 1. Update sustained-reverse state with hysteresis (prevents flickering)
            bool wantsReverse = state.Mode == DriveMode.Reverse && state.ForwardSpeedKmh <= ReverseEnterSpeedKmh;
            bool wantsForward = state.Mode == DriveMode.Drive || state.ForwardSpeedKmh >= ReverseExitSpeedKmh;

            if (wantsReverse)
            {
                _forwardTimer = 0f;
                _reverseTimer += dt;
                if (_reverseTimer >= ReverseEnterDelay)
                    IsSustainedReversing = true;
            }
            else if (wantsForward)
            {
                _reverseTimer = 0f;
                _forwardTimer += dt;
                if (_forwardTimer >= ReverseExitDelay)
                    IsSustainedReversing = false;
            }

            // 2. Interior steering wheel = front road wheel angle x steering ratio (clamped), smoothed FPS-independently
            if (steeringWheelVisual != null)
            {
                float ratio = (car.Spec != null && car.Spec.SteeringRatio > 0.1f)
                    ? car.Spec.SteeringRatio
                    : FallbackSteeringRatio;
                float rawSw = -state.SteerAngleDeg * ratio;
                float maxSw = Mathf.Max(90f, SteeringWheelMaxVisualDeg);
                float targetAngle = Mathf.Clamp(rawSw, -maxSw, maxSw);
                float swAlpha = 1f - Mathf.Exp(-SteeringWheelSmoothRate * dt);
                _currentSwAngle = Mathf.Lerp(_currentSwAngle, targetAngle, swAlpha);
                steeringWheelVisual.localRotation = Quaternion.Euler(0f, 0f, _currentSwAngle);
            }

            // 3. Apply active camera view
            if (CurrentMode == CameraViewMode.Interior && interiorMount != null)
            {
                // Interior camera stays fixed rigidly to the car (no added shake or sway)
                transform.SetPositionAndRotation(interiorMount.position, interiorMount.rotation);
                _currentFov = Mathf.Lerp(_currentFov, InteriorFov, 1f - Mathf.Exp(-8f * dt));
                mainCamera.fieldOfView = _currentFov;

                // Rear-view screen active & rendering ONLY when inside cockpit AND reversing
                SetRearViewActive(IsSustainedReversing);
            }
            else if (CurrentMode == CameraViewMode.Free)
            {
                SetRearViewActive(false);
                UpdateFreeCamera(dt, state);
            }
            else
            {
                SetRearViewActive(false);
                UpdateChaseCamera(dt, state.SpeedKmh);
            }
        }

        private void UpdateFreeCamera(float dt, CarPhysicsState state)
        {
            Vector3 carPos = car.transform.position;
            float vAlpha = 1f - Mathf.Exp(-Mathf.Max(0.5f, VerticalFollowRate) * dt);
            _smoothedCarY = Mathf.Lerp(_smoothedCarY, carPos.y, vAlpha);

            // Read look input ONLY while unpaused and cursor is locked in Free View.
            Vector2 look = Vector2.zero;
            bool usingGamepad = false;
            if (_skipLookFrames > 0)
            {
                _skipLookFrames--;
            }
            else if (inputReader != null && Time.timeScale > 0f && Cursor.lockState == CursorLockMode.Locked)
            {
                look = inputReader.LookDelta;
                usingGamepad = inputReader.IsUsingGamepadLook;
            }

            float deadzone = usingGamepad ? FreeGamepadDeadzone : FreeMouseDeadzone;
            bool hasLookInput = look.sqrMagnitude > deadzone * deadzone;

            if (hasLookInput)
            {
                _freeIdleTimer = 0f;
                if (_freeIsRecentering)
                {
                    // Immediately cancel recentering from current visual angle with zero jump.
                    _freeIsRecentering = false;
                    _freeTargetYawDeg = _freeYawDeg;
                    _freeTargetPitchDeg = _freePitchDeg;
                    _freeYawVel = 0f;
                    _freePitchVel = 0f;
                }

                float ySign = FreeInvertY ? 1f : -1f;
                if (usingGamepad)
                {
                    _freeTargetYawDeg += look.x * FreeGamepadSensitivityX * dt;
                    _freeTargetPitchDeg += look.y * FreeGamepadSensitivityY * dt * ySign;
                }
                else
                {
                    _freeTargetYawDeg += look.x * FreeMouseSensitivityX;
                    _freeTargetPitchDeg += look.y * FreeMouseSensitivityY * ySign;
                }

                _freeTargetPitchDeg = Mathf.Clamp(_freeTargetPitchDeg, FreePitchMinDeg, FreePitchMaxDeg);
            }
            else
            {
                _freeIdleTimer += dt;
            }

            bool isMoving = state.SpeedKmh >= FreeRecenterSpeedThresholdKmh;
            if (!hasLookInput && isMoving && _freeIdleTimer >= FreeRecenterIdleDelay)
            {
                _freeIsRecentering = true;

                Vector3 flatFwd = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                flatFwd.Normalize();

                float carYawDeg = Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg;
                float recenterYaw = IsSustainedReversing ? carYawDeg + 180f : carYawDeg;
                float recenterPitch = Mathf.Clamp(FreeDefaultPitchDeg, FreePitchMinDeg, FreePitchMaxDeg);
                float recenterSmooth = Mathf.Max(0.05f, FreeRecenterSmoothTime);

                _freeYawDeg = Mathf.SmoothDampAngle(_freeYawDeg, recenterYaw, ref _freeYawVel, recenterSmooth, Mathf.Infinity, dt);
                _freePitchDeg = Mathf.SmoothDamp(_freePitchDeg, recenterPitch, ref _freePitchVel, recenterSmooth, Mathf.Infinity, dt);
                _freeTargetYawDeg = _freeYawDeg;
                _freeTargetPitchDeg = _freePitchDeg;
            }
            else
            {
                _freeIsRecentering = false;
                float smooth = Mathf.Max(0.005f, FreeRotationSmoothTime);
                _freeYawDeg = Mathf.SmoothDampAngle(_freeYawDeg, _freeTargetYawDeg, ref _freeYawVel, smooth, Mathf.Infinity, dt);
                _freePitchDeg = Mathf.SmoothDamp(_freePitchDeg, _freeTargetPitchDeg, ref _freePitchVel, smooth, Mathf.Infinity, dt);
            }

            Vector3 pivot = new Vector3(carPos.x, _smoothedCarY, carPos.z) + FreePivotOffset;
            Quaternion orbitRot = Quaternion.Euler(_freePitchDeg, _freeYawDeg, 0f);
            Vector3 desiredPos = pivot + orbitRot * new Vector3(0f, 0f, -FreeOrbitDistance);

            desiredPos = ApplyCollisionAndGroundClamp(pivot, desiredPos, carPos);

            transform.position = desiredPos;
            Vector3 toPivot = pivot - transform.position;
            if (toPivot.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(toPivot, Vector3.up);
            }

            // Speed-based FOV boost matching Chase View
            float speedNorm = Mathf.Clamp01(state.SpeedKmh / Mathf.Max(1f, FovSpeedRefKmh));
            float targetFov = Mathf.Lerp(BaseFov, MaxSpeedFov, speedNorm);
            _currentFov = Mathf.Lerp(_currentFov, targetFov, 1f - Mathf.Exp(-Mathf.Max(0.5f, FovSmoothRate) * dt));
            mainCamera.fieldOfView = _currentFov;
        }

        private Vector3 ApplyCollisionAndGroundClamp(Vector3 pivot, Vector3 desiredPos, Vector3 carPos)
        {
            // SphereCast collision avoidance (ignores car's own colliders)
            Vector3 dir = desiredPos - pivot;
            float dist = dir.magnitude;
            if (dist > 0.1f)
            {
                var hits = Physics.SphereCastAll(pivot, CollisionRadius, dir.normalized, dist, collisionMask, QueryTriggerInteraction.Ignore);
                float nearest = dist;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (IsOwnCollider(hits[i].collider)) continue;
                    if (hits[i].distance < nearest) nearest = hits[i].distance;
                }
                if (nearest < dist)
                {
                    float clamped = Mathf.Max(MinWallDistance, nearest - 0.15f);
                    desiredPos = pivot + dir.normalized * clamped;
                }
            }

            // Clamp above ground below camera
            if (Physics.Raycast(desiredPos + Vector3.up * 2f, Vector3.down, out RaycastHit gHit, 4f, collisionMask, QueryTriggerInteraction.Ignore))
            {
                if (!IsOwnCollider(gHit.collider))
                    desiredPos.y = Mathf.Max(desiredPos.y, gHit.point.y + MinHeightAboveGround);
            }
            desiredPos.y = Mathf.Max(desiredPos.y, carPos.y + MinHeightAboveGround);
            return desiredPos;
        }

        private void UpdateChaseCamera(float dt, float speedKmh)
        {
            float targetRevBlend = IsSustainedReversing ? 1f : 0f;
            _reverseBlend = Mathf.MoveTowards(_reverseBlend, targetRevBlend, ReverseSwingSpeed * dt);

            Vector3 carPos = car.transform.position;
            Vector3 flatForward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            // Gently damp camera yaw with slight lag (critically damped SmoothDampAngle = no overshoot, FPS-independent)
            float targetYawDeg = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
            float yawSmoothTime = Mathf.Max(0.02f, ChaseYawSmoothTime);
            _cameraYawDeg = Mathf.SmoothDampAngle(_cameraYawDeg, targetYawDeg, ref _cameraYawVel, yawSmoothTime, Mathf.Infinity, dt);

            // Clamp maximum lag so the car stays clearly in view even during sharp spins or slides
            float maxLag = Mathf.Max(5f, ChaseMaxYawLagDeg);
            float yawError = Mathf.DeltaAngle(targetYawDeg, _cameraYawDeg);
            if (Mathf.Abs(yawError) > maxLag)
            {
                _cameraYawDeg = targetYawDeg + Mathf.Sign(yawError) * maxLag;
                _cameraYawVel = 0f;
            }

            // Smooth vertical height independently so minor bumps do not jitter the horizon
            float vAlpha = 1f - Mathf.Exp(-Mathf.Max(0.5f, VerticalFollowRate) * dt);
            _smoothedCarY = Mathf.Lerp(_smoothedCarY, carPos.y, vAlpha);

            // Smoothly swing yaw 180 deg around car when reversing
            float swingYaw = Mathf.SmoothStep(0f, 180f, _reverseBlend);
            Quaternion smoothedOrbitRot = Quaternion.Euler(0f, _cameraYawDeg + swingYaw, 0f);

            // Maintain exact longitudinal framing distance at all speeds (0 - 305 km/h)
            Vector3 baseAnchor = new Vector3(carPos.x, _smoothedCarY, carPos.z);
            Vector3 pivot = carPos + Vector3.up * 1.15f;
            Vector3 desiredPos = baseAnchor + smoothedOrbitRot * ChaseOffset;

            desiredPos = ApplyCollisionAndGroundClamp(pivot, desiredPos, carPos);

            transform.position = desiredPos;

            Vector3 lookTarget = baseAnchor + smoothedOrbitRot * ChaseLookOffset;
            Vector3 toTarget = lookTarget - transform.position;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                Quaternion desiredRot = Quaternion.LookRotation(toTarget, Vector3.up);
                float rotAlpha = 1f - Mathf.Exp(-Mathf.Max(0.5f, ChaseLookRotationRate) * dt);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, rotAlpha);
            }

            // Speed-based FOV boost (frame-rate independent)
            float speedNorm = Mathf.Clamp01(speedKmh / Mathf.Max(1f, FovSpeedRefKmh));
            float targetFov = Mathf.Lerp(BaseFov, MaxSpeedFov, speedNorm);
            _currentFov = Mathf.Lerp(_currentFov, targetFov, 1f - Mathf.Exp(-Mathf.Max(0.5f, FovSmoothRate) * dt));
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
            if (car != null)
                car.OnCarReset -= SnapChaseCameraToCar;

            car = targetCar;
            inputReader = input;
            interiorMount = eyeMount;
            steeringWheelVisual = swVisual;
            rearViewCamera = rvCam;
            rearViewScreenObject = rvScreen;
            if (car != null)
            {
                _carColliders = car.GetComponentsInChildren<Collider>(true);
                if (isActiveAndEnabled)
                    car.OnCarReset += SnapChaseCameraToCar;
            }
        }
    }
}
