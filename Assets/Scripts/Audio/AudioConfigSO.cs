using UnityEngine;

namespace Overdrive.Audio
{
    /// <summary>
    /// Centralized audio clip assignments and tuning parameters for Overdrive.
    /// All volumes are pre-balanced against the measured RMS loudness of the 13 WAV files in Assets/Audio/.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultAudioConfig", menuName = "Overdrive/Audio Config")]
    public class AudioConfigSO : ScriptableObject
    {
        [Header("Audio Clips (Assets/Audio/)")]
        [Tooltip("UI button click sound. Plays only on UI buttons, including while paused.")]
        public AudioClip buttonClickClip;
        [Tooltip("One-shot bump/thump when climbing kerbs, hitting bumps, or landing from small jumps.")]
        public AudioClip carBumpClip;
        [Tooltip("One-shot collision sound for solid obstacle/wall/tree/building impacts.")]
        public AudioClip carCrashClip;
        [Tooltip("Horn sound looped cleanly while H is held (plays even when engine is off).")]
        public AudioClip carHornClip;
        [Tooltip("High-RPM continuous engine loop (WAV RMS ~ -12.2 dB).")]
        public AudioClip engineHighRpmClip;
        [Tooltip("Idle continuous engine loop (WAV RMS ~ -24.6 dB).")]
        public AudioClip engineIdleClip;
        [Tooltip("Low/mid-RPM continuous engine loop (WAV RMS ~ -20.7 dB).")]
        public AudioClip engineLowRpmClip;
        [Tooltip("One-shot engine crank/ignition sound on game start or pressing I from Off.")]
        public AudioClip engineStartClip;
        [Tooltip("One-shot engine shutdown sound when pressing I from Running.")]
        public AudioClip engineStopClip;
        [Tooltip("One-shot automatic gearbox shift sound.")]
        public AudioClip gearShiftClip;
        [Tooltip("Reverse gearbox whine loop while actually moving backward in Reverse.")]
        public AudioClip reverseWhineClip;
        [Tooltip("Continuous ambient road/wind noise loop (WAV RMS ~ -42.4 dB).")]
        public AudioClip roadWindNoiseClip;
        [Tooltip("Continuous tyre skid loop when tyres lose grip while grounded.")]
        public AudioClip tireSkidClip;

        [Header("UI Button Click (Effects Slider)")]
        [Tooltip("Base volume for button_click.wav multiplied by Effects slider.")]
        [Range(0f, 1f)] public float buttonClickVolume = 0.65f;

        [Header("Engine Start / Stop (Engine Slider)")]
        [Tooltip("Base volume for engine_start.wav multiplied by Engine slider.")]
        [Range(0f, 1f)] public float engineStartVolume = 0.95f;
        [Tooltip("Base volume for engine_stop.wav multiplied by Engine slider.")]
        [Range(0f, 1f)] public float engineStopVolume = 0.42f;
        [Tooltip("Seconds before engine_start.wav ends to begin fading in engine_idle.wav for a seamless handoff.")]
        [Range(0.05f, 0.8f)] public float startToIdleBlendLead = 0.35f;
        [Tooltip("Fade-out speed (1/s) applied to engine/reverse layers when stopping or turning off the engine.")]
        [Range(4f, 40f)] public float engineStopFadeOutRate = 18f;

