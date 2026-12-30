using UnityEngine;
using UnityEngine.UI;
using Overdrive.Car;

namespace Overdrive.UI
{
    /// <summary>
    /// Phase 1 Test Mode telemetry HUD.
    /// Measures 0-100 km/h, 0-200 km/h, top speed, and 100-0 km/h braking distance with target / pass / fail.
    /// </summary>
    public class TestModeHUD : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private Vector3 resetPosition = new Vector3(0f, 0.25f, 0f);
        [SerializeField] private Quaternion resetRotation = Quaternion.identity;

        [Header("UI Text References (optional — auto-rendered via OnGUI if unset)")]
        [SerializeField] private Text readoutText;
        [SerializeField] private Button resetButton;

        // Acceleration run tracking
        private bool _accelArmed = true;
        private bool _accelRunning;
        private float _accelTimer;
        private float _best0To100 = -1f;
        private float _best0To200 = -1f;
        private float _last0To100 = -1f;
        private float _last0To200 = -1f;
        private float _topSpeedKmh;

        // Braking test tracking (100 -> 0 km/h)
        private bool _brakeActive;
        private bool _brakeCrossed100;
        private Vector3 _brakeStartPos;
        private float _bestBrakeDist = -1f;
        private float _lastBrakeDist = -1f;
        private float _prevSpeedKmh;
        private Vector3 _prevPos;

        private GUIStyle _boxStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _bodyStyle;
        private bool _isVisible = true;

        public bool IsVisible => _isVisible;

        public void SetVisible(bool visible)
        {
            _isVisible = visible;
        }

        private void Start()
        {
            if (car == null)
                car = FindAnyObjectByType<CarController>();

            if (car != null)
            {
                resetPosition = car.transform.position;
                resetRotation = car.transform.rotation;
            }

            if (resetButton != null)
                resetButton.onClick.AddListener(ResetTest);
        }

        public void Configure(CarController targetCar, Vector3 spawnPos, Quaternion spawnRot)
        {
            car = targetCar;
            resetPosition = spawnPos;
            resetRotation = spawnRot;
        }

        public void ResetTest()
        {
            if (car != null)
                car.ResetTo(resetPosition, resetRotation);

            _accelArmed = true;
            _accelRunning = false;
            _accelTimer = 0f;
            _brakeActive = false;
            _brakeCrossed100 = false;
            _prevSpeedKmh = 0f;
            _prevPos = resetPosition;
        }

        public void ClearRecords()
        {
            _best0To100 = -1f;
            _best0To200 = -1f;
            _last0To100 = -1f;
            _last0To200 = -1f;
            _topSpeedKmh = 0f;
            _bestBrakeDist = -1f;
            _lastBrakeDist = -1f;
            ResetTest();
        }

        private void FixedUpdate()
        {
            if (car == null || car.Spec == null) return;

            var s = car.State;
            float speed = s.SpeedKmh;
            float fwd = s.ForwardSpeedKmh;
            Vector3 pos = car.transform.position;

            if (fwd > _topSpeedKmh) _topSpeedKmh = fwd;

            // Acceleration test (arm when stopped)
            if (speed < 0.6f)
            {
                _accelArmed = true;
                _accelRunning = false;
                _accelTimer = 0f;
            }

            if (_accelArmed && !_accelRunning && s.ThrottleInput > 0.1f && fwd > 0.5f && s.Mode == DriveMode.Drive)
            {
                _accelArmed = false;
                _accelRunning = true;
                _accelTimer = 0f;
                _last0To100 = -1f;
                _last0To200 = -1f;
            }

            if (_accelRunning)
            {
                _accelTimer += Time.fixedDeltaTime;
                if (_last0To100 < 0f && fwd >= 100f)
                {
                    _last0To100 = _accelTimer;
                    if (_best0To100 < 0f || _last0To100 < _best0To100) _best0To100 = _last0To100;
                }
                if (_last0To200 < 0f && fwd >= 200f)
                {
                    _last0To200 = _accelTimer;
                    if (_best0To200 < 0f || _last0To200 < _best0To200) _best0To200 = _last0To200;
                    _accelRunning = false;
                }
                if (s.BrakeInput > 0.2f)
                {
                    _accelRunning = false;
                }
            }

            // 100 -> 0 Braking distance test
            if (s.BrakeInput > 0.5f && fwd >= 98f && !_brakeActive)
            {
                _brakeActive = true;
                _brakeCrossed100 = false;
                if (fwd <= 102f)
                {
                    _brakeCrossed100 = true;
                    _brakeStartPos = pos;
                }
            }

            if (_brakeActive)
            {
                if (!_brakeCrossed100 && _prevSpeedKmh >= 100f && fwd < 100f)
                {
                    float denom = Mathf.Max(0.001f, _prevSpeedKmh - fwd);
                    float t = Mathf.Clamp01((_prevSpeedKmh - 100f) / denom);
                    _brakeStartPos = Vector3.Lerp(_prevPos, pos, t);
                    _brakeCrossed100 = true;
                }

                if (_brakeCrossed100 && fwd <= 1.0f)
                {
                    _lastBrakeDist = Vector3.Distance(_brakeStartPos, pos);
                    if (_bestBrakeDist < 0f || _lastBrakeDist < _bestBrakeDist) _bestBrakeDist = _lastBrakeDist;
                    _brakeActive = false;
                    _brakeCrossed100 = false;
                }
                else if (s.ThrottleInput > 0.2f || s.BrakeInput < 0.2f)
                {
                    _brakeActive = false;
                    _brakeCrossed100 = false;
                }
            }

            _prevSpeedKmh = fwd;
            _prevPos = pos;
        }

