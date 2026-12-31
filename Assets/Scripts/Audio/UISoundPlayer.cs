using UnityEngine;
using UnityEngine.UI;
using Overdrive.Settings;

namespace Overdrive.Audio
{
    /// <summary>
    /// Plays UI button click sounds (button_click.wav) even while the game is paused (ignoreListenerPause = true).
    /// Automatically attaches to all Buttons in the scene. Never triggers during normal driving.
    /// </summary>
    public class UISoundPlayer : MonoBehaviour
    {
        [SerializeField] private AudioConfigSO config;
        [SerializeField] private SettingsManager settings;

        private AudioSource _src;

        private void Awake()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();

            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = false;
            _src.spatialBlend = 0f;
            _src.ignoreListenerPause = true;

            foreach (var btn in FindObjectsByType<Button>(FindObjectsInactive.Include))
            {
                // OverdriveUIButton invokes PlayClick() itself; skip to prevent double clicks.
                if (btn.GetComponent<Overdrive.UI.OverdriveUIButton>() != null) continue;
                btn.onClick.AddListener(PlayClick);
            }
        }

        public void PlayClick()
        {
            if (config == null || config.buttonClickClip == null || _src == null) return;
            float vol = (settings != null ? settings.EffectsVolume : 0.80f) * config.buttonClickVolume;
            _src.PlayOneShot(config.buttonClickClip, vol);
        }
    }
}
