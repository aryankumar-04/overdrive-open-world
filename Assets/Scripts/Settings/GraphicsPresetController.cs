using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Overdrive.Car;
using Overdrive.Effects;
using Overdrive.Map;

namespace Overdrive.Settings
{
    /// <summary>
    /// Applies real Low / Medium / High URP pipeline assets and scene optimizations
    /// targeting Ryzen AI 7 350 iGPU (60 FPS @ 1080p Medium) and Intel UHD 620 (30 FPS @ 720p Low).
    /// Also hides the 28.8k-tri hidden engine bay on the Low preset.
    /// </summary>
    public class GraphicsPresetController : MonoBehaviour
    {
        [Header("Dedicated URP Pipeline Assets")]
        [SerializeField] private UniversalRenderPipelineAsset lowAsset;
        [SerializeField] private UniversalRenderPipelineAsset mediumAsset;
        [SerializeField] private UniversalRenderPipelineAsset highAsset;

        [Header("Scene References")]
        [SerializeField] private SettingsManager settings;
        [SerializeField] private ChunkStreamer chunkStreamer;
        [SerializeField] private TyreEffectsManager tyreEffects;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CarController car;
        [SerializeField] private GameObject[] hiddenEngineBayObjects;

        private void Awake()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (chunkStreamer == null) chunkStreamer = FindAnyObjectByType<ChunkStreamer>();
            if (tyreEffects == null) tyreEffects = FindAnyObjectByType<TyreEffectsManager>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (car == null) car = FindAnyObjectByType<CarController>();

            FindHiddenEngineBayIfEmpty();
        }

        private void OnEnable()
        {
            if (settings != null) settings.OnSettingsChanged += ApplyCurrentPreset;
        }

        private void OnDisable()
        {
            if (settings != null) settings.OnSettingsChanged -= ApplyCurrentPreset;
        }

        private void Start()
        {
            ApplyCurrentPreset();
        }

        public void ApplyCurrentPreset()
        {
            GraphicsPreset preset = settings != null ? settings.Preset : GraphicsPreset.Medium;
            ApplyPreset(preset);
        }

        public void ApplyPreset(GraphicsPreset preset)
        {
            UniversalRenderPipelineAsset asset = preset switch
            {
                GraphicsPreset.Low => lowAsset,
                GraphicsPreset.High => highAsset,
                _ => mediumAsset
            };

            if (asset != null)
            {
                GraphicsSettings.defaultRenderPipeline = asset;
                QualitySettings.renderPipeline = asset;
            }

            switch (preset)
            {
                case GraphicsPreset.Low:
                    QualitySettings.globalTextureMipmapLimit = 1; // half-res textures -> huge VRAM/bandwidth win on UHD 620
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                    QualitySettings.lodBias = 0.7f;
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = 60;
                    if (mainCamera != null) mainCamera.farClipPlane = 850f;
                    if (chunkStreamer != null) chunkStreamer.SetDistances(520f, 680f);
                    if (tyreEffects != null) tyreEffects.SetQualityScale(0.45f);
                    SetHiddenDetailActive(false);
                    break;

                case GraphicsPreset.Medium:
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                    QualitySettings.lodBias = 1.2f;
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = 60;
                    if (mainCamera != null) mainCamera.farClipPlane = 1350f;
                    if (chunkStreamer != null) chunkStreamer.SetDistances(680f, 880f);
                    if (tyreEffects != null) tyreEffects.SetQualityScale(0.9f);
                    SetHiddenDetailActive(true);
                    break;

                case GraphicsPreset.High:
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                    QualitySettings.lodBias = 2.0f;
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = -1;
                    if (mainCamera != null) mainCamera.farClipPlane = 2000f;
                    if (chunkStreamer != null) chunkStreamer.SetDistances(860f, 1100f);
                    if (tyreEffects != null) tyreEffects.SetQualityScale(1.25f);
                    SetHiddenDetailActive(true);
                    break;
            }
        }

        private void FindHiddenEngineBayIfEmpty()
        {
            if (hiddenEngineBayObjects != null && hiddenEngineBayObjects.Length > 0) return;
            if (car == null) return;

            var list = new System.Collections.Generic.List<GameObject>();
            foreach (var t in car.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name.Contains("Kit1_Engine_Geo_lodA"))
                    list.Add(t.gameObject);
            }
            hiddenEngineBayObjects = list.ToArray();
        }

        private void SetHiddenDetailActive(bool active)
        {
            if (hiddenEngineBayObjects == null) return;
            for (int i = 0; i < hiddenEngineBayObjects.Length; i++)
            {
                if (hiddenEngineBayObjects[i] != null)
                    hiddenEngineBayObjects[i].SetActive(active);
            }
        }

        public void BindAssets(UniversalRenderPipelineAsset low, UniversalRenderPipelineAsset med, UniversalRenderPipelineAsset high)
        {
            lowAsset = low;
            mediumAsset = med;
            highAsset = high;
        }
    }
}
