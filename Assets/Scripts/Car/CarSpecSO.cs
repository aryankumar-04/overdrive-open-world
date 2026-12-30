using UnityEngine;

namespace Overdrive.Car
{
    [System.Serializable]
    public struct WheelFrictionConfig
    {
        public float ExtremumSlip;
        public float ExtremumValue;
        public float AsymptoteSlip;
        public float AsymptoteValue;
        public float Stiffness;

        public WheelFrictionCurve ToUnityCurve(float gripMultiplier = 1f)
        {
            return new WheelFrictionCurve
            {
                extremumSlip = ExtremumSlip,
                extremumValue = ExtremumValue,
                asymptoteSlip = AsymptoteSlip,
                asymptoteValue = AsymptoteValue,
                stiffness = Stiffness * gripMultiplier
            };
        }
    }

    /// <summary>
    /// Holds all tunable vehicle physics, drivetrain, suspension, tyre, assist, aero, and test target values.
    /// Pre-configured to 2024 Audi RS6 Avant GT specs.
    /// </summary>
    [CreateAssetMenu(fileName = "RS6AvantGT_Spec", menuName = "Overdrive/Car Spec")]
    public class CarSpecSO : ScriptableObject
    {
        [Header("Mass & Chassis")]
        [Tooltip("Unladen curb weight in kg (2024 RS6 Avant GT without driver = 2075 kg)")]
        public float MassKg = 2075f;
        [Tooltip("Local centre of mass offset relative to car root (lower Y = less rollover)")]
        public Vector3 CenterOfMassOffset = new Vector3(0f, 0.36f, 0.14f);
        public float WheelRadius = 0.367f;
        public float WheelMass = 24f;

        [Header("Engine (630 PS / 850 Nm Twin-Turbo V8)")]
        public float IdleRpm = 800f;
        public float MaxRpm = 6800f;
        public float LaunchRpm = 3200f;
        [Tooltip("Torque curve: X = RPM, Y = Torque (Nm)")]
        public AnimationCurve TorqueCurve = DefaultTorqueCurve();
        [Range(0.5f, 1.0f)] public float DrivetrainEfficiency = 0.855f;
        [Tooltip("Engine braking torque scale when off throttle")]
        public float EngineBrakingTorqueNm = 240f;
        public float RpmRiseRate = 12f;
        public float RpmFallRate = 8f;

        [Header("Transmission (8-Speed Tiptronic Automatic)")]
        public float[] ForwardGearRatios = { 4.714f, 3.143f, 2.106f, 1.667f, 1.285f, 1.000f, 0.839f, 0.667f };
        public float ReverseGearRatio = 3.317f;
        public float FinalDriveRatio = 3.204f;
        public float ShiftDurationSeconds = 0.155f;
        [Tooltip("Min time between automatic gear shifts to stop gear hunting")]
        public float ShiftCooldownSeconds = 0.35f;
        public float UpshiftRpmHighThrottle = 6450f;
        public float UpshiftRpmLowThrottle = 3000f;
        public float DownshiftRpmNormal = 2000f;
        public float DownshiftRpmKickdown = 4100f;
        public float ReverseEngageMaxSpeedKmh = 2.0f;

        [Header("Speed Governors")]
        public float TopSpeedKmh = 305f;
        public float ReverseSpeedLimitKmh = 40f;
        [Tooltip("Soft cut band below governor limit (km/h)")]
        public float GovernorSoftBandKmh = 4.0f;

        [Header("AWD Torque Split (quattro)")]
        [Range(0f, 1f)] public float FrontTorqueShare = 0.40f;
        [Range(0f, 1f)] public float RearTorqueShare = 0.60f;

        [Header("Brakes & Handbrake")]
        public float MaxBrakeTorquePerAxle = 6200f;
        [Range(0.4f, 0.8f)] public float FrontBrakeBias = 0.62f;
        public float HandbrakeTorqueRear = 4800f;
        public float ParkHoldBrakeTorque = 5500f;
        public float ParkHoldSpeedKmh = 0.8f;