        [Header("Engine RPM Layers (Engine Slider)")]
        [Tooltip("Base volume for engine_idle.wav (balanced against -24.6 dB RMS).")]
        [Range(0f, 1f)] public float engineIdleVolume = 0.92f;
        [Tooltip("Base volume for engine_low_rpm.wav (balanced against -20.7 dB RMS).")]
        [Range(0f, 1f)] public float engineLowVolume = 0.60f;
        [Tooltip("Base volume for engine_high_rpm.wav (balanced against -12.2 dB RMS).")]
        [Range(0f, 1f)] public float engineHighVolume = 0.28f;
        [Tooltip("Minimum engine volume multiplier when completely off throttle (coasting).")]
        [Range(0.4f, 1f)] public float throttleOffVolumeScale = 0.82f;
        [Tooltip("How much vehicle speed (vs. RPM) influences the idle/low/high crossfade blend (0 = pure RPM).")]
        [Range(0f, 0.4f)] public float engineSpeedBlendInfluence = 0.15f;
        [Tooltip("Speed (km/h) corresponding to full speed influence in the engine blend.")]
        public float engineBlendSpeedRefKmh = 260f;
        [Tooltip("Normalized blend (0..1) where idle finishes fading out.")]
        [Range(0.1f, 0.6f)] public float idleFadeOutEnd = 0.34f;
        [Tooltip("Normalized blend (0..1) where low-RPM layer begins fading in.")]
        [Range(0f, 0.4f)] public float lowFadeInStart = 0.10f;
        [Tooltip("Normalized blend (0..1) where low-RPM layer reaches peak before fading out.")]
        [Range(0.25f, 0.65f)] public float lowPeakBlend = 0.42f;
        [Tooltip("Normalized blend (0..1) where low-RPM layer finishes fading out.")]
        [Range(0.5f, 1f)] public float lowFadeOutEnd = 0.80f;
        [Tooltip("Normalized blend (0..1) where high-RPM layer begins fading in.")]
        [Range(0.3f, 0.8f)] public float highFadeInStart = 0.48f;
        [Tooltip("Normalized blend (0..1) where high-RPM layer reaches full strength.")]
        [Range(0.65f, 1f)] public float highFullBlend = 0.90f;
        [Tooltip("Pitch range for engine_idle.wav across RPM (X = min, Y = max).")]
        public Vector2 idlePitchRange = new Vector2(0.94f, 1.14f);
        [Tooltip("Pitch range for engine_low_rpm.wav across RPM (X = min, Y = max).")]
        public Vector2 lowPitchRange = new Vector2(0.82f, 1.24f);
        [Tooltip("Pitch range for engine_high_rpm.wav across RPM (X = min, Y = max).")]
        public Vector2 highPitchRange = new Vector2(0.85f, 1.20f);
        [Tooltip("Smoothing rate (1/s) for engine layer volume and pitch transitions.")]
        [Range(2f, 25f)] public float engineSmoothRate = 10f;
        [Tooltip("Crossfade duration (seconds) for seamless dual-voice looping of engine_idle.wav.")]
        [Range(0.02f, 0.4f)] public float engineIdleLoopCrossfade = 0.14f;
        [Tooltip("Crossfade duration (seconds) for seamless dual-voice looping of engine_low_rpm.wav.")]
        [Range(0.02f, 0.4f)] public float engineLowLoopCrossfade = 0.12f;
        [Tooltip("Crossfade duration (seconds) for seamless dual-voice looping of engine_high_rpm.wav.")]
        [Range(0.02f, 0.4f)] public float engineHighLoopCrossfade = 0.14f;

        [Header("Gear Shift (Engine Slider)")]
        [Tooltip("Base volume for gear_shift.wav (balanced against -27.3 dB RMS).")]
        [Range(0f, 1f)] public float gearShiftVolume = 0.85f;
        [Tooltip("Minimum seconds between gear shift one-shots to prevent stacking.")]
        [Range(0.1f, 1f)] public float gearShiftCooldown = 0.30f;
        [Tooltip("If true, also plays gear_shift.wav when engaging Reverse or returning from Reverse to Drive.")]
        public bool playShiftOnReverseEngage = false;
        [Tooltip("Seconds after game start during which gear_shift.wav is suppressed.")]
        [Range(0f, 2f)] public float gearShiftStartSuppressSeconds = 0.60f;
        [Tooltip("Seconds after car reset (R) during which gear_shift.wav is suppressed.")]
        [Range(0f, 2f)] public float gearShiftResetSuppressSeconds = 0.50f;

        [Header("Reverse Whine (Engine Slider)")]
        [Tooltip("Base volume for reverse_whine.wav (balanced against -13.2 dB RMS).")]
        [Range(0f, 1f)] public float reverseWhineVolume = 0.26f;
        [Tooltip("Minimum backward speed (km/h) before reverse_whine.wav starts playing.")]
        [Range(0.1f, 3f)] public float reverseMinSpeedKmh = 0.5f;
        [Tooltip("Backward speed (km/h) where reverse_whine.wav reaches full volume and pitch.")]
        public float reverseFullSpeedKmh = 40f;
        [Tooltip("Pitch range for reverse_whine.wav (X = min, Y = max).")]
        public Vector2 reversePitchRange = new Vector2(0.84f, 1.32f);
        [Tooltip("Fade-in / fade-out smoothing rate (1/s) for reverse_whine.wav.")]
        [Range(2f, 25f)] public float reverseFadeRate = 10f;
        [Tooltip("Crossfade duration (seconds) for seamless dual-voice looping of reverse_whine.wav.")]
        [Range(0.02f, 0.4f)] public float reverseLoopCrossfade = 0.14f;

