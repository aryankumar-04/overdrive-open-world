using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Settings;
using Overdrive.UI;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Updates ONLY the Main Menu TopBar (joined cyan+navy frame, rounded-square green plus buttons,
    /// trimmed overdrive_name.png logo, 32px gap to gear, 24px right margin, vertically balanced)
    /// and the Loading Screen logo, plus shared prefabs so rebuilds keep the exact layout.
    /// Does NOT touch the car, bottom buttons, Settings, Pause Menu, music, or game logic.
    /// </summary>
    public static class OverdriveTopBarUpdater
    {
        public const string LogoPath = "Assets/Images/overdrive_name.png";
        public const string JoinedPanelPath = "Assets/UI/Sprites/panel_topbar_joined.png";
        public const string GreenSquarePath = "Assets/UI/Sprites/btn_green_square.png";
        public const string JoinedPrefabPath = "Assets/Prefabs/UI/TopPanel_Joined.prefab";
        public const string WordmarkPrefabPath = "Assets/Prefabs/UI/Overdrive_Wordmark.prefab";
        public const string PlusPrefabPath = "Assets/Prefabs/UI/Btn_Plus.prefab";

        [MenuItem("Overdrive/UI Redesign/3. Update Top Bar & Logo Only")]
        public static void Run()
        {
            ConfigureSprite(JoinedPanelPath, 1024);
            ConfigureSprite(GreenSquarePath, 256);
            var logoSprite = ConfigureAndTrimLogoSprite();

            var font = OverdriveUIRedesignAssets.LoadTitanFont();
            var thinMat = UpdateThinFontMaterial(font);

            var wordmarkPrefab = BuildWordmarkPrefab(logoSprite);
            var plusPrefab = BuildGreenSquarePlusPrefab();
            var joinedPrefab = BuildJoinedTopPanelPrefab(font, thinMat, plusPrefab);

            UpdateMainMenuTopBar(joinedPrefab, wordmarkPrefab);
            UpdateLoadingScreenLogo(logoSprite);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[Overdrive] Top Bar & overdrive_name.png logo updated cleanly.");
        }

        private static void ConfigureSprite(string path, int maxSize)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                imp = AssetImporter.GetAtPath(path) as TextureImporter;
            }
            if (imp == null) return;

            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.mipmapEnabled = false;
            imp.ignoreMipmapLimit = true;
            imp.alphaIsTransparency = true;
            imp.filterMode = FilterMode.Bilinear;
            imp.maxTextureSize = maxSize;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.spriteBorder = Vector4.zero;
            imp.SaveAndReimport();
        }

        public static Sprite ConfigureAndTrimLogoSprite()
        {
            var imp = AssetImporter.GetAtPath(LogoPath) as TextureImporter;
            if (imp == null)
            {
                Debug.LogError("[Overdrive] Missing " + LogoPath);
                return null;
            }

            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Multiple;
            imp.mipmapEnabled = false;
            imp.ignoreMipmapLimit = true;
            imp.alphaIsTransparency = true;
            imp.filterMode = FilterMode.Bilinear;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.spritePixelsPerUnit = 100f;
            imp.isReadable = false;

            // Measure exact alpha bounds in ORIGINAL source PNG pixel space (never double-scaled by maxTextureSize!)
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), LogoPath);
            Rect trimRect = new Rect(0, 0, 2172, 724);
            if (File.Exists(fullPath))
            {
                var rawTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (ImageConversion.LoadImage(rawTex, File.ReadAllBytes(fullPath)))
                {
                    Color32[] pixels = rawTex.GetPixels32();
                    int w = rawTex.width;
                    int h = rawTex.height;
                    int minX = w, minY = h, maxX = -1, maxY = -1;
                    for (int y = 0; y < h; y++)
                    {
                        int row = y * w;
                        for (int x = 0; x < w; x++)
                        {
                            if (pixels[row + x].a > 10)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }
                    if (maxX > minX && maxY > minY)
                    {
                        // Small 4px safety pad inside source bounds so borders never clip
                        minX = Mathf.Max(0, minX - 4);
                        minY = Mathf.Max(0, minY - 4);
                        maxX = Mathf.Min(w - 1, maxX + 4);
                        maxY = Mathf.Min(h - 1, maxY + 4);
                        trimRect = new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
                    }
                }
                UnityEngine.Object.DestroyImmediate(rawTex);
            }

            // Apply single trimmed sprite rect via built-in TextureImporter.spritesheet (source pixel coordinates!)
#pragma warning disable CS0618
            imp.spritesheet = new[]
            {
                new SpriteMetaData
                {
                    name = "overdrive_name_trimmed",
                    rect = trimRect,
                    alignment = (int)SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f)
                }
            };
