using UnityEngine;
using Overdrive.Car;
using Overdrive.Input;

namespace Overdrive.Lights
{
    public enum HeadlightMode
    {
        Off = 0,
        LowBeam = 1,
        HighBeam = 2
    }

    /// <summary>
    /// Controls headlights (L cycles OFF -> LOW BEAM -> HIGH BEAM -> OFF),
    /// F (hold) high beam flash (returns to previous L state on release),
    /// crisp left/right tail & brake lights (with high centre brake light), reverse lights,
    /// and lightweight Fresnel volumetric headlight beam cones.
    /// Never overridden by the Day/Night cycle.
    /// </summary>
    public class CarLightsController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private EnvironmentDayNight environment;

        [Header("Headlight Spot Lights (Low & High Beam)")]
        [SerializeField] private Light[] lowBeamLights;
        [SerializeField] private Light[] highBeamLights;

        [Header("Volumetric Headlight Beam Cones (Cheap Additive Fresnel)")]
        [SerializeField] private Renderer[] lowBeamCones;
        [SerializeField] private Renderer[] highBeamCones;
        [SerializeField] private float lowBeamConeIntensity = 0.28f;
        [SerializeField] private float highBeamConeIntensity = 0.36f;

        [Header("Rear Subtle Road Spill Lights (Spot — Night Only, Never Washes White Body)")]
        [SerializeField] private Light[] brakeGlowLights;
        [SerializeField] private Light[] reverseLights;

        [Header("Emissive Lens Renderers")]
        [SerializeField] private Renderer[] headlightEmissives;
        [SerializeField] private Renderer[] tailEmissives;
        [SerializeField] private Renderer[] brakeEmissives;
        [SerializeField] private Renderer[] reverseEmissives;

        [Header("Headlight Tuning (Low Beam Preserved)")]
        [SerializeField] private float lowBeamIntensityDay = 55f;
        [SerializeField] private float lowBeamIntensityNight = 420f;
        [SerializeField] private float highBeamIntensityDay = 150f;
        [SerializeField] private float highBeamIntensityNight = 680f;

        [Header("Rear Spill Tuning (Soft ~2 m Night Glow; Hardly Visible in Daytime)")]
        [SerializeField] private float tailSpillIntensityNight = 0.85f;
        [SerializeField] private float brakeSpillIntensityNight = 2.65f;
        [SerializeField] private float brakeSpillIntensityDay = 0.25f;
        [SerializeField] private float reverseLightIntensity = 3.5f;

        [Header("Rear Emissive Lens Tuning (Deep Red — Brake ~3x Tail, Tight Bloom Halo)")]
        [SerializeField] private Color deepRedTint = new Color(1.0f, 0.012f, 0.008f);
        [SerializeField] private float tailEmissionNight = 0.90f;
        [SerializeField] private float tailEmissionDay = 0.65f;
        [SerializeField] private float brakeEmissionNight = 2.85f;
        [SerializeField] private float brakeEmissionDay = 2.35f;

        /// <summary>Persistent state set by the L key (Off -> LowBeam -> HighBeam -> Off).</summary>
        public HeadlightMode ManualMode { get; private set; } = HeadlightMode.Off;

        /// <summary>Effective beam state including temporary F-key high beam flash.</summary>
        public HeadlightMode ActiveMode { get; private set; } = HeadlightMode.Off;

        public bool HeadlightsOn => ActiveMode != HeadlightMode.Off;
        public bool LowBeamOn => ActiveMode == HeadlightMode.LowBeam || ActiveMode == HeadlightMode.HighBeam;
        public bool HighBeamOn => ActiveMode == HeadlightMode.HighBeam;
        public bool BrakeLightsOn { get; private set; }
        public bool ReverseLightsOn { get; private set; }

        private MaterialPropertyBlock _mpb;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BeamIntensityId = Shader.PropertyToID("_Intensity");

        private void Awake()
        {
            if (car == null) car = GetComponent<CarController>();
            if (inputReader == null) inputReader = GetComponent<CarInputReader>();
            if (environment == null) environment = FindAnyObjectByType<EnvironmentDayNight>();
            _mpb = new MaterialPropertyBlock();
            AutoFindBeamConesIfEmpty();
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnHeadlightsToggle += CycleHeadlights;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnHeadlightsToggle -= CycleHeadlights;
        }

        /// <summary>L key cycles: OFF -> LOW BEAM -> HIGH BEAM -> OFF.</summary>
        public void CycleHeadlights()
        {
            ManualMode = ManualMode switch
            {
                HeadlightMode.Off => HeadlightMode.LowBeam,
                HeadlightMode.LowBeam => HeadlightMode.HighBeam,
                _ => HeadlightMode.Off
            };
        }

        public void SetHeadlightMode(HeadlightMode mode) => ManualMode = mode;

        // Backward-compatibility helpers
        public void ToggleHeadlights() => CycleHeadlights();
        public void SetHeadlights(bool on) => ManualMode = on ? HeadlightMode.LowBeam : HeadlightMode.Off;

