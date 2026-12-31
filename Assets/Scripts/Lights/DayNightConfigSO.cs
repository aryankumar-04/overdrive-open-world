using UnityEngine;

namespace Overdrive.Lights
{
    /// <summary>
    /// Configuration asset for Overdrive's continuous 24-hour Day/Night cycle.
    /// Defaults to a 20-minute real-time full day starting at 16:45 (Golden Hour).
    /// </summary>
    [CreateAssetMenu(menuName = "Overdrive/Day-Night Config", fileName = "DayNightConfig")]
    public class DayNightConfigSO : ScriptableObject
    {
        [Header("Cycle Timing")]
        [Tooltip("Real-life minutes for one complete 24-hour in-game day (default 20 minutes).")]
        [Min(0.5f)] public float CycleLengthMinutes = 20f;

        [Tooltip("Starting in-game time in hours (0-24). 7.0 = 07:00 morning with a rising sun.")]
        [Range(0f, 24f)] public float StartTimeHours = 7.0f;

        [Tooltip("Fixed in-game hour used by Always Day mode.")]
        [Range(0f, 24f)] public float ToggleDayHour = 11.0f;

        [Tooltip("Fixed in-game hour used by Always Night mode.")]
        [Range(0f, 24f)] public float ToggleNightHour = 22.0f;

        [Tooltip("Duration in seconds of the smooth transition when pressing the Pause Menu Day/Night button.")]
        [Range(0.1f, 5f)] public float ToggleTransitionSeconds = 1.2f;

        [Tooltip("Azimuth yaw offset of the sun's arc across the sky (degrees).")]
        public float SunAzimuthDeg = -36f;

        [Header("Directional Sun / Moon Light")]
        [Tooltip("Color of the directional sunlight across 00:00-24:00 (normalized 0-1).")]
        public Gradient SunColor;

        [Tooltip("Intensity of the directional sunlight/moonlight across 00:00-24:00 (normalized 0-1).")]
        public AnimationCurve SunIntensity;

        [Header("Atmospheric Sky Gradients")]
        [Tooltip("Sky zenith (top) color over 24 hours.")]
        public Gradient SkyZenithColor;

        [Tooltip("Sky horizon color over 24 hours.")]
        public Gradient SkyHorizonColor;

        [Tooltip("Sky ground/bounce color over 24 hours.")]
        public Gradient SkyGroundColor;

        [Tooltip("Sun disc and atmospheric Mie haze glow color over 24 hours.")]
        public Gradient SkySunGlowColor;

        [Tooltip("Cloud wisp tint over 24 hours.")]
        public Gradient CloudColor;

        [Tooltip("Sky shader exposure multiplier over 24 hours.")]
        public AnimationCurve SkyExposure;

        [Tooltip("Night blend factor (0 = full day, 1 = full night with stars & moon).")]
        public AnimationCurve NightFactor;

        [Header("Trilight Ambient Lighting")]
        public Gradient AmbientSkyColor;
        public Gradient AmbientEquatorColor;
        public Gradient AmbientGroundColor;

        [Header("Atmospheric Haze / Linear Fog")]
        public Gradient FogColor;
        public AnimationCurve FogStartDistance;
        public AnimationCurve FogEndDistance;

        [Header("Reflections & Headlight Beam Visibility")]
        [Tooltip("Environment reflection intensity (RenderSettings.reflectionIntensity) over 24 hours.")]
        public AnimationCurve ReflectionIntensity;

        [Tooltip("Multiplier controlling how visible volumetric headlight cones are (brightest at Dusk/Night).")]
        public AnimationCurve VolumetricBeamVisibility;

        [Header("Dynamic Color Grading (Global Volume)")]
        [Tooltip("Split Toning cool shadow tint blended across 24 hours.")]
        public Gradient SplitToningShadows;

        [Tooltip("Split Toning warm highlight tint blended across 24 hours.")]
        public Gradient SplitToningHighlights;

