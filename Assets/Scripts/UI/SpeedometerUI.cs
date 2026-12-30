using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Car;
using Overdrive.Lights;

namespace Overdrive.UI
{
    /// <summary>
    /// Minimal dark circular speedometer (0-320 km/h):
    /// smooth red speed needle, crisp TMP SDF digital km/h readout, D1-D8/N/R gear badge,
    /// and small Low/High Beam headlight icon.
    /// (ABS/ESP/TCS pills removed from UI; assists remain active in CarController physics.)
    /// </summary>
    public class SpeedometerUI : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private CarLightsController carLights;
        [SerializeField] private RectTransform needleTransform;
        [SerializeField] private TMP_Text digitalSpeedText;
        [SerializeField] private TMP_Text gearText;

        [Header("Headlight Indicator (Near Speedometer)")]
        [SerializeField] private Image headlightIcon;
        [SerializeField] private Sprite lowBeamSprite;
        [SerializeField] private Sprite highBeamSprite;

        [Header("Dial Scale")]
        [SerializeField] private float maxDialSpeedKmh = 320f;
        [SerializeField] private float zeroAngleZ = 135f;   // 7:30 o'clock (CCW positive)
        [SerializeField] private float maxAngleZ = -135f;   // 4:30 o'clock
        [SerializeField] private float needleSmooth = 14f;

        private float _displaySpeed;

        private static readonly Color LowBeamTint = new Color(0.17f, 0.90f, 0.41f, 0.96f);
        private static readonly Color HighBeamTint = new Color(0.25f, 0.66f, 1.00f, 1.00f);

        private void Start()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (carLights == null && car != null) carLights = car.GetComponent<CarLightsController>();
            UpdateHeadlightIcon();
        }

        private void Update()
        {
            if (car == null) return;
            var s = car.State;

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

            UpdateHeadlightIcon();
        }

        private void UpdateHeadlightIcon()
        {
            if (headlightIcon == null) return;
            if (carLights == null || carLights.ActiveMode == HeadlightMode.Off)
            {
                if (headlightIcon.enabled) headlightIcon.enabled = false;
                return;
            }

            headlightIcon.enabled = true;
            bool isHigh = carLights.ActiveMode == HeadlightMode.HighBeam;
            Sprite targetSprite = isHigh ? highBeamSprite : lowBeamSprite;
            if (targetSprite != null && headlightIcon.sprite != targetSprite)
                headlightIcon.sprite = targetSprite;
            headlightIcon.color = isHigh ? HighBeamTint : LowBeamTint;
        }

        public void Bind(CarController targetCar, RectTransform needle, TMP_Text speedTxt, TMP_Text gearTxt)
        {
            car = targetCar;
            needleTransform = needle;
            digitalSpeedText = speedTxt;
            gearText = gearTxt;
        }

        public void BindHeadlightIndicator(CarLightsController lights, Image icon, Sprite lowSpr, Sprite highSpr)
        {
            carLights = lights;
            headlightIcon = icon;
            lowBeamSprite = lowSpr;
            highBeamSprite = highSpr;
        }
    }
}
