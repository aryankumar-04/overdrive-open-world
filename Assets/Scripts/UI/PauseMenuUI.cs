using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Settings;

namespace Overdrive.UI
{
    /// <summary>
    /// Full Pause Menu (Esc): Resume, Restart, Graphics, Volume, Controls, Day/Night, Dry/Wet, Credits, Quit.
    /// </summary>
    public class PauseMenuUI : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private FullMapUI fullMap;

        [Header("Panels")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private GameObject graphicsPanel;
        [SerializeField] private GameObject volumePanel;
        [SerializeField] private GameObject controlsPanel;
        [SerializeField] private GameObject creditsPanel;

        [Header("Dynamic Button Labels")]
        [SerializeField] private Text dayNightLabel;
        [SerializeField] private Text dryWetLabel;
        [SerializeField] private Text graphicsStatusLabel;

        [Header("Volume Sliders")]
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider engineSlider;
        [SerializeField] private Slider effectsSlider;
        [SerializeField] private Slider ambientSlider;

        public bool IsPaused { get; private set; }

        private Vector3 _spawnPos;
        private Quaternion _spawnRot;

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (fullMap == null) fullMap = FindAnyObjectByType<FullMapUI>();

            if (car != null)
            {
                _spawnPos = car.transform.position;
                _spawnRot = car.transform.rotation;
            }

            if (rootPanel != null) rootPanel.SetActive(false);
            HideSubPanels();
        }

        private void OnEnable()
        {
            if (inputReader != null) inputReader.OnPauseToggle += HandleEscape;
            if (settings != null) settings.OnSettingsChanged += RefreshLabels;
        }

        private void OnDisable()
        {
            if (inputReader != null) inputReader.OnPauseToggle -= HandleEscape;
            if (settings != null) settings.OnSettingsChanged -= RefreshLabels;
        }

        private void Start()
        {
            SyncSlidersFromSettings();
            RefreshLabels();
        }

        private void HandleEscape()
        {
            // Close Full Map first if open
            if (fullMap != null && fullMap.IsOpen)
            {
                fullMap.SetOpen(false);
                return;
            }
            SetPaused(!IsPaused);
        }

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            if (rootPanel != null) rootPanel.SetActive(paused);
            if (!paused) HideSubPanels();
            else
            {
                SyncSlidersFromSettings();
                RefreshLabels();
            }

            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
        }

        public void OnResumeClicked() => SetPaused(false);

        public void OnRestartClicked()
        {
            SetPaused(false);
            if (car != null) car.ResetTo(_spawnPos, _spawnRot);
        }

        public void OnGraphicsClicked() => ToggleSubPanel(graphicsPanel);
        public void OnVolumeClicked() => ToggleSubPanel(volumePanel);
        public void OnControlsClicked() => ToggleSubPanel(controlsPanel);
        public void OnCreditsClicked() => ToggleSubPanel(creditsPanel);

        public void OnDayNightClicked()
        {
            if (settings != null) settings.CycleTimeOfDayMode();
            RefreshLabels();
        }

        public void OnDryWetClicked()
        {
            if (settings != null) settings.ToggleDryWet();
            RefreshLabels();
        }

        public void OnSetGraphicsLow() { settings?.SetGraphicsPreset(GraphicsPreset.Low); RefreshLabels(); }
        public void OnSetGraphicsMedium() { settings?.SetGraphicsPreset(GraphicsPreset.Medium); RefreshLabels(); }
        public void OnSetGraphicsHigh() { settings?.SetGraphicsPreset(GraphicsPreset.High); RefreshLabels(); }

        public void OnVolumeSliderChanged(float _unused) => OnVolumeSliderChanged();

        public void OnVolumeSliderChanged()
        {
            if (settings == null) return;
            settings.SetVolumes(
                masterSlider != null ? masterSlider.value : settings.MasterVolume,
                engineSlider != null ? engineSlider.value : settings.EngineVolume,
                effectsSlider != null ? effectsSlider.value : settings.EffectsVolume,
                ambientSlider != null ? ambientSlider.value : settings.AmbientVolume
            );
        }

        public void OnQuitClicked()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OnSwitchSceneClicked()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            string current = SceneManager.GetActiveScene().name;
            string target = current == "OpenWorld" ? "TestTrack" : "OpenWorld";
            if (Application.CanStreamedLevelBeLoaded(target))
            {
                SceneManager.LoadScene(target);
            }
            else
            {
                Debug.LogWarning($"[Overdrive] Scene '{target}' is not in Build Settings.");
            }
        }

        private void ToggleSubPanel(GameObject target)
        {
            bool show = target != null && !target.activeSelf;
            HideSubPanels();
            if (target != null && show) target.SetActive(true);
        }

        private void HideSubPanels()
        {
            if (graphicsPanel != null) graphicsPanel.SetActive(false);
            if (volumePanel != null) volumePanel.SetActive(false);
            if (controlsPanel != null) controlsPanel.SetActive(false);
            if (creditsPanel != null) creditsPanel.SetActive(false);
        }

        private void SyncSlidersFromSettings()
        {
            if (settings == null) return;
            if (masterSlider != null) masterSlider.SetValueWithoutNotify(settings.MasterVolume);
            if (engineSlider != null) engineSlider.SetValueWithoutNotify(settings.EngineVolume);
            if (effectsSlider != null) effectsSlider.SetValueWithoutNotify(settings.EffectsVolume);
            if (ambientSlider != null) ambientSlider.SetValueWithoutNotify(settings.AmbientVolume);
        }

        private void RefreshLabels()
        {
            if (settings == null) return;
            if (dayNightLabel != null)
            {
                dayNightLabel.text = settings.TimeMode switch
                {
                    Overdrive.Lights.TimeOfDayMode.AlwaysDay => "Time of Day: Always Day",
                    Overdrive.Lights.TimeOfDayMode.AlwaysNight => "Time of Day: Always Night",
                    _ => "Time of Day: Auto Cycle"
                };
            }
            if (dryWetLabel != null) dryWetLabel.text = settings.IsWet ? "Road: WET" : "Road: DRY";
            if (graphicsStatusLabel != null) graphicsStatusLabel.text = $"Current Preset: {settings.Preset}";
        }
    }
}
