using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Overdrive.Car;
using Overdrive.Effects;
using Overdrive.Lights;
using Overdrive.Map;

namespace Overdrive.Settings
{
    /// <summary>
    /// Applies dedicated Low / Medium / High URP pipeline assets, Global Volume profiles,
    /// camera anti-aliasing (FXAA / SMAA Medium / SMAA High), per-layer culling distances,
    /// chunk streaming radii, car LOD/reflection probe quality, and dust motes.
    /// Render Scale is kept at 1.0 across ALL presets for razor-sharp image quality.
    /// </summary>
    public class GraphicsPresetController : MonoBehaviour
    {
        [Header("Dedicated URP Pipeline Assets")]
        [SerializeField] private UniversalRenderPipelineAsset lowAsset;
        [SerializeField] private UniversalRenderPipelineAsset mediumAsset;
        [SerializeField] private UniversalRenderPipelineAsset highAsset;

        [Header("Global Volume Profiles (Per Preset)")]
        [SerializeField] private VolumeProfile lowVolumeProfile;
        [SerializeField] private VolumeProfile mediumVolumeProfile;
        [SerializeField] private VolumeProfile highVolumeProfile;

        [Header("Scene References")]
        [SerializeField] private SettingsManager settings;
        [SerializeField] private ChunkStreamer chunkStreamer;
        [SerializeField] private TyreEffectsManager tyreEffects;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CarController car;
        [SerializeField] private CarVisualOptimizer carOptimizer;
        [SerializeField] private DynamicPostProcessController dynamicPostProcess;
        [SerializeField] private EnvironmentDayNight environment;
        [SerializeField] private Volume globalVolume;

        [Header("Layer Cull Indices (Optional; match TagManager layers 8-11)")]
        [SerializeField] private int propsLayer = 8;
        [SerializeField] private int foliageLayer = 9;
        [SerializeField] private int buildingsLayer = 10;
        [SerializeField] private int roadsLayer = 11;

        private void Awake()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (chunkStreamer == null) chunkStreamer = FindAnyObjectByType<ChunkStreamer>();
            if (tyreEffects == null) tyreEffects = FindAnyObjectByType<TyreEffectsManager>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (carOptimizer == null && car != null) carOptimizer = car.GetComponent<CarVisualOptimizer>();
            if (dynamicPostProcess == null) dynamicPostProcess = FindAnyObjectByType<DynamicPostProcessController>();
            if (environment == null) environment = FindAnyObjectByType<EnvironmentDayNight>();
            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();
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
            GraphicsPreset preset = settings != null ? settings.Preset : GraphicsPreset.High;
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

            VolumeProfile profile = preset switch
            {
                GraphicsPreset.Low => lowVolumeProfile,
                GraphicsPreset.High => highVolumeProfile,
                _ => mediumVolumeProfile
            };

            if (asset != null)
            {
                GraphicsSettings.defaultRenderPipeline = asset;
                QualitySettings.renderPipeline = asset;
            }

            // Never cap framerate artificially; let integrated GPU hit 60-90+ (High/Med) and 120+ (Low)
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            UniversalAdditionalCameraData uacd = null;
            if (mainCamera != null)
            {
                uacd = mainCamera.GetComponent<UniversalAdditionalCameraData>();
                if (uacd == null) uacd = mainCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                uacd.renderPostProcessing = true;
                uacd.dithering = true;
                mainCamera.allowHDR = true;
                mainCamera.allowMSAA = false; // Never stack MSAA + SMAA on integrated GPUs!
            }

            if (globalVolume != null && profile != null)
                globalVolume.sharedProfile = profile;

            if (dynamicPostProcess != null)
                dynamicPostProcess.SetPresetMode(preset, profile);

            if (environment != null && globalVolume != null)
                environment.SetVolume(globalVolume);

            if (carOptimizer != null)
                carOptimizer.ApplyPreset(preset);

            switch (preset)
            {
                case GraphicsPreset.Low:
                    QualitySettings.globalTextureMipmapLimit = 1; // World textures half-res; UI textures have ignoreMipmapLimit=true so stay RAZOR-SHARP!
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                    QualitySettings.lodBias = 0.75f;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
                    if (uacd != null)
                    {
                        uacd.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                        uacd.antialiasingQuality = AntialiasingQuality.Low;
                    }
                    if (mainCamera != null)
                    {
                        mainCamera.farClipPlane = 820f;
                        ApplyLayerCulls(mainCamera, propsDist: 110f, foliageDist: 190f, buildingsDist: 650f, roadsDist: 820f);
                    }
                    if (chunkStreamer != null) chunkStreamer.SetDistances(480f, 620f);
                    if (tyreEffects != null) tyreEffects.SetQualityScale(0.45f);
                    break;

                case GraphicsPreset.Medium:
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                    QualitySettings.lodBias = 1.25f;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                    if (uacd != null)
                    {
                        uacd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        uacd.antialiasingQuality = AntialiasingQuality.Medium;
                    }
                    if (mainCamera != null)
                    {
                        mainCamera.farClipPlane = 1350f;
                        ApplyLayerCulls(mainCamera, propsDist: 200f, foliageDist: 340f, buildingsDist: 1100f, roadsDist: 1350f);
                    }
                    if (chunkStreamer != null) chunkStreamer.SetDistances(660f, 840f);
                    if (tyreEffects != null) tyreEffects.SetQualityScale(0.90f);
                    break;

                case GraphicsPreset.High:
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                    QualitySettings.lodBias = 2.0f;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                    if (uacd != null)
                    {
                        uacd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        uacd.antialiasingQuality = AntialiasingQuality.High;
                    }
                    if (mainCamera != null)
                    {
                        mainCamera.farClipPlane = 1850f;
                        ApplyLayerCulls(mainCamera, propsDist: 300f, foliageDist: 480f, buildingsDist: 1550f, roadsDist: 1850f);
                    }
                    if (chunkStreamer != null) chunkStreamer.SetDistances(840f, 1080f);
                    if (tyreEffects != null) tyreEffects.SetQualityScale(1.20f);
                    break;
            }
        }

        private void ApplyLayerCulls(Camera cam, float propsDist, float foliageDist, float buildingsDist, float roadsDist)
        {
            float[] dists = new float[32];
            if (propsLayer >= 0 && propsLayer < 32) dists[propsLayer] = propsDist;
            if (foliageLayer >= 0 && foliageLayer < 32) dists[foliageLayer] = foliageDist;
            if (buildingsLayer >= 0 && buildingsLayer < 32) dists[buildingsLayer] = buildingsDist;
            if (roadsLayer >= 0 && roadsLayer < 32) dists[roadsLayer] = roadsDist;
            cam.layerCullDistances = dists;
            // Note: Camera.layerCullSpherical is Built-in RP only; omit in URP to avoid warnings.
        }

        public void BindAssets(UniversalRenderPipelineAsset low, UniversalRenderPipelineAsset med, UniversalRenderPipelineAsset high)
        {
            lowAsset = low;
            mediumAsset = med;
            highAsset = high;
        }

        public void BindVolumes(VolumeProfile low, VolumeProfile med, VolumeProfile high, Volume sceneVolume)
        {
            lowVolumeProfile = low;
            mediumVolumeProfile = med;
            highVolumeProfile = high;
            globalVolume = sceneVolume;
        }
    }
}
