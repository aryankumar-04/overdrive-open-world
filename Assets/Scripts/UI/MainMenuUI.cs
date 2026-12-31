using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Overdrive.Audio;
using Overdrive.Settings;

namespace Overdrive.UI
{
    /// <summary>
    /// Redesigned OVERDRIVE Main Menu matching DESIGN.md & menu.png:
    /// - Full-screen garage background (background.png, scaled without stretching)
    /// - Display-only 3D red Audi RS6 Avant rotating 360 deg horizontally on drag
    /// - Top bar: Profile panel, Currency panel, OVERDRIVE wordmark, Gear button (opens Settings)
    /// - Bottom center: CONTROLS (cyan), NEW GAME (pink), CONTINUE (yellow, default focus)
    /// - Settings window (match settings.png), Controls window, Rename popup, Confirm popup
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private GameFlowManager gameFlow;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private UISoundPlayer uiSound;
        [SerializeField] private GarageCarDisplay garageCar;

        [Header("Root & Backdrop")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private CanvasGroup rootCanvasGroup;
        [SerializeField] private BackdropBlurOverlay backdropBlur;
        [SerializeField] private float fadeSpeed = 10f;

        [Header("Top Bar")]
        [SerializeField] private TopBarController topBar;
        [SerializeField] private Button gearButton;

        [Header("Bottom Menu Buttons")]
        [SerializeField] private GameObject bottomButtonsGroup;
        [SerializeField] private Button controlsButton;
        [SerializeField] private Button newGameButton;
        [SerializeField] private Button continueButton;

        [Header("Settings Window")]
        [SerializeField] private GameObject settingsWindow;
        [SerializeField] private Button settingsCloseButton;
        [SerializeField] private SettingsCardsController settingsCards;
        [SerializeField] private Button settingsResetButton;
        [SerializeField] private Button settingsQuitButton;

        [Header("Sub-Windows & Popups")]
        [SerializeField] private ControlsWindowUI controlsWindow;
        [SerializeField] private UIConfirmPopup confirmPopup;
        [SerializeField] private ProfileRenamePopup renamePopup;

        private bool _hasSave;
        private bool _visible;
        private bool _settingsOpen;
        private int _settingsOpenedFrame = -1;

        private void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlowManager>();
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (uiSound == null) uiSound = FindAnyObjectByType<UISoundPlayer>();

            if (controlsButton != null) controlsButton.onClick.AddListener(OpenControls);
            if (newGameButton != null) newGameButton.onClick.AddListener(HandleNewGameClicked);
            if (continueButton != null) continueButton.onClick.AddListener(HandleContinueClicked);
            if (gearButton != null) gearButton.onClick.AddListener(OpenSettings);

            if (settingsCloseButton != null) settingsCloseButton.onClick.AddListener(CloseSettings);
            if (settingsResetButton != null) settingsResetButton.onClick.AddListener(HandleResetSettingsClicked);
            if (settingsQuitButton != null) settingsQuitButton.onClick.AddListener(HandleQuitClicked);

            if (settingsWindow != null) settingsWindow.SetActive(false);
            if (backdropBlur != null) backdropBlur.Hide();
        }

        public void Show(bool hasValidSave)
        {
            _hasSave = hasValidSave;
            _visible = true;
            _settingsOpen = false;

            if (rootPanel != null) rootPanel.SetActive(true);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (settingsWindow != null) settingsWindow.SetActive(false);
            if (controlsWindow != null && controlsWindow.IsOpen) controlsWindow.Close();
            if (confirmPopup != null && confirmPopup.IsOpen) confirmPopup.Close();
            if (renamePopup != null && renamePopup.IsOpen) renamePopup.Close();
            if (backdropBlur != null) backdropBlur.Hide();

            if (bottomButtonsGroup != null) bottomButtonsGroup.SetActive(true);
            if (continueButton != null) continueButton.interactable = _hasSave;
            if (controlsButton != null) controlsButton.interactable = true;
            if (newGameButton != null) newGameButton.interactable = true;

            if (topBar != null)
            {
                topBar.SetGearVisible(true);
                topBar.SetInteractive(true, true);
                topBar.RefreshWithXpAnimation();
            }

            if (garageCar != null)
                garageCar.SetActive(true, dragAllowed: true);

            FocusDefaultButton();
        }

