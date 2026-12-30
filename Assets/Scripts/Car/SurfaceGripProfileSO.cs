using UnityEngine;

namespace Overdrive.Car
{
    public enum SurfaceType
    {
        Road = 0,
        Grass = 1,
        Dirt = 2,
        WetRoad = 3
    }

    [System.Serializable]
    public struct SurfaceFrictionSettings
    {
        public SurfaceType SurfaceType;
        public string Label;
        [Range(0.2f, 2.0f)] public float ForwardGripMultiplier;
        [Range(0.2f, 2.0f)] public float SidewaysGripMultiplier;
        [Range(0.0f, 0.2f)] public float RollingResistance;
        [Range(0.0f, 1.0f)] public float DragFactor;
    }

    /// <summary>
    /// Stores tyre grip multipliers and rolling resistance per ground surface.
    /// </summary>
    [CreateAssetMenu(fileName = "SurfaceGrips", menuName = "Overdrive/Surface Grip Profile")]
    public class SurfaceGripProfileSO : ScriptableObject
    {
        public SurfaceFrictionSettings Road = new SurfaceFrictionSettings
        {
            SurfaceType = SurfaceType.Road,
            Label = "Road (Dry)",
            ForwardGripMultiplier = 1.00f,
            SidewaysGripMultiplier = 1.00f,
            RollingResistance = 0.012f,
            DragFactor = 0.0f
        };

        public SurfaceFrictionSettings WetRoad = new SurfaceFrictionSettings
        {
            SurfaceType = SurfaceType.WetRoad,
            Label = "Road (Wet)",
            ForwardGripMultiplier = 0.72f,
            SidewaysGripMultiplier = 0.68f,
            RollingResistance = 0.018f,
            DragFactor = 0.08f
        };

        public SurfaceFrictionSettings Dirt = new SurfaceFrictionSettings
        {
            SurfaceType = SurfaceType.Dirt,
            Label = "Dirt / Gravel",
            ForwardGripMultiplier = 0.62f,
            SidewaysGripMultiplier = 0.56f,
            RollingResistance = 0.032f,
            DragFactor = 0.14f
        };

        public SurfaceFrictionSettings Grass = new SurfaceFrictionSettings
        {
            SurfaceType = SurfaceType.Grass,
            Label = "Grass",
            ForwardGripMultiplier = 0.48f,
            SidewaysGripMultiplier = 0.44f,
            RollingResistance = 0.045f,
            DragFactor = 0.22f
        };

        public SurfaceFrictionSettings Get(SurfaceType type)
        {
            switch (type)
            {
                case SurfaceType.WetRoad: return WetRoad;
                case SurfaceType.Dirt: return Dirt;
                case SurfaceType.Grass: return Grass;
                default: return Road;
            }
        }
    }
}
