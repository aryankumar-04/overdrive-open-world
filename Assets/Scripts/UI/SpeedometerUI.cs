using UnityEngine;
using UnityEngine.UI;
using Overdrive.Car;

namespace Overdrive.UI
{
    /// <summary>
    /// Minimal dark circular speedometer (0-320 km/h):
    /// smooth red speed needle, digital km/h readout, D1-D8/N/R gear badge, and ABS/ESP/TCS indicators (lit only when active).
    /// </summary>
    public class SpeedometerUI : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private RectTransform needleTransform;
        [SerializeField] private Text digitalSpeedText;
        [SerializeField] private Text gearText;

        [Header("Assist Indicators (light up ONLY when active)")]
        [SerializeField] private Image absBg;
        [SerializeField] private Text absText;
        [SerializeField] private Image espBg;
        [SerializeField] private Text espText;
        [SerializeField] private Image tcsBg;
        [SerializeField] private Text tcsText;

        [Header("Dial Scale")]
        [SerializeField] private float maxDialSpeedKmh = 320f;
        [SerializeField] private float zeroAngleZ = 135f;   // 7:30 o'clock (CCW positive)
        [SerializeField] private float maxAngleZ = -135f;   // 4:30 o'clock
        [SerializeField] private float needleSmooth = 14f;

        private float _displaySpeed;

        private static readonly Color ActiveBg = new Color(0.95f, 0.72f, 0.12f, 0.96f);
        private static readonly Color InactiveBg = new Color(0.10f, 0.12f, 0.15f, 0.55f);
        private static readonly Color ActiveText = new Color(0.08f, 0.08f, 0.10f, 1f);
        private static readonly Color InactiveText = new Color(0.35f, 0.39f, 0.45f, 0.65f);

        private void Start()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            UpdateIndicator(absBg, absText, false);
            UpdateIndicator(espBg, espText, false);
            UpdateIndicator(tcsBg, tcsText, false);
        }

        private void Update()
        {
            if (car == null) return;
            var s = car.State;

            // Show speed magnitude so needle & digital speed stay consistent in forward and reverse.
            float targetSpeed = Mathf.Clamp(s.SpeedKmh, 0f, maxDialSpeedKmh);
            _displaySpeed = Mathf.Lerp(_displaySpeed, targetSpeed, 1f - Mathf.Exp(-needleSmooth * Time.unscaledDeltaTime));

            if (needleTransform != null)
            {
                float t = Mathf.Clamp01(_displaySpeed / Mathf.Max(1f, maxDialSpeedKmh));
                float angleZ = Mathf.Lerp(zeroAngleZ, maxAngleZ, t);
                needleTransform.localRotation = Quaternion.Euler(0f, 0f, angleZ);
            }

            if (digitalSpeedText != null)
                digitalSpeedText.text = Mathf.RoundToInt(_displaySpeed).ToString();

            if (gearText != null)
                gearText.text = string.IsNullOrEmpty(s.GearLabel) ? "D1" : s.GearLabel;

            UpdateIndicator(absBg, absText, s.IsAbsActive);
            UpdateIndicator(espBg, espText, s.IsEspActive);
            UpdateIndicator(tcsBg, tcsText, s.IsTcsActive);
        }

        private static void UpdateIndicator(Image bg, Text label, bool active)
        {
            if (bg != null) bg.color = active ? ActiveBg : InactiveBg;
            if (label != null) label.color = active ? ActiveText : InactiveText;
        }

        public void Bind(
            CarController targetCar,
            RectTransform needle,
            Text speedTxt,
            Text gearTxt,
            Image absB, Text absT,
            Image espB, Text espT,
            Image tcsB, Text tcsT)
        {
            car = targetCar;
            needleTransform = needle;
            digitalSpeedText = speedTxt;
            gearText = gearTxt;
            absBg = absB; absText = absT;
            espBg = espB; espText = espT;
            tcsBg = tcsB; tcsText = tcsT;
        }
    }
}
