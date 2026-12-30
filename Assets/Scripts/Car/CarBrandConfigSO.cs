using UnityEngine;

namespace Overdrive.Car
{
    /// <summary>
    /// Isolates car name, subtitle, and badges so branding can be replaced easily before release.
    /// </summary>
    [CreateAssetMenu(fileName = "CarBrandConfig", menuName = "Overdrive/Car Brand Config")]
    public class CarBrandConfigSO : ScriptableObject
    {
        [Header("Display Identity (Easy to replace for trademark safety)")]
        public string DisplayName = "RS6 Avant GT";
        public string ManufacturerName = "Audi";
        public string ModelYear = "2024";
        public string FullDisplayTitle = "2024 Audi RS6 Avant GT";

        [Header("Optional Swappable Logos / Badges")]
        public Sprite BrandLogo;
        public Texture2D BadgeAlbedoOverride;
        public bool HideManufacturerBadges;
    }
}
