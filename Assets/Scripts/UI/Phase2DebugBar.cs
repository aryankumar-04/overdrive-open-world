using UnityEngine;
using Overdrive.CameraSystem;
using Overdrive.Input;
using Overdrive.Lights;

namespace Overdrive.UI
{
    /// <summary>
    /// Minimal Phase 2 quick controls bar (top-right) for testing Day/Night, Dry/Wet, Lights, Cameras, M and Esc.
    /// Phase 3 moves Day/Night & Dry/Wet into the full Pause Menu.
    /// </summary>
    public class Phase2DebugBar : MonoBehaviour
    {
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private CarLightsController lights;
        [SerializeField] private CameraRigController cameraRig;
        [SerializeField] private EnvironmentDayNight dayNight;
        [SerializeField] private WetRoadController wetRoad;

        private string _toastText;
        private float _toastTimer;
        private GUIStyle _boxStyle;
        private GUIStyle _labelStyle;

        private void Start()
        {
            if (inputReader == null) inputReader = FindAnyObjectByType<CarInputReader>();
            if (lights == null) lights = FindAnyObjectByType<CarLightsController>();
            if (cameraRig == null) cameraRig = FindAnyObjectByType<CameraRigController>();
            if (dayNight == null) dayNight = FindAnyObjectByType<EnvironmentDayNight>();
            if (wetRoad == null) wetRoad = FindAnyObjectByType<WetRoadController>();

            if (inputReader != null)
            {
                inputReader.OnMapToggle += HandleMapKey;
                inputReader.OnPauseToggle += HandlePauseKey;
            }
        }

        private void OnDestroy()
        {
            if (inputReader != null)
            {
                inputReader.OnMapToggle -= HandleMapKey;
                inputReader.OnPauseToggle -= HandlePauseKey;
            }
        }

        private void HandleMapKey() => ShowToast("M pressed — Full Map (Phase 3 UI)");
        private void HandlePauseKey() => ShowToast("Esc pressed — Pause Menu (Phase 3 UI)");

        private void ShowToast(string msg)
        {
            _toastText = msg;
            _toastTimer = 2.2f;
        }

        private void Update()
        {
            if (_toastTimer > 0f) _toastTimer -= Time.unscaledDeltaTime;
        }

        private void OnGUI()
        {
            if (_boxStyle == null)
            {
                _boxStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
                _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true };
                _labelStyle.normal.textColor = new Color(0.92f, 0.94f, 0.97f);
            }

            float w = 270f;
            GUILayout.BeginArea(new Rect(Screen.width - w - 16f, 16f, w, 215f), _boxStyle);
            GUILayout.Label("<b>Phase 2 Controls</b>", _labelStyle);

            if (cameraRig != null)
            {
                string camLabel = cameraRig.CurrentMode == CameraViewMode.Interior ? "Interior" : "Chase";
                string revTag = cameraRig.IsSustainedReversing ? " <color=#77CCFF>[REV]</color>" : "";
                GUILayout.Label($"Camera (C): <b>{camLabel}</b>{revTag}", _labelStyle);
            }

            if (lights != null)
            {
                string lo = lights.HeadlightsOn ? "<color=#FFE066>LOW</color>" : "<color=#55606E>LOW</color>";
                string hi = lights.HighBeamOn ? "<color=#88EEFF>HIGH</color>" : "<color=#55606E>HIGH</color>";
                string br = lights.BrakeLightsOn ? "<color=#FF5555>BRAKE</color>" : "<color=#55606E>BRAKE</color>";
                string rv = lights.ReverseLightsOn ? "<color=#FFFFFF>REV</color>" : "<color=#55606E>REV</color>";
                GUILayout.Label($"Lights: {lo}  {hi}  {br}  {rv}", _labelStyle);
            }

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (dayNight != null && GUILayout.Button(dayNight.IsNight ? "Switch: DAY" : "Switch: NIGHT", GUILayout.Height(26)))
                dayNight.ToggleDayNight();
            if (wetRoad != null && GUILayout.Button(wetRoad.IsWet ? "Switch: DRY" : "Switch: WET", GUILayout.Height(26)))
                wetRoad.ToggleDryWet();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (lights != null && GUILayout.Button(lights.HeadlightsOn ? "Lights OFF (L)" : "Lights ON (L)", GUILayout.Height(24)))
                lights.ToggleHeadlights();
            if (cameraRig != null && GUILayout.Button("Camera (C)", GUILayout.Height(24)))
                cameraRig.ToggleCameraMode();
            GUILayout.EndHorizontal();

            GUILayout.Label("<color=#99AABB>L: Headlights · F(hold): High beam\nC: Chase/Interior · M: Map · Esc: Pause</color>", _labelStyle);
            if (_toastTimer > 0f && !string.IsNullOrEmpty(_toastText))
                GUILayout.Label($"<color=#FFD84D><b>{_toastText}</b></color>", _labelStyle);

            GUILayout.EndArea();
        }
    }
}
