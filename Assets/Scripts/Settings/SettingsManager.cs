using System;
using UnityEngine;
using Overdrive.Lights;
using Overdrive.UI;

namespace Overdrive.Settings
{
    public enum GraphicsPreset
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>
    /// Stores and persists game settings (Graphics, Volume, Day/Night, Dry/Wet, Test Mode) via PlayerPrefs.
    /// Phase 5 connects volume channels to the audio mixer and full URP assets to graphics presets.
    /// </summary>
    public class SettingsManager : MonoBehaviour
    {
        private const string KeyGraphics = "od_graphics";
        private const string KeyMasterVol = "od_vol_master";
        private const string KeyEngineVol = "od_vol_engine";
        private const string KeyEffectsVol = "od_vol_effects";
        private const string KeyAmbientVol = "od_vol_ambient";
        private const string KeyNight = "od_night";
        private const string KeyWet = "od_wet";
        private const string KeyTestMode = "od_testmode";

        [SerializeField] private EnvironmentDayNight dayNight;
        [SerializeField] private WetRoadController wetRoad;
        [SerializeField] private TestModeHUD testModeHud;

        public GraphicsPreset Preset { get; private set; } = GraphicsPreset.Medium;
        public float MasterVolume { get; private set; } = 0.85f;
        public float EngineVolume { get; private set; } = 0.85f;
        public float EffectsVolume { get; private set; } = 0.80f;
        public float AmbientVolume { get; private set; } = 0.65f;
        public bool IsNight { get; private set; }
        public bool IsWet { get; private set; }
        public bool ShowTestMode { get; private set; } = true;

        public event Action OnSettingsChanged;

        private void Awake()
        {
            if (dayNight == null) dayNight = FindAnyObjectByType<EnvironmentDayNight>();
            if (wetRoad == null) wetRoad = FindAnyObjectByType<WetRoadController>();
            if (testModeHud == null) testModeHud = FindAnyObjectByType<TestModeHUD>();
            Load();
        }

        private void Start()
        {
            ApplyAll();
        }

        public void Load()
        {
            Preset = (GraphicsPreset)Mathf.Clamp(PlayerPrefs.GetInt(KeyGraphics, (int)GraphicsPreset.Medium), 0, 2);
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMasterVol, 0.85f));
            EngineVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyEngineVol, 0.85f));
            EffectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyEffectsVol, 0.80f));
            AmbientVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyAmbientVol, 0.65f));
            IsNight = PlayerPrefs.GetInt(KeyNight, 0) == 1;
            IsWet = PlayerPrefs.GetInt(KeyWet, 0) == 1;
            ShowTestMode = PlayerPrefs.GetInt(KeyTestMode, 1) == 1;
        }

        public void Save()
        {
            PlayerPrefs.SetInt(KeyGraphics, (int)Preset);
            PlayerPrefs.SetFloat(KeyMasterVol, MasterVolume);
            PlayerPrefs.SetFloat(KeyEngineVol, EngineVolume);
            PlayerPrefs.SetFloat(KeyEffectsVol, EffectsVolume);
            PlayerPrefs.SetFloat(KeyAmbientVol, AmbientVolume);
            PlayerPrefs.SetInt(KeyNight, IsNight ? 1 : 0);
            PlayerPrefs.SetInt(KeyWet, IsWet ? 1 : 0);
            PlayerPrefs.SetInt(KeyTestMode, ShowTestMode ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void SetGraphicsPreset(GraphicsPreset preset)
        {
            Preset = preset;
            ApplyGraphics();
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void SetVolumes(float master, float engine, float effects, float ambient)
        {
            MasterVolume = Mathf.Clamp01(master);
            EngineVolume = Mathf.Clamp01(engine);
            EffectsVolume = Mathf.Clamp01(effects);
            AmbientVolume = Mathf.Clamp01(ambient);
            AudioListener.volume = MasterVolume;
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void ToggleDayNight()
        {
            IsNight = !IsNight;
            if (dayNight != null) dayNight.SetNight(IsNight);
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void ToggleDryWet()
        {
            IsWet = !IsWet;
            if (wetRoad != null) wetRoad.SetWet(IsWet);
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void ToggleTestMode()
        {
            ShowTestMode = !ShowTestMode;
            if (testModeHud != null) testModeHud.SetVisible(ShowTestMode);
            Save();
            OnSettingsChanged?.Invoke();
        }

        public void ApplyAll()
        {
            ApplyGraphics();
            AudioListener.volume = MasterVolume;
            if (dayNight != null) dayNight.SetNight(IsNight);
            if (wetRoad != null) wetRoad.SetWet(IsWet);
            if (testModeHud != null) testModeHud.SetVisible(ShowTestMode);
            OnSettingsChanged?.Invoke();
        }

        private void ApplyGraphics()
        {
            // Uses available QualitySettings index safely (Phase 5 installs dedicated Low/Med/High URP assets).
            int maxIdx = Mathf.Max(0, QualitySettings.names.Length - 1);
            int targetIdx = Preset == GraphicsPreset.Low ? 0 : maxIdx;
            QualitySettings.SetQualityLevel(Mathf.Clamp(targetIdx, 0, maxIdx), true);
        }

        public void BindReferences(EnvironmentDayNight dn, WetRoadController wr, TestModeHUD tm)
        {
            dayNight = dn;
            wetRoad = wr;
            testModeHud = tm;
        }
    }
}
