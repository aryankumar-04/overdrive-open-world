using UnityEngine;
using Overdrive.Car;

namespace Overdrive.Lights
{
    /// <summary>
    /// Dry/Wet toggle: switches road grip via CarController.ForceWetSurface and adjusts asphalt smoothness/albedo visually.
    /// </summary>
    public class WetRoadController : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private Material[] roadMaterials;
        [SerializeField] private float drySmoothness = 0.25f;
        [SerializeField] private float wetSmoothness = 0.88f;
        [SerializeField] private Color dryColor = Color.white;
        [SerializeField] private Color wetColor = new Color(0.62f, 0.66f, 0.72f, 1f);
        [SerializeField] private bool startWet;

        public bool IsWet { get; private set; }

        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            Apply(startWet);
        }

        public void ToggleDryWet()
        {
            Apply(!IsWet);
        }

        public void SetWet(bool wet)
        {
            Apply(wet);
        }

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
                if (mat.HasProperty(SmoothnessId)) mat.SetFloat(SmoothnessId, wet ? wetSmoothness : drySmoothness);
                if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, wet ? wetColor : dryColor);
            }
        }
    }
}
