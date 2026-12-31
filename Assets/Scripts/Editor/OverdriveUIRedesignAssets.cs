using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TextCore.LowLevel;
using TMPro;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Step 1 of the OVERDRIVE UI Redesign:
    /// Configures asset imports (UI sprites with 9-slice borders, background.png, logo.png Windows icon,
    /// music.wav streaming looping 2D audio), generates Titan One TMP SDF font & materials,
    /// creates menu-only red Audi paint material, and builds all reusable UI prefabs in Assets/Prefabs/UI/.
    /// </summary>
    public static class OverdriveUIRedesignAssets
    {
        public const string SpritesDir = "Assets/UI/Sprites";
        public const string FontsDir = "Assets/UI/Fonts/TitanOne";
        public const string PrefabsDir = "Assets/Prefabs/UI";
        public const string FontTtfPath = FontsDir + "/TitanOne-Regular.ttf";
        public const string FontAssetPath = FontsDir + "/TitanOne SDF.asset";
        public const string RedCarMatPath = "Assets/UI/MenuCar_RedPaint.mat";
        public const string ContactShadowMatPath = "Assets/UI/MenuCar_ContactShadow.mat";
        public const string GarageRTPath = "Assets/UI/GarageCar_RT.renderTexture";

        // Exact DESIGN.md Palette
        public static readonly Color Cyan = Hex("#2AC5F3");
        public static readonly Color CyanEdge = Hex("#1B648E");
        public static readonly Color Pink = Hex("#FA2492");
        public static readonly Color PinkEdge = Hex("#AA1468");
        public static readonly Color Yellow = Hex("#FDB529");
        public static readonly Color YellowEdge = Hex("#B06F23");
        public static readonly Color Green = Hex("#3DD84A");
        public static readonly Color GreenEdge = Hex("#1B8330");
        public static readonly Color Navy = Hex("#27335C");
        public static readonly Color NavyEdge = Hex("#131E3E");
        public static readonly Color Ink = Hex("#242652");
        public static readonly Color White = Color.white;
        public static readonly Color OverCyan = Hex("#72E1F9");
        public static readonly Color DrivePink = Hex("#E94BA5");

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        [MenuItem("Overdrive/UI Redesign/1. Setup Fonts, Sprites, Icon, Music & Prefabs")]
        public static void RunAll()
        {
            EnsureDir("Assets/UI");
            EnsureDir(PrefabsDir);

            ConfigureImagesAndIcon();
            ConfigureMenuMusic();
            ConfigureSprites();

            var font = CreateOrLoadTitanOneFont();
            var outlineMat = CreateOrUpdateFontMaterial(font, "TitanOne_Outline.mat", Color.white, Ink, 0.24f, true);
            var thinMat = CreateOrUpdateFontMaterial(font, "TitanOne_OutlineThin.mat", Color.white, Ink, 0.16f, true);
            var inkMat = CreateOrUpdateFontMaterial(font, "TitanOne_InkFlat.mat", Ink, Ink, 0f, false);
            var overMat = CreateOrUpdateFontMaterial(font, "TitanOne_Wordmark_Over.mat", OverCyan, Color.white, 0.28f, false);
            var driveMat = CreateOrUpdateFontMaterial(font, "TitanOne_Wordmark_Drive.mat", DrivePink, Color.white, 0.28f, false);

            CreateMenuCarMaterials();
            CreateGarageRenderTexture();
            BuildAllPrefabs(font, outlineMat, thinMat, inkMat, overMat, driveMat);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Overdrive] UI Redesign Step 1 completed successfully.");
        }

        public static void EnsureDir(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureDir(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        public static Sprite LoadSprite(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"{SpritesDir}/{name}.png");
        }

        public static TMP_FontAsset LoadTitanFont() => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        public static Material LoadOutlineMat() => AssetDatabase.LoadAssetAtPath<Material>($"{FontsDir}/TitanOne_Outline.mat");
        public static Material LoadThinMat() => AssetDatabase.LoadAssetAtPath<Material>($"{FontsDir}/TitanOne_OutlineThin.mat");
        public static Material LoadInkMat() => AssetDatabase.LoadAssetAtPath<Material>($"{FontsDir}/TitanOne_InkFlat.mat");
        public static Material LoadOverMat() => AssetDatabase.LoadAssetAtPath<Material>($"{FontsDir}/TitanOne_Wordmark_Over.mat");
        public static Material LoadDriveMat() => AssetDatabase.LoadAssetAtPath<Material>($"{FontsDir}/TitanOne_Wordmark_Drive.mat");

        private static void ConfigureImagesAndIcon()
        {
            // background.png as crisp Sprite
            string bgPath = "Assets/Images/background.png";
            var bgImp = AssetImporter.GetAtPath(bgPath) as TextureImporter;
            if (bgImp != null)
            {
                bgImp.textureType = TextureImporterType.Sprite;
                bgImp.spriteImportMode = SpriteImportMode.Single;
                bgImp.mipmapEnabled = false;
                bgImp.ignoreMipmapLimit = true;
                bgImp.alphaIsTransparency = false;
                bgImp.filterMode = FilterMode.Bilinear;
                bgImp.maxTextureSize = 2048;
                bgImp.textureCompression = TextureImporterCompression.Uncompressed;
                bgImp.SaveAndReimport();
            }

            // logo.png as sharp Windows game icon (all Standalone sizes)
            string logoPath = "Assets/Images/logo.png";
            var logoImp = AssetImporter.GetAtPath(logoPath) as TextureImporter;
            if (logoImp != null)
            {
                logoImp.textureType = TextureImporterType.Default;
                logoImp.mipmapEnabled = false;
                logoImp.ignoreMipmapLimit = true;
                logoImp.alphaIsTransparency = true;
                logoImp.filterMode = FilterMode.Bilinear;
                logoImp.maxTextureSize = 2048;
                logoImp.textureCompression = TextureImporterCompression.Uncompressed;
                logoImp.npotScale = TextureImporterNPOTScale.None;
                logoImp.SaveAndReimport();
            }

            var logoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(logoPath);
            if (logoTex != null)
            {
                // Default icon
                PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { logoTex }, IconKind.Any);

                // All Standalone (Windows) icon sizes
                int[] sizes = PlayerSettings.GetIconSizes(UnityEditor.Build.NamedBuildTarget.Standalone, IconKind.Any);
                if (sizes != null && sizes.Length > 0)
                {
                    var icons = new Texture2D[sizes.Length];
                    for (int i = 0; i < sizes.Length; i++) icons[i] = logoTex;
                    PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Standalone, icons, IconKind.Any);
                }
                Debug.Log($"[Overdrive] Set logo.png as Windows game icon ({sizes?.Length ?? 0} sizes).");
            }
        }

        private static void ConfigureMenuMusic()
        {
            string musicPath = "Assets/Audio/music.wav";
            var imp = AssetImporter.GetAtPath(musicPath) as AudioImporter;
            if (imp == null) return;

            var sample = imp.defaultSampleSettings;
            sample.loadType = AudioClipLoadType.Streaming;
            sample.compressionFormat = AudioCompressionFormat.Vorbis;
            sample.quality = 0.8f;
            imp.defaultSampleSettings = sample;
            imp.forceToMono = false;
            imp.loadInBackground = true;
            imp.SaveAndReimport();

            // Also ensure meta marks 3D: 0 (2D audio) if present
            string metaPath = Path.Combine(Directory.GetCurrentDirectory(), musicPath + ".meta");
            if (File.Exists(metaPath))
            {
                string text = File.ReadAllText(metaPath);
                if (text.Contains("3D: 1"))
                {
                    text = text.Replace("3D: 1", "3D: 0");
                    File.WriteAllText(metaPath, text);
                    AssetDatabase.ImportAsset(musicPath, ImportAssetOptions.ForceUpdate);
                }
            }
            Debug.Log("[Overdrive] Configured music.wav as looping 2D Streaming audio.");
        }

        private static void ConfigureSprites()
        {
            var nineSlices = new Dictionary<string, Vector4>
            {
                ["btn_yellow"] = new Vector4(48, 52, 48, 44),
                ["btn_pink"] = new Vector4(48, 52, 48, 44),
                ["btn_cyan"] = new Vector4(48, 52, 48, 44),
                ["btn_navy"] = new Vector4(48, 52, 48, 44),
                ["btn_disabled"] = new Vector4(48, 52, 48, 44),
                ["btn_green"] = new Vector4(36, 40, 36, 36),
                ["btn_glow_white"] = new Vector4(62, 62, 62, 62),
                ["btn_glow_yellow"] = new Vector4(62, 62, 62, 62),
                ["window_navy"] = new Vector4(48, 54, 48, 48),
                ["window_header_cyan"] = new Vector4(42, 24, 42, 36),
                ["card_navy_dark"] = new Vector4(36, 36, 36, 36),
                ["slider_track_ink"] = new Vector4(24, 0, 24, 0),
                ["slider_fill_gradient"] = new Vector4(24, 0, 24, 0),
                ["pill_ink"] = new Vector4(32, 0, 32, 0),
                ["keycap_white"] = new Vector4(28, 34, 28, 28),
            };

            string[] files = Directory.GetFiles(SpritesDir, "*.png");
            foreach (string rawPath in files)
            {
                string path = rawPath.Replace("\\", "/");
                string stem = Path.GetFileNameWithoutExtension(path);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;

                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.mipmapEnabled = false;
                imp.ignoreMipmapLimit = true;
                imp.alphaIsTransparency = true;
                imp.filterMode = FilterMode.Bilinear;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.maxTextureSize = 1024;
                imp.wrapMode = stem == "pattern_zigzag" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;

                if (nineSlices.TryGetValue(stem, out Vector4 border))
                    imp.spriteBorder = border;
                else
                    imp.spriteBorder = Vector4.zero;

                imp.SaveAndReimport();
            }
        }

        public static TMP_FontAsset CreateOrLoadTitanOneFont()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (existing != null) return existing;

            var ttf = AssetDatabase.LoadAssetAtPath<Font>(FontTtfPath);
            if (ttf == null)
            {
                Debug.LogError("[Overdrive] Missing TitanOne-Regular.ttf at " + FontTtfPath);
                return null;
            }

            var fontAsset = TMP_FontAsset.CreateFontAsset(
                ttf, 90, 10, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fontAsset.name = "TitanOne SDF";

            // Pre-populate crisp ASCII glyphs so text renders immediately with zero missing characters
            string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,!?:;-+/%()[]<>'\"&*_•—";
            fontAsset.TryAddCharacters(chars);

            AssetDatabase.CreateAsset(fontAsset, FontAssetPath);
            if (fontAsset.atlasTexture != null)
            {
                fontAsset.atlasTexture.name = "TitanOne SDF Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
            }
            if (fontAsset.material != null)
            {
                fontAsset.material.name = "TitanOne SDF Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }
            AssetDatabase.SaveAssets();
            return fontAsset;
        }

        private static Material CreateOrUpdateFontMaterial(
            TMP_FontAsset font, string matFile, Color faceColor, Color outlineColor, float outlineWidth, bool shadow)
        {
            if (font == null || font.material == null) return null;
            string path = $"{FontsDir}/{matFile}";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(font.material);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.CopyPropertiesFromMaterial(font.material);
            mat.SetColor(ShaderUtilities.ID_FaceColor, faceColor);
            if (outlineWidth > 0.001f)
            {
                mat.EnableKeyword("OUTLINE_ON");
                mat.SetColor(ShaderUtilities.ID_OutlineColor, outlineColor);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, outlineWidth);
                mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.04f);
            }
            else
            {
                mat.DisableKeyword("OUTLINE_ON");
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
            }

            if (shadow)
            {
                mat.EnableKeyword("UNDERLAY_ON");
                mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(Ink.r, Ink.g, Ink.b, 0.90f));
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.65f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.25f);
                mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.05f);
            }
            else
            {
                mat.DisableKeyword("UNDERLAY_ON");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void CreateMenuCarMaterials()
        {
            // Remove menu-only red paint override if present; display car now uses original GLB materials.
            if (AssetDatabase.LoadAssetAtPath<Material>(RedCarMatPath) != null)
                AssetDatabase.DeleteAsset(RedCarMatPath);

            // Soft contact shadow material
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                var smat = AssetDatabase.LoadAssetAtPath<Material>(ContactShadowMatPath);
                if (smat == null)
                {
                    smat = new Material(unlit);
                    AssetDatabase.CreateAsset(smat, ContactShadowMatPath);
                }
                var shTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{SpritesDir}/car_contact_shadow.png");
                smat.SetTexture("_BaseMap", shTex);
                smat.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0.85f));
                smat.SetFloat("_Surface", 1f);
                smat.SetFloat("_Blend", 0f);
                smat.SetFloat("_ZWrite", 0f);
                smat.SetOverrideTag("RenderType", "Transparent");
                smat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                smat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                smat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                smat.renderQueue = 3000;
                EditorUtility.SetDirty(smat);
            }
        }

        public static RenderTexture CreateGarageRenderTexture()
        {
            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(GarageRTPath);
            if (rt == null)
            {
                rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32)
                {
                    name = "GarageCar_RT",
                    filterMode = FilterMode.Bilinear,
                    antiAliasing = 4,
                    useMipMap = false
                };
                AssetDatabase.CreateAsset(rt, GarageRTPath);
            }
            return rt;
        }

        private static void BuildAllPrefabs(
            TMP_FontAsset font, Material outlineMat, Material thinMat, Material inkMat, Material overMat, Material driveMat)
        {
            SaveButtonPrefab("Btn_Primary.prefab", "btn_yellow", "icon_play", "CONTINUE", new Vector2(330, 90), 36, true, font, outlineMat);
            SaveButtonPrefab("Btn_New.prefab", "btn_pink", "icon_plus", "NEW GAME", new Vector2(325, 85), 34, false, font, outlineMat);
            SaveButtonPrefab("Btn_Secondary.prefab", "btn_cyan", "icon_gamepad", "CONTROLS", new Vector2(315, 85), 34, false, font, outlineMat);
            SaveButtonPrefab("Btn_Navy.prefab", "btn_navy", null, "CANCEL", new Vector2(240, 72), 30, false, font, outlineMat);
            SaveIconButtonPrefab("Btn_Icon_Gear.prefab", "btn_cyan", "icon_gear", new Vector2(72, 72), new Vector2(38, 38));
            SaveIconButtonPrefab("Btn_Close.prefab", "btn_pink", "icon_close", new Vector2(74, 74), new Vector2(34, 34));
            var plusPrefab = OverdriveTopBarUpdater.BuildGreenSquarePlusPrefab();
            var logoSprite = OverdriveTopBarUpdater.ConfigureAndTrimLogoSprite();
            OverdriveTopBarUpdater.BuildWordmarkPrefab(logoSprite);
            SaveTopPanelProfilePrefab(font, outlineMat, thinMat);
            SaveTopPanelCurrencyPrefab(font, outlineMat);
            OverdriveTopBarUpdater.BuildJoinedTopPanelPrefab(font, thinMat, plusPrefab);
            SaveWindowPrefab(font, outlineMat);
            SaveCardPrefab(font, outlineMat);
            SaveSliderPrefab(font, thinMat);
            SaveSteppedSliderPrefab(font, thinMat);
            SaveSelectorPrefab(font, outlineMat);
            SaveConfirmPopupPrefab(font, outlineMat, thinMat);
            SaveKeycapRowPrefab(font, outlineMat, inkMat);
        }

        public static TMP_Text MakeTMP(Transform parent, string name, string text, float size, TMP_FontAsset font, Material mat,
            TextAlignmentOptions align = TextAlignmentOptions.Center, Color? color = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            if (mat != null) tmp.fontSharedMaterial = mat;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = color ?? Color.white;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        public static Image MakeImg(Transform parent, string name, string spriteName, bool sliced = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            if (!string.IsNullOrEmpty(spriteName))
            {
                img.sprite = LoadSprite(spriteName);
                img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
                img.preserveAspect = !sliced;
            }
            return img;
        }

        private static GameObject SaveAsPrefab(GameObject go, string fileName)
        {
            string path = $"{PrefabsDir}/{fileName}";
            var saved = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return saved;
        }

        public static GameObject CreateButtonObject(
            string name, string bgSprite, string iconName, string label, Vector2 size, float fontSize, bool yellowGlow,
            TMP_FontAsset font, Material mat, Transform parent = null)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(Button));
            if (parent != null) root.transform.SetParent(parent, false);
            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = size;

            var hit = root.GetComponent<Image>();
            hit.color = new Color(1, 1, 1, 0f);
            hit.raycastTarget = true;

            var visual = new GameObject("Visual", typeof(RectTransform));
            visual.transform.SetParent(root.transform, false);
            var vrt = visual.GetComponent<RectTransform>();
            Stretch(vrt);

            if (yellowGlow)
            {
                var bgGlow = MakeImg(visual.transform, "PrimaryGlow", "btn_glow_yellow", true);
                bgGlow.raycastTarget = false;
                bgGlow.color = new Color(1f, 1f, 1f, 0.72f);
                var grt = bgGlow.rectTransform;
                Stretch(grt, -18, -14, -18, -18);
            }

            var focusGlow = MakeImg(visual.transform, "FocusGlow", "btn_glow_white", true);
            focusGlow.raycastTarget = false;
            focusGlow.color = new Color(1f, 1f, 1f, 0.90f);
            Stretch(focusGlow.rectTransform, -16, -14, -16, -16);
            focusGlow.gameObject.SetActive(false);

            var face = MakeImg(visual.transform, "Face", bgSprite, true);
            face.raycastTarget = false;
            // Scale 9-slice borders slightly tighter on shorter buttons so white outline + bottom lip stay crisp.
            if (size.y < 86f) face.pixelsPerUnitMultiplier = Mathf.Clamp(96f / Mathf.Max(48f, size.y), 1.0f, 1.45f);
            Stretch(face.rectTransform);

            // Center text & icon on the VISIBLE colored face (exclude bottom lip + outer shadow!).
            // Measured sprite face center is ~+9.5px up on 192px sprite -> scaled for button height.
            float lipBiasBottom = Mathf.Round(size.y * 0.24f);
            float lipBiasTop = Mathf.Round(size.y * 0.08f);
            var content = new GameObject("Content", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            content.transform.SetParent(visual.transform, false);
            Stretch(content.GetComponent<RectTransform>(), 18, lipBiasBottom, 18, lipBiasTop);
            var hlg = content.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 12f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            if (!string.IsNullOrEmpty(iconName))
            {
                var icon = MakeImg(content.transform, "Icon", iconName, false);
                icon.raycastTarget = false;
                icon.rectTransform.sizeDelta = new Vector2(size.y * 0.42f, size.y * 0.42f);
            }

            var lbl = MakeTMP(content.transform, "Label", label.ToUpperInvariant(), fontSize, font, mat);
            lbl.rectTransform.sizeDelta = new Vector2(Mathf.Max(60f, size.x - (string.IsNullOrEmpty(iconName) ? 44f : 104f)), size.y * 0.62f);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 18;
            lbl.fontSizeMax = fontSize;
            lbl.margin = new Vector4(0f, 0f, 0f, 0f);
            lbl.verticalAlignment = VerticalAlignmentOptions.Middle;

            var btn = root.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = face;

            var fx = root.AddComponent<Overdrive.UI.OverdriveUIButton>();
            var so = new SerializedObject(fx);
            so.FindProperty("visualRoot").objectReferenceValue = vrt;
            so.FindProperty("canvasGroup").objectReferenceValue = root.GetComponent<CanvasGroup>();
            so.FindProperty("focusGlow").objectReferenceValue = focusGlow.gameObject;
            so.FindProperty("faceImage").objectReferenceValue = face;
            so.FindProperty("normalSprite").objectReferenceValue = LoadSprite(bgSprite);
            so.FindProperty("disabledSprite").objectReferenceValue = LoadSprite("btn_disabled");
            so.ApplyModifiedPropertiesWithoutUndo();

            return root;
        }

        public static GameObject CreateIconButtonObject(
            string name, string bgSprite, string iconName, Vector2 size, Vector2 iconSize, Transform parent = null)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(Button));
            if (parent != null) root.transform.SetParent(parent, false);
            root.GetComponent<RectTransform>().sizeDelta = size;
            root.GetComponent<Image>().color = new Color(1, 1, 1, 0f);

            var visual = new GameObject("Visual", typeof(RectTransform));
            visual.transform.SetParent(root.transform, false);
            var vrt = visual.GetComponent<RectTransform>();
            Stretch(vrt);

            var focusGlow = MakeImg(visual.transform, "FocusGlow", "btn_glow_white", true);
            focusGlow.raycastTarget = false;
            Stretch(focusGlow.rectTransform, -14, -12, -14, -14);
            focusGlow.gameObject.SetActive(false);

            var face = MakeImg(visual.transform, "Face", bgSprite, bgSprite.StartsWith("btn_"));
            face.raycastTarget = false;
            if (bgSprite.StartsWith("btn_") && size.y < 86f)
                face.pixelsPerUnitMultiplier = Mathf.Clamp(96f / Mathf.Max(42f, size.y), 1.0f, 1.85f);
            Stretch(face.rectTransform);

            var icon = MakeImg(visual.transform, "Icon", iconName, false);
            icon.raycastTarget = false;
            icon.rectTransform.sizeDelta = iconSize;
            // Shift icon up onto the visible glossy face (excluding darker bottom edge + shadow).
            float iconLift = bgSprite.StartsWith("round_") ? Mathf.Round(size.y * 0.06f) : Mathf.Round(size.y * 0.08f);
            icon.rectTransform.anchoredPosition = new Vector2(0, iconLift);

            var btn = root.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = face;

            var fx = root.AddComponent<Overdrive.UI.OverdriveUIButton>();
            var so = new SerializedObject(fx);
            so.FindProperty("visualRoot").objectReferenceValue = vrt;
            so.FindProperty("canvasGroup").objectReferenceValue = root.GetComponent<CanvasGroup>();
            so.FindProperty("focusGlow").objectReferenceValue = focusGlow.gameObject;
            so.FindProperty("faceImage").objectReferenceValue = face;
            so.FindProperty("normalSprite").objectReferenceValue = LoadSprite(bgSprite);
            so.FindProperty("disabledSprite").objectReferenceValue = LoadSprite("btn_disabled");
            so.ApplyModifiedPropertiesWithoutUndo();

            return root;
        }

        private static void SaveButtonPrefab(string file, string bg, string icon, string label, Vector2 sz, float fs, bool glow, TMP_FontAsset font, Material mat)
        {
            var go = CreateButtonObject(Path.GetFileNameWithoutExtension(file), bg, icon, label, sz, fs, glow, font, mat);
            SaveAsPrefab(go, file);
        }

        private static void SaveIconButtonPrefab(string file, string bg, string icon, Vector2 sz, Vector2 iconSz)
        {
            var go = CreateIconButtonObject(Path.GetFileNameWithoutExtension(file), bg, icon, sz, iconSz);
            SaveAsPrefab(go, file);
        }

        private static void SaveWordmarkPrefab(TMP_FontAsset font, Material overMat, Material driveMat)
        {
            var go = new GameObject("Overdrive_Wordmark", typeof(RectTransform));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(430, 82);

            // Outer ink drop shadow layer for chunky bubble pop matching menu.png
            var sh = MakeTMP(go.transform, "InkShadow",
                "<color=#242652>OVERDRIVE</color>", 64, font, null, TextAlignmentOptions.Center, Ink);
            Stretch(sh.rectTransform, 0, 0, 0, -6);

            var txt = MakeTMP(go.transform, "Text",
                "<color=#72E1F9>OVER</color><color=#E94BA5>DRIVE</color>", 64, font, overMat, TextAlignmentOptions.Center, Color.white);
            txt.color = Color.white;
            txt.characterSpacing = -2f;
            sh.characterSpacing = -2f;
            Stretch(txt.rectTransform);
            SaveAsPrefab(go, "Overdrive_Wordmark.prefab");
        }

        private static void SaveTopPanelProfilePrefab(TMP_FontAsset font, Material outlineMat, Material thinMat)
        {
            var go = new GameObject("TopPanel_Profile", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(400, 108);

            var bg = go.GetComponent<Image>();
            bg.sprite = LoadSprite("panel_profile_cyan");
            bg.preserveAspect = false;
            bg.raycastTarget = true;

            var av = MakeImg(go.transform, "Avatar", "icon_avatar", false);
            av.raycastTarget = false;
            av.rectTransform.anchorMin = new Vector2(0, 0.5f);
            av.rectTransform.anchorMax = new Vector2(0, 0.5f);
            av.rectTransform.pivot = new Vector2(0, 0.5f);
            av.rectTransform.anchoredPosition = new Vector2(20, 4);
            av.rectTransform.sizeDelta = new Vector2(72, 72);

            var nameT = MakeTMP(go.transform, "PlayerName", "PLAYER", 30, font, outlineMat, TextAlignmentOptions.Left);
            nameT.rectTransform.anchorMin = new Vector2(0, 0.5f);
            nameT.rectTransform.anchorMax = new Vector2(0, 0.5f);
            nameT.rectTransform.pivot = new Vector2(0, 0.5f);
            nameT.rectTransform.anchoredPosition = new Vector2(106, 17);
            nameT.rectTransform.sizeDelta = new Vector2(240, 38);
            nameT.enableAutoSizing = true;
            nameT.fontSizeMin = 20;
            nameT.fontSizeMax = 30;

            var idT = MakeTMP(go.transform, "PlayerID", "ID: 12598", 22, font, thinMat, TextAlignmentOptions.Left);
            idT.rectTransform.anchorMin = new Vector2(0, 0.5f);
            idT.rectTransform.anchorMax = new Vector2(0, 0.5f);
            idT.rectTransform.pivot = new Vector2(0, 0.5f);
            idT.rectTransform.anchoredPosition = new Vector2(106, -16);
            idT.rectTransform.sizeDelta = new Vector2(200, 30);

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            SaveAsPrefab(go, "TopPanel_Profile.prefab");
        }

        private static void SaveTopPanelCurrencyPrefab(TMP_FontAsset font, Material outlineMat)
        {
            var go = new GameObject("TopPanel_Currency", typeof(RectTransform), typeof(Image));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(610, 98);
            var bg = go.GetComponent<Image>();
            bg.sprite = LoadSprite("panel_currency_navy");
            bg.preserveAspect = false;
            bg.raycastTarget = true;

            var xpIcon = MakeImg(go.transform, "XPIcon", "icon_xp_hex", false);
            xpIcon.raycastTarget = false;
            SetLeftPos(xpIcon.rectTransform, 64, 3, new Vector2(62, 62));

            var xpVal = MakeTMP(go.transform, "XPValue", "0", 30, font, outlineMat, TextAlignmentOptions.Center);
            SetLeftPos(xpVal.rectTransform, 130, 3, new Vector2(124, 42));

            var xpPlus = CreateIconButtonObject("XPPlusBtn", "btn_green", "icon_plus", new Vector2(48, 48), new Vector2(24, 24), go.transform);
            SetLeftPos(xpPlus.GetComponent<RectTransform>(), 258, 3, new Vector2(48, 48));

            var gemIcon = MakeImg(go.transform, "DiamondIcon", "icon_diamond", false);
            gemIcon.raycastTarget = false;
            SetLeftPos(gemIcon.rectTransform, 344, 3, new Vector2(56, 56));

            var gemVal = MakeTMP(go.transform, "DiamondValue", "0", 30, font, outlineMat, TextAlignmentOptions.Center);
            SetLeftPos(gemVal.rectTransform, 404, 3, new Vector2(98, 42));

            var gemPlus = CreateIconButtonObject("DiamondPlusBtn", "btn_green", "icon_plus", new Vector2(48, 48), new Vector2(24, 24), go.transform);
            SetLeftPos(gemPlus.GetComponent<RectTransform>(), 506, 3, new Vector2(48, 48));

            SaveAsPrefab(go, "TopPanel_Currency.prefab");
        }

        private static void SaveWindowPrefab(TMP_FontAsset font, Material outlineMat)
        {
            var go = new GameObject("UI_Window", typeof(RectTransform), typeof(Overdrive.UI.WindowBounceAnimator));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(1320, 820);

            var body = MakeImg(go.transform, "Body", "window_navy", true);
            Stretch(body.rectTransform);

            // Subtle zigzag overlay clipped inside window
            var zz = MakeImg(go.transform, "Zigzag", "pattern_zigzag", false);
            zz.type = Image.Type.Tiled;
            zz.raycastTarget = false;
            zz.color = new Color(1, 1, 1, 0.55f);
            Stretch(zz.rectTransform, 22, 22, 22, 26);

            var hdr = MakeImg(go.transform, "HeaderBar", "window_header_cyan", true);
            hdr.rectTransform.anchorMin = new Vector2(0, 1);
            hdr.rectTransform.anchorMax = new Vector2(1, 1);
            hdr.rectTransform.pivot = new Vector2(0.5f, 1);
            hdr.rectTransform.anchoredPosition = new Vector2(0, -10);
            hdr.rectTransform.sizeDelta = new Vector2(-20, 98);

            var title = MakeTMP(hdr.transform, "Title", "SETTINGS", 52, font, outlineMat);
            Stretch(title.rectTransform, 80, 0, 80, 8);

            var close = CreateIconButtonObject("CloseBtn", "btn_pink", "icon_close", new Vector2(74, 74), new Vector2(34, 34), go.transform);
            var crt = close.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1, 1);
            crt.anchorMax = new Vector2(1, 1);
            crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(10, 10);

            SaveAsPrefab(go, "UI_Window.prefab");
        }

        private static void SaveCardPrefab(TMP_FontAsset font, Material outlineMat)
        {
            var go = new GameObject("UI_Card", typeof(RectTransform));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(1200, 148);
            var bg = MakeImg(go.transform, "Bg", "card_navy_dark", true);
            Stretch(bg.rectTransform);

            var icon = MakeImg(go.transform, "Icon", "icon_monitor", false);
            icon.raycastTarget = false;
            SetLeftPos(icon.rectTransform, 32, 0, new Vector2(78, 78));

            var title = MakeTMP(go.transform, "Title", "GRAPHICS", 34, font, outlineMat, TextAlignmentOptions.Left);
            SetLeftPos(title.rectTransform, 130, 0, new Vector2(280, 56));

            SaveAsPrefab(go, "UI_Card.prefab");
        }

        private static void SaveSliderPrefab(TMP_FontAsset font, Material thinMat)
        {
            var go = CreateSliderObject("UI_Slider", false, font, thinMat);
            SaveAsPrefab(go, "UI_Slider.prefab");
        }

        private static void SaveSteppedSliderPrefab(TMP_FontAsset font, Material thinMat)
        {
            var go = CreateSliderObject("UI_SteppedSlider", true, font, thinMat);
            SaveAsPrefab(go, "UI_SteppedSlider.prefab");
        }

        public static GameObject CreateSliderObject(string name, bool stepped, TMP_FontAsset font, Material thinMat, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(stepped ? 520 : 540, stepped ? 72 : 48);

            var sliderGO = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderGO.transform.SetParent(go.transform, false);
            var srt = sliderGO.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0, stepped ? 0.65f : 0.5f);
            srt.anchorMax = new Vector2(1, stepped ? 0.65f : 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.sizeDelta = new Vector2(stepped ? -20 : -92, 26);
            srt.anchoredPosition = new Vector2(stepped ? 0 : -46, 0);

            var bg = MakeImg(sliderGO.transform, "Background", "slider_track_ink", true);
            Stretch(bg.rectTransform);

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGO.transform, false);
            Stretch(fillArea.GetComponent<RectTransform>());
            var fill = MakeImg(fillArea.transform, "Fill", "slider_fill_gradient", true);
            fill.raycastTarget = false;
            Stretch(fill.rectTransform);

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGO.transform, false);
            Stretch(handleArea.GetComponent<RectTransform>(), 12, 0, 12, 0);
            var handle = MakeImg(handleArea.transform, "Handle", "slider_handle_yellow", false);
            handle.rectTransform.sizeDelta = new Vector2(48, 48);

            var slider = sliderGO.GetComponent<Slider>();
            slider.fillRect = null; // use Image fillAmount or standard fillRect
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.wholeNumbers = stepped;
            slider.minValue = 0f;
            slider.maxValue = stepped ? 2f : 1f;
            slider.value = stepped ? 1f : 0.7f;

            if (stepped)
            {
                string[] labels = { "LOW", "MEDIUM", "HIGH" };
                for (int i = 0; i < 3; i++)
                {
                    float ax = i * 0.5f;
                    var dot = MakeImg(sliderGO.transform, $"Dot_{i}", "slider_track_ink", true);
                    dot.color = new Color(0.08f, 0.08f, 0.2f, 0.9f);
                    dot.raycastTarget = false;
                    dot.rectTransform.anchorMin = new Vector2(ax, 0.5f);
                    dot.rectTransform.anchorMax = new Vector2(ax, 0.5f);
                    dot.rectTransform.sizeDelta = new Vector2(10, 10);
                    dot.rectTransform.anchoredPosition = new Vector2(i == 0 ? 12 : (i == 2 ? -12 : 0), 0);

                    var lbl = MakeTMP(go.transform, $"StepLabel_{i}", labels[i], 22, font, thinMat, TextAlignmentOptions.Center);
                    lbl.rectTransform.anchorMin = new Vector2(ax, 0f);
                    lbl.rectTransform.anchorMax = new Vector2(ax, 0f);
                    lbl.rectTransform.pivot = new Vector2(0.5f, 0f);
                    lbl.rectTransform.sizeDelta = new Vector2(130, 30);
                    lbl.rectTransform.anchoredPosition = new Vector2(i == 0 ? 22 : (i == 2 ? -22 : 0), -4);
                }
            }
            else
            {
                var pct = MakeTMP(go.transform, "Percent", "70%", 24, font, thinMat, TextAlignmentOptions.Right);
                pct.rectTransform.anchorMin = new Vector2(1, 0.5f);
                pct.rectTransform.anchorMax = new Vector2(1, 0.5f);
                pct.rectTransform.pivot = new Vector2(1, 0.5f);
                pct.rectTransform.sizeDelta = new Vector2(82, 36);
                pct.rectTransform.anchoredPosition = Vector2.zero;
            }
            return go;
        }

        private static void SaveSelectorPrefab(TMP_FontAsset font, Material outlineMat)
        {
            var go = CreateSelectorObject("UI_Selector", font, outlineMat);
            SaveAsPrefab(go, "UI_Selector.prefab");
        }

        public static GameObject CreateSelectorObject(string name, TMP_FontAsset font, Material outlineMat, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(480, 66);

            var pill = MakeImg(go.transform, "Pill", "pill_ink", true);
            Stretch(pill.rectTransform, 14, 4, 14, 4);

            var prev = CreateIconButtonObject("PrevBtn", "round_btn_cyan", "icon_arrow_left", new Vector2(60, 60), new Vector2(26, 26), go.transform);
            SetLeftPos(prev.GetComponent<RectTransform>(), 0, 0, new Vector2(60, 60));

            var val = MakeTMP(go.transform, "Value", "AUTO CYCLE", 28, font, outlineMat, TextAlignmentOptions.Center);
            Stretch(val.rectTransform, 68, 0, 68, 0);

            var next = CreateIconButtonObject("NextBtn", "round_btn_yellow", "icon_arrow_right", new Vector2(60, 60), new Vector2(26, 26), go.transform);
            var nrt = next.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(1, 0.5f);
            nrt.anchorMax = new Vector2(1, 0.5f);
            nrt.pivot = new Vector2(1, 0.5f);
            nrt.anchoredPosition = Vector2.zero;
            nrt.sizeDelta = new Vector2(60, 60);

            return go;
        }

        private static void SaveConfirmPopupPrefab(TMP_FontAsset font, Material outlineMat, Material thinMat)
        {
            var go = CreateConfirmPopupObject("UI_ConfirmPopup", font, outlineMat, thinMat);
            SaveAsPrefab(go, "UI_ConfirmPopup.prefab");
        }

        public static GameObject CreateConfirmPopupObject(string name, TMP_FontAsset font, Material outlineMat, Material thinMat, Transform parent = null)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Overdrive.UI.WindowBounceAnimator));
            if (parent != null) root.transform.SetParent(parent, false);
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(760, 390);

            var body = MakeImg(root.transform, "Body", "window_navy", true);
            Stretch(body.rectTransform);
            var zz = MakeImg(root.transform, "Zigzag", "pattern_zigzag", false);
            zz.type = Image.Type.Tiled;
            zz.raycastTarget = false;
            zz.color = new Color(1, 1, 1, 0.45f);
            Stretch(zz.rectTransform, 18, 18, 18, 24);

            var hdr = MakeImg(root.transform, "HeaderBar", "window_header_cyan", true);
            hdr.rectTransform.anchorMin = new Vector2(0, 1);
            hdr.rectTransform.anchorMax = new Vector2(1, 1);
            hdr.rectTransform.pivot = new Vector2(0.5f, 1);
            hdr.rectTransform.anchoredPosition = new Vector2(0, -10);
            hdr.rectTransform.sizeDelta = new Vector2(-20, 82);

            var title = MakeTMP(hdr.transform, "Title", "CONFIRM", 42, font, outlineMat);
            Stretch(title.rectTransform, 64, 0, 64, 6);

            var close = CreateIconButtonObject("CloseBtn", "btn_pink", "icon_close", new Vector2(64, 64), new Vector2(28, 28), root.transform);
            var crt = close.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1, 1);
            crt.anchorMax = new Vector2(1, 1);
            crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(8, 8);

            var msg = MakeTMP(root.transform, "Message", "ARE YOU SURE?", 26, font, thinMat, TextAlignmentOptions.Center);
            msg.textWrappingMode = TextWrappingModes.Normal;
            Stretch(msg.rectTransform, 50, 118, 50, 108);

            var cancel = CreateButtonObject("CancelBtn", "btn_navy", null, "CANCEL", new Vector2(250, 74), 30, false, font, outlineMat, root.transform);
            var cr = cancel.GetComponent<RectTransform>();
            cr.anchorMin = new Vector2(0.5f, 0);
            cr.anchorMax = new Vector2(0.5f, 0);
            cr.pivot = new Vector2(0.5f, 0);
            cr.anchoredPosition = new Vector2(-148, 30);

            var confirm = CreateButtonObject("ConfirmBtn", "btn_pink", "icon_check", "CONFIRM", new Vector2(260, 74), 30, false, font, outlineMat, root.transform);
            var yr = confirm.GetComponent<RectTransform>();
            yr.anchorMin = new Vector2(0.5f, 0);
            yr.anchorMax = new Vector2(0.5f, 0);
            yr.pivot = new Vector2(0.5f, 0);
            yr.anchoredPosition = new Vector2(148, 30);

            var comp = root.AddComponent<Overdrive.UI.UIConfirmPopup>();
            comp.Bind(
                root, title, msg,
                confirm.GetComponent<Button>(), confirm.GetComponentInChildren<TMP_Text>(),
                cancel.GetComponent<Button>(), cancel.GetComponentInChildren<TMP_Text>(),
                close.GetComponent<Button>());
            return root;
        }

        private static void SaveKeycapRowPrefab(TMP_FontAsset font, Material outlineMat, Material inkMat)
        {
            var go = CreateKeycapRowObject("UI_KeycapRow", "W / UP", "ACCELERATE", font, outlineMat, inkMat);
            SaveAsPrefab(go, "UI_KeycapRow.prefab");
        }

        public static GameObject CreateKeycapRowObject(string name, string keyText, string actionText,
            TMP_FontAsset font, Material outlineMat, Material inkMat, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(540, 56);

            var cap = MakeImg(go.transform, "Keycap", "keycap_white", true);
            SetLeftPos(cap.rectTransform, 0, 0, new Vector2(205, 50));

            var keyTmp = MakeTMP(cap.transform, "KeyText", keyText, 21, font, inkMat, TextAlignmentOptions.Center, Ink);
            Stretch(keyTmp.rectTransform, 10, 0, 10, 6);
            keyTmp.enableAutoSizing = true;
            keyTmp.fontSizeMin = 14;
            keyTmp.fontSizeMax = 21;

            var actTmp = MakeTMP(go.transform, "ActionText", actionText, 22, font, outlineMat, TextAlignmentOptions.Left);
            SetLeftPos(actTmp.rectTransform, 220, 0, new Vector2(310, 44));
            actTmp.enableAutoSizing = true;
            actTmp.fontSizeMin = 15;
            actTmp.fontSizeMax = 22;

            return go;
        }

        public static void Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        public static void SetLeftPos(RectTransform rt, float x, float y, Vector2 size)
        {
            rt.anchorMin = new Vector2(0, 0.5f);
            rt.anchorMax = new Vector2(0, 0.5f);
            rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = size;
        }
    }
}