        [Header("Car Horn (Effects Slider)")]
        [Tooltip("Base volume for car_horn.wav (balanced against -12.5 dB RMS).")]
        [Range(0f, 1f)] public float hornVolume = 0.45f;
        [Tooltip("Loop start point (seconds) inside car_horn.wav to skip the initial attack on repeats.")]
        [Range(0f, 0.3f)] public float hornLoopStartSeconds = 0.09f;
        [Tooltip("Loop end point (seconds) inside car_horn.wav to avoid the trailing release dip.")]
        [Range(0.2f, 0.53f)] public float hornLoopEndSeconds = 0.43f;
        [Tooltip("Crossfade duration (seconds) for seamless horn sustain looping while H is held.")]
        [Range(0.02f, 0.12f)] public float hornLoopCrossfade = 0.06f;
        [Tooltip("Fade-in rate (1/s) when pressing H.")]
        [Range(10f, 60f)] public float hornFadeInRate = 40f;
        [Tooltip("Fade-out rate (1/s) when releasing H to prevent clicks.")]
        [Range(8f, 40f)] public float hornFadeOutRate = 22f;

        [Header("Road Bumps & Kerbs (Effects Slider)")]
        [Tooltip("Base volume for car_bump.wav (balanced against -13.6 dB RMS).")]
        [Range(0f, 1f)] public float bumpVolume = 0.52f;
        [Tooltip("Minimum suspension compression jump (0..1) per fixed step on a grounded wheel to trigger a bump.")]
        [Range(0.03f, 0.4f)] public float bumpCompressionDeltaThreshold = 0.09f;
        [Tooltip("Minimum suspension compression velocity (1/s) to trigger a bump.")]
        [Range(1f, 10f)] public float bumpCompressionRateThreshold = 3.2f;
        [Tooltip("Minimum downward vertical speed (m/s) when a wheel lands from airborne to trigger a bump.")]
        [Range(0.4f, 6f)] public float bumpLandingSpeedThreshold = 1.1f;
        [Tooltip("Minimum vehicle speed (km/h) for curb/road bump detection.")]
        [Range(1f, 15f)] public float bumpMinSpeedKmh = 4.0f;
        [Tooltip("Cooldown (seconds) between car_bump.wav triggers.")]
        [Range(0.1f, 0.8f)] public float bumpCooldown = 0.22f;
        [Tooltip("Seconds after a crash during which bumps are suppressed so both do not fight.")]
        [Range(0f, 0.8f)] public float bumpSuppressAfterCrashSeconds = 0.25f;
        [Tooltip("Seconds after game start / reset during which settling bumps are ignored.")]
        [Range(0.1f, 1.5f)] public float bumpStartSuppressSeconds = 0.60f;
        [Tooltip("Random pitch jitter (+/-) for slight natural variation on bumps.")]
        [Range(0f, 0.15f)] public float bumpPitchVariation = 0.06f;

        [Header("Solid Collisions / Crash (Effects Slider)")]
        [Tooltip("Base volume for car_crash.wav (balanced against -18.5 dB RMS).")]
        [Range(0f, 1f)] public float crashVolume = 0.90f;
        [Tooltip("Minimum relative impact speed (m/s) to play car_crash.wav (~4.5 m/s = 16 km/h).")]
        [Range(1.5f, 12f)] public float crashMinSpeedMs = 4.5f;
        [Tooltip("Impact speed (m/s) at which car_crash.wav plays at full volume (~20 m/s = 72 km/h).")]
        [Range(10f, 40f)] public float crashFullSpeedMs = 20.0f;
        [Tooltip("Contacts more vertical than this Dot(normal, up) are treated as ground landings/bumps, not crashes.")]
        [Range(0.5f, 0.98f)] public float crashMaxUpNormalDot = 0.82f;
        [Tooltip("Minimum seconds between crash triggers so scraping a wall never spams crashes.")]
        [Range(0.15f, 1.0f)] public float crashCooldown = 0.35f;
        [Tooltip("Random pitch jitter (+/-) for slight natural variation on crashes.")]
        [Range(0f, 0.12f)] public float crashPitchVariation = 0.05f;

