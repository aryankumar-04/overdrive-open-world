using System;
using UnityEngine;
using Overdrive.Lights;

namespace Overdrive.Settings
{
    public enum GraphicsPreset
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>
    /// Stores and persists game settings (Graphics, 5 Volume sliders, Time of Day mode) via PlayerPrefs.
    /// Loads immediately in Awake before any sound plays. Road surface is always forced Dry.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class SettingsManager : MonoBehaviour
    {
        private const string KeyGraphics = "od_graphics";
        private const string KeyMasterVol = "od_vol_master";
        private const string KeyMusicVol = "od_vol_music";
        private const string KeyEngineVol = "od_vol_engine";
        private const string KeyEffectsVol = "od_vol_effects";
        private const string KeyAmbientVol = "od_vol_ambient";
        private const string KeyTimeMode = "od_time_mode";
        private const string KeyWet = "od_wet";

        public const GraphicsPreset DefaultGraphics = GraphicsPreset.High;
        public const float DefaultMasterVol = 0.85f;
        public const float DefaultMusicVol = 0.70f;
        public const float DefaultEngineVol = 0.85f;
        public const float DefaultEffectsVol = 0.80f;
        public const float DefaultAmbientVol = 0.65f;
        public const TimeOfDayMode DefaultTimeMode = TimeOfDayMode.AutoCycle;

        [SerializeField] private EnvironmentDayNight dayNight;
        [SerializeField] private WetRoadController wetRoad;

        public GraphicsPreset Preset { get; private set; } = DefaultGraphics;
        public float MasterVolume { get; private set; } = DefaultMasterVol;
        public float MusicVolume { get; private set; } = DefaultMusicVol;
        public float EngineVolume { get; private set; } = DefaultEngineVol;
        public float EffectsVolume { get; private set; } = DefaultEffectsVol;
        public float AmbientVolume { get; private set; } = DefaultAmbientVol;
        public TimeOfDayMode TimeMode { get; private set; } = DefaultTimeMode;
        public bool IsNight => dayNight != null ? dayNight.IsNight : (TimeMode == TimeOfDayMode.AlwaysNight);
        public bool IsWet => false;

        public event Action OnSettingsChanged;

        private void Awake()
        {
            if (dayNight == null) dayNight = FindAnyObjectByType<EnvironmentDayNight>();
            if (wetRoad == null) wetRoad = FindAnyObjectByType<WetRoadController>();
            Load();
            AudioListener.volume = MasterVolume;
            if (wetRoad != null) wetRoad.SetWet(false);
        }

        private void Start()
        {
            ApplyAll(immediateTime: true);
        }

        public void Load()
        {
            Preset = (GraphicsPreset)Mathf.Clamp(PlayerPrefs.GetInt(KeyGraphics, (int)DefaultGraphics), 0, 2);
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMasterVol, DefaultMasterVol));
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMusicVol, DefaultMusicVol));
            EngineVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyEngineVol, DefaultEngineVol));
            EffectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyEffectsVol, DefaultEffectsVol));
            AmbientVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyAmbientVol, DefaultAmbientVol));
            TimeMode = (TimeOfDayMode)Mathf.Clamp(PlayerPrefs.GetInt(KeyTimeMode, (int)DefaultTimeMode), 0, 2);

            // Road Wet/Dry removed from UI: always force dry even if an old save said wet.
            if (PlayerPrefs.GetInt(KeyWet, 0) != 0)
            {
                PlayerPrefs.SetInt(KeyWet, 0);
                PlayerPrefs.Save();
            }
        }

        public void Save()
        {
            PlayerPrefs.SetInt(KeyGraphics, (int)Preset);
            PlayerPrefs.SetFloat(KeyMasterVol, MasterVolume);
            PlayerPrefs.SetFloat(KeyMusicVol, MusicVolume);
            PlayerPrefs.SetFloat(KeyEngineVol, EngineVolume);
            PlayerPrefs.SetFloat(KeyEffectsVol, EffectsVolume);
            PlayerPrefs.SetFloat(KeyAmbientVol, AmbientVolume);
            PlayerPrefs.SetInt(KeyTimeMode, (int)TimeMode);
            PlayerPrefs.SetInt(KeyWet, 0);
            PlayerPrefs.Save();
        }

        public void ResetSettingsToDefault()
        {
            Preset = DefaultGraphics;
            MasterVolume = DefaultMasterVol;
            MusicVolume = DefaultMusicVol;
            EngineVolume = DefaultEngineVol;
            EffectsVolume = DefaultEffectsVol;
            AmbientVolume = DefaultAmbientVol;
            TimeMode = DefaultTimeMode;
            Save();
            ApplyAll(immediateTime: false);
        }

        public void SetGraphicsPreset(GraphicsPreset preset)
        {
            Preset = preset;
            ApplyGraphics();
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void SetVolumes(float master, float music, float engine, float effects, float ambient)
        {
            MasterVolume = Mathf.Clamp01(master);
            MusicVolume = Mathf.Clamp01(music);
            EngineVolume = Mathf.Clamp01(engine);
            EffectsVolume = Mathf.Clamp01(effects);
            AmbientVolume = Mathf.Clamp01(ambient);
            AudioListener.volume = MasterVolume;
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void SetVolumes(float master, float engine, float effects, float ambient)
        {
            SetVolumes(master, MusicVolume, engine, effects, ambient);
        }

        public void CycleTimeOfDayMode()
        {
            TimeOfDayMode next = TimeMode switch
            {
                TimeOfDayMode.AutoCycle => TimeOfDayMode.AlwaysDay,
                TimeOfDayMode.AlwaysDay => TimeOfDayMode.AlwaysNight,
                _ => TimeOfDayMode.AutoCycle
            };
            SetTimeOfDayMode(next);
        }

        public void SetTimeOfDayMode(TimeOfDayMode mode)
        {
            TimeMode = mode;
            if (dayNight != null) dayNight.SetTimeOfDayMode(mode, immediate: false);
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void ToggleDayNight() => CycleTimeOfDayMode();

        public void ToggleDryWet()
        {
            // Road Wet/Dry removed from UI; keep method as a no-op dry enforcer so legacy references compile safely.
            if (wetRoad != null) wetRoad.SetWet(false);
            PlayerPrefs.SetInt(KeyWet, 0);
            PlayerPrefs.Save();
            OnSettingsChanged?.Invoke();
        }

        public void ApplyAll(bool immediateTime = false)
        {
            ApplyGraphics();
            AudioListener.volume = MasterVolume;
            if (dayNight != null) dayNight.SetTimeOfDayMode(TimeMode, immediate: immediateTime);
            if (wetRoad != null) wetRoad.SetWet(false);
            OnSettingsChanged?.Invoke();
        }

        private void ApplyGraphics()
        {
            // Dedicated Low/Medium/High URP pipeline assets are applied exclusively by
            // GraphicsPresetController (listening to OnSettingsChanged).
        }

        public void BindReferences(EnvironmentDayNight dn, WetRoadController wr)
        {
            dayNight = dn;
            wetRoad = wr;
        }
    }
}
