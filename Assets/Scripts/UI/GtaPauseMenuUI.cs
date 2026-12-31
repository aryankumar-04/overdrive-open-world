using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Overdrive.Audio;
using Overdrive.Input;
using Overdrive.Settings;

namespace Overdrive.UI
{
    public enum PauseTab
    {
        Map = 0,
        Settings = 1,
        // Legacy values retained only so older archived editor scripts compile; no UI tabs exist for them.
        Controls = 2,
        Game = 3
    }

    /// <summary>
    /// Redesigned OVERDRIVE Pause Menu:
    /// - Paused game world blurred & darkened behind the menu
    /// - Clean top with ONLY two centered tabs: MAP and SETTINGS (no profile/currency/wordmark/gear)
    /// - Esc opens SETTINGS, M opens MAP
    /// - MAP tab preserves FullMapUI, waypoints, route, and map controls 100% intact
    /// - SETTINGS tab: Graphics, Audio (5 sliders), Gameplay (Time of Day only — no Wet/Dry),
    ///   plus bottom buttons left-to-right: QUIT, CONTROLS, RESET, MAIN MENU, RESUME (only yellow, default focus)
    /// - Triggers MenuMusicPlayer fade in/out (keeps playing while AudioListener.pause == true)
    /// </summary>
    public class GtaPauseMenuUI : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private FullMapUI fullMap;
        [SerializeField] private UISoundPlayer uiSound;
        [SerializeField] private GameSaveManager saveManager;
        [SerializeField] private GameFlowManager gameFlow;
        [SerializeField] private MenuMusicPlayer menuMusic;