        [Header("Tyre Skid (Effects Slider)")]
        [Tooltip("Base volume for tire_skid.wav (balanced against -22.9 dB RMS).")]
        [Range(0f, 1f)] public float tireSkidVolume = 0.72f;
        [Tooltip("Minimum speed (km/h) before slip-based tyre skid plays.")]
        [Range(3f, 25f)] public float skidMinSpeedKmh = 10f;
        [Tooltip("Minimum speed (km/h) before handbrake skid plays.")]
        [Range(3f, 25f)] public float skidHandbrakeMinSpeedKmh = 12f;
        [Tooltip("Wheel slip magnitude (forward or sideways) where skid begins fading in.")]
        [Range(0.1f, 0.6f)] public float skidSlipThreshold = 0.25f;
        [Tooltip("Wheel slip magnitude where skid reaches full volume.")]
        [Range(0.4f, 1.5f)] public float skidFullSlip = 0.85f;
        [Tooltip("Minimum skid intensity while grounded handbrake is held above skidHandbrakeMinSpeedKmh.")]
        [Range(0.2f, 1f)] public float skidHandbrakeIntensity = 0.72f;
        [Tooltip("Pitch range for tire_skid.wav scaled by slip intensity (X = min, Y = max).")]
        public Vector2 skidPitchRange = new Vector2(0.90f, 1.12f);
        [Tooltip("Loop start (seconds) in tire_skid.wav to skip the initial loud chirp when sustaining a slide.")]
        [Range(0f, 0.3f)] public float skidLoopStartSeconds = 0.15f;
        [Tooltip("Loop end (seconds) in tire_skid.wav before clip tail.")]
        [Range(0.4f, 0.94f)] public float skidLoopEndSeconds = 0.86f;
        [Tooltip("Crossfade duration (seconds) for seamless dual-voice looping of tire_skid.wav.")]
        [Range(0.02f, 0.2f)] public float skidLoopCrossfade = 0.08f;
        [Tooltip("Fade-in rate (1/s) for tire_skid.wav.")]
        [Range(2f, 25f)] public float skidFadeInRate = 10f;
        [Tooltip("Fade-out rate (1/s) for tire_skid.wav.")]
        [Range(2f, 25f)] public float skidFadeOutRate = 8f;

        [Header("Road & Wind Noise (Ambient Slider)")]
        [Tooltip("Non-destructive runtime makeup gain for quiet road_wind_noise.wav (WAV peak is -24.4 dB; 4.0 = +12 dB -> -12.4 dB peak).")]
        [Range(1f, 10f)] public float roadWindMakeupGain = 4.0f;
        [Tooltip("Soft ambient volume when parked at 0 km/h (multiplied by Ambient slider).")]
        [Range(0f, 0.6f)] public float roadWindParkedVolume = 0.22f;
        [Tooltip("Full volume at or above roadWindFullSpeedKmh (multiplied by Ambient slider).")]
        [Range(0.1f, 1f)] public float roadWindMaxVolume = 0.95f;
        [Tooltip("Speed (km/h) in forward or reverse where road/wind noise reaches full volume.")]
        public float roadWindFullSpeedKmh = 280f;
        [Tooltip("Subtle pitch range across speed for road_wind_noise.wav (X = parked, Y = top speed).")]
        public Vector2 roadWindPitchRange = new Vector2(0.90f, 1.25f);
        [Tooltip("Loop start (seconds) in road_wind_noise.wav to skip the initial -52 dB fade-in.")]
        [Range(0f, 0.8f)] public float roadWindLoopStartSeconds = 0.35f;
        [Tooltip("Loop end (seconds) in road_wind_noise.wav before clip tail.")]
        [Range(1.5f, 3.04f)] public float roadWindLoopEndSeconds = 2.95f;
        [Tooltip("Crossfade duration (seconds) for seamless dual-voice looping of road_wind_noise.wav.")]
        [Range(0.05f, 0.5f)] public float roadWindLoopCrossfade = 0.25f;
        [Tooltip("Smoothing rate (1/s) for road/wind volume and pitch.")]
        [Range(1f, 15f)] public float roadWindSmoothRate = 6f;
    }
}
