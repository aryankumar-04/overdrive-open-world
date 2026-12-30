using UnityEngine;
using Overdrive.Input;

namespace Overdrive.Car
{
    /// <summary>
    /// Modular sim-cade vehicle controller built on Rigidbody + WheelColliders.
    /// Tuning values live in CarSpecSO and SurfaceGripProfileSO.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Header("Configuration Assets")]
        [SerializeField] private CarSpecSO spec;
        [SerializeField] private SurfaceGripProfileSO surfaceGrips;
        [SerializeField] private CarBrandConfigSO brandConfig;
        [SerializeField] private CarInputReader inputReader;

        [Header("Wheel Colliders (FL, FR, RL, RR)")]
        [SerializeField] private WheelCollider wheelFL;
        [SerializeField] private WheelCollider wheelFR;
        [SerializeField] private WheelCollider wheelRL;
        [SerializeField] private WheelCollider wheelRR;

        [Header("Visual Wheels (spin + steer)")]
        [SerializeField] private Transform visualWheelFL;
        [SerializeField] private Transform visualWheelFR;
        [SerializeField] private Transform visualWheelRL;
        [SerializeField] private Transform visualWheelRR;

        [Header("Visual Brake Calipers (follow suspension + steer, no spin)")]
        [SerializeField] private Transform visualCaliperFL;
        [SerializeField] private Transform visualCaliperFR;
        [SerializeField] private Transform visualCaliperRL;
        [SerializeField] private Transform visualCaliperRR;

        public CarSpecSO Spec => spec;
        public CarBrandConfigSO BrandConfig => brandConfig;
        public CarPhysicsState State => _state;
        public Rigidbody Rb => _rb;
        public WheelCollider[] Wheels => _wheels;
        public float ScrapeIntensity => _scrapeIntensity;

        public struct WheelTelemetry
        {
            public bool Grounded;
            public Vector3 HitPoint;
            public Vector3 HitNormal;
            public float ForwardSlip;
            public float SidewaysSlip;
            public float WheelRpm;
            public SurfaceType Surface;
        }

        public event System.Action<float, Vector3> OnImpact;
        public event System.Action<float, Vector3, Vector3> OnCollisionImpact;
        public event System.Action<int, int> OnGearChanged;
        public event System.Action<EngineState, EngineState> OnEngineStateChanged;
        public event System.Action OnWaterSplash;
        public event System.Action OnCarReset;

        public EngineState EngineState => _engineState;
        public bool IsEngineRunning => _engineState == EngineState.Running;
        public float EngineStateElapsed => _engineStateTimer;
        public float EngineStartDuration => _engineStartDuration;
        public float EngineStopDuration => _engineStopDuration;

        private Rigidbody _rb;
        private readonly CarDrivetrain _drivetrain = new CarDrivetrain();
        private CarPhysicsState _state;

        private WheelCollider[] _wheels;
        private Transform[] _visualWheels;
        private Transform[] _visualCalipers;
        private Collider[] _ownColliders;

        private float _currentSteerInput;
        private float _currentSteerAngle;
        private float _flipTimer;
        private float _wheelbase = 2.929f;
        private Vector3 _initialSpawnPos;
        private Quaternion _initialSpawnRot;
        private bool _forceWetSurface;
        private readonly SurfaceType[] _wheelSurfaces = new SurfaceType[4];
        private readonly WheelTelemetry[] _wheelTelemetry = new WheelTelemetry[4];
        private readonly WheelHit[] _hitsBuffer = new WheelHit[4];
        private readonly bool[] _groundedBuffer = new bool[4];
        private int _lastGearIndex = 1;
        private float _scrapeIntensity;
        private float _scrapeTimer;
        private EngineState _engineState = EngineState.Off;
        private float _engineStateTimer;
        private float _engineStartDuration = 1.58f;
        private float _engineStopDuration = 1.16f;
        private float _suppressGearEventsTimer = 0.6f;

        public WheelTelemetry GetWheelTelemetry(int index)
        {
            if (index < 0 || index >= 4) return default;
            return _wheelTelemetry[index];
        }

        public void NotifyWaterSplash()
        {
            OnWaterSplash?.Invoke();
        }

