using UnityEngine;
using Overdrive.Settings;

namespace Overdrive.Audio
{
    /// <summary>
    /// Singleton looping 2D music player for Main Menu, Settings, Pause Menu, Controls, and Map.
    /// Never plays while driving. Keeps playing while AudioListener.pause == true.
    /// Smoothly fades in/out over ~0.5s using unscaled time. Volume = Master * Music.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public class MenuMusicPlayer : MonoBehaviour
    {
        public static MenuMusicPlayer Instance { get; private set; }

        [SerializeField] private AudioClip musicClip;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private float fadeDurationSeconds = 0.5f;

        private AudioSource _source;
        private float _fade01;
        private float _targetFade01;
        private bool _wantsPlaying;

        public bool IsPlayingMusic => _wantsPlaying || (_source != null && _source.isPlaying && _fade01 > 0.001f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();

            _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();
            _source.clip = musicClip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;
            _source.priority = 0;
            _source.volume = 0f;
        }

        private void OnEnable()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (settings != null)
            {
                settings.OnSettingsChanged -= HandleSettingsChanged;
                settings.OnSettingsChanged += HandleSettingsChanged;
            }
        }

        private void OnDisable()
        {
            if (settings != null) settings.OnSettingsChanged -= HandleSettingsChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetSettingsReference(SettingsManager sm)
        {
            if (settings != null) settings.OnSettingsChanged -= HandleSettingsChanged;
            settings = sm;
            if (settings != null) settings.OnSettingsChanged += HandleSettingsChanged;
            ApplyVolume();
        }

        public void SetMusicClip(AudioClip clip)
        {
            musicClip = clip;
            if (_source != null) _source.clip = clip;
        }

        public void FadeIn()
        {
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            _wantsPlaying = true;
            _targetFade01 = 1f;

            if (_source != null && _source.clip != null && !_source.isPlaying)
            {
                ApplyVolume();
                _source.Play();
            }
        }

        public void FadeOut()
        {
            _wantsPlaying = false;
            _targetFade01 = 0f;
        }

        public void StopImmediate()
        {
            _wantsPlaying = false;
            _targetFade01 = 0f;
            _fade01 = 0f;
            if (_source != null)
            {
                _source.volume = 0f;
                _source.Stop();
            }
        }

        private void Update()
        {
            if (_source == null) return;

            float duration = Mathf.Max(0.05f, fadeDurationSeconds);
            float step = Time.unscaledDeltaTime / duration;
            _fade01 = Mathf.MoveTowards(_fade01, _targetFade01, step);

            ApplyVolume();

            if (!_wantsPlaying && _fade01 <= 0.0005f && _source.isPlaying)
            {
                _source.Stop();
            }
        }

        private void HandleSettingsChanged()
        {
            ApplyVolume();
        }

        private void ApplyVolume()
        {
            if (_source == null) return;
            float master = settings != null ? settings.MasterVolume : 0.85f;
            float music = settings != null ? settings.MusicVolume : 0.70f;
            // AudioListener.volume is set to MasterVolume by SettingsManager, so AudioSource
            // receives only MusicVolume here => effective output = Master * Music (no double-scaling).
            // Guard against listener volume mismatch by keeping AudioSource = Music * fade.
            _source.volume = Mathf.Clamp01(music) * Mathf.Clamp01(_fade01);
            if (!Mathf.Approximately(AudioListener.volume, master))
                AudioListener.volume = master;
        }
    }
}