        public void Hide()
        {
            _visible = false;
            _settingsOpen = false;
            if (settingsWindow != null) settingsWindow.SetActive(false);
            if (controlsWindow != null && controlsWindow.IsOpen) controlsWindow.Close();
            if (confirmPopup != null && confirmPopup.IsOpen) confirmPopup.Close();
            if (renamePopup != null && renamePopup.IsOpen) renamePopup.Close();
            if (backdropBlur != null) backdropBlur.Hide();
            if (garageCar != null) garageCar.SetActive(false, dragAllowed: false);
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        private void FocusDefaultButton()
        {
            if (EventSystem.current == null) return;
            GameObject target = (_hasSave && continueButton != null)
                ? continueButton.gameObject
                : (newGameButton != null ? newGameButton.gameObject : null);
            if (target != null)
                EventSystem.current.SetSelectedGameObject(target);
        }

        private void Update()
        {
            if (!_visible) return;

            if (rootCanvasGroup != null && rootCanvasGroup.alpha < 1f)
                rootCanvasGroup.alpha = Mathf.MoveTowards(rootCanvasGroup.alpha, 1f, fadeSpeed * Time.unscaledDeltaTime);

            // Sync garage drag blocking whenever any modal window/popup is open
            bool modalOpen = _settingsOpen
                || (controlsWindow != null && controlsWindow.IsOpen)
                || (confirmPopup != null && confirmPopup.IsOpen)
                || (renamePopup != null && renamePopup.IsOpen);

            if (garageCar != null)
                garageCar.SetDragAllowed(!modalOpen);

            if (bottomButtonsGroup != null)
            {
                bool showBottom = !modalOpen;
                if (bottomButtonsGroup.activeSelf != showBottom)
                    bottomButtonsGroup.SetActive(showBottom);
            }

            if (backdropBlur != null && !modalOpen && backdropBlur.gameObject.activeSelf)
                backdropBlur.Hide();

            if (!_settingsOpen) return;
            if (Time.frameCount == _settingsOpenedFrame) return;

            // Popups handle their own Esc first
            if ((confirmPopup != null && confirmPopup.IsOpen) ||
                (renamePopup != null && renamePopup.IsOpen) ||
                (controlsWindow != null && controlsWindow.IsOpen))
                return;

            var kb = Keyboard.current;
            if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))
                CloseSettings();
        }

        private void HandleContinueClicked()
        {
            if (!_hasSave || gameFlow == null) return;
            gameFlow.StartContinueGame();
        }

        private void HandleNewGameClicked()
        {
            if (_hasSave && confirmPopup != null)
            {
                ShowBackdrop();
                confirmPopup.Open(
                    "NEW GAME",
                    "START A NEW GAME?\nYOUR SAVED POSITION AND WAYPOINT WILL BE REPLACED.\nSETTINGS AND PROFILE WILL BE KEPT.",
                    "NEW GAME",
                    "CANCEL",
                    onConfirm: () => { if (gameFlow != null) gameFlow.StartNewGame(); },
                    onCancel: () => { HideBackdropIfNoModal(); FocusDefaultButton(); });
            }
            else if (gameFlow != null)
            {
                gameFlow.StartNewGame();
            }
        }

        public void OpenSettings()
        {
            if (_settingsOpen) return;
            _settingsOpen = true;
            _settingsOpenedFrame = Time.frameCount;

            ShowBackdrop();
            if (bottomButtonsGroup != null) bottomButtonsGroup.SetActive(false);
            if (garageCar != null) garageCar.SetDragAllowed(false);

            if (settingsWindow != null)
            {
                settingsWindow.SetActive(true);
                settingsWindow.transform.SetAsLastSibling();
            }
            if (settingsCards != null) settingsCards.SyncFromSettings();

            if (EventSystem.current != null && settingsCloseButton != null)
                EventSystem.current.SetSelectedGameObject(settingsCloseButton.gameObject);
        }

        public void CloseSettings()
        {
            if (!_settingsOpen) return;
            _settingsOpen = false;
            if (settingsWindow != null) settingsWindow.SetActive(false);
            HideBackdropIfNoModal();
            if (bottomButtonsGroup != null) bottomButtonsGroup.SetActive(true);
            if (garageCar != null) garageCar.SetDragAllowed(true);
            FocusDefaultButton();
        }

        public void OpenControls()
        {
            if (controlsWindow == null) return;
            ShowBackdrop();
            if (bottomButtonsGroup != null) bottomButtonsGroup.SetActive(false);
            if (garageCar != null) garageCar.SetDragAllowed(false);

            controlsWindow.Open(() =>
            {
                HideBackdropIfNoModal();
                if (!_settingsOpen)
                {
                    if (bottomButtonsGroup != null) bottomButtonsGroup.SetActive(true);
                    if (garageCar != null) garageCar.SetDragAllowed(true);
                    FocusDefaultButton();
                }
            });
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
                });
        }

        private void HandleQuitClicked()
        {
            if (confirmPopup == null)
            {
                settings?.Save();
                gameFlow?.QuitGame();
                return;
            }

            confirmPopup.OpenQuitConfirm(
                "ARE YOU SURE YOU WANT TO QUIT OVERDRIVE?",
                saveAndQuit: () => gameFlow?.QuitGame());
        }

        private void ShowBackdrop()
        {
            if (backdropBlur != null)
            {
                backdropBlur.transform.SetSiblingIndex(Mathf.Max(0, GetModalBaseSiblingIndex()));
                backdropBlur.Show(captureBlur: true);
            }
        }

        private void HideBackdropIfNoModal()
        {
            bool any = _settingsOpen
                || (controlsWindow != null && controlsWindow.IsOpen)
                || (confirmPopup != null && confirmPopup.IsOpen)
                || (renamePopup != null && renamePopup.IsOpen);
            if (!any && backdropBlur != null) backdropBlur.Hide();
        }

        private int GetModalBaseSiblingIndex()
        {
            if (bottomButtonsGroup != null) return bottomButtonsGroup.transform.GetSiblingIndex() + 1;
            return 2;
        }

        public void Bind(
            GameFlowManager flow, SettingsManager sm, UISoundPlayer snd, GarageCarDisplay carDisp,
            GameObject root, CanvasGroup cg, BackdropBlurOverlay blur,
            TopBarController bar, Button gear,
            GameObject bottomGrp, Button ctrlBtn, Button newBtn, Button contBtn,
            GameObject setWin, Button setClose, SettingsCardsController setCards, Button setReset, Button setQuit,
            ControlsWindowUI ctrlWin, UIConfirmPopup confirm, ProfileRenamePopup rename)
        {
            gameFlow = flow;
            settings = sm;
            uiSound = snd;
            garageCar = carDisp;
            rootPanel = root;
            rootCanvasGroup = cg;
            backdropBlur = blur;
            topBar = bar;
            gearButton = gear;
            bottomButtonsGroup = bottomGrp;
            controlsButton = ctrlBtn;
            newGameButton = newBtn;
            continueButton = contBtn;
            settingsWindow = setWin;
            settingsCloseButton = setClose;
            settingsCards = setCards;
            settingsResetButton = setReset;
            settingsQuitButton = setQuit;
            controlsWindow = ctrlWin;
            confirmPopup = confirm;
            renamePopup = rename;
        }
    }
}