        public bool ForceWetSurface
        {
            get => _forceWetSurface;
            set => _forceWetSurface = value;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            if (inputReader == null) inputReader = GetComponent<CarInputReader>();

            _wheels = new[] { wheelFL, wheelFR, wheelRL, wheelRR };
            _visualWheels = new[] { visualWheelFL, visualWheelFR, visualWheelRL, visualWheelRR };
            _visualCalipers = new[] { visualCaliperFL, visualCaliperFR, visualCaliperRL, visualCaliperRR };
            _ownColliders = GetComponentsInChildren<Collider>(true);

            _initialSpawnPos = transform.position;
            _initialSpawnRot = transform.rotation;

            ApplyStaticConfiguration();
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnResetPressed += HandleQuickReset;
                inputReader.OnEngineToggle += RequestEngineToggle;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnResetPressed -= HandleQuickReset;
                inputReader.OnEngineToggle -= RequestEngineToggle;
            }
        }

        private void Start()
        {
            // Engine starts automatically when the game begins (Off -> Starting -> Running).
            _suppressGearEventsTimer = 0.6f;
            if (_engineState == EngineState.Off)
            {
                SetEngineState(EngineState.Starting);
            }
        }

        public void ConfigureEngineDurations(float startDurationSeconds, float stopDurationSeconds)
        {
            _engineStartDuration = Mathf.Max(0.15f, startDurationSeconds);
            _engineStopDuration = Mathf.Max(0.15f, stopDurationSeconds);
        }

        public void RequestEngineToggle()
        {
            if (Time.timeScale <= 0f) return;
            if (_engineState == EngineState.Off)
            {
                SetEngineState(EngineState.Starting);
            }
            else if (_engineState == EngineState.Running)
            {
                SetEngineState(EngineState.Stopping);
            }
            // Ignore input while Starting or Stopping so clips never overlap or corrupt state.
        }

        private void SetEngineState(EngineState next)
        {
            if (_engineState == next) return;
            EngineState prev = _engineState;
            _engineState = next;
            _engineStateTimer = 0f;
            _state.EngineState = next;
            OnEngineStateChanged?.Invoke(prev, next);
        }

        private void HandleQuickReset()
        {
            ResetTo(_initialSpawnPos, _initialSpawnRot);
        }

        public void SetSpawnPoint(Vector3 pos, Quaternion rot)
        {
            _initialSpawnPos = pos;
            _initialSpawnRot = rot;
        }

        public void ApplyStaticConfiguration()
        {
            if (spec == null || _rb == null) return;

            _rb.mass = spec.MassKg;
            _rb.centerOfMass = spec.CenterOfMassOffset;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0.08f;

            if (wheelFL != null && wheelRL != null)
            {
                _wheelbase = Mathf.Max(1.5f, Mathf.Abs(wheelFL.transform.localPosition.z - wheelRL.transform.localPosition.z));
            }

            for (int i = 0; i < 4; i++)
            {
                var wc = _wheels[i];
                if (wc == null) continue;
                bool isFront = i < 2;

                wc.mass = spec.WheelMass;
                wc.radius = spec.WheelRadius;
                wc.suspensionDistance = spec.SuspensionDistance;

                var spring = wc.suspensionSpring;
                spring.spring = isFront ? spec.FrontSpring : spec.RearSpring;
                spring.damper = isFront ? spec.FrontDamper : spec.RearDamper;
                spring.targetPosition = spec.SuspensionTargetPosition;
                wc.suspensionSpring = spring;

                wc.forwardFriction = (isFront ? spec.FrontForwardFriction : spec.RearForwardFriction).ToUnityCurve(1f);
                wc.sidewaysFriction = (isFront ? spec.FrontSidewaysFriction : spec.RearSidewaysFriction).ToUnityCurve(1f);

                wc.ConfigureVehicleSubsteps(
                    spec.SubstepSpeedThreshold,
                    spec.SubstepsBelowThreshold,
                    spec.SubstepsAboveThreshold
                );
            }
        }

        private void FixedUpdate()
        {
            if (spec == null || _rb == null || _wheels == null) return;

            float dt = Time.fixedDeltaTime;
            float throttleIn = inputReader != null ? inputReader.Throttle : 0f;
            float brakeIn = inputReader != null ? inputReader.Brake : 0f;
            float rawSteer = inputReader != null ? inputReader.RawSteer : 0f;
            bool handbrake = inputReader != null && inputReader.Handbrake;

            float forwardSpeedMs = Vector3.Dot(_rb.linearVelocity, transform.forward);
            float forwardKmh = forwardSpeedMs * 3.6f;
            float speedKmh = _rb.linearVelocity.magnitude * 3.6f;

            // 1. Arcade speed-sensitive front-wheel steering (no 0.8 g cap, no rear-wheel steering)
            bool usingGamepad = inputReader != null && inputReader.IsUsingGamepadSteering;
            if (usingGamepad)
            {
                float dz = Mathf.Clamp(spec.GamepadSteerDeadzone, 0f, 0.35f);
                float absRaw = Mathf.Abs(rawSteer);
                float shapedRaw = absRaw <= dz ? 0f : Mathf.Sign(rawSteer) * ((absRaw - dz) / Mathf.Max(0.01f, 1f - dz));
                float smoothAlpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.005f, spec.GamepadSteerSmoothTime));
                _currentSteerInput = Mathf.Lerp(_currentSteerInput, shapedRaw, smoothAlpha);
            }
            else
            {
                float steerRateNorm = Mathf.Clamp01(speedKmh / Mathf.Max(1f, spec.SteerRateHighSpeedRefKmh));
                float turnInRate = Mathf.Lerp(spec.SteerRateLowSpeed, spec.SteerRateHighSpeed, steerRateNorm);
                float returnRate = spec.SteerReturnRate;

                if (Mathf.Abs(rawSteer) < 0.01f)
                {
                    _currentSteerInput = Mathf.MoveTowards(_currentSteerInput, 0f, returnRate * dt);
                }
                else if (rawSteer * _currentSteerInput < -0.0001f)
                {
                    // Quick, smooth A <-> D direction reversal passing cleanly through centre
                    float distToCenter = Mathf.Abs(_currentSteerInput);
                    float maxReturnStep = returnRate * dt;
                    if (maxReturnStep >= distToCenter)
                    {
                        float remainDt = dt - (distToCenter / Mathf.Max(0.01f, returnRate));
                        _currentSteerInput = Mathf.MoveTowards(0f, rawSteer, turnInRate * remainDt);
                    }
                    else
                    {
                        _currentSteerInput = Mathf.MoveTowards(_currentSteerInput, 0f, maxReturnStep);
                    }
                }
                else
                {
                    _currentSteerInput = Mathf.MoveTowards(_currentSteerInput, rawSteer, turnInRate * dt);
                }
            }

            float steerAngleNorm = Mathf.Clamp01(speedKmh / Mathf.Max(1f, spec.HighSpeedSteerRefKmh));
            float maxAngle = spec.MaxSteerAngleLowSpeed * spec.SteerAngleVsSpeedNorm.Evaluate(steerAngleNorm);
            maxAngle = Mathf.Max(maxAngle, spec.MinSteerAngleHighSpeed);
            _currentSteerAngle = _currentSteerInput * maxAngle;

            if (wheelFL != null) wheelFL.steerAngle = _currentSteerAngle;
            if (wheelFR != null) wheelFR.steerAngle = _currentSteerAngle;
            if (wheelRL != null) wheelRL.steerAngle = 0f;
            if (wheelRR != null) wheelRR.steerAngle = 0f;

            // 2. Sample ground hits, surface types, slips & average wheel RPM
            float avgWheelRpm = 0f;
            int groundedCount = 0;
            float maxFwdSlip = 0f;
            float maxSideSlip = 0f;
            float avgRollRes = 0f;
            float avgDragFactor = 0f;
            var hits = _hitsBuffer;
            var grounded = _groundedBuffer;

            for (int i = 0; i < 4; i++)
            {
                var wc = _wheels[i];
                if (wc == null) continue;
                bool isFront = i < 2;

                grounded[i] = wc.GetGroundHit(out hits[i]);
                SurfaceType surf = SurfaceType.Road;

                if (grounded[i])
                {
                    groundedCount++;
                    avgWheelRpm += wc.rpm;
                    float fs = Mathf.Abs(hits[i].forwardSlip);
                    float ss = Mathf.Abs(hits[i].sidewaysSlip);
                    if (fs > maxFwdSlip) maxFwdSlip = fs;
                    if (ss > maxSideSlip) maxSideSlip = ss;

                    if (hits[i].collider != null)
                    {
                        var tag = hits[i].collider.GetComponentInParent<SurfaceTag>();
                        if (tag != null) surf = tag.SurfaceType;
                    }
                    if (_forceWetSurface && surf == SurfaceType.Road)
                        surf = SurfaceType.WetRoad;

                    _wheelTelemetry[i] = new WheelTelemetry
                    {
                        Grounded = true,
                        HitPoint = hits[i].point,
                        HitNormal = hits[i].normal,
                        ForwardSlip = hits[i].forwardSlip,
                        SidewaysSlip = hits[i].sidewaysSlip,
                        WheelRpm = wc.rpm,
                        Surface = surf
                    };
                }
                else
                {
                    if (_forceWetSurface) surf = SurfaceType.WetRoad;
                    _wheelTelemetry[i] = new WheelTelemetry
                    {
                        Grounded = false,
                        Surface = surf
                    };
                }

                _wheelSurfaces[i] = surf;
                var sg = surfaceGrips != null ? surfaceGrips.Get(surf) : default;
                float fwdMul = surfaceGrips != null ? sg.ForwardGripMultiplier : 1f;
                float sideMul = surfaceGrips != null ? sg.SidewaysGripMultiplier : 1f;
                avgRollRes += surfaceGrips != null ? sg.RollingResistance : 0.012f;
                avgDragFactor += surfaceGrips != null ? sg.DragFactor : 0f;

                // Apply dynamic per-wheel surface friction curves
                wc.forwardFriction = (isFront ? spec.FrontForwardFriction : spec.RearForwardFriction).ToUnityCurve(fwdMul);
                wc.sidewaysFriction = (isFront ? spec.FrontSidewaysFriction : spec.RearSidewaysFriction).ToUnityCurve(sideMul);
            }

            if (groundedCount > 0) avgWheelRpm /= groundedCount;
            avgRollRes *= 0.25f;
            avgDragFactor *= 0.25f;

            // 3. Engine start/stop state machine & Drivetrain (8-speed auto, torque curve, reverse interlock, governors)
            if (_suppressGearEventsTimer > 0f) _suppressGearEventsTimer -= dt;
            if (_engineState == EngineState.Starting)
            {
                _engineStateTimer += dt;
                if (_engineStateTimer >= _engineStartDuration)
                {
                    SetEngineState(EngineState.Running);
                }
            }
            else if (_engineState == EngineState.Stopping)
            {
                _engineStateTimer += dt;
                if (_engineStateTimer >= _engineStopDuration)
                {
                    SetEngineState(EngineState.Off);
                }
            }

            bool engineRunning = _engineState == EngineState.Running;

            _drivetrain.Step(
                spec,
                dt,
                throttleIn,
                brakeIn,
                forwardSpeedMs,
                avgWheelRpm,
                out float motorThrottle,
                out float serviceBrake,
                out float totalWheelTorque,
                out bool isEngineBraking,
                engineRunning
            );

            // 4. Parking hold (prevents shaking/creeping when stopped, including on slopes)
            bool shouldParkHold = motorThrottle < 0.05f && serviceBrake < 0.05f && !handbrake && speedKmh < spec.ParkHoldSpeedKmh;

            // 5. Traction Control (TCS) — ease off during normal turns so corner exits stay lively
            bool tcsActive = false;
            float tcsScale = 1f;
            if (spec.EnableTcs && motorThrottle > 0.1f && groundedCount > 0 && !isEngineBraking && maxFwdSlip > spec.TcsSlipThreshold)
            {
                tcsActive = true;
                float excess = Mathf.Clamp01((maxFwdSlip - spec.TcsSlipThreshold) / 0.35f);
                float turnEase = Mathf.Lerp(1f, 0.35f, Mathf.Abs(_currentSteerInput));
                tcsScale = Mathf.Lerp(1f, 1f - (spec.TcsCutStrength * turnEase), excess);
            }
            totalWheelTorque *= tcsScale;

            // 6. AWD torque split (quattro 40/60) & Service Brakes + ABS
            bool absActive = false;
            float frontTorqueEach = totalWheelTorque * spec.FrontTorqueShare * 0.5f;
            float rearTorqueEach = totalWheelTorque * spec.RearTorqueShare * 0.5f;

            float frontBrakeBase = serviceBrake * spec.MaxBrakeTorquePerAxle * spec.FrontBrakeBias;
            float rearBrakeBase = serviceBrake * spec.MaxBrakeTorquePerAxle * (1f - spec.FrontBrakeBias);

            float[] brakeTorques =
            {
                frontBrakeBase,
                frontBrakeBase,
                rearBrakeBase,
                rearBrakeBase
            };

            if (handbrake)
            {
                brakeTorques[2] = Mathf.Max(brakeTorques[2], spec.HandbrakeTorqueRear);
                brakeTorques[3] = Mathf.Max(brakeTorques[3], spec.HandbrakeTorqueRear);
            }

            if (spec.EnableAbs && serviceBrake > 0.1f && speedKmh > spec.AbsMinSpeedKmh)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (grounded[i] && Mathf.Abs(hits[i].forwardSlip) > spec.AbsSlipThreshold)
                    {
                        brakeTorques[i] *= spec.AbsReleaseFactor;
                        absActive = true;
                    }
                }
            }

            // 7. ESP (Electronic Stability Program) — original HEAD formula, gentler during normal arcade turns
            bool espActive = false;
            float yawRate = _rb.angularVelocity.y;
            if (spec.EnableEsp && speedKmh > spec.EspMinSpeedKmh && groundedCount >= 3 && !handbrake)
            {
                float steerRad = _currentSteerAngle * Mathf.Deg2Rad;
                float expectedYaw = (forwardSpeedMs / _wheelbase) * Mathf.Tan(steerRad);
                float yawError = yawRate - expectedYaw;

                if (Mathf.Abs(yawError) > spec.EspYawErrorThreshold)
                {
                    float factor = Mathf.Clamp01((Mathf.Abs(yawError) - spec.EspYawErrorThreshold) / 1.0f);
                    float espTorque = spec.EspBrakeStrength * factor;

                    // Oversteer correction: brake outside front wheel
                    bool turningRight = _currentSteerAngle > 0.5f;
                    bool oversteering = (turningRight && yawError > 0f) || (!turningRight && yawError < 0f);
                    if (oversteering)
                    {
                        espActive = true;
                        if (yawError > 0f) brakeTorques[0] += espTorque; // FL
                        else brakeTorques[1] += espTorque;               // FR
                    }
                    else if (Mathf.Abs(_currentSteerInput) < 0.25f)
                    {
                        // Mild understeer correction only when nearly straight (don't fight normal turns)
                        espActive = true;
                        if (turningRight) brakeTorques[3] += espTorque * 0.2f;  // RR
                        else brakeTorques[2] += espTorque * 0.2f;               // RL
                    }
                }
            }

            // Apply torques to WheelColliders
            for (int i = 0; i < 4; i++)
            {
                var wc = _wheels[i];
                if (wc == null) continue;
                bool isFront = i < 2;

                if (shouldParkHold)
                {
                    wc.motorTorque = 0f;
                    wc.brakeTorque = spec.ParkHoldBrakeTorque;
                }
                else
                {
                    // Cut drive torque to rear wheels during handbrake for crisp tail slide
                    float drive = isFront ? frontTorqueEach : (handbrake ? 0f : rearTorqueEach);
                    wc.motorTorque = drive;
                    wc.brakeTorque = brakeTorques[i];
                }
            }

            if (shouldParkHold && groundedCount >= 3)
            {
                _rb.linearVelocity = Vector3.MoveTowards(_rb.linearVelocity, Vector3.zero, 2.5f * dt);
                _rb.angularVelocity = Vector3.MoveTowards(_rb.angularVelocity, Vector3.zero, 4f * dt);
            }

            // 8. Front & rear Anti-Roll Bars
            ApplyAntiRollBar(wheelFL, wheelFR, spec.FrontAntiRoll);
            ApplyAntiRollBar(wheelRL, wheelRR, spec.RearAntiRoll);

            // 8b. Mild arcade yaw & grip assist while steering (prevents front-tyre washout without spinning; off on handbrake)
            if (spec.EnableArcadeTurnAssist && !handbrake && groundedCount >= 3 && speedKmh > spec.ArcadeAssistMinSpeedKmh)
            {
                float absSteer = Mathf.Abs(_currentSteerInput);
                if (absSteer > 0.02f)
                {
                    float dirSign = forwardSpeedMs >= -0.5f ? 1f : -1f;
                    float yawSpeedNorm = Mathf.Clamp01(speedKmh / Mathf.Max(1f, spec.ArcadeYawSpeedRefKmh));
                    float maxYaw = Mathf.Lerp(spec.ArcadeMaxYawRateLowSpeed, spec.ArcadeMaxYawRateHighSpeed, yawSpeedNorm);
                    float targetYaw = _currentSteerInput * maxYaw * dirSign;

                    // Gently assist yaw rate toward target without pushing beyond maxYaw
                    Vector3 angVel = _rb.angularVelocity;
                    float yawBlend = 1f - Mathf.Exp(-spec.ArcadeYawAssistStrength * absSteer * dt);
                    angVel.y = Mathf.Lerp(angVel.y, targetYaw, yawBlend);
                    _rb.angularVelocity = angVel;

                    // Gently redirect horizontal velocity toward car heading to stop front tyres plowing wide
                    Vector3 vel = _rb.linearVelocity;
                    Vector3 flatVel = new Vector3(vel.x, 0f, vel.z);
                    float flatSpeed = flatVel.magnitude;
                    if (flatSpeed > 2f)
                    {
                        Vector3 desiredDir = Vector3.ProjectOnPlane(transform.forward * dirSign, Vector3.up).normalized;
                        float gripBlend = 1f - Mathf.Exp(-spec.ArcadeGripAssistStrength * absSteer * dt);
                        Vector3 redirected = Vector3.RotateTowards(flatVel.normalized, desiredDir, gripBlend * 0.45f, 0f) * flatSpeed;
                        _rb.linearVelocity = new Vector3(redirected.x, vel.y, redirected.z);
                    }
                }
            }

            // 9. Aerodynamics (drag + downforce) & surface rolling resistance
            float vSq = _rb.linearVelocity.sqrMagnitude;
            if (vSq > 0.01f)
            {
                float v = Mathf.Sqrt(vSq);
                float dragMag = 0.5f * spec.AirDensity * spec.DragCoefficient * spec.FrontalAreaSqM * vSq;
                float rollMag = avgRollRes * spec.MassKg * 9.81f + avgDragFactor * v * 25f;
                Vector3 resistForce = -_rb.linearVelocity.normalized * (dragMag + (groundedCount > 0 ? rollMag : 0f));
                _rb.AddForce(resistForce, ForceMode.Force);

                float downforce = 0.5f * spec.AirDensity * spec.DownforceCoefficient * spec.FrontalAreaSqM * vSq;
                if (downforce > 0.1f)
                {
                    Vector3 frontPt = transform.TransformPoint(new Vector3(0f, 0.2f, _wheelbase * 0.5f));
                    Vector3 rearPt = transform.TransformPoint(new Vector3(0f, 0.2f, -_wheelbase * 0.5f));
                    _rb.AddForceAtPosition(-transform.up * (downforce * spec.FrontDownforceShare), frontPt, ForceMode.Force);
                    _rb.AddForceAtPosition(-transform.up * (downforce * (1f - spec.FrontDownforceShare)), rearPt, ForceMode.Force);
                }
            }

            // 10. Flip / On-Side Auto-Recovery (3 seconds)
            float tiltAngle = Vector3.Angle(transform.up, Vector3.up);
            bool isFlipped = tiltAngle > spec.FlipAngleThresholdDeg;
            if (isFlipped)
            {
                _flipTimer += dt;
                if (_flipTimer >= spec.FlipRecoverDelaySeconds)
                {
                    RecoverUpright();
                }
            }
            else
            {
                _flipTimer = 0f;
            }

            // 11. Update telemetry snapshot
            if (_drivetrain.GearIndex != _lastGearIndex)
            {
                int prev = _lastGearIndex;
                _lastGearIndex = _drivetrain.GearIndex;
                if (engineRunning && _suppressGearEventsTimer <= 0f)
                {
                    OnGearChanged?.Invoke(prev, _lastGearIndex);
                }
            }

            if (_scrapeTimer > 0f)
            {
                _scrapeTimer -= dt;
                if (_scrapeTimer <= 0f) _scrapeIntensity = 0f;
            }

            _state.SpeedKmh = speedKmh;
            _state.ForwardSpeedMs = forwardSpeedMs;
            _state.ForwardSpeedKmh = forwardKmh;
            _state.Rpm = _drivetrain.EngineRpm;
            _state.NormalizedRpm = Mathf.InverseLerp(spec.IdleRpm, spec.MaxRpm, _drivetrain.EngineRpm);
            _state.Mode = _drivetrain.Mode;
            _state.EngineState = _engineState;
            _state.GearIndex = _drivetrain.GearIndex;
            _state.GearLabel = _drivetrain.GetGearLabel();
            _state.IsShifting = _drivetrain.IsShifting;
            _state.IsReversing = _drivetrain.Mode == DriveMode.Reverse && forwardKmh < -0.5f;
            _state.IsBraking = serviceBrake > 0.05f || handbrake;

            _state.ThrottleInput = motorThrottle;
            _state.BrakeInput = serviceBrake;
            _state.SteerInput = _currentSteerInput;
            _state.SteerAngleDeg = _currentSteerAngle;
            _state.HandbrakeActive = handbrake;

            _state.IsAbsActive = absActive;
            _state.IsTcsActive = tcsActive;
            _state.IsEspActive = espActive;

            _state.MaxForwardSlip = maxFwdSlip;
            _state.MaxSidewaysSlip = maxSideSlip;
            _state.GroundedWheels = groundedCount;
            _state.PrimarySurface = GetPrimarySurface();
            _state.IsFlipped = isFlipped;
            _state.FlipTimer = _flipTimer;
            _state.YawRateDegPerSec = yawRate * Mathf.Rad2Deg;
        }

        private void LateUpdate()
        {
            SyncVisualWheelsAndCalipers();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < 1.8f) return;
            Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Vector3 hitNormal = collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.forward;
            OnImpact?.Invoke(speed, hitPt);
            OnCollisionImpact?.Invoke(speed, hitPt, hitNormal);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (collision == null || collision.contactCount == 0) return;
            // Detect sustained wall/barrier scraping (horizontal normal relative to up vector)
            Vector3 normal = collision.GetContact(0).normal;
            if (Mathf.Abs(Vector3.Dot(normal, Vector3.up)) < 0.55f && _rb != null)
            {
                float speedMs = _rb.linearVelocity.magnitude;
                if (speedMs > 1.5f)
                {
                    _scrapeIntensity = Mathf.Clamp01(speedMs / 25f);
                    _scrapeTimer = 0.12f;
                }
            }
        }

        private void OnCollisionExit(Collision collision)
        {
            _scrapeIntensity = 0f;
            _scrapeTimer = 0f;
        }

        private void ApplyAntiRollBar(WheelCollider left, WheelCollider right, float stiffness)
        {
            if (left == null || right == null || stiffness <= 0f) return;

            float travelL = 1f;
            float travelR = 1f;

            bool groundedL = left.GetGroundHit(out WheelHit hitL);
            if (groundedL)
                travelL = (-left.transform.InverseTransformPoint(hitL.point).y - left.radius) / left.suspensionDistance;

            bool groundedR = right.GetGroundHit(out WheelHit hitR);
            if (groundedR)
                travelR = (-right.transform.InverseTransformPoint(hitR.point).y - right.radius) / right.suspensionDistance;

            float antiRollForce = (travelL - travelR) * stiffness;

            if (groundedL)
                _rb.AddForceAtPosition(left.transform.up * -antiRollForce, left.transform.position);
            if (groundedR)
                _rb.AddForceAtPosition(right.transform.up * antiRollForce, right.transform.position);
        }

        private void SyncVisualWheelsAndCalipers()
        {
            for (int i = 0; i < 4; i++)
            {
                var wc = _wheels[i];
                if (wc == null) continue;

                wc.GetWorldPose(out Vector3 pos, out Quaternion rot);

                if (_visualWheels != null && i < _visualWheels.Length && _visualWheels[i] != null)
                {
                    _visualWheels[i].position = pos;
                    _visualWheels[i].rotation = rot;
                }

                if (_visualCalipers != null && i < _visualCalipers.Length && _visualCalipers[i] != null)
                {
                    _visualCalipers[i].position = pos;
                    _visualCalipers[i].rotation = transform.rotation * Quaternion.Euler(0f, wc.steerAngle, 0f);
                }
            }
        }

        private SurfaceType GetPrimarySurface()
        {
            // Return the most frequent surface under the 4 wheels
            int[] counts = new int[4];
            for (int i = 0; i < 4; i++)
                counts[(int)_wheelSurfaces[i]]++;

            int best = 0;
            for (int i = 1; i < 4; i++)
                if (counts[i] > counts[best]) best = i;
            return (SurfaceType)best;
        }

        private void RecoverUpright()
        {
            Vector3 forwardProj = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forwardProj.sqrMagnitude < 0.01f) forwardProj = Vector3.forward;
            Quaternion targetRot = Quaternion.LookRotation(forwardProj.normalized, Vector3.up);

            Vector3 targetPos = transform.position + Vector3.up * 1.1f;
            if (!IsSpotClear(targetPos, targetRot))
            {
                // Spiral search for nearest unobstructed clear point
                float[] radii = { 2.5f, 5f, 8f, 12f };
                bool found = false;
                foreach (float r in radii)
                {
                    for (int a = 0; a < 8; a++)
                    {
                        float ang = a * (Mathf.PI * 2f / 8f);
                        Vector3 candidate = transform.position + new Vector3(Mathf.Cos(ang) * r, 1.4f, Mathf.Sin(ang) * r);
                        if (IsSpotClear(candidate, targetRot))
                        {
                            targetPos = candidate;
                            found = true;
                            break;
                        }
                    }
                    if (found) break;
                }
            }

            // Snap cleanly onto ground below targetPos
            if (Physics.Raycast(targetPos + Vector3.up * 2f, Vector3.down, out RaycastHit groundHit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!IsOwnCollider(groundHit.collider))
                    targetPos.y = groundHit.point.y + 0.15f;
            }

            ResetTo(targetPos, targetRot);
        }

        private bool IsSpotClear(Vector3 pos, Quaternion rot)
        {
            Vector3 halfExtents = new Vector3(1.1f, 0.7f, 2.4f);
            Collider[] hits = Physics.OverlapBox(pos + Vector3.up * 0.85f, halfExtents, rot, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (!IsOwnCollider(h)) return false;
            }
            return true;
        }

        private bool IsOwnCollider(Collider col)
        {
            if (_ownColliders == null || col == null) return false;
            for (int i = 0; i < _ownColliders.Length; i++)
                if (_ownColliders[i] == col) return true;
            return false;
        }

        public void ResetTo(Vector3 position, Quaternion rotation)
        {
            _flipTimer = 0f;
            _currentSteerInput = 0f;
            _currentSteerAngle = 0f;
            _drivetrain.Reset(spec);

            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            _rb.position = position;
            _rb.rotation = rotation;
            Physics.SyncTransforms();

            for (int i = 0; i < 4; i++)
            {
                var wc = _wheels[i];
                if (wc == null) continue;
                wc.motorTorque = 0f;
                wc.brakeTorque = 0f;
                wc.steerAngle = 0f;
            }

            // Immediately sync telemetry state so UI never shows stale gear (e.g. "R") right after Reset.
            // Reset leaves the car in a clean, playable state with engine running.
            _lastGearIndex = 1;
            _scrapeIntensity = 0f;
            _scrapeTimer = 0f;
            _suppressGearEventsTimer = 0.5f;
            _engineStateTimer = 0f;
            _engineState = EngineState.Running;
            _state = new CarPhysicsState
            {
                Mode = DriveMode.Drive,
                EngineState = EngineState.Running,
                GearIndex = 1,
                GearLabel = "D1",
                Rpm = spec != null ? spec.IdleRpm : 800f,
                GroundedWheels = 4,
                PrimarySurface = SurfaceType.Road
            };
            OnCarReset?.Invoke();
        }
    }
}