        private void LateUpdate()
        {
            float nightFactor = environment != null ? environment.NightFactor : 0f;
            float beamVis = environment != null ? environment.VolumetricBeamVisibility : (nightFactor > 0.5f ? 1f : 0.25f);
            bool isNight = nightFactor >= 0.45f;

            // F (hold) temporarily flashes High Beam; releasing returns cleanly to ManualMode!
            bool flashHeld = inputReader != null && inputReader.HighBeamHeld;
            ActiveMode = flashHeld ? HeadlightMode.HighBeam : ManualMode;

            bool lowActive = (ActiveMode == HeadlightMode.LowBeam) || (ActiveMode == HeadlightMode.HighBeam);
            bool highActive = (ActiveMode == HeadlightMode.HighBeam);
            bool tailActive = (ManualMode != HeadlightMode.Off); // Tail lights stay tied to L headlights, not momentary flash

            bool handbrake = (inputReader != null && inputReader.Handbrake) || (car != null && car.State.HandbrakeActive);
            bool inReverse = car != null && car.State.Mode == DriveMode.Reverse;
            bool brakingInput = (car != null && car.State.IsBraking) ||
                                (inputReader != null && inputReader.RawBrake > 0.05f && !inReverse);
            BrakeLightsOn = handbrake || brakingInput;
            ReverseLightsOn = inReverse;

            // White low-beam look preserved exactly; high beam adds longer, narrower forward throw
            float lowInt = lowActive ? Mathf.Lerp(lowBeamIntensityDay, lowBeamIntensityNight, nightFactor) : 0f;
            float highInt = highActive ? Mathf.Lerp(highBeamIntensityDay, highBeamIntensityNight, nightFactor) : 0f;

            SetLights(lowBeamLights, lowActive, lowInt);
            SetLights(highBeamLights, highActive, highInt);

            // Rear road spill: soft ~2 m red glow behind car (visible at night, hardly visible in daytime)
            float rearSpillInt = 0f;
            bool rearSpillActive = false;
            if (BrakeLightsOn)
            {
                rearSpillInt = Mathf.Lerp(brakeSpillIntensityDay, brakeSpillIntensityNight, nightFactor);
                rearSpillActive = rearSpillInt > 0.05f;
            }
            else if (tailActive && nightFactor > 0.12f)
            {
                rearSpillInt = tailSpillIntensityNight * nightFactor;
                rearSpillActive = rearSpillInt > 0.05f;
            }
            SetLights(brakeGlowLights, rearSpillActive, rearSpillInt);
            SetLights(reverseLights, ReverseLightsOn, reverseLightIntensity);

            // Sync lightweight Fresnel volumetric beam cones with actual beam state
            UpdateBeamCones(lowBeamCones, lowActive && beamVis > 0.05f, lowBeamConeIntensity * beamVis);
            UpdateBeamCones(highBeamCones, highActive && beamVis > 0.05f, highBeamConeIntensity * beamVis);

            // Headlight lens emissives
            Color headBase = lowActive ? new Color(1f, 0.98f, 0.92f) : new Color(0.75f, 0.78f, 0.82f);
            Color headEm = highActive
                ? new Color(1f, 0.98f, 0.92f) * 5.2f
                : (lowActive ? new Color(0.96f, 0.97f, 1f) * 3.2f : new Color(0.9f, 0.94f, 1f) * 0.22f);
            ApplyEmission(headlightEmissives, headBase, headEm);

            // Tail lights (L on): dim, deep red — crisp lamp shape below Bloom threshold
            Color tailBase = tailActive ? new Color(0.55f, 0.015f, 0.010f) : new Color(0.16f, 0.01f, 0.01f);
            Color tailEm = tailActive
                ? deepRedTint * (isNight ? tailEmissionNight : tailEmissionDay)
                : Color.black;
            ApplyEmission(tailEmissives, tailBase, tailEm);

            // Brake lights (left + right + high centre): ~3x brighter than tail, deep HDR red
            Color brakeBase = BrakeLightsOn ? new Color(0.75f, 0.015f, 0.010f) : new Color(0.18f, 0.01f, 0.01f);
            Color brakeEm = BrakeLightsOn
                ? deepRedTint * (isNight ? brakeEmissionNight : brakeEmissionDay)
                : Color.black;
            ApplyEmission(brakeEmissives, brakeBase, brakeEm);

            // Reverse lights (ONLY in R — small, soft white)
            Color revBase = ReverseLightsOn ? new Color(0.95f, 0.96f, 1f) : new Color(0.52f, 0.52f, 0.56f);
            Color revEm = ReverseLightsOn ? new Color(0.95f, 0.96f, 1f) * 2.4f : Color.black;
            ApplyEmission(reverseEmissives, revBase, revEm);
        }

        private void AutoFindBeamConesIfEmpty()
        {
            if (lowBeamCones != null && lowBeamCones.Length > 0) return;
            var low = new System.Collections.Generic.List<Renderer>();
            var high = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("LowBeamCone_")) low.Add(r);
                else if (r.name.StartsWith("HighBeamCone_")) high.Add(r);
            }
            lowBeamCones = low.ToArray();
            highBeamCones = high.ToArray();
        }

        private void UpdateBeamCones(Renderer[] cones, bool active, float intensity)
        {
            if (cones == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < cones.Length; i++)
            {
                var r = cones[i];
                if (r == null) continue;
                if (r.gameObject.activeSelf != active)
                    r.gameObject.SetActive(active);
                if (active)
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(BeamIntensityId, intensity);
                    r.SetPropertyBlock(_mpb);
                }
            }
        }

        private static void SetLights(Light[] lights, bool active, float intensity)
        {
            if (lights == null) return;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].enabled = active;
                lights[i].intensity = intensity;
            }
        }

        private void ApplyEmission(Renderer[] renderers, Color baseColor, Color emission)
        {
            if (renderers == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, baseColor);
                _mpb.SetColor(EmissionColorId, emission);
                r.SetPropertyBlock(_mpb);
            }
        }

        public void BindBeamCones(Renderer[] lowCones, Renderer[] highCones)
        {
            lowBeamCones = lowCones;
            highBeamCones = highCones;
        }
    }
}