        [Header("Steering (Arcade Speed-Sensitive)")]
        [Tooltip("Maximum front wheel steering angle (degrees) at 0 km/h.")]
        public float MaxSteerAngleLowSpeed = 33f;
        [Tooltip("Minimum front wheel steering angle (degrees) at HighSpeedSteerRefKmh.")]
        public float MinSteerAngleHighSpeed = 5.5f;
        [Tooltip("Speed reference (km/h) for the normalized steering angle curve.")]
        public float HighSpeedSteerRefKmh = 305f;
        [Tooltip("Normalized front wheel angle vs speed (X = speed / HighSpeedSteerRefKmh, Y = angle / MaxSteerAngleLowSpeed). Default: 0->33, 50->27, 100->18, 150->12, 200->8.5, 305->5.5 deg.")]
        public AnimationCurve SteerAngleVsSpeedNorm = DefaultSteerAngleCurve();
        [Tooltip("Keyboard A/D steering rate (1/s) from centre to full at low speed (4.0 = 0.25 s).")]
        public float SteerRateLowSpeed = 4.0f;
        [Tooltip("Keyboard A/D steering rate (1/s) from centre to full at/above SteerRateHighSpeedRefKmh (2.5 = 0.40 s).")]
        public float SteerRateHighSpeed = 2.5f;
        [Tooltip("Speed (km/h) where keyboard turn-in reaches SteerRateHighSpeed.")]
        public float SteerRateHighSpeedRefKmh = 100f;
        [Tooltip("Keyboard steering return-to-centre rate (1/s) on release or reversing direction (5.56 = 0.18 s).")]
        public float SteerReturnRate = 5.56f;
        [Tooltip("Analogue gamepad stick deadzone before steering responds.")]
        [Range(0f, 0.3f)] public float GamepadSteerDeadzone = 0.08f;
        [Tooltip("Light smoothing time (seconds) for analogue gamepad steering input.")]
        public float GamepadSteerSmoothTime = 0.03f;

        [Header("Arcade Turning Assist")]
        [Tooltip("Enable mild arcade yaw & grip assist while steering so turns bite cleanly without washing out or spinning.")]
        public bool EnableArcadeTurnAssist = true;
        [Tooltip("Minimum speed (km/h) before arcade turn assist activates.")]
        public float ArcadeAssistMinSpeedKmh = 12f;
        [Tooltip("Mild yaw-rate assist strength pulling turn rate smoothly toward target (0 = off).")]
        public float ArcadeYawAssistStrength = 2.2f;
        [Tooltip("Mild velocity-redirect grip assist while steering to prevent front-tyre plow (0 = off).")]
        public float ArcadeGripAssistStrength = 1.6f;
        [Tooltip("Max assisted yaw rate (rad/s) at low speed (~1.75 rad/s = 100 deg/s).")]
        public float ArcadeMaxYawRateLowSpeed = 1.75f;
        [Tooltip("Max assisted yaw rate (rad/s) at high speed (~0.65 rad/s = 37 deg/s).")]
        public float ArcadeMaxYawRateHighSpeed = 0.65f;
        [Tooltip("Speed (km/h) where assisted max yaw rate reaches ArcadeMaxYawRateHighSpeed.")]
        public float ArcadeYawSpeedRefKmh = 220f;
        [Tooltip("Interior steering wheel degrees per degree of front road wheel angle.")]
        public float SteeringRatio = 15.8f;

        [Header("Suspension & Anti-Roll Bars")]
        public float SuspensionDistance = 0.22f;
        public float SuspensionTargetPosition = 0.50f;
        public float FrontSpring = 46000f;
        public float FrontDamper = 5800f;
        public float RearSpring = 48000f;
        public float RearDamper = 6100f;
        public float FrontAntiRoll = 26000f;
        public float RearAntiRoll = 22000f;

