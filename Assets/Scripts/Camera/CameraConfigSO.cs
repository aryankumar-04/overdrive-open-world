using UnityEngine;

namespace Overdrive.CameraSystem
{
    /// <summary>
    /// Holds all tunable chase camera, interior steering wheel, FOV, collision, and reverse-view settings.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultCameraConfig", menuName = "Overdrive/Camera Config")]
    public class CameraConfigSO : ScriptableObject
    {
        [Header("Chase Camera Position & Framing")]
        [Tooltip("Camera offset behind and above the car in chase view (metres).")]
        public Vector3 ChaseOffset = new Vector3(0f, 2.25f, -6.1f);
        [Tooltip("Look target offset relative to the car so the vehicle stays framed clearly.")]
        public Vector3 ChaseLookOffset = new Vector3(0f, 1.02f, 2.2f);
        [Tooltip("How fast the chase camera follows vertical height changes (frame-rate independent).")]
        public float VerticalFollowRate = 10f;

        [Header("Chase Camera Turn Damping")]
        [Tooltip("Seconds for the chase camera yaw to gently catch up to the car's heading (no snapping or overshoot).")]
        public float ChaseYawSmoothTime = 0.15f;
        [Tooltip("Maximum degrees the chase camera may lag behind the car so it stays clearly in view.")]
        public float ChaseMaxYawLagDeg = 20f;
        [Tooltip("How smoothly the camera rotates toward the look target (frame-rate independent).")]
        public float ChaseLookRotationRate = 15f;
        [Tooltip("Position jump (metres) that snaps the camera immediately on reset or respawn.")]
        public float ResetSnapDistance = 15f;

        [Header("Wall Anti-Clipping")]
        [Tooltip("SphereCast radius used to prevent clipping into walls.")]
        public float CollisionRadius = 0.35f;
        [Tooltip("Closest allowed distance to the car when pushed forward by a wall.")]
        public float MinWallDistance = 1.6f;
        [Tooltip("Minimum height above the road/ground below the camera.")]
        public float MinHeightAboveGround = 0.65f;

        [Header("Dynamic FOV")]
        [Tooltip("Chase camera field of view when stopped.")]
        public float BaseFov = 60f;
        [Tooltip("Chase camera field of view at FovSpeedRefKmh.")]
        public float MaxSpeedFov = 76f;
        [Tooltip("Speed (km/h) at which chase camera reaches MaxSpeedFov.")]
        public float FovSpeedRefKmh = 300f;
        [Tooltip("How smoothly FOV blends with speed (frame-rate independent).")]
        public float FovSmoothRate = 5f;
        [Tooltip("Fixed interior cockpit field of view.")]
        public float InteriorFov = 64f;

        [Header("Reverse View Hysteresis")]
        [Tooltip("Forward speed (km/h) below which chase cam starts switching to reverse view.")]
        public float ReverseEnterSpeedKmh = -3.0f;
        [Tooltip("Seconds in reverse below threshold before camera swings behind.")]
        public float ReverseEnterDelay = 0.35f;
        [Tooltip("Forward speed (km/h) above which chase cam starts returning to forward view.")]
        public float ReverseExitSpeedKmh = 1.0f;
        [Tooltip("Seconds above exit threshold before camera swings back forward.")]
        public float ReverseExitDelay = 0.25f;
        [Tooltip("Blend speed for the smooth 180-degree reverse camera swing.")]
        public float ReverseSwingSpeed = 2.8f;

        [Header("Interior Steering Wheel")]
        [Tooltip("How smoothly the interior steering wheel visual tracks front road wheel angle x steering ratio.")]
        public float SteeringWheelSmoothRate = 16f;
        [Tooltip("Maximum visual rotation angle (degrees each way) for the interior steering wheel mesh.")]
        public float SteeringWheelMaxVisualDeg = 450f;
        [Tooltip("Fallback steering ratio used if CarSpecSO is missing.")]
        public float FallbackSteeringRatio = 15.8f;

        [Header("Free View Orbit Camera")]
        [Tooltip("Fixed distance (metres) from the car orbit pivot in Free View (matches Chase framing).")]
        public float FreeOrbitDistance = 6.2f;
        [Tooltip("Pivot offset relative to the car root in Free View so the car stays well-framed from all angles.")]
        public Vector3 FreePivotOffset = new Vector3(0f, 1.15f, 0f);
        [Tooltip("Default resting pitch angle (degrees above horizon) used when recentering Free View.")]
        public float FreeDefaultPitchDeg = 10.2f;
        [Tooltip("Minimum allowed orbit pitch (degrees above horizon) so the camera stays above ground.")]
        public float FreePitchMinDeg = 5f;
        [Tooltip("Maximum allowed orbit pitch (degrees above horizon) so the camera cannot flip overhead.")]
        public float FreePitchMaxDeg = 65f;
        [Tooltip("Horizontal mouse orbit sensitivity (degrees per pixel of mouse delta).")]
        public float FreeMouseSensitivityX = 0.14f;
        [Tooltip("Vertical mouse orbit sensitivity (degrees per pixel of mouse delta).")]
        public float FreeMouseSensitivityY = 0.11f;
        [Tooltip("Gamepad right-stick horizontal orbit sensitivity (degrees per second).")]
        public float FreeGamepadSensitivityX = 140f;
        [Tooltip("Gamepad right-stick vertical orbit sensitivity (degrees per second).")]
        public float FreeGamepadSensitivityY = 100f;
        [Tooltip("If true, inverts vertical orbit direction for Free View.")]
        public bool FreeInvertY = false;
        [Tooltip("Smoothing time (seconds) for manual Free View yaw/pitch rotation (frame-rate independent).")]
        public float FreeRotationSmoothTime = 0.055f;
        [Tooltip("Minimum mouse delta magnitude (pixels) ignored as desk/sensor jitter.")]
        public float FreeMouseDeadzone = 0.75f;
        [Tooltip("Minimum gamepad right-stick magnitude ignored as stick drift.")]
        public float FreeGamepadDeadzone = 0.12f;
        [Tooltip("Speed (km/h) below which Free View does NOT auto-recenter so the player can inspect the car while parked.")]
        public float FreeRecenterSpeedThresholdKmh = 3.0f;
        [Tooltip("Idle time (seconds) without look input before Free View smoothly swings back behind the car while moving.")]
        public float FreeRecenterIdleDelay = 2.0f;
        [Tooltip("Smoothing time (seconds) for Free View auto-recentering yaw and pitch along the shortest angular path.")]
        public float FreeRecenterSmoothTime = 0.45f;
    }
}
