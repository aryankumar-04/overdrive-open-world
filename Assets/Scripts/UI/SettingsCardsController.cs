using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Lights;
using Overdrive.Settings;

namespace Overdrive.UI
{
    /// <summary>
    /// Shared controller for the 3 Settings cards (Graphics, Audio, Gameplay).
    /// Used inside both Main Menu Settings and Pause Menu Settings so they always read/write
    /// the exact same SettingsManager values and save immediately on every change.
    /// Road Wet/Dry is intentionally excluded.
    /// </summary>
    public class SettingsCardsController : MonoBehaviour
    {
        [SerializeField] private SettingsManager settings;

        [Header("Graphics Card (Stepped Slider: 0=Low, 1=Medium, 2=High)")]
        [SerializeField] private Slider graphicsSlider;
        [SerializeField] private TMP_Text[] graphicsStepLabels = new TMP_Text[3];

        [Header("Audio Card (0=Master, 1=Music, 2=Engine, 3=Effects, 4=Ambient)")]
        [SerializeField] private Slider[] audioSliders = new Slider[5];
        [SerializeField] private TMP_Text[] audioPercentTexts = new TMP_Text[5];

        [Header("Gameplay Card (Time of Day Selector)")]
        [SerializeField] private Button timePrevButton;
        [SerializeField] private Button timeNextButton;
        [SerializeField] private TMP_Text timeOfDayValueText;

        private bool _suppressCallbacks;

        private static readonly Color ActiveLabelColor = Color.white;
        private static readonly Color InactiveLabelColor = new Color(0.70f, 0.78f, 0.90f, 1f);

        private void Awake()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();

            if (graphicsSlider != null)
            {
                graphicsSlider.wholeNumbers = true;
                graphicsSlider.minValue = 0;
                graphicsSlider.maxValue = 2;
                graphicsSlider.onValueChanged.AddListener(HandleGraphicsChanged);
            }

            for (int i = 0; i < audioSliders.Length; i++)
            {
                if (audioSliders[i] == null) continue;
                audioSliders[i].minValue = 0f;
                audioSliders[i].maxValue = 1f;
                audioSliders[i].onValueChanged.AddListener(HandleAudioSliderChanged);
            }

            if (timePrevButton != null)
                timePrevButton.onClick.AddListener(() => StepTimeOfDay(-1));
            if (timeNextButton != null)
                timeNextButton.onClick.AddListener(() => StepTimeOfDay(+1));
        }

        private void OnEnable()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (settings != null)
            {
                settings.OnSettingsChanged -= SyncFromSettings;
                settings.OnSettingsChanged += SyncFromSettings;
            }
            SyncFromSettings();
        }

        private void OnDisable()
        {
            if (settings != null) settings.OnSettingsChanged -= SyncFromSettings;
        }

        public void SyncFromSettings()
        {
            if (settings == null) return;

            _suppressCallbacks = true;
            if (graphicsSlider != null)
                graphicsSlider.SetValueWithoutNotify((int)settings.Preset);

            for (int i = 0; i < graphicsStepLabels.Length; i++)
            {
                if (graphicsStepLabels[i] != null)
                    graphicsStepLabels[i].color = (i == (int)settings.Preset) ? ActiveLabelColor : InactiveLabelColor;
            }

            float[] vols =
            {
                settings.MasterVolume,
                settings.MusicVolume,
                settings.EngineVolume,
                settings.EffectsVolume,
                settings.AmbientVolume
            };

            for (int i = 0; i < audioSliders.Length && i < vols.Length; i++)
            {
                if (audioSliders[i] != null) audioSliders[i].SetValueWithoutNotify(vols[i]);
                if (i < audioPercentTexts.Length && audioPercentTexts[i] != null)
                    audioPercentTexts[i].text = $"{Mathf.RoundToInt(vols[i] * 100f)}%";
            }

            if (timeOfDayValueText != null)
            {
                timeOfDayValueText.text = settings.TimeMode switch
                {
                    TimeOfDayMode.AlwaysDay => "ALWAYS DAY",
                    TimeOfDayMode.AlwaysNight => "ALWAYS NIGHT",
                    _ => "AUTO CYCLE"
                };
            }
            _suppressCallbacks = false;
        }

        private void HandleGraphicsChanged(float value)
        {
            if (_suppressCallbacks || settings == null) return;
            int idx = Mathf.Clamp(Mathf.RoundToInt(value), 0, 2);
            settings.SetGraphicsPreset((GraphicsPreset)idx);
            SyncFromSettings();
        }

        private void HandleAudioSliderChanged(float _)
        {
            if (_suppressCallbacks || settings == null) return;
            float m = audioSliders.Length > 0 && audioSliders[0] != null ? audioSliders[0].value : settings.MasterVolume;
            float mu = audioSliders.Length > 1 && audioSliders[1] != null ? audioSliders[1].value : settings.MusicVolume;
            float e = audioSliders.Length > 2 && audioSliders[2] != null ? audioSliders[2].value : settings.EngineVolume;
            float fx = audioSliders.Length > 3 && audioSliders[3] != null ? audioSliders[3].value : settings.EffectsVolume;
            float amb = audioSliders.Length > 4 && audioSliders[4] != null ? audioSliders[4].value : settings.AmbientVolume;

            settings.SetVolumes(m, mu, e, fx, amb);
            UpdatePercentLabels(m, mu, e, fx, amb);
        }

        private void UpdatePercentLabels(float m, float mu, float e, float fx, float amb)
        {
            float[] vals = { m, mu, e, fx, amb };
            for (int i = 0; i < vals.Length && i < audioPercentTexts.Length; i++)
            {
                if (audioPercentTexts[i] != null)
                    audioPercentTexts[i].text = $"{Mathf.RoundToInt(vals[i] * 100f)}%";
            }
        }

        private void StepTimeOfDay(int delta)
        {
            if (settings == null) return;
            int next = ((int)settings.TimeMode + delta + 3) % 3;
            settings.SetTimeOfDayMode((TimeOfDayMode)next);
            SyncFromSettings();
        }

        public void Bind(
            SettingsManager sm,
            Slider gfx, TMP_Text[] gfxLabels,
            Slider[] audSliders, TMP_Text[] audPercents,
            Button tPrev, Button tNext, TMP_Text tVal)
        {
            settings = sm;
            graphicsSlider = gfx;
            graphicsStepLabels = gfxLabels;
            audioSliders = audSliders;
            audioPercentTexts = audPercents;
            timePrevButton = tPrev;
            timeNextButton = tNext;
            timeOfDayValueText = tVal;
        }
    }
}
