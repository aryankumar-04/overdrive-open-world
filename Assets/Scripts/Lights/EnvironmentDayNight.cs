using UnityEngine;
using UnityEngine.Rendering;

namespace Overdrive.Lights
{
    /// <summary>
    /// Option A Day/Night lighting controller: instant real-time Sun/Moon + Sky/Fog + Trilight ambient switch.
    /// Zero extra lightmap VRAM cost for Target B (Intel UHD 620).
    /// </summary>
    public class EnvironmentDayNight : MonoBehaviour
    {
        [SerializeField] private Light sunLight;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private bool startAtNight;

        [Header("Day Settings")]
        [SerializeField] private Vector3 daySunRotation = new Vector3(42f, -38f, 0f);
        [SerializeField] private Color daySunColor = new Color(1.0f, 0.96f, 0.89f);
        [SerializeField] private float daySunIntensity = 1.25f;
        [SerializeField] private Color daySkyAmbient = new Color(0.55f, 0.68f, 0.85f);
        [SerializeField] private Color dayEquatorAmbient = new Color(0.45f, 0.48f, 0.52f);
        [SerializeField] private Color dayGroundAmbient = new Color(0.22f, 0.22f, 0.20f);
        [SerializeField] private Color dayFogColor = new Color(0.72f, 0.80f, 0.90f);
        [SerializeField] private float dayFogStart = 280f;
        [SerializeField] private float dayFogEnd = 1600f;

        [Header("Night Settings")]
        [SerializeField] private Vector3 nightMoonRotation = new Vector3(32f, 145f, 0f);
        [SerializeField] private Color nightMoonColor = new Color(0.35f, 0.48f, 0.80f);
        [SerializeField] private float nightMoonIntensity = 0.08f;
        [SerializeField] private Color nightSkyAmbient = new Color(0.03f, 0.045f, 0.09f);
        [SerializeField] private Color nightEquatorAmbient = new Color(0.015f, 0.02f, 0.045f);
        [SerializeField] private Color nightGroundAmbient = new Color(0.008f, 0.010f, 0.015f);
        [SerializeField] private Color nightFogColor = new Color(0.012f, 0.018f, 0.035f);
        [SerializeField] private float nightFogStart = 60f;
        [SerializeField] private float nightFogEnd = 480f;

        public bool IsNight { get; private set; }
        private Material _daySkybox;

        private void Awake()
        {
            if (sunLight == null) sunLight = RenderSettings.sun;
            if (targetCamera == null) targetCamera = Camera.main;
            if (_daySkybox == null) _daySkybox = RenderSettings.skybox;
            Apply(startAtNight);
        }

        public void ToggleDayNight()
        {
            Apply(!IsNight);
        }

        public void SetNight(bool isNight)
        {
            Apply(isNight);
        }

        private void Apply(bool night)
        {
            IsNight = night;
            if (_daySkybox == null && RenderSettings.skybox != null)
                _daySkybox = RenderSettings.skybox;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.skybox = night ? null : _daySkybox;

            if (sunLight != null)
            {
                sunLight.transform.rotation = Quaternion.Euler(night ? nightMoonRotation : daySunRotation);
                sunLight.color = night ? nightMoonColor : daySunColor;
                sunLight.intensity = night ? nightMoonIntensity : daySunIntensity;
            }

            RenderSettings.ambientSkyColor = night ? nightSkyAmbient : daySkyAmbient;
            RenderSettings.ambientEquatorColor = night ? nightEquatorAmbient : dayEquatorAmbient;
            RenderSettings.ambientGroundColor = night ? nightGroundAmbient : dayGroundAmbient;
            RenderSettings.fogColor = night ? nightFogColor : dayFogColor;
            RenderSettings.fogStartDistance = night ? nightFogStart : dayFogStart;
            RenderSettings.fogEndDistance = night ? nightFogEnd : dayFogEnd;
            RenderSettings.reflectionIntensity = night ? 0.22f : 1.0f;

            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera != null)
            {
                targetCamera.clearFlags = night ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
                targetCamera.backgroundColor = night ? new Color(0.015f, 0.022f, 0.045f) : dayFogColor;
            }
            DynamicGI.UpdateEnvironment();
        }
    }
}
