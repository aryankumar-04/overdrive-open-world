using UnityEngine;
using Overdrive.Car;
using Overdrive.Input;

namespace Overdrive.Lights
{
    /// <summary>
    /// Controls headlights (L toggle), high beam (F hold), brake lights, and reverse lights.
    /// Uses both URP Spot/Point lights (no extra shadows for low-end GPU performance) and emissive lens renderers.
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

        [Header("Rear Glow Lights")]
        [SerializeField] private Light[] brakeGlowLights;
        [SerializeField] private Light[] reverseLights;

        [Header("Emissive Lens Renderers")]
        [SerializeField] private Renderer[] headlightEmissives;
        [SerializeField] private Renderer[] tailEmissives;
        [SerializeField] private Renderer[] brakeEmissives;
        [SerializeField] private Renderer[] reverseEmissives;

        [Header("Tuning")]
        [SerializeField] private float lowBeamIntensityDay = 55f;
        [SerializeField] private float lowBeamIntensityNight = 380f;
        [SerializeField] private float highBeamIntensityDay = 140f;
        [SerializeField] private float highBeamIntensityNight = 850f;
        [SerializeField] private float brakeLightIntensity = 20f;
        [SerializeField] private float reverseLightIntensity = 42f;

        public bool HeadlightsOn { get; private set; }
        public bool HighBeamOn { get; private set; }
        public bool BrakeLightsOn { get; private set; }
        public bool ReverseLightsOn { get; private set; }

        private MaterialPropertyBlock _mpb;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            if (car == null) car = GetComponent<CarController>();
            if (inputReader == null) inputReader = GetComponent<CarInputReader>();
            if (environment == null) environment = FindAnyObjectByType<EnvironmentDayNight>();
            _mpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnHeadlightsToggle += ToggleHeadlights;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnHeadlightsToggle -= ToggleHeadlights;
        }

        public void ToggleHeadlights()
        {
            SetHeadlights(!HeadlightsOn);
        }

        public void SetHeadlights(bool on)
        {
            HeadlightsOn = on;
        }

        private void LateUpdate()
        {
            bool isNight = environment != null && environment.IsNight;
            bool highHeld = inputReader != null && inputReader.HighBeamHeld;
            HighBeamOn = highHeld;

            bool braking = car != null && car.State.IsBraking;
            bool reversing = car != null && car.State.Mode == DriveMode.Reverse;
            BrakeLightsOn = braking;
            ReverseLightsOn = reversing;

            float lowInt = HeadlightsOn ? (isNight ? lowBeamIntensityNight : lowBeamIntensityDay) : 0f;
            float highInt = HighBeamOn ? (isNight ? highBeamIntensityNight : highBeamIntensityDay) : 0f;

            SetLights(lowBeamLights, HeadlightsOn, lowInt);
            SetLights(highBeamLights, HighBeamOn, highInt);
            SetLights(brakeGlowLights, BrakeLightsOn, brakeLightIntensity);
            SetLights(reverseLights, ReverseLightsOn, reverseLightIntensity);

            // Emissive lenses
            Color headBase = HeadlightsOn || HighBeamOn ? new Color(1f, 0.98f, 0.92f) : new Color(0.75f, 0.78f, 0.82f);
            Color headEm = HighBeamOn
                ? new Color(1f, 0.98f, 0.9f) * 8f
                : (HeadlightsOn ? new Color(0.95f, 0.96f, 1f) * 3.5f : new Color(0.9f, 0.94f, 1f) * 0.25f);
            ApplyEmission(headlightEmissives, headBase, headEm);

            Color tailBase = new Color(0.55f, 0.04f, 0.04f);
            Color tailEm = HeadlightsOn ? new Color(1f, 0.08f, 0.05f) * (isNight ? 2.4f : 1.3f) : new Color(0.4f, 0.02f, 0.02f) * 0.1f;
            ApplyEmission(tailEmissives, tailBase, tailEm);

            Color brakeBase = new Color(0.75f, 0.04f, 0.04f);
            Color brakeEm = BrakeLightsOn ? new Color(1f, 0.06f, 0.04f) * (isNight ? 6.5f : 4.5f) : Color.black;
            ApplyEmission(brakeEmissives, brakeBase, brakeEm);

            Color revBase = ReverseLightsOn ? Color.white : new Color(0.65f, 0.65f, 0.68f);
            Color revEm = ReverseLightsOn ? Color.white * 5.0f : Color.black;
            ApplyEmission(reverseEmissives, revBase, revEm);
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
    }
}