#pragma warning restore CS0618
            imp.SaveAndReimport();

            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(LogoPath))
            {
                if (obj is Sprite s)
                {
                    Debug.Log($"[Overdrive] Trimmed logo sprite rect={s.rect} (aspect={s.rect.width / Mathf.Max(1f, s.rect.height):F3})");
                    return s;
                }
            }
            return null;
        }

        private static Material UpdateThinFontMaterial(TMP_FontAsset font)
        {
            var mat = OverdriveUIRedesignAssets.LoadThinMat();
            if (mat == null && font != null) return null;
            if (mat != null)
            {
                mat.EnableKeyword("OUTLINE_ON");
                mat.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, OverdriveUIRedesignAssets.Ink);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.14f);
                mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.04f);
                mat.EnableKeyword("UNDERLAY_ON");
                mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(OverdriveUIRedesignAssets.Ink.r, OverdriveUIRedesignAssets.Ink.g, OverdriveUIRedesignAssets.Ink.b, 0.85f));
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.45f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.18f);
                mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.04f);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        public static GameObject BuildWordmarkPrefab(Sprite logoSprite)
        {
            float aspect = (logoSprite != null && logoSprite.rect.height > 0.01f)
                ? (logoSprite.rect.width / logoSprite.rect.height)
                : 5.016f;
            float w = 400f;
            float h = Mathf.Round(w / aspect);

            var go = new GameObject("Overdrive_Wordmark", typeof(RectTransform), typeof(Image));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.sprite = logoSprite;
            img.preserveAspect = true;
            img.color = Color.white; // NO outline, NO shadow, NO tint!
            img.raycastTarget = false;

            var saved = PrefabUtility.SaveAsPrefabAsset(go, WordmarkPrefabPath);
            UnityEngine.Object.DestroyImmediate(go);
            return saved;
        }

        public static GameObject BuildGreenSquarePlusPrefab()
        {
            var go = OverdriveUIRedesignAssets.CreateIconButtonObject(
                "Btn_Plus", "btn_green_square", "icon_plus", new Vector2(46, 46), new Vector2(22, 22));
            // Keep rounded-square corners crisp (Simple, NOT sliced!)
            var face = go.transform.Find("Visual/Face")?.GetComponent<Image>();
            if (face != null)
            {
                face.type = Image.Type.Simple;
                face.preserveAspect = true;
                face.pixelsPerUnitMultiplier = 1f;
            }
            var icon = go.transform.Find("Visual/Icon")?.GetComponent<RectTransform>();
            if (icon != null) icon.anchoredPosition = new Vector2(0f, 3f);

            var saved = PrefabUtility.SaveAsPrefabAsset(go, PlusPrefabPath);
            UnityEngine.Object.DestroyImmediate(go);
            return saved;
        }

        public static GameObject BuildJoinedTopPanelPrefab(TMP_FontAsset font, Material thinMat, GameObject plusPrefab)
        {
            var root = new GameObject("TopPanel_Joined", typeof(RectTransform), typeof(Image));
            var rrt = root.GetComponent<RectTransform>();
            rrt.sizeDelta = new Vector2(950, 118);

            var bg = root.GetComponent<Image>();
            bg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(JoinedPanelPath);
            bg.type = Image.Type.Simple;
            bg.preserveAspect = false;
            bg.raycastTarget = true;

            // Invisible click button spanning only the left cyan profile half
            var profBtnGO = new GameObject("ProfileButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
            profBtnGO.transform.SetParent(root.transform, false);
            var pbrt = profBtnGO.GetComponent<RectTransform>();
            pbrt.anchorMin = new Vector2(0, 1);
            pbrt.anchorMax = new Vector2(0, 1);
            pbrt.pivot = new Vector2(0, 1);
            pbrt.anchoredPosition = Vector2.zero;
            pbrt.sizeDelta = new Vector2(416, 108);
            var pHit = profBtnGO.GetComponent<Image>();
            pHit.color = new Color(1, 1, 1, 0f);
            pHit.raycastTarget = true;
            var pBtn = profBtnGO.GetComponent<Button>();
            pBtn.transition = Selectable.Transition.None;

            // Visible center of the 104px colored face is y = -52 from top!
            var avatar = OverdriveUIRedesignAssets.MakeImg(root.transform, "Avatar", "icon_avatar", false);
            avatar.raycastTarget = false;
            SetTopLeft(avatar.rectTransform, 20, -52, new Vector2(70, 70), new Vector2(0, 0.5f));

            // Left-aligned name & ID with generous width for 16-char names before the slanted seam
            var nameT = OverdriveUIRedesignAssets.MakeTMP(root.transform, "PlayerName", "PLAYER", 28, font, thinMat, TextAlignmentOptions.Left);
            SetTopLeft(nameT.rectTransform, 104, -36, new Vector2(278, 36), new Vector2(0, 0.5f));
            nameT.enableAutoSizing = true;
            nameT.fontSizeMin = 17;
            nameT.fontSizeMax = 28;
            nameT.textWrappingMode = TextWrappingModes.NoWrap;

            var idT = OverdriveUIRedesignAssets.MakeTMP(root.transform, "PlayerID", "ID: 12598", 20, font, thinMat, TextAlignmentOptions.Left);
            SetTopLeft(idT.rectTransform, 104, -69, new Vector2(220, 28), new Vector2(0, 0.5f));

            // Right navy section: XP group & Diamond group, evenly spaced and vertically centered at y = -52
            var xpIcon = OverdriveUIRedesignAssets.MakeImg(root.transform, "XPIcon", "icon_xp_hex", false);
            xpIcon.raycastTarget = false;
            SetTopLeft(xpIcon.rectTransform, 444, -52, new Vector2(56, 56), new Vector2(0, 0.5f));

            var xpVal = OverdriveUIRedesignAssets.MakeTMP(root.transform, "XPValue", "0", 28, font, thinMat, TextAlignmentOptions.Center);
            SetTopLeft(xpVal.rectTransform, 502, -52, new Vector2(118, 38), new Vector2(0, 0.5f));
            xpVal.enableAutoSizing = true;
            xpVal.fontSizeMin = 17;
            xpVal.fontSizeMax = 28;
            xpVal.textWrappingMode = TextWrappingModes.NoWrap;

            var xpPlus = PrefabUtility.InstantiatePrefab(plusPrefab, root.transform) as GameObject;
            xpPlus.name = "XPPlusBtn";
            SetTopLeft(xpPlus.GetComponent<RectTransform>(), 626, -52, new Vector2(46, 46), new Vector2(0, 0.5f));

            var gemIcon = OverdriveUIRedesignAssets.MakeImg(root.transform, "DiamondIcon", "icon_diamond", false);
            gemIcon.raycastTarget = false;
            SetTopLeft(gemIcon.rectTransform, 696, -52, new Vector2(50, 50), new Vector2(0, 0.5f));

            var gemVal = OverdriveUIRedesignAssets.MakeTMP(root.transform, "DiamondValue", "0", 28, font, thinMat, TextAlignmentOptions.Center);
            SetTopLeft(gemVal.rectTransform, 750, -52, new Vector2(82, 38), new Vector2(0, 0.5f));
            gemVal.enableAutoSizing = true;
            gemVal.fontSizeMin = 17;
            gemVal.fontSizeMax = 28;
            gemVal.textWrappingMode = TextWrappingModes.NoWrap;

            var gemPlus = PrefabUtility.InstantiatePrefab(plusPrefab, root.transform) as GameObject;
            gemPlus.name = "DiamondPlusBtn";
            SetTopLeft(gemPlus.GetComponent<RectTransform>(), 836, -52, new Vector2(46, 46), new Vector2(0, 0.5f));

            var saved = PrefabUtility.SaveAsPrefabAsset(root, JoinedPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved;
        }

        private static void UpdateMainMenuTopBar(GameObject joinedPrefab, GameObject wordmarkPrefab)
        {
            var mm = UnityEngine.Object.FindAnyObjectByType<MainMenuUI>();
            if (mm == null) return;
            var overlay = mm.transform.Find("MainMenuOverlay");
            if (overlay == null) return;

            var oldBar = overlay.Find("TopBar");
            if (oldBar == null) return;

            int barIndex = oldBar.GetSiblingIndex();
            var rename = overlay.Find("RenameProfilePopup")?.GetComponent<ProfileRenamePopup>();
            var toast = overlay.Find("ComingSoonToast")?.GetComponent<ComingSoonToast>();
            var profile = UnityEngine.Object.FindAnyObjectByType<PlayerProfileManager>();

            UnityEngine.Object.DestroyImmediate(oldBar.gameObject);

            var barGO = new GameObject("TopBar", typeof(RectTransform));
            barGO.transform.SetParent(overlay, false);
            barGO.transform.SetSiblingIndex(barIndex);
            var brt = barGO.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0, 1);
            brt.anchorMax = new Vector2(1, 1);
            brt.pivot = new Vector2(0.5f, 1);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(0, 118);

            // Top-left: ONE joined continuous frame flush with top & left edges
            var joined = PrefabUtility.InstantiatePrefab(joinedPrefab, barGO.transform) as GameObject;
            joined.name = "TopPanel_Joined";
            var jrt = joined.GetComponent<RectTransform>();
            jrt.anchorMin = new Vector2(0, 1);
            jrt.anchorMax = new Vector2(0, 1);
            jrt.pivot = new Vector2(0, 1);
            jrt.anchoredPosition = Vector2.zero;
            jrt.sizeDelta = new Vector2(950, 118);

            // Top-right: Gear button (72x72, 24px from right edge, vertically centered at y = -52)
            var gearPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Btn_Icon_Gear.prefab");
            var gearGO = PrefabUtility.InstantiatePrefab(gearPrefab, barGO.transform) as GameObject;
            gearGO.name = "Btn_Icon_Gear";
            var grt = gearGO.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(1, 1);
            grt.anchorMax = new Vector2(1, 1);
            grt.pivot = new Vector2(1, 0.5f);
            grt.anchoredPosition = new Vector2(-24, -52);
            grt.sizeDelta = new Vector2(72, 72);
            var gearBtn = gearGO.GetComponent<Button>();

            // Top-right: overdrive_name.png logo (400 wide, keep aspect, 32px gap to gear, centered at y = -52)
            var wm = PrefabUtility.InstantiatePrefab(wordmarkPrefab, barGO.transform) as GameObject;
            wm.name = "Overdrive_Wordmark";
            var wrt = wm.GetComponent<RectTransform>();
            float aspect = 5.016f;
            var wmImg = wm.GetComponent<Image>();
            if (wmImg != null && wmImg.sprite != null && wmImg.sprite.rect.height > 0.01f)
                aspect = wmImg.sprite.rect.width / wmImg.sprite.rect.height;
            wrt.anchorMin = new Vector2(1, 1);
            wrt.anchorMax = new Vector2(1, 1);
            wrt.pivot = new Vector2(1, 0.5f);
            wrt.anchoredPosition = new Vector2(-(24 + 72 + 32), -52); // -128
            wrt.sizeDelta = new Vector2(400, Mathf.Round(400f / aspect));

            // Wire TopBarController
            var topBar = barGO.AddComponent<TopBarController>();
            topBar.Bind(
                profile,
                joined.transform.Find("ProfileButton")?.GetComponent<Button>(),
                joined.transform.Find("PlayerName")?.GetComponent<TMP_Text>(),
                joined.transform.Find("PlayerID")?.GetComponent<TMP_Text>(),
                joined.transform.Find("XPValue")?.GetComponent<TMP_Text>(),
                joined.transform.Find("DiamondValue")?.GetComponent<TMP_Text>(),
                joined.transform.Find("XPPlusBtn")?.GetComponent<Button>(),
                joined.transform.Find("DiamondPlusBtn")?.GetComponent<Button>(),
                rename, toast, gearBtn);

            // Re-wire MainMenuUI references to the new TopBar & Gear button
            var mmSo = new SerializedObject(mm);
            mmSo.FindProperty("topBar").objectReferenceValue = topBar;
            mmSo.FindProperty("gearButton").objectReferenceValue = gearBtn;
            mmSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void UpdateLoadingScreenLogo(Sprite logoSprite)
        {
            var ls = UnityEngine.Object.FindAnyObjectByType<LoadingScreenUI>();
            if (ls == null || logoSprite == null) return;
            var overlay = ls.transform.Find("LoadingScreenOverlay");
            if (overlay == null) return;

            var oldBrand = overlay.Find("Brand");
            if (oldBrand != null)
            {
                // Replace plain text Brand with clean Image logo (no outline, shadow, or tint)
                int idx = oldBrand.GetSiblingIndex();
                var oldRt = oldBrand as RectTransform;
                Vector2 aMin = oldRt.anchorMin;
                Vector2 aMax = oldRt.anchorMax;
                Vector2 pos = oldRt.anchoredPosition;
                UnityEngine.Object.DestroyImmediate(oldBrand.gameObject);

                var logoGO = new GameObject("Brand", typeof(RectTransform), typeof(Image));
                logoGO.transform.SetParent(overlay, false);
                logoGO.transform.SetSiblingIndex(idx);
                var rt = logoGO.GetComponent<RectTransform>();
                rt.anchorMin = aMin;
                rt.anchorMax = aMax;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
                float aspect = logoSprite.rect.width / Mathf.Max(1f, logoSprite.rect.height);
                rt.sizeDelta = new Vector2(560, Mathf.Round(560f / aspect));

                var img = logoGO.GetComponent<Image>();
                img.sprite = logoSprite;
                img.preserveAspect = true;
                img.color = Color.white;
                img.raycastTarget = false;
            }
        }

        private static void SetTopLeft(RectTransform rt, float x, float y, Vector2 size, Vector2 pivot)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = pivot;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = size;
        }
    }
}
