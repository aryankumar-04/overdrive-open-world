using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Overdrive.CameraSystem;
using Overdrive.Car;
using Overdrive.Effects;
using Overdrive.Lights;
using Overdrive.Map;
using Overdrive.Settings;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Applies Overdrive's full graphics upgrade, sharpness/AA fixes, 20-minute Day/Night cycle,
    /// 12 lightweight URP visual upgrades, and integrated-GPU FPS optimizations.
    /// Never touches Assets/Models/car.glb or Assets/Models/map.glb (working copies only).
    /// Leaves OpenWorld.unity open and saved.
    /// </summary>
    public static class OverdriveGraphicsUpgrader
    {
        private const string GfxTexDir = "Assets/Textures/Graphics";
        private const string GfxMatDir = "Assets/Materials/Graphics";
        private const string GfxSoDir = "Assets/ScriptableObjects/Graphics";
        private const string VolDir = "Assets/Settings/Volumes";
        private const string PresetDir = "Assets/Settings/Presets";
        private const string CarMatDir = "Assets/Materials/Car";
        private const string MapMatDir = "Assets/Materials/Map";
        private const string CarPrefabPath = "Assets/Prefabs/Car/RS6AvantGT.prefab";
        private const string CarLodDir = "Assets/Models/WorkingCopies/CarLOD";
        private const string OpenWorldPath = "Assets/Scenes/OpenWorld.unity";
        private const string TestTrackPath = "Assets/Scenes/TestTrack.unity";
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";

        private const int LayerProps = 8;
        private const int LayerFoliage = 9;
        private const int LayerBuildings = 10;
        private const int LayerRoads = 11;

        [MenuItem("Overdrive/Apply Graphics Upgrade & Optimizations")]
        public static void ApplyAll()
        {
            try
            {
                EnsureDirs();
                SetupLayers();
                AssetDatabase.Refresh();

                // 1. Texture sharpness (UI + generated PBR normal/detail/smoothness maps)
                ConfigureUiAndMinimapTextures();
                var tex = ConfigureGraphicsTextures();

                // 2. Shared graphics materials & DayNightConfigSO
                var skyMat = CreateOrUpdateSkyMaterial();
                var dnConfig = CreateOrUpdateDayNightConfig();
                var beamMat = CreateOrUpdateHeadlightBeamMaterial();
                var aoMat = CreateOrUpdateContactAoMaterial(tex.ContactAo);
                var cabinMat = CreateOrUpdateDarkCabinMaterial();
                var dustMat = CreateOrUpdateDustMoteMaterial(tex.DustMote);

                // 3. Upgrade Car & Map working-copy materials to URP/Lit + Overdrive/FoliageCutout
                UpgradeCarMaterials(tex);
                var roadMats = UpgradeMapMaterials(tex);

                // 4. Optimize URP Renderers, Pipeline Presets & Global Volume Profiles
                OptimizeRenderers();
                var lowRp = CreateOrUpdateUrpAsset("Overdrive_Low_RP.asset", MobileRendererPath, GraphicsPreset.Low);
                var medRp = CreateOrUpdateUrpAsset("Overdrive_Med_RP.asset", MobileRendererPath, GraphicsPreset.Medium);
                var highRp = CreateOrUpdateUrpAsset("Overdrive_High_RP.asset", PcRendererPath, GraphicsPreset.High);

                var lowVol = CreateOrUpdateVolumeProfile("Overdrive_Volume_Low.asset", GraphicsPreset.Low);
                var medVol = CreateOrUpdateVolumeProfile("Overdrive_Volume_Med.asset", GraphicsPreset.Medium);
                var highVol = CreateOrUpdateVolumeProfile("Overdrive_Volume_High.asset", GraphicsPreset.High);

                // Default pipeline in Editor & ProjectSettings -> High (crisp, fast 2K, no MSAA+SMAA stacking)
                GraphicsSettings.defaultRenderPipeline = highRp;
                QualitySettings.renderPipeline = highRp;

                // 5. Optimize RS6AvantGT.prefab (hide engine bay, add ContactAO, DarkCabinShell, ReflectionProbe, Volumetric cones, Low LODs)
                OptimizeCarPrefab(aoMat, cabinMat, beamMat);

                // 6. Optimize Map Chunk Prefabs (layers + disable unnecessary shadow casting)
                OptimizeMapChunks();

                // 7. Wire TestTrack.unity first, then OpenWorld.unity (leaving OpenWorld.unity open and saved!)
                if (File.Exists(TestTrackPath))
                    WireScene(TestTrackPath, lowRp, medRp, highRp, lowVol, medVol, highVol, skyMat, dnConfig, dustMat, roadMats, tex);
                if (File.Exists(OpenWorldPath))
                    WireScene(OpenWorldPath, lowRp, medRp, highRp, lowVol, medVol, highVol, skyMat, dnConfig, dustMat, roadMats, tex);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Overdrive] Full graphics upgrade, 20-min Day/Night cycle, sharpness fixes & optimizations applied cleanly!");
            }
            catch (Exception ex)
            {
                Debug.LogError("[Overdrive] Graphics upgrade failed: " + ex);
                throw;
            }
        }

        private static void EnsureDirs()
        {
            foreach (var d in new[] { GfxTexDir, GfxMatDir, GfxSoDir, VolDir, PresetDir })
                Directory.CreateDirectory(d);
        }

        private static void SetupLayers()
        {
            var tmAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (tmAssets == null || tmAssets.Length == 0) return;
            var so = new SerializedObject(tmAssets[0]);
            var layers = so.FindProperty("layers");
            SetLayerName(layers, LayerProps, "Props");
            SetLayerName(layers, LayerFoliage, "Foliage");
            SetLayerName(layers, LayerBuildings, "Buildings");
            SetLayerName(layers, LayerRoads, "Roads");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetLayerName(SerializedProperty layers, int idx, string name)
        {
            if (layers == null || idx >= layers.arraySize) return;
            var el = layers.GetArrayElementAtIndex(idx);
            if (string.IsNullOrEmpty(el.stringValue))
                el.stringValue = name;
        }

        private struct GraphicsTextures
        {
            public Texture2D AsphaltNormal;
            public Texture2D AsphaltWetNormal;
            public Texture2D AsphaltDetail;
            public Texture2D AsphaltDryMg;
            public Texture2D AsphaltWetMg;
            public Texture2D ConcreteNormal;
            public Texture2D ConcreteDetail;
            public Texture2D BuildingNormal;
            public Texture2D BuildingDetail;
            public Texture2D GrassNormal;
            public Texture2D GrassDetail;
            public Texture2D TyreNormal;
            public Texture2D CarDetail;
            public Texture2D CarOrangePeel;
            public Texture2D ContactAo;
            public Texture2D DustMote;
        }

        private static void ConfigureUiAndMinimapTextures()
        {
            string[] dirs = { "Assets/Textures/UI", "Assets/Textures/Minimap" };
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) continue;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.ignoreMipmapLimit = true;
                    ti.mipmapEnabled = false;
                    ti.maxTextureSize = 2048;
                    ti.filterMode = FilterMode.Bilinear;
                    ti.anisoLevel = 1;
                    ti.alphaIsTransparency = true;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.SaveAndReimport();
                }
            }
        }

        private static GraphicsTextures ConfigureGraphicsTextures()
        {
            return new GraphicsTextures
            {
                AsphaltNormal = ImportTex($"{GfxTexDir}/Asphalt_Normal.png", isNormal: true, srgb: false, maxSize: 1024, clamp: false),
                AsphaltWetNormal = ImportTex($"{GfxTexDir}/Asphalt_Wet_Normal.png", isNormal: true, srgb: false, maxSize: 1024, clamp: false),
                AsphaltDetail = ImportTex($"{GfxTexDir}/Asphalt_DetailAlbedo.png", isNormal: false, srgb: true, maxSize: 1024, clamp: false),
                AsphaltDryMg = ImportTex($"{GfxTexDir}/Asphalt_Dry_MetallicSmooth.png", isNormal: false, srgb: false, maxSize: 1024, clamp: false),
                AsphaltWetMg = ImportTex($"{GfxTexDir}/Asphalt_Wet_MetallicSmooth.png", isNormal: false, srgb: false, maxSize: 1024, clamp: false),
                ConcreteNormal = ImportTex($"{GfxTexDir}/Concrete_Normal.png", isNormal: true, srgb: false, maxSize: 1024, clamp: false),
                ConcreteDetail = ImportTex($"{GfxTexDir}/Concrete_DetailAlbedo.png", isNormal: false, srgb: true, maxSize: 1024, clamp: false),
                BuildingNormal = ImportTex($"{GfxTexDir}/Building_Normal.png", isNormal: true, srgb: false, maxSize: 1024, clamp: false),
                BuildingDetail = ImportTex($"{GfxTexDir}/Building_DetailAlbedo.png", isNormal: false, srgb: true, maxSize: 1024, clamp: false),
                GrassNormal = ImportTex($"{GfxTexDir}/Grass_Normal.png", isNormal: true, srgb: false, maxSize: 1024, clamp: false),
                GrassDetail = ImportTex($"{GfxTexDir}/Grass_DetailAlbedo.png", isNormal: false, srgb: true, maxSize: 1024, clamp: false),
                TyreNormal = ImportTex($"{GfxTexDir}/TyreTread_Normal.png", isNormal: true, srgb: false, maxSize: 512, clamp: false),
                CarDetail = ImportTex($"{GfxTexDir}/Car_DetailAlbedo.png", isNormal: false, srgb: true, maxSize: 512, clamp: false),
                CarOrangePeel = ImportTex($"{GfxTexDir}/Car_OrangePeel_Normal.png", isNormal: true, srgb: false, maxSize: 512, clamp: false),
                ContactAo = ImportTex($"{GfxTexDir}/Car_ContactAO.png", isNormal: false, srgb: true, maxSize: 512, clamp: true, alphaTransparent: true, ignoreMipLimit: true),
                DustMote = ImportTex($"{GfxTexDir}/Sunlit_DustMote.png", isNormal: false, srgb: true, maxSize: 128, clamp: true, alphaTransparent: true)
            };
        }

        private static Texture2D ImportTex(string path, bool isNormal, bool srgb, int maxSize, bool clamp, bool alphaTransparent = false, bool ignoreMipLimit = false)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb;
                ti.alphaIsTransparency = alphaTransparent;
                ti.maxTextureSize = maxSize;
                ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                ti.filterMode = clamp ? FilterMode.Bilinear : FilterMode.Trilinear;
                ti.anisoLevel = clamp ? 1 : 16;
                ti.mipmapEnabled = !ignoreMipLimit;
                ti.ignoreMipmapLimit = ignoreMipLimit;
                ti.textureCompression = ignoreMipLimit ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Texture2D ConvertGltfMetallicRoughnessToUrp(Texture srcTex, string outName, float minSmooth, float maxSmooth, float metallicScale = 1f)
        {
            if (srcTex == null) return null;
            string outPath = $"{GfxTexDir}/{outName}.png";
            int w = Mathf.Clamp(srcTex.width, 64, 1024);
            int h = Mathf.Clamp(srcTex.height, 64, 1024);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            Graphics.Blit(srcTex, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            var px = read.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                // glTF metallicRoughnessTexture: B = Metallic, G = Roughness
                float metal = (px[i].b / 255f) * metallicScale;
                float rough = px[i].g / 255f;
                float smooth = Mathf.Clamp(1f - rough, minSmooth, maxSmooth);
                byte mB = (byte)Mathf.RoundToInt(Mathf.Clamp01(metal) * 255f);
                byte sB = (byte)Mathf.RoundToInt(Mathf.Clamp01(smooth) * 255f);
                px[i] = new Color32(mB, 0, 0, sB);
            }
            read.SetPixels32(px);
            File.WriteAllBytes(outPath, read.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(read);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            return ImportTex(outPath, isNormal: false, srgb: false, maxSize: 1024, clamp: false);
        }

        private static Texture2D CopyTextureAsLinearOrSrgb(Texture srcTex, string outName, bool isNormal)
        {
            if (srcTex == null) return null;
            string outPath = $"{GfxTexDir}/{outName}.png";
            int w = Mathf.Clamp(srcTex.width, 32, 2048);
            int h = Mathf.Clamp(srcTex.height, 32, 2048);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, isNormal ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(srcTex, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false, isNormal);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(outPath, read.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(read);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            return ImportTex(outPath, isNormal: isNormal, srgb: !isNormal, maxSize: 2048, clamp: false);
        }

        private static Material CreateOrUpdateSkyMaterial()
        {
            string path = $"{GfxMatDir}/Overdrive_AtmosphericSky.mat";
            var sh = Shader.Find("Overdrive/AtmosphericSky");
            if (sh == null) throw new InvalidOperationException("Missing shader Overdrive/AtmosphericSky");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static DayNightConfigSO CreateOrUpdateDayNightConfig()
        {
            string path = $"{GfxSoDir}/DefaultDayNightConfig.asset";
            var cfg = AssetDatabase.LoadAssetAtPath<DayNightConfigSO>(path);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<DayNightConfigSO>();
                AssetDatabase.CreateAsset(cfg, path);
            }
            cfg.PopulateDefaultCurves();
            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static Material CreateOrUpdateHeadlightBeamMaterial()
        {
            string path = $"{GfxMatDir}/HeadlightBeamCone.mat";
            var sh = Shader.Find("Overdrive/VolumetricHeadlightBeam");
            if (sh == null) throw new InvalidOperationException("Missing shader Overdrive/VolumetricHeadlightBeam");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            mat.SetColor("_BeamColor", new Color(1.0f, 0.96f, 0.86f, 1.0f));
            mat.SetFloat("_Intensity", 0.30f);
            mat.SetFloat("_FadePower", 2.1f);
            mat.SetFloat("_FresnelPower", 2.2f);
            mat.SetFloat("_NearFade", 0.08f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateContactAoMaterial(Texture2D aoTex)
        {
            string path = $"{GfxMatDir}/Car_ContactAO.mat";
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            mat.SetTexture("_BaseMap", aoTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent - 20;
            mat.doubleSidedGI = false;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateDarkCabinMaterial()
        {
            string path = $"{GfxMatDir}/DarkCabinShell.mat";
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            mat.SetColor("_BaseColor", new Color(0.025f, 0.028f, 0.036f, 1f));
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.12f);
            mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.doubleSidedGI = false;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateDustMoteMaterial(Texture2D moteTex)
        {
            string path = $"{GfxMatDir}/SunlitDustMote.mat";
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            TyreEffectsManager.ConfigureUrpParticleMaterial(mat, moteTex);
            mat.SetColor("_BaseColor", new Color(1.0f, 0.90f, 0.72f, 0.48f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void UpgradeCarMaterials(GraphicsTextures tex)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { CarMatDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                string nm = mat.name;

                if (nm == "CarLens_Emissive" || nm == "RearViewScreen")
                {
                    mat.doubleSidedGI = false;
                    EditorUtility.SetDirty(mat);
                    continue;
                }

                // Read existing glTFast properties BEFORE swapping shader
                Texture origBase = mat.HasProperty("baseColorTexture") ? mat.GetTexture("baseColorTexture") : (mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null);
                Color origCol = mat.HasProperty("baseColorFactor") ? mat.GetColor("baseColorFactor") : (mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white);
                Texture origNormal = mat.HasProperty("normalTexture") ? mat.GetTexture("normalTexture") : (mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null);
                Texture origMr = mat.HasProperty("metallicRoughnessTexture") ? mat.GetTexture("metallicRoughnessTexture") : null;
                float origMetal = mat.HasProperty("metallicFactor") ? mat.GetFloat("metallicFactor") : 0f;
                float origRough = mat.HasProperty("roughnessFactor") ? mat.GetFloat("roughnessFactor") : 0.5f;
                bool wasTransparent = nm.Contains("Window") || nm.Contains("red_glass");

                // Save crisp Paint texture working copy with Trilinear/Aniso 16x if Paint material
                if (nm.Contains("Paint_Material") && origBase != null && origBase.width <= 128)
                {
                    var paintCopy = CopyTextureAsLinearOrSrgb(origBase, "CarPaint_Livery_Copy", isNormal: false);
                    if (paintCopy != null) origBase = paintCopy;
                }

                mat.shader = urpLit;
                mat.doubleSidedGI = false;
                mat.enableInstancing = false; // SRP Batcher priority
                mat.SetFloat("_Cull", (float)CullMode.Back);
                mat.SetFloat("_WorkflowMode", 1f);
                mat.DisableKeyword("_TRANSMISSION");

                if (origBase != null) mat.SetTexture("_BaseMap", origBase);
                mat.SetColor("_BaseColor", origCol);

                if (wasTransparent)
                {
                    // Crisp tinted reflective car glass / red taillight glass
                    bool isRedGlass = nm.Contains("red_glass");
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.SetColor("_BaseColor", isRedGlass
                        ? new Color(0.55f, 0.04f, 0.04f, 0.72f)
                        : new Color(0.03f, 0.05f, 0.08f, 0.58f));
                    mat.SetFloat("_Metallic", 0.14f);
                    mat.SetFloat("_Smoothness", 0.96f);
                    mat.SetFloat("_EnvironmentReflections", 1f);
                    mat.SetFloat("_SpecularHighlights", 1f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    mat.SetFloat("_Surface", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                    mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    mat.SetFloat("_ZWrite", 1f);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;

                    if (nm.Contains("Badge") || nm.Contains("LicensePlate") || nm.Contains("CallipersCalliperBadge"))
                    {
                        mat.SetFloat("_AlphaClip", 1f);
                        mat.SetFloat("_Cutoff", 0.35f);
                        mat.EnableKeyword("_ALPHATEST_ON");
                        mat.renderQueue = (int)RenderQueue.AlphaTest;
                    }
                    else
                    {
                        mat.SetFloat("_AlphaClip", 0f);
                        mat.DisableKeyword("_ALPHATEST_ON");
                    }

                    // Apply normal map if present (preserve glTF normals)
                    if (origNormal != null)
                    {
                        mat.SetTexture("_BumpMap", origNormal);
                        mat.SetFloat("_BumpScale", 1.0f);
                        mat.EnableKeyword("_NORMALMAP");
                    }

                    // Specific high-craft material tuning
                    if (nm.Contains("Paint_Material"))
                    {
                        mat.SetFloat("_Metallic", 0.28f);
                        mat.SetFloat("_Smoothness", 0.90f);
                        // Clear-coat automotive paint
                        mat.SetFloat("_ClearCoatMask", 0.88f);
                        mat.SetFloat("_ClearCoatSmoothness", 0.95f);
                        mat.EnableKeyword("_CLEARCOAT");
                        // Subtle orange-peel normal + light micro-detail
                        mat.SetTexture("_DetailAlbedoMap", tex.CarDetail);
                        mat.SetTexture("_DetailNormalMap", tex.CarOrangePeel);
                        mat.SetTextureScale("_DetailAlbedoMap", new Vector2(18f, 18f));
                        mat.SetTextureScale("_DetailNormalMap", new Vector2(18f, 18f));
                        mat.SetFloat("_DetailAlbedoMapScale", 0.18f);
                        mat.SetFloat("_DetailNormalMapScale", 0.12f);
                        mat.EnableKeyword("_DETAIL_MULX2");
                    }
                    else if (nm.Contains("Carbon1"))
                    {
                        mat.SetFloat("_Metallic", 0.35f);
                        mat.SetFloat("_Smoothness", 0.72f);
                        mat.SetFloat("_ClearCoatMask", 0.55f);
                        mat.SetFloat("_ClearCoatSmoothness", 0.88f);
                        mat.EnableKeyword("_CLEARCOAT");
                    }
                    else if (nm.Contains("Wheel1A"))
                    {
                        if (origMr != null)
                        {
                            var mg = ConvertGltfMetallicRoughnessToUrp(origMr, "CarWheel_MetallicSmooth", 0.16f, 0.88f);
                            mat.SetTexture("_MetallicGlossMap", mg);
                            mat.SetFloat("_Smoothness", 1.0f);
                            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                        }
                        else
                        {
                            mat.SetFloat("_Metallic", 0.5f);
                            mat.SetFloat("_Smoothness", 0.55f);
                        }
                        if (origNormal == null && tex.TyreNormal != null)
                        {
                            mat.SetTexture("_BumpMap", tex.TyreNormal);
                            mat.SetFloat("_BumpScale", 0.5f);
                            mat.EnableKeyword("_NORMALMAP");
                        }
                    }
                    else if (nm.Contains("Coloured_Material"))
                    {
                        if (origMr != null)
                        {
                            var mg = ConvertGltfMetallicRoughnessToUrp(origMr, "CarColoured_MetallicSmooth", 0.25f, 0.90f);
                            mat.SetTexture("_MetallicGlossMap", mg);
                            mat.SetFloat("_Smoothness", 1.0f);
                            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                        }
                        else
                        {
                            mat.SetFloat("_Metallic", Mathf.Clamp01(origMetal * 0.6f));
                            mat.SetFloat("_Smoothness", 0.78f);
                        }
                    }
                    else if (nm.Contains("emis"))
                    {
                        mat.SetColor("_EmissionColor", new Color(0.95f, 0.95f, 1.0f) * 1.1f);
                        mat.EnableKeyword("_EMISSION");
                        mat.SetFloat("_Smoothness", 0.75f);
                    }
                    else
                    {
                        mat.SetFloat("_Metallic", Mathf.Clamp(origMetal * 0.65f, 0f, 0.92f));
                        mat.SetFloat("_Smoothness", Mathf.Clamp(1f - origRough, 0.18f, 0.82f));
                    }
                }

                EditorUtility.SetDirty(mat);
            }
        }

        private static Material[] UpgradeMapMaterials(GraphicsTextures tex)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            var foliageSh = Shader.Find("Overdrive/FoliageCutout");
            var roadMats = new List<Material>();
            if (urpLit == null || !Directory.Exists(MapMatDir)) return roadMats.ToArray();

            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MapMatDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                string nm = mat.name;
                string lower = nm.ToLowerInvariant();

                // Read existing glTFast properties BEFORE swapping shader
                Texture origBase = mat.HasProperty("baseColorTexture") ? mat.GetTexture("baseColorTexture") : (mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null);
                Texture origNormal = mat.HasProperty("normalTexture") ? mat.GetTexture("normalTexture") : (mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null);
                Texture origMr = mat.HasProperty("metallicRoughnessTexture") ? mat.GetTexture("metallicRoughnessTexture") : null;
                Color origCol = mat.HasProperty("baseColorFactor") ? mat.GetColor("baseColorFactor") : (mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white);

                // Strictly matte alpha-cutout backlit foliage!
                if (lower.Contains("vegetation") && foliageSh != null)
                {
                    mat.shader = foliageSh;
                    if (origBase != null) mat.SetTexture("_BaseMap", origBase);
                    mat.SetColor("_BaseColor", new Color(0.95f, 0.98f, 0.92f, 1f));
                    mat.SetFloat("_Cutoff", 0.42f);
                    mat.SetColor("_BacklightColor", new Color(0.80f, 0.92f, 0.28f, 1f));
                    mat.SetFloat("_BacklightStrength", 0.48f);
                    mat.SetFloat("_WrapFactor", 0.30f);
                    mat.SetFloat("_ShadowStrength", 0.65f);
                    mat.enableInstancing = true;
                    mat.doubleSidedGI = false;
                    mat.renderQueue = (int)RenderQueue.AlphaTest;
                    EditorUtility.SetDirty(mat);
                    continue;
                }

                // Skip invisible Default-Material (alpha 0)
                if (nm == "Default-Material")
                {
                    mat.doubleSidedGI = false;
                    EditorUtility.SetDirty(mat);
                    continue;
                }

                mat.shader = urpLit;
                mat.doubleSidedGI = false;
                mat.enableInstancing = false; // SRP Batcher priority!
                mat.SetFloat("_Cull", (float)CullMode.Back);
                mat.SetFloat("_WorkflowMode", 1f);
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.Geometry;

                if (origBase != null) mat.SetTexture("_BaseMap", origBase);
                mat.SetColor("_BaseColor", origCol);
                if (origNormal != null)
                {
                    mat.SetTexture("_BumpMap", origNormal);
                    mat.SetFloat("_BumpScale", 1f);
                    mat.EnableKeyword("_NORMALMAP");
                }

                if (lower.Contains("street") || lower.Contains("parking"))
                {
                    // Asphalt roads: matte dry, smooth wet puddles via WetRoadController!
                    // Use _DetailAlbedoMap + _DetailNormalMap for independent crisp tiling!
                    mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_Smoothness", 1.0f);
                    mat.SetTexture("_MetallicGlossMap", tex.AsphaltDryMg);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetTexture("_DetailAlbedoMap", tex.AsphaltDetail);
                    mat.SetTexture("_DetailNormalMap", tex.AsphaltNormal);
                    mat.SetTextureScale("_DetailAlbedoMap", new Vector2(14f, 14f));
                    mat.SetFloat("_DetailAlbedoMapScale", 0.44f);
                    mat.SetFloat("_DetailNormalMapScale", 0.90f);
                    mat.EnableKeyword("_DETAIL_MULX2");
                    roadMats.Add(mat);
                }
                else if (lower.Contains("water") || lower.Contains("ocean"))
                {
                    // Glossy Fresnel water reflecting AtmosphericSky (no 2nd-camera planar cost!)
                    mat.SetColor("_BaseColor", nm == "OceanWater"
                        ? new Color(0.05f, 0.20f, 0.34f, 1f)
                        : new Color(0.06f, 0.22f, 0.38f, 1f));
                    mat.SetFloat("_Metallic", 0.10f);
                    mat.SetFloat("_Smoothness", 0.95f);
                    mat.SetFloat("_EnvironmentReflections", 1f);
                }
                else if (lower.Contains("building"))
                {
                    // Building facades: preserve metallic/glass variation while keeping concrete matte!
                    if (origMr != null)
                    {
                        var bMg = ConvertGltfMetallicRoughnessToUrp(origMr, $"{nm}_MetallicSmooth", 0.12f, 0.86f, metallicScale: 0.45f);
                        mat.SetTexture("_MetallicGlossMap", bMg);
                        mat.SetFloat("_Smoothness", 1.0f);
                        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                    else
                    {
                        mat.SetFloat("_Metallic", 0.08f);
                        mat.SetFloat("_Smoothness", 0.34f);
                    }
                    mat.SetTexture("_DetailAlbedoMap", tex.BuildingDetail);
                    mat.SetTexture("_DetailNormalMap", tex.BuildingNormal);
                    mat.SetTextureScale("_DetailAlbedoMap", new Vector2(10f, 10f));
                    mat.SetFloat("_DetailAlbedoMapScale", 0.28f);
                    mat.SetFloat("_DetailNormalMapScale", 0.52f);
                    mat.EnableKeyword("_DETAIL_MULX2");
                }
                else if (lower.Contains("blocks") || lower.Contains("materialpiso") || lower.Contains("auxiliar") || lower.Contains("pisosombra"))
                {
                    // Sidewalks, curbs, plazas, ground blocks: matte concrete with subtle cracks/grain
                    mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_Smoothness", 0.18f);
                    mat.SetTexture("_DetailAlbedoMap", tex.ConcreteDetail);
                    mat.SetTexture("_DetailNormalMap", tex.ConcreteNormal);
                    mat.SetTextureScale("_DetailAlbedoMap", new Vector2(18f, 18f));
                    mat.SetFloat("_DetailAlbedoMapScale", 0.36f);
                    mat.SetFloat("_DetailNormalMapScale", 0.65f);
                    mat.EnableKeyword("_DETAIL_MULX2");
                }
                else if (lower.Contains("grass"))
                {
                    mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_Smoothness", 0.06f);
                    mat.SetTexture("_DetailAlbedoMap", tex.GrassDetail);
                    mat.SetTexture("_DetailNormalMap", tex.GrassNormal);
                    mat.SetTextureScale("_DetailAlbedoMap", new Vector2(16f, 16f));
                    mat.SetFloat("_DetailAlbedoMapScale", 0.35f);
                    mat.SetFloat("_DetailNormalMapScale", 0.72f);
                    mat.EnableKeyword("_DETAIL_MULX2");
                }
                else
                {
                    mat.SetFloat("_Metallic", 0.05f);
                    mat.SetFloat("_Smoothness", 0.28f);
                }

                EditorUtility.SetDirty(mat);
            }
            return roadMats.ToArray();
        }

        private static void OptimizeRenderers()
        {
            // PC_Renderer: switch Forward+ -> Forward (lighter on iGPU), turn ShadowTransparentReceive OFF,
            // and set SSAO to HALF-RES (Downsample = 1) with Low samples -> massive 2K FPS win!
            var pc = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(PcRendererPath);
            if (pc != null)
            {
                var so = new SerializedObject(pc);
                SetInt(so, "m_RenderingMode", 0); // Forward
                SetBool(so, "m_ShadowTransparentReceive", false);
                so.ApplyModifiedPropertiesWithoutUndo();

                foreach (var feat in pc.rendererFeatures)
                {
                    if (feat == null) continue;
                    if (feat.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
                    {
                        var fso = new SerializedObject(feat);
                        fso.FindProperty("m_Active").boolValue = true;
                        var settingsProp = fso.FindProperty("m_Settings");
                        if (settingsProp != null)
                        {
                            SetInt(settingsProp, "Downsample", 1);          // HALF-RES (4x faster at 2K!)
                            SetInt(settingsProp, "Source", 1);              // DepthNormals
                            SetInt(settingsProp, "NormalSamples", 0);       // Low
                            SetInt(settingsProp, "Samples", 0);             // Low (4 samples)
                            SetInt(settingsProp, "BlurQuality", 0);         // High/Fast bilateral
                            SetFloat(settingsProp, "Intensity", 0.44f);
                            SetFloat(settingsProp, "DirectLightingStrength", 0.16f);
                            SetFloat(settingsProp, "Radius", 0.34f);
                            SetFloat(settingsProp, "Falloff", 90f);
                        }
                        fso.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(feat);
                    }
                }
                EditorUtility.SetDirty(pc);
            }

            // Mobile_Renderer: ensure clean Forward, no SSAO, no transparent shadow receive
            var mob = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(MobileRendererPath);
            if (mob != null)
            {
                var so = new SerializedObject(mob);
                SetInt(so, "m_RenderingMode", 0);
                SetBool(so, "m_ShadowTransparentReceive", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(mob);
            }
        }

        private static UniversalRenderPipelineAsset CreateOrUpdateUrpAsset(string fileName, string rendererPath, GraphicsPreset preset)
        {
            string dstPath = $"{PresetDir}/{fileName}";
            if (!File.Exists(dstPath))
            {
                string src = preset == GraphicsPreset.High ? "Assets/Settings/PC_RPAsset.asset" : "Assets/Settings/Mobile_RPAsset.asset";
                AssetDatabase.CopyAsset(src, dstPath);
                AssetDatabase.ImportAsset(dstPath);
            }
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(dstPath);
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererPath);
            if (asset == null) throw new InvalidOperationException($"Missing URP asset {dstPath}");

            var so = new SerializedObject(asset);
            var listProp = so.FindProperty("m_RendererDataList");
            if (listProp != null && listProp.arraySize > 0 && renderer != null)
                listProp.GetArrayElementAtIndex(0).objectReferenceValue = renderer;

            // Razor-sharp Render Scale 1.0 on ALL presets! NEVER stack MSAA with SMAA!
            SetFloat(so, "m_RenderScale", 1.0f);
            SetInt(so, "m_MSAA", 1);
            SetBool(so, "m_SupportsHDR", true);
            SetBool(so, "m_UseSRPBatcher", true);
            SetBool(so, "m_RequireDepthTexture", false);
            SetBool(so, "m_RequireOpaqueTexture", false);
            SetBool(so, "m_AdditionalLightShadowsSupported", false);
            SetBool(so, "m_ReflectionProbeBlending", true);
            SetBool(so, "m_ReflectionProbeBoxProjection", false);
            SetBool(so, "m_SupportDataDrivenLensFlare", false);
            SetBool(so, "m_SupportScreenSpaceLensFlare", false);

            if (preset == GraphicsPreset.Low)
            {
                SetInt(so, "m_MainLightShadowmapResolution", 1024);
                SetFloat(so, "m_ShadowDistance", 32f);
                SetInt(so, "m_ShadowCascadeCount", 1);
                SetBool(so, "m_SoftShadowsSupported", false);
                SetFloat(so, "m_ShadowDepthBias", 0.45f);
                SetFloat(so, "m_ShadowNormalBias", 0.85f);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 2);
                SetInt(so, "m_ColorGradingLutSize", 16);
            }
            else if (preset == GraphicsPreset.Medium)
            {
                SetInt(so, "m_MainLightShadowmapResolution", 2048);
                SetFloat(so, "m_ShadowDistance", 60f);
                SetInt(so, "m_ShadowCascadeCount", 2);
                SetFloat(so, "m_Cascade2Split", 0.30f);
                SetFloat(so, "m_CascadeBorder", 0.12f);
                SetBool(so, "m_SoftShadowsSupported", true);
                SetInt(so, "m_SoftShadowQuality", 1); // Low soft shadows
                SetFloat(so, "m_ShadowDepthBias", 0.30f);
                SetFloat(so, "m_ShadowNormalBias", 0.72f);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 4);
                SetInt(so, "m_ColorGradingLutSize", 32);
            }
            else
            {
                SetInt(so, "m_MainLightShadowmapResolution", 2048);
                SetFloat(so, "m_ShadowDistance", 90f);
                SetInt(so, "m_ShadowCascadeCount", 4);
                var c4 = so.FindProperty("m_Cascade4Split");
                if (c4 != null) c4.vector3Value = new Vector3(0.08f, 0.22f, 0.48f);
                SetFloat(so, "m_CascadeBorder", 0.10f);
                SetBool(so, "m_SoftShadowsSupported", true);
                SetInt(so, "m_SoftShadowQuality", 2); // Medium crisp & fast
                SetFloat(so, "m_ShadowDepthBias", 0.22f);
                SetFloat(so, "m_ShadowNormalBias", 0.62f);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 4);
                SetInt(so, "m_ColorGradingLutSize", 32);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static VolumeProfile CreateOrUpdateVolumeProfile(string fileName, GraphicsPreset preset)
        {
            string path = $"{VolDir}/{fileName}";
            var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (prof == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(prof, path);
            }
            else
            {
                // Rebuild cleanly so re-running is idempotent
                for (int i = prof.components.Count - 1; i >= 0; i--)
                {
                    var c = prof.components[i];
                    if (c != null) Undo.DestroyObjectImmediate(c);
                }
                prof.components.Clear();
            }

            var tm = prof.Add<Tonemapping>(true);
            tm.mode.Override(preset == GraphicsPreset.Low ? TonemappingMode.Neutral : TonemappingMode.ACES);

            var ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.05f);
            ca.contrast.Override(preset == GraphicsPreset.High ? 9f : (preset == GraphicsPreset.Medium ? 6f : 3f));
            ca.saturation.Override(preset == GraphicsPreset.High ? 10f : (preset == GraphicsPreset.Medium ? 8f : 4f));

            if (preset != GraphicsPreset.Low)
            {
                var st = prof.Add<SplitToning>(true);
                st.shadows.Override(new Color(0.41f, 0.46f, 0.58f));
                st.highlights.Override(new Color(0.62f, 0.52f, 0.41f));
                st.balance.Override(-8f);

                var bloom = prof.Add<Bloom>(true);
                bloom.threshold.Override(preset == GraphicsPreset.High ? 1.35f : 1.42f);
                bloom.intensity.Override(preset == GraphicsPreset.High ? 0.26f : 0.19f);
                bloom.scatter.Override(preset == GraphicsPreset.High ? 0.55f : 0.48f);
                bloom.highQualityFiltering.Override(false); // Fast on iGPU!
                bloom.maxIterations.Override(5);

                var vig = prof.Add<Vignette>(true);
                vig.intensity.Override(preset == GraphicsPreset.High ? 0.18f : 0.14f);
                vig.smoothness.Override(0.32f);

                var grain = prof.Add<FilmGrain>(true);
                grain.type.Override(FilmGrainLookup.Thin1);
                grain.intensity.Override(preset == GraphicsPreset.High ? 0.11f : 0.07f);
                grain.response.Override(0.8f);
            }

            if (preset == GraphicsPreset.High)
            {
                var mb = prof.Add<MotionBlur>(true);
                mb.active = false; // Enabled dynamically by DynamicPostProcessController at high speed!
                mb.mode.Override(MotionBlurMode.CameraOnly);
                mb.quality.Override(MotionBlurQuality.Low);
                mb.intensity.Override(0f);
                mb.clamp.Override(0.045f);
            }

            EditorUtility.SetDirty(prof);
            return prof;
        }

        private static void OptimizeCarPrefab(Material aoMat, Material cabinMat, Material beamMat)
        {
            var root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            try
            {
                // 1. Permanently hide unseen 28.8k-tri engine bay
                var engineList = new List<GameObject>();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.Contains("Kit1_Engine_Geo_lodA"))
                    {
                        t.gameObject.SetActive(false);
                        engineList.Add(t.gameObject);
                    }
                }

                // 2. Collect high-poly interior objects (hidden in external Chase/Free view!)
                var interiorList = new List<GameObject>();
                var p2 = root.transform.Find("Phase2Parts");
                if (p2 != null)
                {
                    var intNw = p2.Find("InteriorNoWheel");
                    if (intNw != null) interiorList.Add(intNw.gameObject);
                    var swPivot = p2.Find("SteeringWheelPivot");
                    if (swPivot != null) interiorList.Add(swPivot.gameObject);
                }
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.Contains("Kit1_InteriorTilling"))
                        interiorList.Add(t.gameObject);
                }

                // Clean old helper objects for idempotency
                DestroyIfExists(root.transform, "Car_ContactAO");
                DestroyIfExists(root.transform, "DarkCabinShell");
                DestroyIfExists(root.transform, "CarReflectionProbe");
                var lightsRig = root.transform.Find("CarLightsRig");
                if (lightsRig != null)
                {
                    foreach (var n in new[] { "LowBeamCone_L", "LowBeamCone_R", "HighBeamCone_L", "HighBeamCone_R" })
                        DestroyIfExists(lightsRig, n);
                }

                // 3. Soft Grounding Contact AO Quad underneath chassis (ALL presets including Low!)
                var ao = GameObject.CreatePrimitive(PrimitiveType.Quad);
                ao.name = "Car_ContactAO";
                ao.transform.SetParent(root.transform, false);
                ao.transform.localPosition = new Vector3(0f, 0.035f, 0f);
                ao.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                ao.transform.localScale = new Vector3(2.35f, 5.15f, 1f);
                UnityEngine.Object.DestroyImmediate(ao.GetComponent<Collider>());
                var aoRend = ao.GetComponent<MeshRenderer>();
                aoRend.sharedMaterial = aoMat;
                aoRend.shadowCastingMode = ShadowCastingMode.Off;
                aoRend.receiveShadows = false;

                // 4. Delete any legacy DarkCabinShell placeholder (real interior is shown with lightweight LOD!)
                DestroyIfExists(root.transform, "DarkCabinShell");

                // 5. Smart amortized Reflection Probe attached to car (raised above roof + world-enclosing bounds)
                var probeGo = new GameObject("CarReflectionProbe");
                probeGo.transform.SetParent(root.transform, false);
                probeGo.transform.localPosition = new Vector3(0f, 2.15f, 0f);
                var probe = probeGo.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                probe.resolution = 256;
                probe.size = new Vector3(4000f, 1000f, 4000f);
                probe.farClipPlane = 260f;
                probe.nearClipPlane = 2.5f;
                probe.boxProjection = false;
                probe.blendDistance = 0f;
                probe.clearFlags = ReflectionProbeClearFlags.Skybox;

                // 6. Lightweight Fresnel Volumetric Headlight Cones
                Mesh coneMesh = GetOrCreateConeMesh();
                var lowCones = new List<Renderer>();
                var highCones = new List<Renderer>();
                if (lightsRig != null)
                {
                    lowCones.Add(CreateBeamCone("LowBeamCone_L", lightsRig, coneMesh, beamMat, new Vector3(-0.70f, 0.66f, 2.26f), Quaternion.Euler(7f, -2f, 0f), new Vector3(1.25f, 0.95f, 11.5f)));
                    lowCones.Add(CreateBeamCone("LowBeamCone_R", lightsRig, coneMesh, beamMat, new Vector3( 0.70f, 0.66f, 2.26f), Quaternion.Euler(7f,  2f, 0f), new Vector3(1.25f, 0.95f, 11.5f)));
                    highCones.Add(CreateBeamCone("HighBeamCone_L", lightsRig, coneMesh, beamMat, new Vector3(-0.66f, 0.68f, 2.28f), Quaternion.Euler(1.2f, -1f, 0f), new Vector3(1.35f, 1.00f, 26f)));
                    highCones.Add(CreateBeamCone("HighBeamCone_R", lightsRig, coneMesh, beamMat, new Vector3( 0.66f, 0.68f, 2.28f), Quaternion.Euler(1.2f,  1f, 0f), new Vector3(1.35f, 1.00f, 26f)));
                }

                var lightsCtrl = root.GetComponent<CarLightsController>();
                if (lightsCtrl != null)
                    lightsCtrl.BindBeamCones(lowCones.ToArray(), highCones.ToArray());

                // 7. Attach & bind CarVisualOptimizer + Low-LOD meshes
                var opt = root.GetComponent<CarVisualOptimizer>();
                if (opt == null) opt = root.AddComponent<CarVisualOptimizer>();
                opt.BindReferences(engineList.ToArray(), ao, probe);

                BindLowLodMeshes(root, opt);

                PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void BindLowLodMeshes(GameObject root, CarVisualOptimizer opt)
        {
            var mapping = new (string nodeMatch, string file)[]
            {
                ("Wheel_FL", "Wheel_FL_Low.obj"),
                ("Wheel_FR", "Wheel_FR_Low.obj"),
                ("Wheel_RL", "Wheel_RL_Low.obj"),
                ("Wheel_RR", "Wheel_RR_Low.obj"),
                ("Kit1_Coloured_Geo_lodA", "Coloured_Low.obj"),
                ("Kit1_Paint_Geo_lodA", "Paint_Low.obj"),
                ("Lights_Front", "Lights_Front_Low.obj"),
                ("Lights_Rear", "Lights_Rear_Low.obj"),
                ("Kit1_Badge_Geo_lodA", "Badge_Low.obj"),
                ("Kit1_Carbon1_Geo_lodA", "Carbon1_Low.obj"),
            };

            var targets = new List<MeshFilter>();
            var highs = new List<Mesh>();
            var lows = new List<Mesh>();

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                bool active = true;
                var tr = mf.transform;
                while (tr != null) { if (!tr.gameObject.activeSelf) { active = false; break; } tr = tr.parent; }
                if (!active) continue;

                foreach (var entry in mapping)
                {
                    bool matched = mf.name.Contains(entry.nodeMatch) ||
                                   (mf.transform.parent != null && mf.transform.parent.name == entry.nodeMatch && mf.sharedMesh.triangles.Length / 3 > 1000);
                    if (!matched) continue;

                    string objPath = $"{CarLodDir}/{entry.file}";
                    var lowMesh = LoadMeshFromObj(objPath);
                    if (lowMesh != null)
                    {
                        targets.Add(mf);
                        highs.Add(mf.sharedMesh);
                        lows.Add(lowMesh);
                    }
                    break;
                }
            }
            opt.BindLodMeshes(targets.ToArray(), highs.ToArray(), lows.ToArray());
            Debug.Log($"[Overdrive] Bound {targets.Count} Low-LOD exterior car mesh pairs.");
        }

        private static Mesh LoadMeshFromObj(string assetPath)
        {
            // Parse raw OBJ in exact Unity mesh-space coordinates (no ModelImporter X-axis mirror!)
            // and cache as a native Unity Mesh .asset for instant runtime loading.
            if (!File.Exists(assetPath)) return null;
            string meshAssetPath = Path.ChangeExtension(assetPath, ".asset").Replace('\\', '/');
            var cached = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
            if (cached != null) return cached;

            var srcPos = new List<Vector3>();
            var srcUv = new List<Vector2>();
            var srcNrm = new List<Vector3>();
            var outVerts = new List<Vector3>();
            var outUvs = new List<Vector2>();
            var outNrms = new List<Vector3>();
            var outTris = new List<int>();
            var vertCache = new Dictionary<string, int>();

            foreach (var rawLine in File.ReadLines(assetPath))
            {
                if (rawLine.Length < 2) continue;
                if (rawLine.StartsWith("v "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 4)
                        srcPos.Add(new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3])));
                }
                else if (rawLine.StartsWith("vt "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3)
                        srcUv.Add(new Vector2(ParseF(p[1]), ParseF(p[2])));
                }
                else if (rawLine.StartsWith("vn "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 4)
                        srcNrm.Add(new Vector3(ParseF(p[1]), ParseF(p[2]), ParseF(p[3])));
                }
                else if (rawLine.StartsWith("f "))
                {
                    var p = rawLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 4) continue;
                    int idx0 = GetOrAddObjVert(p[1], srcPos, srcUv, srcNrm, outVerts, outUvs, outNrms, vertCache);
                    for (int i = 2; i < p.Length - 1; i++)
                    {
                        int idx1 = GetOrAddObjVert(p[i], srcPos, srcUv, srcNrm, outVerts, outUvs, outNrms, vertCache);
                        int idx2 = GetOrAddObjVert(p[i + 1], srcPos, srcUv, srcNrm, outVerts, outUvs, outNrms, vertCache);
                        outTris.Add(idx0);
                        outTris.Add(idx1);
                        outTris.Add(idx2);
                    }
                }
            }

            if (outVerts.Count == 0 || outTris.Count == 0) return null;
            var mesh = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(assetPath),
                indexFormat = outVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(outVerts);
            if (outUvs.Count == outVerts.Count && srcUv.Count > 0) mesh.SetUVs(0, outUvs);
            if (outNrms.Count == outVerts.Count && srcNrm.Count > 0) mesh.SetNormals(outNrms);
            else mesh.RecalculateNormals();
            mesh.SetTriangles(outTris, 0, true);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, meshAssetPath);
            return mesh;
        }

        private static float ParseF(string s)
        {
            return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static int GetOrAddObjVert(
            string token,
            List<Vector3> srcPos,
            List<Vector2> srcUv,
            List<Vector3> srcNrm,
            List<Vector3> outVerts,
            List<Vector2> outUvs,
            List<Vector3> outNrms,
            Dictionary<string, int> cache)
        {
            if (cache.TryGetValue(token, out int existing)) return existing;
            var parts = token.Split('/');
            int vi = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) - 1;
            int ti = (parts.Length > 1 && parts[1].Length > 0) ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) - 1 : -1;
            int ni = (parts.Length > 2 && parts[2].Length > 0) ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) - 1 : -1;

            int newIdx = outVerts.Count;
            outVerts.Add(vi >= 0 && vi < srcPos.Count ? srcPos[vi] : Vector3.zero);
            outUvs.Add(ti >= 0 && ti < srcUv.Count ? srcUv[ti] : Vector2.zero);
            outNrms.Add(ni >= 0 && ni < srcNrm.Count ? srcNrm[ni] : Vector3.up);
            cache[token] = newIdx;
            return newIdx;
        }

        private static Mesh GetOrCreateConeMesh()
        {
            string path = $"{GfxMatDir}/HeadlightCone.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            const int segs = 16;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // Open tapered cone along +Z from z=0 (r=0.06) to z=1 (r=0.5)
            for (int i = 0; i <= segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float cx = Mathf.Cos(a);
                float sy = Mathf.Sin(a);
                verts.Add(new Vector3(cx * 0.06f, sy * 0.06f, 0f));
                norms.Add(new Vector3(cx, sy, -0.35f).normalized);
                uvs.Add(new Vector2(i / (float)segs, 0f));

                verts.Add(new Vector3(cx * 0.50f, sy * 0.50f, 1f));
                norms.Add(new Vector3(cx, sy, -0.35f).normalized);
                uvs.Add(new Vector2(i / (float)segs, 1f));
            }
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2;
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0 + 3);
            }
            var mesh = new Mesh { name = "HeadlightCone" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static Renderer CreateBeamCone(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            return mr;
        }

        private static void OptimizeMapChunks()
        {
            string chunkDir = "Assets/Prefabs/MapChunks";
            if (!Directory.Exists(chunkDir)) return;

            int modified = 0;
            int shadowsDisabled = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { chunkDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".prefab")) continue;

                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool changed = false;
                    foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        string nm = mr.name;
                        bool isVeg = nm.Contains("__Vegetation__");
                        bool isGround = nm.Contains("__GroundBlocks__") || nm.Contains("__Road__") || nm.Contains("__Dirt__") || nm.Contains("__Water__");
                        bool isSmallProp = nm.Contains("__Accesories") || nm.Contains("__Obstacles") || nm.Contains("__container") || nm.Contains("__Billboard") || nm.Contains("__Default_Material");
                        bool isBuilding = nm.Contains("__Building") || nm.Contains("__Buildings_text") || nm.Contains("__MercedesTruck") || nm.Contains("__Peterbilt") || nm.Contains("__special_vehicl");

                        int targetLayer = isVeg ? LayerFoliage : (isGround ? LayerRoads : (isSmallProp ? LayerProps : (isBuilding ? LayerBuildings : 0)));
                        if (mr.gameObject.layer != targetLayer)
                        {
                            mr.gameObject.layer = targetLayer;
                            changed = true;
                        }

                        // Disable shadow casting on ground/roads/dirt/water/foliage/small props/invisible walls
                        if (isVeg || isGround || isSmallProp)
                        {
                            if (mr.shadowCastingMode != ShadowCastingMode.Off)
                            {
                                mr.shadowCastingMode = ShadowCastingMode.Off;
                                shadowsDisabled++;
                                changed = true;
                            }
                        }
                        if (mr.receiveShadows != (!nm.Contains("__Default_Material")))
                        {
                            mr.receiveShadows = !nm.Contains("__Default_Material");
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        modified++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            Debug.Log($"[Overdrive] Optimized {modified} map chunk prefabs ({shadowsDisabled} shadow casters turned off, layers assigned).");
        }

        private static void WireScene(
            string scenePath,
            UniversalRenderPipelineAsset lowRp,
            UniversalRenderPipelineAsset medRp,
            UniversalRenderPipelineAsset highRp,
            VolumeProfile lowVol,
            VolumeProfile medVol,
            VolumeProfile highVol,
            Material skyMat,
            DayNightConfigSO dnConfig,
            Material dustMat,
            Material[] roadMats,
            GraphicsTextures tex)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var cam = Camera.main;
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var sun = RenderSettings.sun;

            // 1. Main Camera: add UniversalAdditionalCameraData, SMAA High, PostFX ON, HDR ON, MSAA OFF
            if (cam != null)
            {
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.clearFlags = CameraClearFlags.Skybox;
                var uacd = cam.GetComponent<UniversalAdditionalCameraData>();
                if (uacd == null) uacd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                uacd.renderPostProcessing = true;
                uacd.dithering = true;
                uacd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                uacd.antialiasingQuality = AntialiasingQuality.High;
                EditorUtility.SetDirty(cam);
                EditorUtility.SetDirty(uacd);
            }

            // 2. Global Volume
            Volume vol = UnityEngine.Object.FindAnyObjectByType<Volume>();
            if (vol == null)
            {
                var vGo = new GameObject("Global Volume");
                vol = vGo.AddComponent<Volume>();
            }
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.weight = 1f;
            vol.sharedProfile = highVol;
            EditorUtility.SetDirty(vol);

            // 3. Subtle Sunlit Dust Motes near camera (High only!)
            var oldMotes = GameObject.Find("SunlitDustMotes");
            if (oldMotes != null) UnityEngine.Object.DestroyImmediate(oldMotes);
            var motesGo = new GameObject("SunlitDustMotes");
            var ps = motesGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 45;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.18f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 8f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(24f, 9f, 24f);
            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.92f, 0.72f), 0f), new GradientColorKey(new Color(1f, 0.92f, 0.72f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.35f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = g;
            var psr = motesGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = dustMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            // 4. EnvironmentDayNight (20-min cycle starting at 16:45 Golden Hour!)
            var dn = UnityEngine.Object.FindAnyObjectByType<EnvironmentDayNight>();
            if (dn != null)
            {
                dn.BindReferences(sun, cam, skyMat, dnConfig, vol);
                dn.ApplyEditorPreview();
                EditorUtility.SetDirty(dn);
            }

            // 5. WetRoadController (with puddle MetallicSmooth + wet flattened Normal maps!)
            var wr = UnityEngine.Object.FindAnyObjectByType<WetRoadController>();
            if (wr != null)
            {
                wr.BindMaps(tex.AsphaltDryMg, tex.AsphaltWetMg, tex.AsphaltNormal, tex.AsphaltWetNormal);
                if (scenePath == OpenWorldPath && roadMats != null && roadMats.Length > 0)
                {
                    var wso = new SerializedObject(wr);
                    var arr = wso.FindProperty("roadMaterials");
                    if (arr != null)
                    {
                        arr.arraySize = roadMats.Length;
                        for (int i = 0; i < roadMats.Length; i++)
                            arr.GetArrayElementAtIndex(i).objectReferenceValue = roadMats[i];
                    }
                    wso.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(wr);
            }

            // 6. DynamicPostProcessController
            var dpp = UnityEngine.Object.FindAnyObjectByType<DynamicPostProcessController>();
            if (dpp == null)
            {
                var host = vol.gameObject;
                dpp = host.AddComponent<DynamicPostProcessController>();
            }
            dpp.BindReferences(car, cam, vol, ps);
            EditorUtility.SetDirty(dpp);

            // 7. GraphicsPresetController
            var gpc = UnityEngine.Object.FindAnyObjectByType<GraphicsPresetController>();
            if (gpc != null)
            {
                gpc.BindAssets(lowRp, medRp, highRp);
                gpc.BindVolumes(lowVol, medVol, highVol, vol);
                var gso = new SerializedObject(gpc);
                gso.FindProperty("mainCamera").objectReferenceValue = cam;
                gso.FindProperty("car").objectReferenceValue = car;
                gso.FindProperty("carOptimizer").objectReferenceValue = car != null ? car.GetComponent<CarVisualOptimizer>() : null;
                gso.FindProperty("dynamicPostProcess").objectReferenceValue = dpp;
                gso.FindProperty("environment").objectReferenceValue = dn;
                gso.FindProperty("globalVolume").objectReferenceValue = vol;
                gso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(gpc);
            }

            // 8. Sun shadow quality & OceanWater reflection safety
            if (sun != null)
            {
                sun.shadows = LightShadows.Soft;
                sun.shadowBias = 0.04f;
                sun.shadowNormalBias = 0.35f;
                EditorUtility.SetDirty(sun);
            }

            var ocean = GameObject.Find("OceanWaterPlane");
            if (ocean != null)
            {
                var or = ocean.GetComponent<Renderer>();
                if (or != null)
                {
                    or.shadowCastingMode = ShadowCastingMode.Off;
                    or.receiveShadows = true;
                }
            }

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void DestroyIfExists(Transform parent, string childName)
        {
            var c = parent.Find(childName);
            if (c != null) UnityEngine.Object.DestroyImmediate(c.gameObject);
        }

        private static void SetFloat(SerializedObject so, string prop, float val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.floatValue = val;
        }

        private static void SetFloat(SerializedProperty parent, string prop, float val)
        {
            var p = parent.FindPropertyRelative(prop);
            if (p != null) p.floatValue = val;
        }

        private static void SetInt(SerializedObject so, string prop, int val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.intValue = val;
        }

        private static void SetInt(SerializedProperty parent, string prop, int val)
        {
            var p = parent.FindPropertyRelative(prop);
            if (p != null) p.intValue = val;
        }

        private static void SetBool(SerializedObject so, string prop, bool val)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.boolValue = val;
        }
    }
}
