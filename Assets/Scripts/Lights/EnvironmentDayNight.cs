using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Overdrive.Lights
{
    public enum TimeOfDayMode
    {
        AutoCycle = 0,
        AlwaysDay = 1,
        AlwaysNight = 2
    }

    /// <summary>
    /// Smooth 20-minute continuous 24-hour Day/Night cycle with 3 modes:
    /// - AutoCycle (default): starts at 07:00 morning rising sun and cycles 24h in 20 real minutes.
    /// - AlwaysDay: smoothly transitions to and holds bright day (~11:00).
    /// - AlwaysNight: smoothly transitions to and holds night (~22:00).
    /// Switching back to AutoCycle continues from the time currently shown.
    /// Freezes cleanly while paused (Time.timeScale == 0). Never overrides L headlight choice.
    /// </summary>
    public class EnvironmentDayNight : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private DayNightConfigSO config;

        [Header("Scene References")]
        [SerializeField] private Light sunLight;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Material atmosphericSkyMaterial;
        [SerializeField] private Volume globalVolume;

        [Header("Fallback Defaults (used if config is unassigned)")]
        [SerializeField] private float fallbackCycleMinutes = 20f;
        [SerializeField] private float fallbackStartHour = 7.0f;

        public TimeOfDayMode Mode { get; private set; } = TimeOfDayMode.AutoCycle;
        public float TimeOfDayHours { get; private set; } = 7.0f;
        public bool IsNight { get; private set; }
        public float NightFactor { get; private set; }
        public float VolumetricBeamVisibility { get; private set; } = 0.25f;
        public DayNightConfigSO Config => config;

        private bool _isJumping;
        private float _jumpStartHour;
        private float _jumpTargetHour;
        private float _jumpElapsed;
        private float _jumpDuration = 1.2f;
        private float _envUpdateTimer;

        private SplitToning _splitToning;
        private ColorAdjustments _colorAdjustments;
        private VolumeProfile _cachedProfile;

        private static readonly int ZenithColorId = Shader.PropertyToID("_ZenithColor");
        private static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
        private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int SunDirId = Shader.PropertyToID("_SunDirection");
        private static readonly int CloudColorId = Shader.PropertyToID("_CloudColor");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        private static readonly int NightFactorId = Shader.PropertyToID("_NightFactor");
        private static readonly int MoonDirId = Shader.PropertyToID("_MoonDirection");

        private void Awake()
        {
            if (sunLight == null) sunLight = RenderSettings.sun;
            if (targetCamera == null) targetCamera = Camera.main;
            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();
            if (atmosphericSkyMaterial == null) atmosphericSkyMaterial = RenderSettings.skybox;

            TimeOfDayHours = config != null ? config.StartTimeHours : fallbackStartHour;
            ApplyTimeOfDay(TimeOfDayHours, forceGiUpdate: true);
        }

        private void Update()
        {
            // Time completely stops while the game is paused!
            float dt = Time.deltaTime;
            if (dt <= 0f || Time.timeScale <= 0f) return;

            if (_isJumping)
            {
                _jumpElapsed += dt;
                float u = Mathf.Clamp01(_jumpElapsed / Mathf.Max(0.1f, _jumpDuration));
                float smooth = u * u * (3f - 2f * u);
                float delta = Mathf.Repeat(_jumpTargetHour - _jumpStartHour + 12f, 24f) - 12f;
                TimeOfDayHours = Mathf.Repeat(_jumpStartHour + delta * smooth, 24f);
                if (u >= 1f)
                {
                    TimeOfDayHours = _jumpTargetHour;
                    _isJumping = false;
                }
            }
            else if (Mode == TimeOfDayMode.AutoCycle)
            {
                float cycleMin = config != null ? Mathf.Max(0.5f, config.CycleLengthMinutes) : fallbackCycleMinutes;
                float hoursPerSec = 24f / (cycleMin * 60f);
                TimeOfDayHours = Mathf.Repeat(TimeOfDayHours + hoursPerSec * dt, 24f);
            }

            _envUpdateTimer += dt;
            bool doGiUpdate = _envUpdateTimer >= 0.75f;
            if (doGiUpdate) _envUpdateTimer = 0f;

            ApplyTimeOfDay(TimeOfDayHours, doGiUpdate);
        }

        public void SetTimeOfDayMode(TimeOfDayMode newMode, bool immediate = false)
        {
            Mode = newMode;

            if (newMode == TimeOfDayMode.AutoCycle)
            {
                // Continue seamlessly from the exact time currently shown!
                _isJumping = false;
                ApplyTimeOfDay(TimeOfDayHours, immediate);
                return;
            }

            float targetHour = config != null
                ? (newMode == TimeOfDayMode.AlwaysNight ? config.ToggleNightHour : config.ToggleDayHour)
                : (newMode == TimeOfDayMode.AlwaysNight ? 22.0f : 11.0f);

            if (immediate || !Application.isPlaying)
            {
                TimeOfDayHours = targetHour;
                _isJumping = false;
                ApplyTimeOfDay(TimeOfDayHours, true);
                return;
            }

            _jumpStartHour = TimeOfDayHours;
            _jumpTargetHour = targetHour;
            _jumpElapsed = 0f;
            _jumpDuration = config != null ? config.ToggleTransitionSeconds : 1.2f;
            _isJumping = true;
        }

        public void ToggleDayNight()
        {
            SetTimeOfDayMode(IsNight ? TimeOfDayMode.AlwaysDay : TimeOfDayMode.AlwaysNight);
        }

        public void SetNight(bool isNight)
        {
            SetTimeOfDayMode(isNight ? TimeOfDayMode.AlwaysNight : TimeOfDayMode.AlwaysDay);
        }

        public void SetTimeOfDayImmediate(float hour0To24)
        {
            TimeOfDayHours = Mathf.Repeat(hour0To24, 24f);
            _isJumping = false;
            ApplyTimeOfDay(TimeOfDayHours, true);
        }

        public void SetVolume(Volume volume)
        {
            globalVolume = volume;
            _cachedProfile = null;
            _splitToning = null;
            _colorAdjustments = null;
        }

        public void ApplyEditorPreview()
        {
            if (sunLight == null) sunLight = RenderSettings.sun;
            if (targetCamera == null) targetCamera = Camera.main;
            if (atmosphericSkyMaterial != null) RenderSettings.skybox = atmosphericSkyMaterial;
            TimeOfDayHours = config != null ? config.StartTimeHours : fallbackStartHour;
            ApplyTimeOfDay(TimeOfDayHours, true);
        }

        private void ApplyTimeOfDay(float hours, bool forceGiUpdate)
        {
            float t = Mathf.Repeat(hours, 24f) / 24f;

            float nightFactor = config != null && config.NightFactor != null
                ? Mathf.Clamp01(config.NightFactor.Evaluate(t))
                : (hours < 5.5f || hours > 19.25f ? 1f : 0f);
            NightFactor = nightFactor;
            IsNight = nightFactor >= 0.5f;

            float azimuth = config != null ? config.SunAzimuthDeg : -36f;
            float dayAngleDeg = (hours - 6f) * 15f; // 0 at 6am, 90 at noon, 180 at 6pm
            float sunElevDeg = Mathf.Sin(dayAngleDeg * Mathf.Deg2Rad) * 60f;
            float moonElevDeg = -sunElevDeg;

            bool useMoon = sunElevDeg < -4f;
            float activeElev = useMoon ? Mathf.Clamp(moonElevDeg, 16f, 52f) : Mathf.Max(6f, sunElevDeg);
            float activeAzim = useMoon ? azimuth + 180f : azimuth + (dayAngleDeg - 90f) * 0.45f;

            Quaternion sunSkyRot = Quaternion.Euler(Mathf.Clamp(sunElevDeg, -55f, 80f), azimuth + (dayAngleDeg - 90f) * 0.45f, 0f);
            Vector3 toSun = -(sunSkyRot * Vector3.forward);
            Vector3 toMoon = -toSun;

            if (sunLight != null)
            {
                sunLight.transform.rotation = Quaternion.Euler(activeElev, activeAzim, 0f);
                sunLight.color = config != null && config.SunColor != null
                    ? config.SunColor.Evaluate(t)
                    : new Color(1f, 0.88f, 0.72f);
                sunLight.intensity = config != null && config.SunIntensity != null
                    ? config.SunIntensity.Evaluate(t)
                    : 1.45f;
            }

            if (atmosphericSkyMaterial != null)
            {
                if (RenderSettings.skybox != atmosphericSkyMaterial)
                    RenderSettings.skybox = atmosphericSkyMaterial;

                if (config != null)
                {
                    if (atmosphericSkyMaterial.HasProperty(ZenithColorId))
                        atmosphericSkyMaterial.SetColor(ZenithColorId, config.SkyZenithColor.Evaluate(t));
                    if (atmosphericSkyMaterial.HasProperty(HorizonColorId))
                        atmosphericSkyMaterial.SetColor(HorizonColorId, config.SkyHorizonColor.Evaluate(t));
                    if (atmosphericSkyMaterial.HasProperty(GroundColorId))
                        atmosphericSkyMaterial.SetColor(GroundColorId, config.SkyGroundColor.Evaluate(t));
                    if (atmosphericSkyMaterial.HasProperty(SunColorId))
                        atmosphericSkyMaterial.SetColor(SunColorId, config.SkySunGlowColor.Evaluate(t));
                    if (atmosphericSkyMaterial.HasProperty(CloudColorId))
                        atmosphericSkyMaterial.SetColor(CloudColorId, config.CloudColor.Evaluate(t));
                    if (atmosphericSkyMaterial.HasProperty(ExposureId))
                        atmosphericSkyMaterial.SetFloat(ExposureId, config.SkyExposure.Evaluate(t));
                }
                if (atmosphericSkyMaterial.HasProperty(SunDirId))
                    atmosphericSkyMaterial.SetVector(SunDirId, new Vector4(toSun.x, toSun.y, toSun.z, 0f));
                if (atmosphericSkyMaterial.HasProperty(MoonDirId))
                    atmosphericSkyMaterial.SetVector(MoonDirId, new Vector4(toMoon.x, toMoon.y, toMoon.z, 0f));
                if (atmosphericSkyMaterial.HasProperty(NightFactorId))
                    atmosphericSkyMaterial.SetFloat(NightFactorId, nightFactor);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;

            if (config != null)
            {
                RenderSettings.ambientSkyColor = config.AmbientSkyColor.Evaluate(t);
                RenderSettings.ambientEquatorColor = config.AmbientEquatorColor.Evaluate(t);
                RenderSettings.ambientGroundColor = config.AmbientGroundColor.Evaluate(t);
                RenderSettings.fogColor = config.FogColor.Evaluate(t);
                RenderSettings.fogStartDistance = config.FogStartDistance.Evaluate(t);
                RenderSettings.fogEndDistance = config.FogEndDistance.Evaluate(t);
                RenderSettings.reflectionIntensity = config.ReflectionIntensity.Evaluate(t);
                VolumetricBeamVisibility = Mathf.Clamp01(config.VolumetricBeamVisibility.Evaluate(t));
            }
            else
            {
                VolumetricBeamVisibility = IsNight ? 1f : 0.35f;
            }

            if (targetCamera != null)
            {
                targetCamera.clearFlags = CameraClearFlags.Skybox;
                targetCamera.backgroundColor = RenderSettings.fogColor;
            }

            ApplyVolumeGrade(t);

            if (forceGiUpdate)
                DynamicGI.UpdateEnvironment();
        }

        private void ApplyVolumeGrade(float t)
        {
            if (config == null || globalVolume == null) return;
            var prof = globalVolume.sharedProfile;
            if (prof == null) return;

            if (_cachedProfile != prof)
            {
                _cachedProfile = prof;
                prof.TryGet(out _splitToning);
                prof.TryGet(out _colorAdjustments);
            }

            if (_splitToning != null && _splitToning.active)
            {
                _splitToning.shadows.overrideState = true;
                _splitToning.highlights.overrideState = true;
                _splitToning.shadows.value = config.SplitToningShadows.Evaluate(t);
                _splitToning.highlights.value = config.SplitToningHighlights.Evaluate(t);
            }

            if (_colorAdjustments != null && _colorAdjustments.active)
            {
                _colorAdjustments.postExposure.overrideState = true;
                _colorAdjustments.postExposure.value = config.PostExposureOffset.Evaluate(t);
            }
        }

        public void BindReferences(Light sun, Camera cam, Material skyMat, DayNightConfigSO cfg, Volume vol)
        {
            sunLight = sun;
            targetCamera = cam;
            atmosphericSkyMaterial = skyMat;
            config = cfg;
            globalVolume = vol;
            _cachedProfile = null;
            _splitToning = null;
            _colorAdjustments = null;
        }
    }
}