        [Tooltip("Subtle post-exposure offset (EV) across 24 hours.")]
        public AnimationCurve PostExposureOffset;

        public void PopulateDefaultCurves()
        {
            // Unity Gradient supports MAX 8 color keys! Every gradient below uses <= 8 keys.
            // 0.00 = 00:00 Midnight | 0.25 = 06:00 Sunrise | 0.292 = 07:00 Bright Crisp Morning
            // 0.50 = 12:00 Noon | 0.65 = 15:35 Afternoon | 0.75 = 18:00 Evening/Sunset | 0.84 = 20:10 Night
            SunColor = MakeGrad(
                (0.00f, new Color(0.32f, 0.46f, 0.82f)),
                (0.21f, new Color(0.34f, 0.48f, 0.80f)),
                (0.25f, new Color(1.00f, 0.72f, 0.52f)), // 06:00 soft sunrise
                (0.29f, new Color(1.00f, 0.94f, 0.84f)), // 07:00 bright crisp morning
                (0.50f, new Color(1.00f, 0.98f, 0.94f)), // 12:00 clean noon
                (0.65f, new Color(1.00f, 0.92f, 0.78f)), // 15:35 warm afternoon
                (0.75f, new Color(1.00f, 0.48f, 0.24f)), // 18:00 deep sunset
                (0.84f, new Color(0.32f, 0.46f, 0.82f))
            );

            SunIntensity = MakeCurve(
                (0.00f, 0.14f), (0.20f, 0.14f), (0.25f, 0.85f), (0.29f, 1.50f),
                (0.50f, 1.85f), (0.65f, 1.70f), (0.74f, 1.05f), (0.79f, 0.25f),
                (0.84f, 0.14f), (1.00f, 0.14f)
            );

            SkyZenithColor = MakeGrad(
                (0.00f, new Color(0.015f, 0.028f, 0.075f)),
                (0.21f, new Color(0.035f, 0.060f, 0.145f)),
                (0.25f, new Color(0.18f, 0.36f, 0.68f)),
                (0.29f, new Color(0.20f, 0.48f, 0.88f)), // 07:00 clear morning blue
                (0.50f, new Color(0.12f, 0.38f, 0.84f)), // 12:00 vivid midday blue
                (0.65f, new Color(0.15f, 0.40f, 0.80f)), // 15:35 afternoon blue
                (0.75f, new Color(0.22f, 0.24f, 0.50f)), // 18:00 evening
                (0.84f, new Color(0.015f, 0.028f, 0.075f))
            );

            SkyHorizonColor = MakeGrad(
                (0.00f, new Color(0.035f, 0.055f, 0.115f)),
                (0.21f, new Color(0.065f, 0.090f, 0.175f)),
                (0.25f, new Color(0.95f, 0.72f, 0.56f)), // 06:00 gentle dawn glow
                (0.29f, new Color(0.76f, 0.86f, 0.97f)), // 07:00 airy crisp morning
                (0.50f, new Color(0.68f, 0.83f, 0.97f)), // 12:00 clear sky
                (0.65f, new Color(0.76f, 0.84f, 0.94f)), // 15:35 bright afternoon
                (0.76f, new Color(0.96f, 0.46f, 0.26f)), // 18:15 golden-orange sunset
                (0.84f, new Color(0.035f, 0.055f, 0.115f))
            );

            SkyGroundColor = MakeGrad(
                (0.00f, new Color(0.015f, 0.018f, 0.030f)),
                (0.25f, new Color(0.14f, 0.14f, 0.16f)),
                (0.29f, new Color(0.24f, 0.26f, 0.28f)),
                (0.50f, new Color(0.25f, 0.27f, 0.30f)),
                (0.74f, new Color(0.22f, 0.18f, 0.16f)),
                (0.81f, new Color(0.05f, 0.05f, 0.08f)),
                (1.00f, new Color(0.015f, 0.018f, 0.030f))
            );

            SkySunGlowColor = MakeGrad(
                (0.00f, new Color(0.35f, 0.48f, 0.75f)),
                (0.25f, new Color(1.00f, 0.68f, 0.42f)),
                (0.29f, new Color(1.00f, 0.94f, 0.80f)), // 07:00 bright morning sun
                (0.50f, new Color(1.00f, 0.97f, 0.90f)),
                (0.72f, new Color(1.00f, 0.72f, 0.38f)),
                (0.78f, new Color(1.00f, 0.42f, 0.18f)),
                (0.84f, new Color(0.35f, 0.42f, 0.70f)),
                (1.00f, new Color(0.35f, 0.48f, 0.75f))
            );

            CloudColor = MakeGrad(
                (0.00f, new Color(0.08f, 0.11f, 0.19f)),
                (0.25f, new Color(1.00f, 0.82f, 0.68f)),
                (0.29f, new Color(1.00f, 0.98f, 0.96f)), // 07:00 clean morning clouds
                (0.50f, new Color(1.00f, 0.99f, 0.98f)),
                (0.72f, new Color(1.00f, 0.84f, 0.64f)),
                (0.78f, new Color(0.95f, 0.48f, 0.38f)),
                (0.84f, new Color(0.08f, 0.11f, 0.19f)),
                (1.00f, new Color(0.08f, 0.11f, 0.19f))
            );

            SkyExposure = MakeCurve(
                (0.00f, 0.85f), (0.24f, 0.98f), (0.29f, 1.08f), (0.50f, 1.10f),
                (0.70f, 1.06f), (0.78f, 0.94f), (0.86f, 0.85f), (1.00f, 0.85f)
            );

            // Clamped linear curve so NightFactor never overshoots below 0 or above 1
            NightFactor = MakeLinearCurve(
                (0.00f, 1.0f), (0.21f, 1.0f), (0.25f, 0.25f), (0.285f, 0.0f),
                (0.715f, 0.0f), (0.76f, 0.22f), (0.81f, 0.85f), (0.85f, 1.0f), (1.00f, 1.0f)
            );

            AmbientSkyColor = MakeGrad(
                (0.00f, new Color(0.06f, 0.09f, 0.18f)),
                (0.25f, new Color(0.42f, 0.48f, 0.66f)),
                (0.29f, new Color(0.56f, 0.72f, 0.92f)), // 07:00 crisp cool sky ambient
                (0.50f, new Color(0.58f, 0.72f, 0.90f)),
                (0.70f, new Color(0.50f, 0.58f, 0.78f)),
                (0.77f, new Color(0.34f, 0.28f, 0.44f)),
                (0.84f, new Color(0.06f, 0.09f, 0.18f)),
                (1.00f, new Color(0.06f, 0.09f, 0.18f))
            );

            AmbientEquatorColor = MakeGrad(
                (0.00f, new Color(0.035f, 0.045f, 0.085f)),
                (0.25f, new Color(0.58f, 0.52f, 0.48f)),
                (0.29f, new Color(0.50f, 0.56f, 0.64f)),
                (0.50f, new Color(0.48f, 0.52f, 0.58f)),
                (0.72f, new Color(0.56f, 0.44f, 0.36f)),
                (0.78f, new Color(0.34f, 0.22f, 0.28f)),
                (0.84f, new Color(0.035f, 0.045f, 0.085f)),
                (1.00f, new Color(0.035f, 0.045f, 0.085f))
            );

            AmbientGroundColor = MakeGrad(
                (0.00f, new Color(0.02f, 0.024f, 0.04f)),
                (0.28f, new Color(0.22f, 0.22f, 0.22f)),
                (0.50f, new Color(0.25f, 0.25f, 0.24f)),
                (0.72f, new Color(0.22f, 0.18f, 0.15f)),
                (0.84f, new Color(0.02f, 0.024f, 0.04f)),
                (1.00f, new Color(0.02f, 0.024f, 0.04f))
            );

            FogColor = MakeGrad(
                (0.00f, new Color(0.032f, 0.048f, 0.095f)),
                (0.25f, new Color(0.72f, 0.68f, 0.72f)),
                (0.29f, new Color(0.70f, 0.80f, 0.92f)), // 07:00 crisp airy morning haze
                (0.50f, new Color(0.66f, 0.78f, 0.92f)),
                (0.66f, new Color(0.74f, 0.78f, 0.82f)),
                (0.74f, new Color(0.84f, 0.64f, 0.48f)), // 17:45 warm evening haze
                (0.79f, new Color(0.24f, 0.20f, 0.34f)),
                (0.86f, new Color(0.032f, 0.048f, 0.095f))
            );

            FogStartDistance = MakeCurve(
                (0.00f, 110f), (0.24f, 140f), (0.50f, 320f),
                (0.70f, 240f), (0.79f, 130f), (0.86f, 110f), (1.00f, 110f)
            );

            FogEndDistance = MakeCurve(
                (0.00f, 680f), (0.24f, 820f), (0.50f, 1750f),
                (0.70f, 1450f), (0.79f, 780f), (0.86f, 680f), (1.00f, 680f)
            );

            ReflectionIntensity = MakeCurve(
                (0.00f, 0.36f), (0.24f, 0.55f), (0.50f, 1.0f),
                (0.70f, 1.0f), (0.78f, 0.55f), (0.85f, 0.36f), (1.00f, 0.36f)
            );

            VolumetricBeamVisibility = MakeCurve(
                (0.00f, 1.0f), (0.22f, 1.0f), (0.27f, 0.55f), (0.34f, 0.15f),
                (0.65f, 0.18f), (0.71f, 0.45f), (0.76f, 0.80f), (0.82f, 1.0f), (1.00f, 1.0f)
            );

            // Cinematic cool shadows + warm sunlight highlights
            SplitToningShadows = MakeGrad(
                (0.00f, new Color(0.42f, 0.48f, 0.60f)),
                (0.30f, new Color(0.44f, 0.49f, 0.58f)),
                (0.50f, new Color(0.45f, 0.49f, 0.56f)),
                (0.70f, new Color(0.41f, 0.46f, 0.58f)),
                (0.82f, new Color(0.42f, 0.48f, 0.60f)),
                (1.00f, new Color(0.42f, 0.48f, 0.60f))
            );

            SplitToningHighlights = MakeGrad(
                (0.00f, new Color(0.48f, 0.52f, 0.58f)),
                (0.28f, new Color(0.58f, 0.51f, 0.44f)),
                (0.50f, new Color(0.55f, 0.52f, 0.47f)),
                (0.70f, new Color(0.62f, 0.52f, 0.41f)),
                (0.80f, new Color(0.50f, 0.49f, 0.54f)),
                (1.00f, new Color(0.48f, 0.52f, 0.58f))
            );

            PostExposureOffset = MakeCurve(
                (0.00f, 0.15f), (0.26f, 0.05f), (0.50f, -0.05f),
                (0.70f, 0.05f), (0.78f, 0.12f), (1.00f, 0.15f)
            );
        }

        private static Gradient MakeGrad(params (float t, Color c)[] stops)
        {
            var g = new Gradient();
            var cks = new GradientColorKey[stops.Length];
            for (int i = 0; i < stops.Length; i++)
                cks[i] = new GradientColorKey(stops[i].c, stops[i].t);
            g.SetKeys(cks, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        private static AnimationCurve MakeCurve(params (float t, float v)[] keys)
        {
            var ac = new AnimationCurve();
            for (int i = 0; i < keys.Length; i++)
                ac.AddKey(new Keyframe(keys[i].t, keys[i].v));
            for (int i = 0; i < keys.Length; i++)
                ac.SmoothTangents(i, 0f);
            return ac;
        }

        private static AnimationCurve MakeLinearCurve(params (float t, float v)[] keys)
        {
            var ac = new AnimationCurve();
            for (int i = 0; i < keys.Length; i++)
                ac.AddKey(new Keyframe(keys[i].t, keys[i].v, 0f, 0f));
            return ac;
        }
    }
}
