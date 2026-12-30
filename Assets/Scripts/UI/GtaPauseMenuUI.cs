using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Overdrive.Audio;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.Settings;

namespace Overdrive.UI
{
    public enum PauseTab
    {
        Map = 0,
        Settings = 1,
        Controls = 2,
        Game = 3
    }

    public enum MenuFocusLevel
    {
        Tabs = 0,
        LeftList = 1,
        RightPanel = 2
    }

    /// <summary>
    /// Full-screen, opaque dark-grey GTA V-inspired pause menu (original Overdrive styling).
    /// Tabs: MAP | SETTINGS | CONTROLS | GAME.
    /// - Esc opens menu on GAME (or closes from anywhere).
    /// - M opens menu directly on MAP (or closes from MAP / switches to MAP from other tabs).
    /// - Q/E or Left/Right switch tabs (except inside MAP, where arrows pan the map).
    /// - Up/Down navigate rows, Enter enters/selects, Left/Right adjust settings, Backspace steps back.
    /// - Solid opaque background completely hides gameplay; all transitions use Time.unscaledDeltaTime.
    /// - Keeps UISoundPlayer click sounds and SettingsManager PlayerPrefs persistence.
    /// </summary>
    public class GtaPauseMenuUI : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private FullMapUI fullMap;
        [SerializeField] private UISoundPlayer uiSound;

