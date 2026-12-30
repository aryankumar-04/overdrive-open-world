using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Overdrive.Audio;

namespace Overdrive.UI
{
    /// <summary>
    /// GTA V-inspired opaque dark-grey startup menu matching GtaPauseMenuUI's exact theme.
    /// Options: Continue, New Game, Settings (reuses pause menu), Controls (reuses pause menu), Quit.
    /// Supports both keyboard (Up/Down/W/S, Enter, Backspace/Esc) and mouse.
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameFlowManager gameFlow;
        [SerializeField] private GtaPauseMenuUI pauseMenu;
        [SerializeField] private UISoundPlayer uiSound;

        [Header("Root & Transitions")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private CanvasGroup rootCanvasGroup;
        [SerializeField] private float fadeSpeed = 10f;

        [Header("Menu Rows (0=Continue, 1=NewGame, 2=Settings, 3=Controls, 4=Quit)")]
        [SerializeField] private Button[] optionButtons = new Button[5];
        [SerializeField] private Image[] optionBgs = new Image[5];
        [SerializeField] private Image[] optionAccents = new Image[5];
        [SerializeField] private TMP_Text[] optionLabels = new TMP_Text[5];

        [Header("Right Info Panel")]
        [SerializeField] private TMP_Text infoTitleText;
        [SerializeField] private TMP_Text infoBodyText;

        [Header("Replace Save Confirmation")]
        [SerializeField] private GameObject confirmPanel;
        [SerializeField] private TMP_Text confirmPromptText;
        [SerializeField] private Button confirmYesButton;
        [SerializeField] private Button confirmCancelButton;
        [SerializeField] private Image confirmYesBg;
        [SerializeField] private Image confirmCancelBg;

        [Header("Bottom Key Hints")]
        [SerializeField] private TMP_Text keyHintsText;

        [Header("Colors")]
        [SerializeField] private Color rowIdleBg = new Color(0.118f, 0.128f, 0.153f, 1f);
        [SerializeField] private Color rowSelectedBg = new Color(0.22f, 0.25f, 0.31f, 1f);
        [SerializeField] private Color accentColor = new Color(0.90f, 0.23f, 0.21f, 1f);
        [SerializeField] private Color textBright = new Color(0.96f, 0.97f, 0.99f, 1f);
        [SerializeField] private Color textMuted = new Color(0.64f, 0.68f, 0.75f, 1f);
        [SerializeField] private Color textDisabled = new Color(0.36f, 0.39f, 0.44f, 1f);

        private bool _hasSave;
        private int _selectedIndex;
        private bool _inConfirm;
        private int _confirmChoice = 1; // default Cancel
        private bool _showingSubmenu;
        private bool _visible;

        private void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlowManager>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();
            if (uiSound == null) uiSound = FindAnyObjectByType<UISoundPlayer>();

            for (int i = 0; i < optionButtons.Length; i++)
            {
                if (optionButtons[i] == null) continue;
                int idx = i;
                optionButtons[i].onClick.AddListener(() =>
                {
                    if (idx == 0 && !_hasSave) return;
                    _selectedIndex = idx;
                    ActivateSelected();
                });
            }

            if (confirmYesButton != null)
                confirmYesButton.onClick.AddListener(ConfirmNewGame);
            if (confirmCancelButton != null)
                confirmCancelButton.onClick.AddListener(CancelConfirm);

            if (confirmPanel != null) confirmPanel.SetActive(false);
        }

        public void Show(bool hasValidSave)
        {
            _hasSave = hasValidSave;
            _inConfirm = false;
            _showingSubmenu = false;
            _selectedIndex = hasValidSave ? 0 : 1;
            _visible = true;

            if (rootPanel != null) rootPanel.SetActive(true);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (confirmPanel != null) confirmPanel.SetActive(false);

            if (optionButtons.Length > 0 && optionButtons[0] != null)
                optionButtons[0].interactable = _hasSave;

            RefreshVisuals();
        }

