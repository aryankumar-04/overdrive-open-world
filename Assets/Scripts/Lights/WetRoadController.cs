using UnityEngine;
using Overdrive.Car;

namespace Overdrive.Lights
{
    /// <summary>
    /// Dry/Wet toggle: switches road grip via CarController.ForceWetSurface and adjusts
    /// asphalt smoothness, wet puddle metallic-smoothness maps, normal flattening, and albedo.
    /// Supports both URP/Lit (_Smoothness, _BaseColor, _MetallicGlossMap, _BumpMap) and
    /// glTFast ShaderGraph (roughnessFactor, baseColorFactor) materials cleanly.
    /// Uses high-smoothness grazing-angle Fresnel + sky/probe reflections (no 2nd-camera planar cost!).
    /// </summary>
    public class WetRoadController : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private Material[] roadMaterials;

        [Header("Dry vs Wet PBR Tuning")]
        [SerializeField] private float drySmoothness = 0.22f;
        [SerializeField] private float wetSmoothness = 0.90f;
        [SerializeField] private Color dryColor = Color.white;
        [SerializeField] private Color wetColor = new Color(0.56f, 0.60f, 0.66f, 1f);
        [SerializeField] private float dryNormalScale = 1.0f;
        [SerializeField] private float wetNormalScale = 0.70f;
        [SerializeField] private bool startWet;

        [Header("Optional Puddle Maps (fast Fresnel reflections without second camera)")]
        [SerializeField] private Texture2D dryMetallicSmoothMap;
        [SerializeField] private Texture2D wetMetallicSmoothMap;
        [SerializeField] private Texture2D dryNormalMap;
        [SerializeField] private Texture2D wetNormalMap;

        public bool IsWet { get; private set; }

        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int DetailNormalScaleId = Shader.PropertyToID("_DetailNormalMapScale");
        private static readonly int DetailNormalMapId = Shader.PropertyToID("_DetailNormalMap");
        private static readonly int MetallicGlossMapId = Shader.PropertyToID("_MetallicGlossMap");
        private static readonly int GltfRoughnessId = Shader.PropertyToID("roughnessFactor");
        private static readonly int GltfBaseColorId = Shader.PropertyToID("baseColorFactor");

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            Apply(startWet);
        }

        public void ToggleDryWet() => Apply(!IsWet);
        public void SetWet(bool wet) => Apply(wet);

        private void Apply(bool wet)
        {
            IsWet = wet;
            if (car != null)
                car.ForceWetSurface = wet;

            if (roadMaterials == null) return;
            for (int i = 0; i < roadMaterials.Length; i++)
            {
                var mat = roadMaterials[i];
                if (mat == null) continue;

                // URP/Lit path
                if (mat.HasProperty(SmoothnessId))
                    mat.SetFloat(SmoothnessId, wet ? wetSmoothness : drySmoothness);
                if (mat.HasProperty(BaseColorId))
                    mat.SetColor(BaseColorId, wet ? wetColor : dryColor);
                if (mat.HasProperty(DetailNormalScaleId))
                    mat.SetFloat(DetailNormalScaleId, wet ? wetNormalScale : dryNormalScale);

                if (mat.HasProperty(MetallicGlossMapId))
                {
                    var mg = wet ? wetMetallicSmoothMap : dryMetallicSmoothMap;
                    if (mg != null)
                    {
                        mat.SetTexture(MetallicGlossMapId, mg);
                        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                        mat.SetFloat(SmoothnessId, 1.0f);
                    }
                }
                if (mat.HasProperty(DetailNormalMapId))
                {
                    var nrm = wet ? wetNormalMap : dryNormalMap;
                    if (nrm != null)
                    {
                        mat.SetTexture(DetailNormalMapId, nrm);
                        mat.EnableKeyword("_DETAIL_MULX2");
                    }
                }

                // glTFast ShaderGraph fallback path
                if (mat.HasProperty(GltfRoughnessId))
                    mat.SetFloat(GltfRoughnessId, wet ? (1f - wetSmoothness) : (1f - drySmoothness));
                if (mat.HasProperty(GltfBaseColorId))
                    mat.SetColor(GltfBaseColorId, wet ? wetColor : dryColor);
            }
        }

        public void BindMaps(Texture2D dryMg, Texture2D wetMg, Texture2D dryNrm, Texture2D wetNrm)
        {
            dryMetallicSmoothMap = dryMg;
            wetMetallicSmoothMap = wetMg;
            dryNormalMap = dryNrm;
            wetNormalMap = wetNrm;
        }
    }
}