        private string FormatPassFail(float measured, float target, float tolPct, bool higherIsBetter = false)
        {
            if (measured <= 1.0f) return "--";
            float diffPct = ((measured - target) / target) * 100f;
            bool pass = Mathf.Abs(diffPct) <= tolPct || (higherIsBetter && measured >= target * (1f - tolPct / 100f) && measured <= target * (1f + tolPct / 100f));
            string tag = pass ? "<color=#4CFF7A>PASS</color>" : "<color=#FF5B5B>FAIL</color>";
            return $"{tag} ({diffPct:+0.0;-0.0}%)";
        }

        private void EnsureStyles()
        {
            if (_boxStyle != null) return;
            _boxStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(14, 14, 10, 10)
            };
            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                richText = true
            };
            _headerStyle.normal.textColor = Color.white;
            _bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                richText = true
            };
            _bodyStyle.normal.textColor = new Color(0.92f, 0.94f, 0.97f);
        }

        private void OnGUI()
        {
            if (!_isVisible || Time.timeScale <= 0f || car == null || car.Spec == null) return;
            EnsureStyles();

            var spec = car.Spec;
            var s = car.State;
            string title = car.BrandConfig != null ? car.BrandConfig.FullDisplayTitle : "Overdrive Test Car";

            // Top-left telemetry & pass/fail panel
            GUILayout.BeginArea(new Rect(16, 16, 400, 340), _boxStyle);
            GUILayout.Label($"<b>{title}</b>  <color=#99AABB>(Test Mode)</color>", _headerStyle);
            GUILayout.Space(4);

            string abs = s.IsAbsActive ? "<color=#FFD84D><b>[ABS]</b></color>" : "<color=#55606E>[ABS]</color>";
            string tcs = s.IsTcsActive ? "<color=#FFD84D><b>[TCS]</b></color>" : "<color=#55606E>[TCS]</color>";
            string esp = s.IsEspActive ? "<color=#FFD84D><b>[ESP]</b></color>" : "<color=#55606E>[ESP]</color>";

            GUILayout.Label($"Speed: <b>{s.SpeedKmh:0.0} km/h</b>   Gear: <b>{s.GearLabel}</b>   RPM: <b>{s.Rpm:0}</b>", _bodyStyle);
            GUILayout.Label($"Assists: {abs}  {tcs}  {esp}   Surface: <b>{s.PrimarySurface}</b>", _bodyStyle);
            GUILayout.Label($"Slip F/S: {s.MaxForwardSlip:0.00} / {s.MaxSidewaysSlip:0.00}   Wheels: {s.GroundedWheels}/4", _bodyStyle);
            if (s.IsFlipped)
            {
                float remain = Mathf.Max(0f, spec.FlipRecoverDelaySeconds - s.FlipTimer);
                GUILayout.Label($"<color=#FF9944><b>FLIPPED — Resetting in {remain:0.0} s...</b></color>", _bodyStyle);
            }

            GUILayout.Space(8);
            GUILayout.Label("<b>Targets (±5% Pass/Fail)</b>", _headerStyle);
            GUILayout.Label($"0–100 km/h : Target {spec.Target0To100Seconds:0.0} s | Best {(_best0To100 > 0 ? _best0To100.ToString("0.00") + " s" : "--")} | {FormatPassFail(_best0To100, spec.Target0To100Seconds, spec.TargetTolerancePercent)}", _bodyStyle);
            GUILayout.Label($"0–200 km/h : Target {spec.Target0To200Seconds:0.0} s | Best {(_best0To200 > 0 ? _best0To200.ToString("0.00") + " s" : "--")} | {FormatPassFail(_best0To200, spec.Target0To200Seconds, spec.TargetTolerancePercent)}", _bodyStyle);
            GUILayout.Label($"Top Speed  : Target {spec.TargetTopSpeedKmh:0} km/h | Max {_topSpeedKmh:0.0} km/h | {FormatPassFail(_topSpeedKmh, spec.TargetTopSpeedKmh, spec.TargetTolerancePercent, true)}", _bodyStyle);
            GUILayout.Label($"100–0 Brake: Target {spec.TargetBrake100To0Meters:0.0} m | Best {(_bestBrakeDist > 0 ? _bestBrakeDist.ToString("0.0") + " m" : "--")} | {FormatPassFail(_bestBrakeDist, spec.TargetBrake100To0Meters, spec.TargetTolerancePercent)}", _bodyStyle);

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset Car (R)", GUILayout.Height(28)))
                ResetTest();
            if (GUILayout.Button("Clear Records", GUILayout.Height(28)))
                ClearRecords();
            GUILayout.EndHorizontal();

            GUILayout.Label("<color=#99AABB>W/S: Gas/Brake(Rev) · A/D: Steer · Space: Handbrake · R: Reset</color>", _bodyStyle);
            GUILayout.EndArea();
        }
    }
}
