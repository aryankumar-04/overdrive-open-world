using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Overdrive.Audio;
using Overdrive.Car;
using Overdrive.Effects;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Phase 5 setup (non-audio + empty audio hooks):
    /// 1. Creates dedicated Low / Medium / High URP pipeline assets tuned for Target A (Ryzen AI 7 350) & Target B (UHD 620).
    /// 2. Wires GraphicsPresetController, TyreEffectsManager, FpsCounterUI, CarAudioController, UISoundPlayer
    ///    into TestTrack.unity and (if present locally) OpenWorld.unity.
    /// 3. Polishes matte vegetation roughness (local Materials/Map/ only).
    /// Does NOT download audio or commit ND map assets.
    /// </summary>
    public static class OverdrivePhase5Builder
    {
        private const string UrpDir = "Assets/Settings/Presets";
        private const string EffectsTexDir = "Assets/Textures/Effects";
        private const string EffectsMatDir = "Assets/Materials/Effects";
        private const string BasePcAsset = "Assets/Settings/PC_RPAsset.asset";
        private const string BaseMobileAsset = "Assets/Settings/Mobile_RPAsset.asset";
        private const string TestTrackPath = "Assets/Scenes/TestTrack.unity";
        private const string OpenWorldPath = "Assets/Scenes/OpenWorld.unity";

        [MenuItem("Overdrive/Rebuild Tyre Particle Assets & Bind Scenes")]
        public static void RebuildTyreParticlesOnly()
        {
            try
            {
                var bundle = CreateOrUpdateTyreParticleAssets();
                if (File.Exists(TestTrackPath)) BindTyreParticlesToScene(TestTrackPath, bundle);
                if (File.Exists(OpenWorldPath)) BindTyreParticlesToScene(OpenWorldPath, bundle);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Tyre particle textures & URP materials rebuilt and bound cleanly!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Tyre particle rebuild failed: " + ex);
                throw;
            }
        }

        private struct TyreParticleBundle
        {
            public Texture2D DustTex;
            public Texture2D DebrisTex;
            public Texture2D GrassTex;
            public Texture2D SprayTex;
            public Material SmokeMat;
            public Material DustMat;
            public Material DebrisMat;
            public Material GrassMat;
            public Material SprayMat;
        }

        private static TyreParticleBundle CreateOrUpdateTyreParticleAssets()
        {
            Directory.CreateDirectory(EffectsMatDir);
            AssetDatabase.Refresh();

            var dustTex = ConfigureParticleTexture($"{EffectsTexDir}/soft_dust.png");
            var debrisTex = ConfigureParticleTexture($"{EffectsTexDir}/debris_atlas.png");
            var grassTex = ConfigureParticleTexture($"{EffectsTexDir}/grass_atlas.png");
            var sprayTex = ConfigureParticleTexture($"{EffectsTexDir}/spray_drop.png");

            var smokeMat = CreateOrUpdateParticleMaterial($"{EffectsMatDir}/TyreSmokeMat.mat", dustTex);
            var dustMat = CreateOrUpdateParticleMaterial($"{EffectsMatDir}/TyreDustMat.mat", dustTex);
            var debrisMat = CreateOrUpdateParticleMaterial($"{EffectsMatDir}/TyreDebrisMat.mat", debrisTex);
            var grassMat = CreateOrUpdateParticleMaterial($"{EffectsMatDir}/TyreGrassMat.mat", grassTex);
            var sprayMat = CreateOrUpdateParticleMaterial($"{EffectsMatDir}/TyreSprayMat.mat", sprayTex);

            return new TyreParticleBundle
            {
                DustTex = dustTex,
                DebrisTex = debrisTex,
                GrassTex = grassTex,
                SprayTex = sprayTex,
                SmokeMat = smokeMat,
                DustMat = dustMat,
                DebrisMat = debrisMat,
                GrassMat = grassMat,
                SprayMat = sprayMat
            };
        }

        private static Texture2D ConfigureParticleTexture(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.mipmapEnabled = true;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreateOrUpdateParticleMaterial(string path, Texture2D tex)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }
            TyreEffectsManager.ConfigureUrpParticleMaterial(mat, tex);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void BindTyreParticlesToScene(string scenePath, TyreParticleBundle bundle)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var fx = UnityEngine.Object.FindAnyObjectByType<TyreEffectsManager>();
            if (fx != null)
            {
                fx.BindTextures(bundle.DustTex, bundle.DebrisTex, bundle.GrassTex, bundle.SprayTex);
                fx.BindMaterials(bundle.SmokeMat, bundle.DustMat, bundle.DebrisMat, bundle.GrassMat, bundle.SprayMat);
                EditorUtility.SetDirty(fx);
                EditorSceneManager.SaveScene(scene, scenePath);
            }
        }

        [MenuItem("Overdrive/Build Phase 5 (Effects, Presets, FPS & Audio Hooks)")]
        public static void BuildPhase5()
        {
            try
            {
                Directory.CreateDirectory(UrpDir);
                AssetDatabase.Refresh();

                var lowAsset = CreateOrUpdatePreset("Overdrive_Low_RP.asset", BaseMobileAsset, GraphicsPreset.Low);
                var medAsset = CreateOrUpdatePreset("Overdrive_Med_RP.asset", BaseMobileAsset, GraphicsPreset.Medium);
                var highAsset = CreateOrUpdatePreset("Overdrive_High_RP.asset", BasePcAsset, GraphicsPreset.High);
                var particleBundle = CreateOrUpdateTyreParticleAssets();

                PolishVegetationMaterials();

                if (File.Exists(TestTrackPath))
                    WireScene(TestTrackPath, lowAsset, medAsset, highAsset, particleBundle);

                if (File.Exists(OpenWorldPath))
                    WireScene(OpenWorldPath, lowAsset, medAsset, highAsset, particleBundle);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Phase 5 non-audio systems, URP presets, and audio hooks wired cleanly!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Phase 5 setup failed: " + ex);
                throw;
            }
        }

        private static UniversalRenderPipelineAsset CreateOrUpdatePreset(string fileName, string sourcePath, GraphicsPreset preset)
        {
            string dstPath = $"{UrpDir}/{fileName}";
            if (!File.Exists(dstPath))
            {
                AssetDatabase.CopyAsset(sourcePath, dstPath);
                AssetDatabase.ImportAsset(dstPath);
            }

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(dstPath);
            if (asset == null)
                throw new InvalidOperationException($"Failed to load URP asset at {dstPath}");

            var so = new SerializedObject(asset);
            if (preset == GraphicsPreset.Low)
            {
                SetFloat(so, "m_RenderScale", 0.85f);
                SetBool(so, "m_RequireDepthTexture", false);
                SetBool(so, "m_RequireOpaqueTexture", false);
                SetInt(so, "m_MainLightShadowmapResolution", 1024);
                SetFloat(so, "m_ShadowDistance", 30f);
                SetInt(so, "m_ShadowCascadeCount", 1);
                SetBool(so, "m_SoftShadowsSupported", false);
                SetBool(so, "m_AdditionalLightShadowsSupported", false);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 2);
                SetInt(so, "m_MSAA", 1);
            }
            else if (preset == GraphicsPreset.Medium)
            {
                SetFloat(so, "m_RenderScale", 1.0f);
                SetBool(so, "m_RequireDepthTexture", false);
                SetBool(so, "m_RequireOpaqueTexture", false);
                SetInt(so, "m_MainLightShadowmapResolution", 2048);
                SetFloat(so, "m_ShadowDistance", 55f);
                SetInt(so, "m_ShadowCascadeCount", 2);
                SetBool(so, "m_SoftShadowsSupported", true);
                SetInt(so, "m_SoftShadowQuality", 1);
                SetBool(so, "m_AdditionalLightShadowsSupported", false);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 4);
                SetInt(so, "m_MSAA", 1);
            }
            else
            {
                SetFloat(so, "m_RenderScale", 1.0f);
                SetBool(so, "m_RequireDepthTexture", true);
                SetBool(so, "m_RequireOpaqueTexture", true);
                SetInt(so, "m_MainLightShadowmapResolution", 2048);
                SetFloat(so, "m_ShadowDistance", 90f);
                SetInt(so, "m_ShadowCascadeCount", 4);
                SetBool(so, "m_SoftShadowsSupported", true);
                SetInt(so, "m_SoftShadowQuality", 2);
                SetBool(so, "m_AdditionalLightShadowsSupported", true);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 4);
                SetInt(so, "m_MSAA", 2);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void WireScene(string scenePath, UniversalRenderPipelineAsset low, UniversalRenderPipelineAsset med, UniversalRenderPipelineAsset high, TyreParticleBundle particleBundle)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var settings = UnityEngine.Object.FindAnyObjectByType<SettingsManager>();

            // TyreEffectsManager
            var fx = UnityEngine.Object.FindAnyObjectByType<TyreEffectsManager>();
            if (fx == null)
            {
                var go = new GameObject("TyreEffectsManager");
                fx = go.AddComponent<TyreEffectsManager>();
            }
            if (car != null)
            {
                var fxSo = new SerializedObject(fx);
                fxSo.FindProperty("car").objectReferenceValue = car;
                fxSo.ApplyModifiedPropertiesWithoutUndo();
            }
            fx.BindTextures(particleBundle.DustTex, particleBundle.DebrisTex, particleBundle.GrassTex, particleBundle.SprayTex);
            fx.BindMaterials(particleBundle.SmokeMat, particleBundle.DustMat, particleBundle.DebrisMat, particleBundle.GrassMat, particleBundle.SprayMat);
            EditorUtility.SetDirty(fx);

            // FpsCounterUI
            var fps = UnityEngine.Object.FindAnyObjectByType<FpsCounterUI>();
            if (fps == null)
            {
                var go = new GameObject("FpsCounterUI");
                fps = go.AddComponent<FpsCounterUI>();
            }
            if (settings != null)
            {
                var fpsSo = new SerializedObject(fps);
                fpsSo.FindProperty("settings").objectReferenceValue = settings;
                fpsSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // GraphicsPresetController
            var gpc = UnityEngine.Object.FindAnyObjectByType<GraphicsPresetController>();
            if (gpc == null)
            {
                var go = settings != null ? settings.gameObject : new GameObject("GraphicsPresetController");
                gpc = go.AddComponent<GraphicsPresetController>();
            }
            gpc.BindAssets(low, med, high);
            EditorUtility.SetDirty(gpc);

            // Audio controllers (wired via DefaultAudioConfig.asset)
            if (car != null && car.GetComponent<CarAudioController>() == null)
                car.gameObject.AddComponent<CarAudioController>();

            var uiRoot = GameObject.Find("OverdriveUI");
            if (uiRoot != null && uiRoot.GetComponent<UISoundPlayer>() == null)
                uiRoot.AddComponent<UISoundPlayer>();

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void PolishVegetationMaterials()
        {
            string[] paths =
            {
                "Assets/Materials/Map/Vegetation_Cutout.mat",
                "Assets/Materials/Map/Vegetation.001_Cutout.mat"
            };
            foreach (var p in paths)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (mat == null) continue;
                if (mat.HasProperty("roughnessFactor")) mat.SetFloat("roughnessFactor", 1.0f);
                if (mat.HasProperty("metallicFactor")) mat.SetFloat("metallicFactor", 0.0f);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.02f);
                if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
                if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
        }

        private static void SetFloat(SerializedObject so, string prop, float val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.floatValue = val;
        }

        private static void SetInt(SerializedObject so, string prop, int val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.intValue = val;
        }

        private static void SetBool(SerializedObject so, string prop, bool val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.boolValue = val;
        }
    }
}