        [Header("Root & Transitions")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private CanvasGroup rootCanvasGroup;
        [SerializeField] private CanvasGroup tabContentCanvasGroup;
        [SerializeField] private float openFadeSpeed = 12f;
        [SerializeField] private float tabFadeSpeed = 16f;

        [Header("Top Tab Bar")]
        [SerializeField] private Button[] tabButtons = new Button[4];
        [SerializeField] private Image[] tabBackgrounds = new Image[4];
        [SerializeField] private Image[] tabUnderlines = new Image[4];
        [SerializeField] private Text[] tabLabels = new Text[4];

        [Header("Tab Content Roots")]
        [SerializeField] private GameObject mapTabContent;
        [SerializeField] private GameObject splitTabContent;

        [Header("Left List Column (Max 4 items per tab)")]
        [SerializeField] private Button[] leftItemButtons = new Button[4];
        [SerializeField] private Image[] leftItemBgs = new Image[4];
        [SerializeField] private Image[] leftItemAccents = new Image[4];
        [SerializeField] private Text[] leftItemLabels = new Text[4];

        [Header("Right Panel Views")]
        [SerializeField] private Text rightTitleText;
        [SerializeField] private Text rightSubtitleText;

        [SerializeField] private GameObject settingsGraphicsPanel;
        [SerializeField] private Text graphicsPresetValueText;
        [SerializeField] private Text graphicsDescText;
        [SerializeField] private Image[] graphicsRowBgs = new Image[1];
        [SerializeField] private Image[] graphicsRowAccents = new Image[1];
        [SerializeField] private Button[] graphicsPresetButtons = new Button[3];
        [SerializeField] private Image[] graphicsPresetButtonBgs = new Image[3];

        [SerializeField] private GameObject settingsAudioPanel;
        [SerializeField] private Slider[] audioSliders = new Slider[4];
        [SerializeField] private Text[] audioValueTexts = new Text[4];
        [SerializeField] private Image[] audioRowBgs = new Image[4];
        [SerializeField] private Image[] audioRowAccents = new Image[4];

        [SerializeField] private GameObject settingsGameplayPanel;
        [SerializeField] private Text timeOfDayValueText;
        [SerializeField] private Text roadSurfaceValueText;
        [SerializeField] private Image[] gameplayRowBgs = new Image[2];
        [SerializeField] private Image[] gameplayRowAccents = new Image[2];

        [SerializeField] private GameObject controlsReadOnlyPanel;
        [SerializeField] private Transform controlsRowsContainer;
        [SerializeField] private GameObject[] controlRowObjects = Array.Empty<GameObject>();
        [SerializeField] private Text[] controlKeyTexts = Array.Empty<Text>();
        [SerializeField] private Text[] controlActionTexts = Array.Empty<Text>();

        [SerializeField] private GameObject gameActionInfoPanel;
        [SerializeField] private Text gameInfoBodyText;

        [SerializeField] private GameObject confirmPanel;
        [SerializeField] private Text confirmPromptText;
        [SerializeField] private Button confirmYesButton;
        [SerializeField] private Button confirmCancelButton;
        [SerializeField] private Image confirmYesBg;
        [SerializeField] private Image confirmCancelBg;

        [Header("Bottom Key Hints Bar")]
        [SerializeField] private Text keyHintsText;

        [Header("Color Palette (Flat Modern Dark)")]
        [SerializeField] private Color tabActiveBg = new Color(0.18f, 0.20f, 0.24f, 1f);
        [SerializeField] private Color tabIdleBg = new Color(0.10f, 0.11f, 0.13f, 1f);
        [SerializeField] private Color tabFocusedBg = new Color(0.24f, 0.26f, 0.31f, 1f);
        [SerializeField] private Color accentColor = new Color(0.90f, 0.23f, 0.21f, 1f);
        [SerializeField] private Color rowSelectedBg = new Color(0.20f, 0.22f, 0.27f, 1f);
        [SerializeField] private Color rowFocusedBg = new Color(0.25f, 0.28f, 0.34f, 1f);
        [SerializeField] private Color rowIdleBg = new Color(0.12f, 0.13f, 0.16f, 1f);
        [SerializeField] private Color textBright = new Color(0.96f, 0.97f, 0.99f, 1f);
        [SerializeField] private Color textMuted = new Color(0.64f, 0.68f, 0.75f, 1f);

        public bool IsOpen { get; private set; }
        public bool IsPaused => IsOpen; // Compatibility alias
        public PauseTab ActiveTab { get; private set; } = PauseTab.Game;
        public MenuFocusLevel FocusLevel { get; private set; } = MenuFocusLevel.LeftList;

        private int _leftIndex;
        private int _rightIndex;
        private int _confirmChoice; // 0 = Confirm, 1 = Cancel
        private PendingGameAction _pendingAction;
        private float _tabFadeAlpha = 1f;
        private bool _suppressSliderCallback;

        private Vector3 _spawnPos;
        private Quaternion _spawnRot;

        private enum PendingGameAction
        {
            None = 0,
            Restart = 1,
            Quit = 2
        }

        private readonly string[] _settingsLeftItems = { "Graphics", "Audio", "Gameplay" };
        private readonly string[] _controlsLeftItems = { "Driving", "Camera", "Car", "Menu" };
        private readonly string[] _gameLeftItems = { "Resume", "Restart", "Quit" };

        private struct ControlHint
        {
            public string Key;
            public string Action;
            public ControlHint(string k, string a) { Key = k; Action = a; }
        }

        private static readonly ControlHint[][] ControlsGroups =
        {
            // Driving
            new[]
            {
                new ControlHint("W  /  Up Arrow", "Accelerate"),
                new ControlHint("S  /  Down Arrow", "Brake (hold when stopped: Reverse)"),
                new ControlHint("A / D  or  Left / Right", "Steer Left / Right"),
                new ControlHint("Space", "Handbrake"),
                new ControlHint("R", "Reset Car to Road"),
            },
            // Camera
            new[]
            {
                new ControlHint("C", "Cycle Camera (Chase / Free / Interior)"),
                new ControlHint("Mouse  /  Right Stick", "Orbit Camera (Free View)"),
            },
            // Car
            new[]
            {
                new ControlHint("I", "Engine Start / Stop"),
                new ControlHint("L", "Headlights On / Off"),
                new ControlHint("F  (hold)", "High Beam Flash"),
                new ControlHint("H  (hold)", "Horn"),
            },
            // Menu
            new[]
            {
                new ControlHint("Esc", "Open / Close Pause Menu"),
                new ControlHint("M", "Open / Close Map Tab"),
                new ControlHint("Q / E  or  Left / Right", "Switch Tabs (arrows pan inside Map)"),
                new ControlHint("Up / Down", "Navigate List & Options"),
                new ControlHint("Enter", "Open Tab / Select / Confirm"),
                new ControlHint("Backspace", "Go Back One Level"),
                new ControlHint("F3", "Toggle FPS Counter"),
            },
        };

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (fullMap == null) fullMap = FindAnyObjectByType<FullMapUI>();
            if (uiSound == null) uiSound = FindAnyObjectByType<UISoundPlayer>();

            if (car != null)
            {
                _spawnPos = car.transform.position;
                _spawnRot = car.transform.rotation;
            }

            if (rootPanel != null) rootPanel.SetActive(false);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (fullMap != null) fullMap.SetEmbeddedActive(false);

            WireUiListeners();
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnPauseToggle += HandleEscapeKey;
                inputReader.OnMapToggle += HandleMapKey;
            }
            if (settings != null)
                settings.OnSettingsChanged += SyncSettingsDisplay;
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnPauseToggle -= HandleEscapeKey;
                inputReader.OnMapToggle -= HandleMapKey;
            }
            if (settings != null)
                settings.OnSettingsChanged -= SyncSettingsDisplay;

            if (inputReader != null && IsOpen)
                inputReader.SetGameplayBlocked(false);
        }

        private void WireUiListeners()
        {
            for (int i = 0; i < tabButtons.Length; i++)
            {
                if (tabButtons[i] == null) continue;
                int tabIdx = i;
                tabButtons[i].onClick.AddListener(() => SelectTab((PauseTab)tabIdx, playClick: false, focusIntoTab: false));
            }

            for (int i = 0; i < leftItemButtons.Length; i++)
            {
                if (leftItemButtons[i] == null) continue;
                int idx = i;
                leftItemButtons[i].onClick.AddListener(() => OnLeftItemClicked(idx));
            }

            for (int i = 0; i < graphicsPresetButtons.Length; i++)
            {
                if (graphicsPresetButtons[i] == null) continue;
                int presetIdx = i;
                graphicsPresetButtons[i].onClick.AddListener(() =>
                {
                    FocusLevel = MenuFocusLevel.RightPanel;
                    _rightIndex = 0;
                    settings?.SetGraphicsPreset((GraphicsPreset)presetIdx);
                    SyncSettingsDisplay();
                    RefreshVisuals();
                });
            }

            for (int i = 0; i < audioSliders.Length; i++)
            {
                if (audioSliders[i] == null) continue;
                int sIdx = i;
                audioSliders[i].onValueChanged.AddListener(_ =>
                {
                    if (_suppressSliderCallback) return;
                    FocusLevel = MenuFocusLevel.RightPanel;
                    _rightIndex = sIdx;
                    ApplyAudioSlidersToSettings();
                    RefreshVisuals();
                });
            }

            if (confirmYesButton != null)
                confirmYesButton.onClick.AddListener(ExecutePendingAction);
            if (confirmCancelButton != null)
                confirmCancelButton.onClick.AddListener(CancelConfirmation);
        }

        // ======================== OPEN / CLOSE ========================

        private void HandleEscapeKey()
        {
            if (IsOpen)
            {
                CloseMenu();
            }
            else
            {
                OpenMenu(PauseTab.Game);
            }
        }

        private void HandleMapKey()
        {
            if (!IsOpen)
            {
                OpenMenu(PauseTab.Map);
            }
            else if (ActiveTab == PauseTab.Map)
            {
                CloseMenu();
            }
            else
            {
                SelectTab(PauseTab.Map, playClick: true, focusIntoTab: true);
            }
        }

        public void OpenMenu(PauseTab startTab)
        {
            IsOpen = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (inputReader != null) inputReader.SetGameplayBlocked(true);

            if (rootPanel != null) rootPanel.SetActive(true);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;

            _pendingAction = PendingGameAction.None;
            _leftIndex = 0;
            _rightIndex = 0;

            SelectTab(startTab, playClick: false, focusIntoTab: true);
            SyncSettingsDisplay();
            RefreshVisuals();
        }

        public void CloseMenu()
        {
            IsOpen = false;
            _pendingAction = PendingGameAction.None;

            if (fullMap != null) fullMap.SetEmbeddedActive(false);
            if (rootPanel != null) rootPanel.SetActive(false);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;

            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (inputReader != null) inputReader.SetGameplayBlocked(false);
        }

        public void SelectTab(PauseTab tab, bool playClick, bool focusIntoTab)
        {
            bool changed = ActiveTab != tab;
            ActiveTab = tab;
            _pendingAction = PendingGameAction.None;
            _leftIndex = 0;
            _rightIndex = 0;
            FocusLevel = (tab == PauseTab.Map || focusIntoTab) ? MenuFocusLevel.LeftList : MenuFocusLevel.Tabs;

            if (changed) _tabFadeAlpha = 0f;

            bool isMap = tab == PauseTab.Map;
            if (mapTabContent != null) mapTabContent.SetActive(isMap);
            if (splitTabContent != null) splitTabContent.SetActive(!isMap);
            if (fullMap != null) fullMap.SetEmbeddedActive(isMap && IsOpen);

            if (playClick) PlayClick();
            RefreshVisuals();
        }

        // ======================== UPDATE & KEYBOARD NAVIGATION ========================

        private void Update()
        {
            if (!IsOpen) return;

            float dt = Time.unscaledDeltaTime;

            // Smooth fade-in while paused (unscaled time!)
            if (rootCanvasGroup != null && rootCanvasGroup.alpha < 1f)
                rootCanvasGroup.alpha = Mathf.MoveTowards(rootCanvasGroup.alpha, 1f, openFadeSpeed * dt);

            if (tabContentCanvasGroup != null && _tabFadeAlpha < 1f)
            {
                _tabFadeAlpha = Mathf.MoveTowards(_tabFadeAlpha, 1f, tabFadeSpeed * dt);
                tabContentCanvasGroup.alpha = _tabFadeAlpha;
            }

            HandleKeyboardNavigation();
        }

        private void HandleKeyboardNavigation()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            // Q / E always switch tabs cleanly across ALL tabs (including MAP)
            if (kb.qKey.wasPressedThisFrame)
            {
                StepTab(-1);
                return;
            }
            if (kb.eKey.wasPressedThisFrame)
            {
                StepTab(+1);
                return;
            }

            // Inside MAP tab: arrows & WASD MUST pan the map, NOT switch tabs or lists!
            // FullMapUI handles pan, C recenter, and Enter waypoint placement.
            if (ActiveTab == PauseTab.Map)
            {
                if (kb.backspaceKey.wasPressedThisFrame)
                {
                    FocusLevel = MenuFocusLevel.Tabs;
                    PlayClick();
                    RefreshVisuals();
                }
                return;
            }

            bool left = kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame;
            bool right = kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame;
            bool up = kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame;
            bool down = kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame;
            bool enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            bool back = kb.backspaceKey.wasPressedThisFrame;

            if (FocusLevel == MenuFocusLevel.Tabs)
            {
                if (left) StepTab(-1);
                else if (right) StepTab(+1);
                else if (enter || down)
                {
                    FocusLevel = MenuFocusLevel.LeftList;
                    PlayClick();
                    RefreshVisuals();
                }
                return;
            }

            if (FocusLevel == MenuFocusLevel.LeftList)
            {
                int count = GetLeftItemCount();
                if (up && count > 0)
                {
                    _leftIndex = (_leftIndex - 1 + count) % count;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (down && count > 0)
                {
                    _leftIndex = (_leftIndex + 1) % count;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (left) StepTab(-1);
                else if (right) StepTab(+1);
                else if (back)
                {
                    FocusLevel = MenuFocusLevel.Tabs;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (enter)
                {
                    ActivateLeftItem(_leftIndex);
                }
                return;
            }

            // FocusLevel == RightPanel
            if (back)
            {
                if (_pendingAction != PendingGameAction.None)
                {
                    CancelConfirmation();
                }
                else
                {
                    FocusLevel = MenuFocusLevel.LeftList;
                    PlayClick();
                    RefreshVisuals();
                }
                return;
            }

            if (ActiveTab == PauseTab.Game && _pendingAction != PendingGameAction.None)
            {
                if (left || right || up || down)
                {
                    _confirmChoice = 1 - _confirmChoice;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (enter)
                {
                    if (_confirmChoice == 0) ExecutePendingAction();
                    else CancelConfirmation();
                }
                return;
            }

            if (ActiveTab == PauseTab.Settings)
            {
                HandleSettingsRightInput(up, down, left, right, enter);
            }
        }

        private void HandleSettingsRightInput(bool up, bool down, bool left, bool right, bool enter)
        {
            if (_leftIndex == 0) // Graphics (1 row: Preset Low / Med / High)
            {
                if (left || right || enter)
                {
                    int delta = left ? -1 : 1;
                    int next = ((int)(settings != null ? settings.Preset : GraphicsPreset.Medium) + delta + 3) % 3;
                    settings?.SetGraphicsPreset((GraphicsPreset)next);
                    PlayClick();
                    SyncSettingsDisplay();
                    RefreshVisuals();
                }
            }
            else if (_leftIndex == 1) // Audio (4 rows: Master, Engine, Effects, Ambient)
            {
                if (up)
                {
                    _rightIndex = (_rightIndex + 3) % 4;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (down)
                {
                    _rightIndex = (_rightIndex + 1) % 4;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (left || right)
                {
                    if (_rightIndex >= 0 && _rightIndex < audioSliders.Length && audioSliders[_rightIndex] != null)
                    {
                        float step = left ? -0.05f : 0.05f;
                        float nextVal = Mathf.Clamp01(Mathf.Round((audioSliders[_rightIndex].value + step) * 20f) / 20f);
                        audioSliders[_rightIndex].SetValueWithoutNotify(nextVal);
                        ApplyAudioSlidersToSettings();
                        PlayClick();
                        RefreshVisuals();
                    }
                }
            }
            else if (_leftIndex == 2) // Gameplay (2 rows: Time of Day, Road Dry/Wet)
            {
                if (up || down)
                {
                    _rightIndex = 1 - _rightIndex;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (left || right || enter)
                {
                    if (_rightIndex == 0)
                    {
                        int delta = left ? -1 : 1;
                        int nextMode = ((int)(settings != null ? settings.TimeMode : TimeOfDayMode.AutoCycle) + delta + 3) % 3;
                        settings?.SetTimeOfDayMode((TimeOfDayMode)nextMode);
                    }
                    else
                    {
                        settings?.ToggleDryWet();
                    }
                    PlayClick();
                    SyncSettingsDisplay();
                    RefreshVisuals();
                }
            }
        }

        private void StepTab(int dir)
        {
            int next = ((int)ActiveTab + dir + 4) % 4;
            SelectTab((PauseTab)next, playClick: true, focusIntoTab: false);
        }

        private void OnLeftItemClicked(int index)
        {
            if (index >= GetLeftItemCount()) return;
            _leftIndex = index;
            FocusLevel = MenuFocusLevel.LeftList;
            ActivateLeftItem(index);
        }

        private void ActivateLeftItem(int index)
        {
            if (ActiveTab == PauseTab.Game)
            {
                if (index == 0)
                {
                    PlayClick();
                    CloseMenu();
                }
                else if (index == 1)
                {
                    PlayClick();
                    _pendingAction = PendingGameAction.Restart;
                    _confirmChoice = 1; // Default safely to Cancel
                    FocusLevel = MenuFocusLevel.RightPanel;
                    RefreshVisuals();
                }
                else if (index == 2)
                {
                    PlayClick();
                    _pendingAction = PendingGameAction.Quit;
                    _confirmChoice = 1;
                    FocusLevel = MenuFocusLevel.RightPanel;
                    RefreshVisuals();
                }
            }
            else if (ActiveTab == PauseTab.Settings)
            {
                PlayClick();
                _rightIndex = 0;
                FocusLevel = MenuFocusLevel.RightPanel;
                RefreshVisuals();
            }
            else if (ActiveTab == PauseTab.Controls)
            {
                PlayClick();
                RefreshVisuals();
            }
        }

        public void OnCycleTimeOfDayClicked()
        {
            FocusLevel = MenuFocusLevel.RightPanel;
            _rightIndex = 0;
            settings?.CycleTimeOfDayMode();
            SyncSettingsDisplay();
            RefreshVisuals();
        }

        public void OnToggleRoadSurfaceClicked()
        {
            FocusLevel = MenuFocusLevel.RightPanel;
            _rightIndex = 1;
            settings?.ToggleDryWet();
            SyncSettingsDisplay();
            RefreshVisuals();
        }

        public void OnCycleGraphicsClicked(int delta)
        {
            FocusLevel = MenuFocusLevel.RightPanel;
            _rightIndex = 0;
            int next = ((int)(settings != null ? settings.Preset : GraphicsPreset.Medium) + delta + 3) % 3;
            settings?.SetGraphicsPreset((GraphicsPreset)next);
            SyncSettingsDisplay();
            RefreshVisuals();
        }

        private void ExecutePendingAction()
        {
            var action = _pendingAction;
            _pendingAction = PendingGameAction.None;

            if (action == PendingGameAction.Restart)
            {
                CloseMenu();
                if (car != null) car.ResetTo(_spawnPos, _spawnRot);
            }
            else if (action == PendingGameAction.Quit)
            {
                Time.timeScale = 1f;
                AudioListener.pause = false;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void CancelConfirmation()
        {
            _pendingAction = PendingGameAction.None;
            FocusLevel = MenuFocusLevel.LeftList;
            PlayClick();
            RefreshVisuals();
        }

        private void ApplyAudioSlidersToSettings()
        {
            if (settings == null) return;
            float m = audioSliders.Length > 0 && audioSliders[0] != null ? audioSliders[0].value : settings.MasterVolume;
            float e = audioSliders.Length > 1 && audioSliders[1] != null ? audioSliders[1].value : settings.EngineVolume;
            float fx = audioSliders.Length > 2 && audioSliders[2] != null ? audioSliders[2].value : settings.EffectsVolume;
            float amb = audioSliders.Length > 3 && audioSliders[3] != null ? audioSliders[3].value : settings.AmbientVolume;
            settings.SetVolumes(m, e, fx, amb);
            UpdateAudioPercentLabels(m, e, fx, amb);
        }

        private void SyncSettingsDisplay()
        {
            if (settings == null) return;

            if (graphicsPresetValueText != null)
                graphicsPresetValueText.text = settings.Preset.ToString().ToUpperInvariant();

            if (graphicsDescText != null)
            {
                graphicsDescText.text = settings.Preset switch
                {
                    GraphicsPreset.Low => "Performance mode — lower draw distance, shadows off, optimized for 720p.",
                    GraphicsPreset.High => "Maximum visual detail — sharpest shadows, reflections, and full draw distance.",
                    _ => "Balanced quality & smoothness — recommended for 1080p 60 FPS."
                };
            }

            for (int i = 0; i < graphicsPresetButtonBgs.Length; i++)
            {
                if (graphicsPresetButtonBgs[i] == null) continue;
                bool active = (int)settings.Preset == i;
                graphicsPresetButtonBgs[i].color = active ? accentColor : rowIdleBg;
            }

            _suppressSliderCallback = true;
            if (audioSliders.Length > 0 && audioSliders[0] != null) audioSliders[0].SetValueWithoutNotify(settings.MasterVolume);
            if (audioSliders.Length > 1 && audioSliders[1] != null) audioSliders[1].SetValueWithoutNotify(settings.EngineVolume);
            if (audioSliders.Length > 2 && audioSliders[2] != null) audioSliders[2].SetValueWithoutNotify(settings.EffectsVolume);
            if (audioSliders.Length > 3 && audioSliders[3] != null) audioSliders[3].SetValueWithoutNotify(settings.AmbientVolume);
            _suppressSliderCallback = false;
            UpdateAudioPercentLabels(settings.MasterVolume, settings.EngineVolume, settings.EffectsVolume, settings.AmbientVolume);

            if (timeOfDayValueText != null)
            {
                timeOfDayValueText.text = settings.TimeMode switch
                {
                    TimeOfDayMode.AlwaysDay => "ALWAYS DAY",
                    TimeOfDayMode.AlwaysNight => "ALWAYS NIGHT",
                    _ => "AUTO CYCLE"
                };
            }

            if (roadSurfaceValueText != null)
                roadSurfaceValueText.text = settings.IsWet ? "WET" : "DRY";
        }

        private void UpdateAudioPercentLabels(float m, float e, float fx, float amb)
        {
            if (audioValueTexts.Length > 0 && audioValueTexts[0] != null) audioValueTexts[0].text = $"{Mathf.RoundToInt(m * 100f)}%";
            if (audioValueTexts.Length > 1 && audioValueTexts[1] != null) audioValueTexts[1].text = $"{Mathf.RoundToInt(e * 100f)}%";
            if (audioValueTexts.Length > 2 && audioValueTexts[2] != null) audioValueTexts[2].text = $"{Mathf.RoundToInt(fx * 100f)}%";
            if (audioValueTexts.Length > 3 && audioValueTexts[3] != null) audioValueTexts[3].text = $"{Mathf.RoundToInt(amb * 100f)}%";
        }

        // ======================== VISUAL REFRESH ========================

        private int GetLeftItemCount() => ActiveTab switch
        {
            PauseTab.Settings => _settingsLeftItems.Length,
            PauseTab.Controls => _controlsLeftItems.Length,
            PauseTab.Game => _gameLeftItems.Length,
            _ => 0
        };

        private string[] GetLeftItems() => ActiveTab switch
        {
            PauseTab.Settings => _settingsLeftItems,
            PauseTab.Controls => _controlsLeftItems,
            PauseTab.Game => _gameLeftItems,
            _ => Array.Empty<string>()
        };

        private void RefreshVisuals()
        {
            // Top tab bar highlight
            for (int i = 0; i < 4; i++)
            {
                bool active = (int)ActiveTab == i;
                bool focused = active && FocusLevel == MenuFocusLevel.Tabs;
                if (tabBackgrounds.Length > i && tabBackgrounds[i] != null)
                    tabBackgrounds[i].color = focused ? tabFocusedBg : (active ? tabActiveBg : tabIdleBg);
                if (tabUnderlines.Length > i && tabUnderlines[i] != null)
                    tabUnderlines[i].color = active ? accentColor : new Color(1f, 1f, 1f, 0f);
                if (tabLabels.Length > i && tabLabels[i] != null)
                    tabLabels[i].color = active ? textBright : textMuted;
            }

            // Bottom key hints strip adapts contextually
            if (keyHintsText != null)
            {
                keyHintsText.text = ActiveTab switch
                {
                    PauseTab.Map => "Q / E: Switch Tab    •    Drag / WASD / Arrows: Pan    •    Scroll: Zoom    •    Right-Click / Enter: Waypoint    •    C: Center on Car    •    M / Esc: Close",
                    PauseTab.Settings when FocusLevel == MenuFocusLevel.RightPanel => "↑ / ↓: Option    •    ← / →: Change Value    •    Backspace: Back    •    Q / E: Switch Tab    •    Esc: Resume",
                    PauseTab.Game when _pendingAction != PendingGameAction.None => "← / →: Choose    •    Enter: Confirm    •    Backspace: Cancel    •    Esc: Resume",
                    PauseTab.Controls => "↑ / ↓: Category    •    ← / → or Q / E: Switch Tab    •    Backspace: Tabs    •    Esc: Resume",
                    _ => "← / → or Q / E: Switch Tab    •    ↑ / ↓: Select    •    Enter: Open    •    Backspace: Back    •    Esc: Resume"
                };
            }

            if (ActiveTab == PauseTab.Map) return;

            // Populate left list
            var items = GetLeftItems();
            for (int i = 0; i < leftItemButtons.Length; i++)
            {
                bool used = i < items.Length;
                if (leftItemButtons[i] != null) leftItemButtons[i].gameObject.SetActive(used);
                if (!used) continue;

                bool selected = i == _leftIndex;
                bool focused = selected && FocusLevel == MenuFocusLevel.LeftList;
                if (leftItemBgs.Length > i && leftItemBgs[i] != null)
                    leftItemBgs[i].color = focused ? rowFocusedBg : (selected ? rowSelectedBg : rowIdleBg);
                if (leftItemAccents.Length > i && leftItemAccents[i] != null)
                    leftItemAccents[i].color = selected ? accentColor : new Color(1f, 1f, 1f, 0f);
                if (leftItemLabels.Length > i && leftItemLabels[i] != null)
                {
                    leftItemLabels[i].text = items[i].ToUpperInvariant();
                    leftItemLabels[i].color = selected ? textBright : textMuted;
                }
            }

            // Hide all right panels first
            SetActive(settingsGraphicsPanel, false);
            SetActive(settingsAudioPanel, false);
            SetActive(settingsGameplayPanel, false);
            SetActive(controlsReadOnlyPanel, false);
            SetActive(gameActionInfoPanel, false);
            SetActive(confirmPanel, false);

            bool rightFocused = FocusLevel == MenuFocusLevel.RightPanel;

            if (ActiveTab == PauseTab.Settings)
            {
                if (_leftIndex == 0)
                {
                    SetRightHeader("GRAPHICS", "Choose a rendering preset for your hardware.");
                    SetActive(settingsGraphicsPanel, true);
                    HighlightRow(graphicsRowBgs, graphicsRowAccents, 0, rightFocused);
                }
                else if (_leftIndex == 1)
                {
                    SetRightHeader("AUDIO", "Adjust volume levels. Changes save automatically.");
                    SetActive(settingsAudioPanel, true);
                    HighlightRow(audioRowBgs, audioRowAccents, _rightIndex, rightFocused);
                }
                else
                {
                    SetRightHeader("GAMEPLAY", "Configure world lighting cycle and road conditions.");
                    SetActive(settingsGameplayPanel, true);
                    HighlightRow(gameplayRowBgs, gameplayRowAccents, _rightIndex, rightFocused);
                }
            }
            else if (ActiveTab == PauseTab.Controls)
            {
                int g = Mathf.Clamp(_leftIndex, 0, ControlsGroups.Length - 1);
                SetRightHeader($"{_controlsLeftItems[g].ToUpperInvariant()} CONTROLS", "Read-only key binding reference.");
                SetActive(controlsReadOnlyPanel, true);
                var list = ControlsGroups[g];
                for (int i = 0; i < controlRowObjects.Length; i++)
                {
                    bool used = i < list.Length;
                    if (controlRowObjects[i] != null) controlRowObjects[i].SetActive(used);
                    if (!used) continue;
                    if (controlKeyTexts.Length > i && controlKeyTexts[i] != null) controlKeyTexts[i].text = list[i].Key;
                    if (controlActionTexts.Length > i && controlActionTexts[i] != null) controlActionTexts[i].text = list[i].Action;
                }
            }
            else if (ActiveTab == PauseTab.Game)
            {
                if (_pendingAction != PendingGameAction.None)
                {
                    bool isRestart = _pendingAction == PendingGameAction.Restart;
                    SetRightHeader(isRestart ? "RESTART" : "QUIT", "Please confirm your action.");
                    SetActive(confirmPanel, true);
                    if (confirmPromptText != null)
                    {
                        confirmPromptText.text = isRestart
                            ? "Are you sure?\n\nRestart will return your car to the spawn point."
                            : "Are you sure?\n\nExit Overdrive to the desktop.";
                    }
                    if (confirmYesBg != null) confirmYesBg.color = _confirmChoice == 0 ? accentColor : rowIdleBg;
                    if (confirmCancelBg != null) confirmCancelBg.color = _confirmChoice == 1 ? rowFocusedBg : rowIdleBg;
                }
                else
                {
                    SetActive(gameActionInfoPanel, true);
                    if (_leftIndex == 0)
                    {
                        SetRightHeader("RESUME", "Return immediately to driving.");
                        if (gameInfoBodyText != null) gameInfoBodyText.text = "Press Enter or click Resume (or press Esc) to jump right back into the open world.";
                    }
                    else if (_leftIndex == 1)
                    {
                        SetRightHeader("RESTART", "Reset your car to the starting road.");
                        if (gameInfoBodyText != null) gameInfoBodyText.text = "Press Enter or click Restart to reset your car's position and velocity to spawn. You will be asked to confirm.";
                    }
                    else
                    {
                        SetRightHeader("QUIT", "Close Overdrive.");
                        if (gameInfoBodyText != null) gameInfoBodyText.text = "Press Enter or click Quit to exit the game. All settings are already saved. You will be asked to confirm.";
                    }
                }
            }
        }

        private void SetRightHeader(string title, string subtitle)
        {
            if (rightTitleText != null) rightTitleText.text = title;
            if (rightSubtitleText != null) rightSubtitleText.text = subtitle;
        }

        private void HighlightRow(Image[] bgs, Image[] accents, int selectedIdx, bool panelFocused)
        {
            if (bgs == null) return;
            for (int i = 0; i < bgs.Length; i++)
            {
                bool active = panelFocused && i == selectedIdx;
                if (bgs[i] != null) bgs[i].color = active ? rowFocusedBg : rowIdleBg;
                if (accents != null && i < accents.Length && accents[i] != null)
                    accents[i].color = active ? accentColor : new Color(1f, 1f, 1f, 0f);
            }
        }

        private void PlayClick()
        {
            if (uiSound != null) uiSound.PlayClick();
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        public void BindCore(CarController c, CarInputReader inp, SettingsManager sm, FullMapUI fm, UISoundPlayer uis)
        {
            car = c;
            inputReader = inp;
            settings = sm;
            fullMap = fm;
            uiSound = uis;
        }
    }
}