        public void Hide()
        {
            _visible = false;
            _showingSubmenu = false;
            _inConfirm = false;
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        public void OnSubmenuClosed()
        {
            _showingSubmenu = false;
            if (_visible && rootPanel != null) rootPanel.SetActive(true);
            RefreshVisuals();
        }

        private void Update()
        {
            if (!_visible || _showingSubmenu) return;

            if (rootCanvasGroup != null && rootCanvasGroup.alpha < 1f)
                rootCanvasGroup.alpha = Mathf.MoveTowards(rootCanvasGroup.alpha, 1f, fadeSpeed * Time.unscaledDeltaTime);

            var kb = Keyboard.current;
            if (kb == null) return;

            bool up = kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame;
            bool down = kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame;
            bool left = kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame;
            bool right = kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame;
            bool enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            bool back = kb.backspaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame;

            if (_inConfirm)
            {
                if (left || right || up || down)
                {
                    _confirmChoice = 1 - _confirmChoice;
                    PlayClick();
                    RefreshVisuals();
                }
                else if (enter)
                {
                    if (_confirmChoice == 0) ConfirmNewGame();
                    else CancelConfirm();
                }
                else if (back)
                {
                    CancelConfirm();
                }
                return;
            }

            if (up) MoveSelection(-1);
            else if (down) MoveSelection(+1);
            else if (enter) ActivateSelected();
        }

        private void MoveSelection(int dir)
        {
            int next = _selectedIndex;
            for (int tries = 0; tries < 5; tries++)
            {
                next = (next + dir + 5) % 5;
                if (next == 0 && !_hasSave) continue;
                break;
            }
            if (next != _selectedIndex)
            {
                _selectedIndex = next;
                PlayClick();
                RefreshVisuals();
            }
        }

        private void ActivateSelected()
        {
            PlayClick();
            switch (_selectedIndex)
            {
                case 0: // Continue
                    if (_hasSave && gameFlow != null) gameFlow.StartContinueGame();
                    break;
                case 1: // New Game
                    if (_hasSave)
                    {
                        _inConfirm = true;
                        _confirmChoice = 1;
                        RefreshVisuals();
                    }
                    else if (gameFlow != null)
                    {
                        gameFlow.StartNewGame();
                    }
                    break;
                case 2: // Settings (reuse pause menu)
                    if (pauseMenu != null)
                    {
                        _showingSubmenu = true;
                        if (rootPanel != null) rootPanel.SetActive(false);
                        pauseMenu.OpenFromMainMenu(PauseTab.Settings, OnSubmenuClosed);
                    }
                    break;
                case 3: // Controls (reuse pause menu)
                    if (pauseMenu != null)
                    {
                        _showingSubmenu = true;
                        if (rootPanel != null) rootPanel.SetActive(false);
                        pauseMenu.OpenFromMainMenu(PauseTab.Controls, OnSubmenuClosed);
                    }
                    break;
                case 4: // Quit
                    if (gameFlow != null) gameFlow.QuitGame();
                    break;
            }
        }

        private void ConfirmNewGame()
        {
            PlayClick();
            _inConfirm = false;
            if (gameFlow != null) gameFlow.StartNewGame();
        }

        private void CancelConfirm()
        {
            PlayClick();
            _inConfirm = false;
            RefreshVisuals();
        }

        private void RefreshVisuals()
        {
            for (int i = 0; i < optionButtons.Length; i++)
            {
                bool disabled = (i == 0 && !_hasSave);
                bool selected = !_inConfirm && i == _selectedIndex && !disabled;

                if (optionBgs.Length > i && optionBgs[i] != null)
                    optionBgs[i].color = selected ? rowSelectedBg : rowIdleBg;
                if (optionAccents.Length > i && optionAccents[i] != null)
                    optionAccents[i].color = selected ? accentColor : new Color(1f, 1f, 1f, 0f);
                if (optionLabels.Length > i && optionLabels[i] != null)
                    optionLabels[i].color = disabled ? textDisabled : (selected ? textBright : textMuted);
            }

            if (confirmPanel != null) confirmPanel.SetActive(_inConfirm);
            if (_inConfirm)
            {
                if (infoTitleText != null) infoTitleText.text = "NEW GAME";
                if (infoBodyText != null) infoBodyText.text = string.Empty;
                if (confirmPromptText != null)
                    confirmPromptText.text = "Are you sure?\n\nStarting a new game will replace your saved position, time of day, and waypoint.\nYour graphics and audio settings will be kept.";
                if (confirmYesBg != null) confirmYesBg.color = _confirmChoice == 0 ? accentColor : rowIdleBg;
                if (confirmCancelBg != null) confirmCancelBg.color = _confirmChoice == 1 ? rowSelectedBg : rowIdleBg;
                if (keyHintsText != null) keyHintsText.text = "← / →: Choose    •    Enter: Confirm    •    Backspace / Esc: Cancel";
                return;
            }

            if (keyHintsText != null)
                keyHintsText.text = "↑ / ↓: Select    •    Enter: Confirm    •    Mouse: Click";

            switch (_selectedIndex)
            {
                case 0:
                    SetInfo("CONTINUE", _hasSave
                        ? "Resume driving from your last saved position, direction, time of day, and waypoint."
                        : "No save found yet. Start a New Game to begin.");
                    break;
                case 1:
                    SetInfo("NEW GAME", "Start at the city center at 07:00 in Auto Cycle with no active waypoint. Your settings are kept.");
                    break;
                case 2:
                    SetInfo("SETTINGS", "Configure Graphics presets, Audio volume levels, Time of Day, and Road Surface.");
                    break;
                case 3:
                    SetInfo("CONTROLS", "View all Driving, Camera, Car, and Menu keyboard bindings.");
                    break;
                case 4:
                    SetInfo("QUIT", "Exit Overdrive.");
                    break;
            }
        }

        private void SetInfo(string title, string body)
        {
            if (infoTitleText != null) infoTitleText.text = title;
            if (infoBodyText != null) infoBodyText.text = body;
        }

        private void PlayClick()
        {
            if (uiSound != null) uiSound.PlayClick();
        }
    }
}