        [Header("Root & Backdrop")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private CanvasGroup rootCanvasGroup;
        [SerializeField] private BackdropBlurOverlay backdropBlur;
        [SerializeField] private BackdropClickHandler backdropClickHandler;
        [SerializeField] private float openFadeSpeed = 12f;

        [Header("2 Centered Top Tabs: 0=MAP, 1=SETTINGS")]
        [SerializeField] private Button mapTabButton;
        [SerializeField] private Button settingsTabButton;
        [SerializeField] private Image mapTabBg;
        [SerializeField] private Image settingsTabBg;
        [SerializeField] private Sprite tabActiveSprite;
        [SerializeField] private Sprite tabIdleSprite;

        [Header("Tab Content Roots")]
        [SerializeField] private GameObject mapTabContent;
        [SerializeField] private GameObject settingsTabContent;

        [Header("Settings Tab Controls (Order: QUIT, CONTROLS, RESET, MAIN MENU, RESUME)")]
        [SerializeField] private SettingsCardsController settingsCards;
        [SerializeField] private Button settingsCloseButton;
        [SerializeField] private Button quitGameButton;
        [SerializeField] private Button controlsButton;
        [SerializeField] private Button resetSettingsButton;
        [SerializeField] private Button mainMenuButton;
        [SerializeField] private Button resumeButton;        // ONLY yellow button & default focus

        [Header("Sub-Windows & Popups")]
        [SerializeField] private ControlsWindowUI controlsWindow;
        [SerializeField] private UIConfirmPopup confirmPopup;

        public bool IsOpen { get; private set; }
        public bool IsPaused => IsOpen;
        public PauseTab ActiveTab { get; private set; } = PauseTab.Settings;

        private void Awake()
        {
            if (inputReader == null) inputReader = FindAnyObjectByType<CarInputReader>();
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (fullMap == null) fullMap = FindAnyObjectByType<FullMapUI>();
            if (uiSound == null) uiSound = FindAnyObjectByType<UISoundPlayer>();
            if (saveManager == null) saveManager = FindAnyObjectByType<GameSaveManager>();
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlowManager>();
            if (menuMusic == null) menuMusic = MenuMusicPlayer.Instance != null ? MenuMusicPlayer.Instance : FindAnyObjectByType<MenuMusicPlayer>();

            if (rootPanel != null) rootPanel.SetActive(false);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (backdropBlur != null) backdropBlur.Hide();
            if (fullMap != null) fullMap.SetEmbeddedActive(false);

            WireButtons();
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnPauseToggle += HandleEscapeKey;
                inputReader.OnMapToggle += HandleMapKey;
            }
            if (backdropClickHandler != null)
                backdropClickHandler.OnBackdropClick += HandleBackdropClicked;
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnPauseToggle -= HandleEscapeKey;
                inputReader.OnMapToggle -= HandleMapKey;
            }
            if (backdropClickHandler != null)
                backdropClickHandler.OnBackdropClick -= HandleBackdropClicked;
            if (inputReader != null && IsOpen)
                inputReader.SetGameplayBlocked(false);
        }

        private void WireButtons()
        {
            if (mapTabButton != null) mapTabButton.onClick.AddListener(() => SelectTab(PauseTab.Map, playClick: false, focusIntoTab: false));
            if (settingsTabButton != null) settingsTabButton.onClick.AddListener(() => SelectTab(PauseTab.Settings, playClick: false, focusIntoTab: false));

            if (settingsCloseButton != null) settingsCloseButton.onClick.AddListener(CloseMenu);
            if (quitGameButton != null) quitGameButton.onClick.AddListener(HandleQuitClicked);
            if (controlsButton != null) controlsButton.onClick.AddListener(OpenControls);
            if (resetSettingsButton != null) resetSettingsButton.onClick.AddListener(HandleResetSettingsClicked);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(HandleMainMenuClicked);
            if (resumeButton != null) resumeButton.onClick.AddListener(CloseMenu);
        }

        private void HandleBackdropClicked()
        {
            if (!IsOpen) return;
            // Outside click closes ONLY the topmost open modal; otherwise resumes identically to RESUME button.
            if (confirmPopup != null && confirmPopup.IsOpen)
            {
                confirmPopup.Close();
                return;
            }
            if (controlsWindow != null && controlsWindow.IsOpen)
            {
                controlsWindow.Close();
                return;
            }
            CloseMenu();
        }

        private void HandleEscapeKey()
        {
            if (gameFlow != null && gameFlow.IsMenuOrLoadingOpen) return;

            if (IsOpen)
            {
                // Popups & Controls window handle Esc to go back ONE level first.
                if ((confirmPopup != null && confirmPopup.IsOpen) ||
                    (controlsWindow != null && controlsWindow.IsOpen))
                    return;

                CloseMenu();
            }
            else
            {
                OpenMenu(PauseTab.Settings);
            }
        }

        private void HandleMapKey()
        {
            if (gameFlow != null && gameFlow.IsMenuOrLoadingOpen) return;

            if ((confirmPopup != null && confirmPopup.IsOpen) ||
                (controlsWindow != null && controlsWindow.IsOpen))
                return;

            if (!IsOpen)
                OpenMenu(PauseTab.Map);
            else if (ActiveTab == PauseTab.Map)
                CloseMenu();
            else
                SelectTab(PauseTab.Map, playClick: true, focusIntoTab: true);
        }

        public void OpenMenu(PauseTab startTab)
        {
            if (startTab != PauseTab.Map && startTab != PauseTab.Settings)
                startTab = PauseTab.Settings;

            if (saveManager != null && (gameFlow == null || gameFlow.CurrentState == GameFlowState.Playing))
                saveManager.TrySaveGame("pause");
            PlayerProfileManager.Instance?.SaveXpForce();

            IsOpen = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (inputReader != null) inputReader.SetGameplayBlocked(true);

            if (menuMusic == null) menuMusic = MenuMusicPlayer.Instance != null ? MenuMusicPlayer.Instance : FindAnyObjectByType<MenuMusicPlayer>();
            if (menuMusic != null) menuMusic.FadeIn();

            if (rootPanel != null) rootPanel.SetActive(true);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (backdropBlur != null) backdropBlur.Show(captureBlur: true);

            SelectTab(startTab, playClick: false, focusIntoTab: true);
            settingsCards?.SyncFromSettings();
        }

        /// <summary>Legacy hook kept for compatibility; Main Menu owns its own Settings & Controls windows.</summary>
        public void OpenFromMainMenu(PauseTab tab, Action onClose)
        {
            onClose?.Invoke();
        }

        // Legacy UI-event compatibility hooks (keeps older archived builder scripts compiling).
        public void OnCycleGraphicsClicked(int delta)
        {
            if (settings == null) return;
            int next = ((int)settings.Preset + delta + 3) % 3;
            settings.SetGraphicsPreset((GraphicsPreset)next);
            settingsCards?.SyncFromSettings();
        }
        public void OnCycleTimeOfDayClicked()
        {
            settings?.CycleTimeOfDayMode();
            settingsCards?.SyncFromSettings();
        }
        public void OnToggleRoadSurfaceClicked()
        {
            settings?.ToggleDryWet();
        }

        public void CloseMenu()
        {
            IsOpen = false;
            if (controlsWindow != null && controlsWindow.IsOpen) controlsWindow.Close();
            if (confirmPopup != null && confirmPopup.IsOpen) confirmPopup.Close();
            if (fullMap != null) fullMap.SetEmbeddedActive(false);
            if (rootPanel != null) rootPanel.SetActive(false);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (backdropBlur != null) backdropBlur.Hide();

            if (menuMusic == null) menuMusic = MenuMusicPlayer.Instance != null ? MenuMusicPlayer.Instance : FindAnyObjectByType<MenuMusicPlayer>();
            if (menuMusic != null) menuMusic.FadeOut();

            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (inputReader != null) inputReader.SetGameplayBlocked(false);
        }

        public void CloseForFlowChange()
        {
            IsOpen = false;
            if (controlsWindow != null && controlsWindow.IsOpen) controlsWindow.Close();
            if (confirmPopup != null && confirmPopup.IsOpen) confirmPopup.Close();
            if (fullMap != null) fullMap.SetEmbeddedActive(false);
            if (rootPanel != null) rootPanel.SetActive(false);
            if (backdropBlur != null) backdropBlur.Hide();
        }

        public void SelectTab(PauseTab tab, bool playClick, bool focusIntoTab)
        {
            if (tab != PauseTab.Map && tab != PauseTab.Settings)
                tab = PauseTab.Settings;

            ActiveTab = tab;
            bool isMap = tab == PauseTab.Map;

            if (mapTabContent != null) mapTabContent.SetActive(isMap);
            if (settingsTabContent != null) settingsTabContent.SetActive(!isMap);
            if (fullMap != null) fullMap.SetEmbeddedActive(isMap && IsOpen);

            if (mapTabBg != null && tabActiveSprite != null && tabIdleSprite != null)
                mapTabBg.sprite = isMap ? tabActiveSprite : tabIdleSprite;
            if (settingsTabBg != null && tabActiveSprite != null && tabIdleSprite != null)
                settingsTabBg.sprite = !isMap ? tabActiveSprite : tabIdleSprite;

            if (!isMap)
            {
                settingsCards?.SyncFromSettings();
                if (focusIntoTab && EventSystem.current != null && resumeButton != null)
                    EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
            }

            if (playClick && uiSound != null) uiSound.PlayClick();
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (rootCanvasGroup != null && rootCanvasGroup.alpha < 1f)
                rootCanvasGroup.alpha = Mathf.MoveTowards(rootCanvasGroup.alpha, 1f, openFadeSpeed * Time.unscaledDeltaTime);

            bool modalOpen = (confirmPopup != null && confirmPopup.IsOpen) ||
                             (controlsWindow != null && controlsWindow.IsOpen);

            // Keep backdrop directly beneath the topmost open modal so clicking outside a popup/Controls
            // (even on the Settings window behind it) closes ONLY that modal and blocks stray clicks behind it.
            if (backdropBlur != null)
            {
                Transform targetModal = null;
                if (confirmPopup != null && confirmPopup.IsOpen) targetModal = confirmPopup.transform;
                else if (controlsWindow != null && controlsWindow.IsOpen) targetModal = controlsWindow.transform;

                int desiredIdx = 0;
                if (targetModal != null)
                    desiredIdx = Mathf.Max(0, targetModal.GetSiblingIndex() - 1);
                if (backdropBlur.transform.GetSiblingIndex() != desiredIdx)
                    backdropBlur.transform.SetSiblingIndex(desiredIdx);
            }

            if (modalOpen) return;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.qKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)
                {
                    SelectTab(ActiveTab == PauseTab.Map ? PauseTab.Settings : PauseTab.Map, playClick: true, focusIntoTab: true);
                }
            }
        }

        private void OpenControls()
        {
            if (controlsWindow == null) return;
            controlsWindow.Open(() =>
            {
                if (EventSystem.current != null && controlsButton != null)
                    EventSystem.current.SetSelectedGameObject(controlsButton.gameObject);
            });
        }

        private void HandleMainMenuClicked()
        {
            if (gameFlow != null) gameFlow.EnterMainMenu(saveFirst: true);
        }

        private void HandleResetSettingsClicked()
        {
            if (confirmPopup == null)
            {
                settings?.ResetSettingsToDefault();
                settingsCards?.SyncFromSettings();
                return;
            }

            confirmPopup.Open(
                "RESET SETTINGS",
                "RESET GRAPHICS, AUDIO, AND TIME OF DAY TO DEFAULTS?\nYOUR NAME, ID, XP, AND CAR SAVE WILL BE KEPT.",
                "RESET",
                "CANCEL",
                onConfirm: () =>
                {
                    settings?.ResetSettingsToDefault();
                    settingsCards?.SyncFromSettings();
                },
                onCancel: FocusResumeButton);
        }

        private void HandleQuitClicked()
        {
            if (confirmPopup == null)
            {
                saveManager?.TrySaveGame("quit");
                Time.timeScale = 1f;
                AudioListener.pause = false;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                return;
            }

            confirmPopup.OpenQuitConfirm(
                "YOUR PROGRESS WILL BE SAVED BEFORE EXITING OVERDRIVE.",
                saveAndQuit: () =>
                {
                    if (saveManager != null)
                    {
                        saveManager.TrySaveGame("quit");
                        saveManager.AutoSaveEnabled = false;
                    }
                    settings?.Save();
                    PlayerProfileManager.Instance?.SaveXpForce();
                    Time.timeScale = 1f;
                    AudioListener.pause = false;
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                },
                onCancel: FocusResumeButton);
        }

        private void FocusResumeButton()
        {
            if (EventSystem.current != null && resumeButton != null)
                EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
        }

        public void BindRedesigned(
            CarInputReader inp, SettingsManager sm, FullMapUI map,
            UISoundPlayer snd, GameSaveManager gsm, GameFlowManager flow, MenuMusicPlayer music,
            GameObject root, CanvasGroup cg, BackdropBlurOverlay blur, BackdropClickHandler clickCatcher,
            Button mapTab, Button setTab, Image mapBg, Image setBg, Sprite tabActive, Sprite tabIdle,
            GameObject mapContent, GameObject setContent,
            SettingsCardsController cards, Button setClose, Button quit, Button ctrl, Button reset, Button mainMenu, Button resume,
            ControlsWindowUI ctrlWin, UIConfirmPopup confirm)
        {
            inputReader = inp;
            settings = sm;
            fullMap = map;
            uiSound = snd;
            saveManager = gsm;
            gameFlow = flow;
            menuMusic = music;
            rootPanel = root;
            rootCanvasGroup = cg;
            backdropBlur = blur;
            backdropClickHandler = clickCatcher;
            mapTabButton = mapTab;
            settingsTabButton = setTab;
            mapTabBg = mapBg;
            settingsTabBg = setBg;
            tabActiveSprite = tabActive;
            tabIdleSprite = tabIdle;
            mapTabContent = mapContent;
            settingsTabContent = setContent;
            settingsCards = cards;
            settingsCloseButton = setClose;
            quitGameButton = quit;
            controlsButton = ctrl;
            resetSettingsButton = reset;
            mainMenuButton = mainMenu;
            resumeButton = resume;
            controlsWindow = ctrlWin;
            confirmPopup = confirm;
        }
    }
}
