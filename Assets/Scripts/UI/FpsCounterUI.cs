using UnityEngine;
using UnityEngine.InputSystem;
using Overdrive.Settings;

namespace Overdrive.UI
{
    /// <summary>
    /// Lightweight on-screen FPS and frame-time counter for benchmarking.
    /// Press F3 to toggle on/off (persisted via PlayerPrefs).
    /// Automatically hidden while any menu (Main Menu, Pause Menu, Map) or Loading Screen is open.
    /// </summary>
    public class FpsCounterUI : MonoBehaviour
    {
        private const string KeyShowFps = "od_show_fps";

        [SerializeField] private bool showCounter = true;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private GtaPauseMenuUI pauseMenu;
        [SerializeField] private GameFlowManager gameFlow;

        private float _accumTime;
        private int _frames;
        private float _fps;
        private float _ms;
        private GUIStyle _bgStyle;
        private GUIStyle _textStyle;

        public bool IsVisible => showCounter;

        private void Awake()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlowManager>();
            showCounter = PlayerPrefs.GetInt(KeyShowFps, 1) == 1;
        }

        public void SetVisible(bool visible)
        {
            showCounter = visible;
            PlayerPrefs.SetInt(KeyShowFps, visible ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Toggle() => SetVisible(!showCounter);

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
                Toggle();

            float dt = Time.unscaledDeltaTime;
            _accumTime += dt;
            _frames++;
            if (_accumTime >= 0.4f)
            {
                _fps = _frames / Mathf.Max(0.0001f, _accumTime);
                _ms = (_accumTime / Mathf.Max(1, _frames)) * 1000f;
                _accumTime = 0f;
                _frames = 0;
            }
        }

        private void OnGUI()
        {
            if (!showCounter) return;
            // Hide cleanly whenever Pause Menu, Map, Main Menu, or Loading Screen is open!
            if (pauseMenu != null && pauseMenu.IsOpen) return;
            if (gameFlow != null && gameFlow.IsMenuOrLoadingOpen) return;

            if (_bgStyle == null)
            {
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, new Color(0.04f, 0.05f, 0.07f, 0.78f));
                tex.Apply();
                _bgStyle = new GUIStyle(GUI.skin.box) { normal = { background = tex } };
                _textStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                    normal = { textColor = new Color(0.92f, 0.96f, 0.98f, 1f) }
                };
            }

            string preset = settings != null ? settings.Preset.ToString() : "Med";
            string label = $"{_fps:0} FPS  ({_ms:0.0} ms) | {Screen.width}x{Screen.height} | {preset}";
            Color tint = _fps >= 55f
                ? new Color(0.45f, 0.95f, 0.55f)
                : (_fps >= 28f ? new Color(0.98f, 0.84f, 0.35f) : new Color(1f, 0.42f, 0.42f));
            _textStyle.normal.textColor = tint;

            Rect rect = new Rect(Screen.width - 308f, 12f, 296f, 28f);
            GUI.Box(rect, GUIContent.none, _bgStyle);
            GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 16f, rect.height), label, _textStyle);
        }

        public void BindFlow(GtaPauseMenuUI pm, GameFlowManager flow)
        {
            pauseMenu = pm;
            gameFlow = flow;
        }
    }
}