        [Header("Tyre Friction (Front / Rear Separate)")]
        public WheelFrictionConfig FrontForwardFriction = new WheelFrictionConfig
        {
            ExtremumSlip = 0.22f, ExtremumValue = 1.18f, AsymptoteSlip = 0.70f, AsymptoteValue = 0.90f, Stiffness = 1.38f
        };
        public WheelFrictionConfig RearForwardFriction = new WheelFrictionConfig
        {
            ExtremumSlip = 0.24f, ExtremumValue = 1.22f, AsymptoteSlip = 0.75f, AsymptoteValue = 0.92f, Stiffness = 1.42f
        };
        public WheelFrictionConfig FrontSidewaysFriction = new WheelFrictionConfig
        {
            ExtremumSlip = 0.22f, ExtremumValue = 1.16f, AsymptoteSlip = 0.60f, AsymptoteValue = 0.88f, Stiffness = 1.35f
        };
        public WheelFrictionConfig RearSidewaysFriction = new WheelFrictionConfig
        {
            ExtremumSlip = 0.24f, ExtremumValue = 1.20f, AsymptoteSlip = 0.65f, AsymptoteValue = 0.86f, Stiffness = 1.38f
        };

        [Header("Aerodynamics")]
        public float AirDensity = 1.225f;
        public float DragCoefficient = 0.35f;
        public float FrontalAreaSqM = 2.45f;
        [Tooltip("Downforce coefficient: F_down = 0.5 * rho * Cl * A * v^2")]
        public float DownforceCoefficient = 0.28f;
        [Range(0.2f, 0.8f)] public float FrontDownforceShare = 0.42f;

        [Header("Driver Assists (ABS / TCS / ESP)")]
        public bool EnableAbs = true;
        public float AbsSlipThreshold = 0.20f;
        public float AbsMinSpeedKmh = 12f;
        [Range(0.05f, 0.7f)] public float AbsReleaseFactor = 0.25f;

        public bool EnableTcs = true;
        public float TcsSlipThreshold = 0.24f;
        [Range(0.1f, 1.0f)] public float TcsCutStrength = 0.65f;

        public bool EnableEsp = true;
        public float EspYawErrorThreshold = 0.32f;
        public float EspBrakeStrength = 2800f;
        public float EspMinSpeedKmh = 25f;

        [Header("WheelCollider Stability Substeps")]
        public float SubstepSpeedThreshold = 5f;
        public int SubstepsBelowThreshold = 15;
        public int SubstepsAboveThreshold = 20;

        [Header("Flip Recovery")]
        public float FlipAngleThresholdDeg = 68f;
        public float FlipRecoverDelaySeconds = 3.0f;

        [Header("Performance Targets (Test Mode Pass/Fail)")]
        public float Target0To100Seconds = 3.3f;
        public float Target0To200Seconds = 11.5f;
        public float TargetTopSpeedKmh = 305.0f;
        public float TargetBrake100To0Meters = 33.0f;
        public float TargetReverseLimitKmh = 40.0f;
        public float TargetTolerancePercent = 5.0f;

        public static AnimationCurve DefaultTorqueCurve()
        {
            var curve = new AnimationCurve(
                new Keyframe(800f, 360f),
                new Keyframe(1500f, 640f),
                new Keyframe(2000f, 800f),
                new Keyframe(2300f, 850f),
                new Keyframe(3500f, 850f),
                new Keyframe(4500f, 850f),
                new Keyframe(5200f, 800f),
                new Keyframe(6000f, 738f),
                new Keyframe(6500f, 670f),
                new Keyframe(6800f, 590f),
                new Keyframe(7100f, 400f)
            );
            for (int i = 0; i < curve.length; i++)
                curve.SmoothTangents(i, 0f);
            return curve;
        }

        public static AnimationCurve DefaultSteerAngleCurve()
        {
            // Normalized to MaxSteerAngleLowSpeed = 33 deg, HighSpeedSteerRefKmh = 305 km/h:
            // 0: 33 deg, 50: 27 deg, 100: 18 deg, 150: 12 deg, 200: 8.5 deg, 305: 5.5 deg
            return new AnimationCurve(
                new Keyframe(0f, 1.0000f, 0f, -0.50f),
                new Keyframe(50f / 305f, 27f / 33f, -1.39f, -1.39f),
                new Keyframe(100f / 305f, 18f / 33f, -1.39f, -1.39f),
                new Keyframe(150f / 305f, 12f / 33f, -0.88f, -0.88f),
                new Keyframe(200f / 305f, 8.5f / 33f, -0.45f, -0.45f),
                new Keyframe(1f, 5.5f / 33f, 0f, 0f)
            );
        }
    }
}
