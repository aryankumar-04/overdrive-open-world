using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

namespace Overdrive.UI
{
    /// <summary>
    /// Reusable glossy confirmation popup supporting both mouse and keyboard (Esc/Cancel, Enter/Confirm).
    /// Also supports a clean zero-delay "QUITTING..." state with a spinning icon that disables all buttons,
    /// renders one frame, executes the save callback once, and exits cleanly.
    /// </summary>
    public class UIConfirmPopup : MonoBehaviour
    {
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private Button confirmButton;
        [SerializeField] private TMP_Text confirmLabel;
        [SerializeField] private Image confirmIcon;
        [SerializeField] private Sprite spinnerSprite;
        [SerializeField] private Button cancelButton;
        [SerializeField] private TMP_Text cancelLabel;
        [SerializeField] private Button closeButton;

        private Action _onConfirm;
        private Action _onCancel;
        private Sprite _defaultConfirmIcon;
        private bool _isQuitting;
        private int _openedFrame = -1;

        public bool IsOpen => rootPanel != null && rootPanel.activeSelf;

        private void Awake()
        {
            if (confirmIcon == null && confirmButton != null)
                confirmIcon = confirmButton.transform.Find("Visual/Content/Icon")?.GetComponent<Image>();
            if (confirmIcon != null) _defaultConfirmIcon = confirmIcon.sprite;

            if (confirmButton != null) confirmButton.onClick.AddListener(HandleConfirm);
            if (cancelButton != null) cancelButton.onClick.AddListener(HandleCancel);
            if (closeButton != null) closeButton.onClick.AddListener(HandleCancel);
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        public void Open(string title, string message, string confirmText, string cancelText, Action onConfirm, Action onCancel = null)
        {
            _isQuitting = false;
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            _openedFrame = Time.frameCount;

            SetAllButtonsInteractable(true);
            if (confirmIcon != null && _defaultConfirmIcon != null)
            {
                confirmIcon.sprite = _defaultConfirmIcon;
                confirmIcon.rectTransform.localRotation = Quaternion.identity;
            }

            if (titleText != null) titleText.text = title.ToUpperInvariant();
            if (messageText != null) messageText.text = message.ToUpperInvariant();
            if (confirmLabel != null) confirmLabel.text = string.IsNullOrEmpty(confirmText) ? "CONFIRM" : confirmText.ToUpperInvariant();
            if (cancelLabel != null) cancelLabel.text = string.IsNullOrEmpty(cancelText) ? "CANCEL" : cancelText.ToUpperInvariant();

            if (rootPanel != null)
            {
                rootPanel.SetActive(true);
                rootPanel.transform.SetAsLastSibling();
            }

            if (EventSystem.current != null && cancelButton != null)
                EventSystem.current.SetSelectedGameObject(cancelButton.gameObject);
        }

        /// <summary>
        /// Shows spinner + "QUITTING..." on the confirm button, disables all UI buttons,
        /// lets one frame draw, then runs saveAndQuit immediately with zero artificial delay.
        /// </summary>
        public void OpenQuitConfirm(string message, Action saveAndQuit, Action onCancel = null)
        {
            Open("QUIT GAME", message, "QUIT", "CANCEL", onConfirm: null, onCancel: onCancel);
            _onConfirm = () =>
            {
                if (_isQuitting) return;
                StartCoroutine(QuitSequence(saveAndQuit));
            };
        }

        private IEnumerator QuitSequence(Action saveAndQuit)
        {
            _isQuitting = true;

            // Disable every button in the scene so nothing can be double-clicked while quitting
            foreach (var btn in FindObjectsByType<Button>(FindObjectsInactive.Exclude))
                btn.interactable = false;

            if (confirmLabel != null) confirmLabel.text = "QUITTING...";
            if (confirmIcon == null && confirmButton != null)
                confirmIcon = confirmButton.transform.Find("Visual/Content/Icon")?.GetComponent<Image>();
            if (confirmIcon != null && spinnerSprite != null)
            {
                confirmIcon.sprite = spinnerSprite;
                confirmIcon.enabled = true;
                confirmIcon.rectTransform.localRotation = Quaternion.identity;
            }

            // Force canvas rebuild & wait exactly ONE frame so "QUITTING..." + spinner actually draws
            Canvas.ForceUpdateCanvases();
            yield return null;

            saveAndQuit?.Invoke();
        }

        public void Close()
        {
            if (_isQuitting) return;
            _onConfirm = null;
            _onCancel = null;
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        private void Update()
        {
            if (_isQuitting)
            {
                if (confirmIcon != null)
                    confirmIcon.rectTransform.Rotate(0f, 0f, -420f * Time.unscaledDeltaTime);
                return;
            }

            if (!IsOpen || Time.frameCount == _openedFrame) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
                HandleCancel();
        }

        private void HandleConfirm()
        {
            if (_isQuitting) return;
            var cb = _onConfirm;
            // If this is a quit confirm, keep popup visible while QuitSequence draws & saves!
            if (titleText != null && titleText.text == "QUIT GAME")
            {
                _onConfirm = null;
                _onCancel = null;
                cb?.Invoke();
                return;
            }
            Close();
            cb?.Invoke();
        }

        private void HandleCancel()
        {
            if (_isQuitting) return;
            var cb = _onCancel;
            Close();
            cb?.Invoke();
        }

        private void SetAllButtonsInteractable(bool interactable)
        {
            if (confirmButton != null) confirmButton.interactable = interactable;
            if (cancelButton != null) cancelButton.interactable = interactable;
            if (closeButton != null) closeButton.interactable = interactable;
        }

        public void SetSpinnerSprite(Sprite sprite)
        {
            spinnerSprite = sprite;
        }

        public void Bind(GameObject root, TMP_Text title, TMP_Text msg, Button yesBtn, TMP_Text yesLbl, Button noBtn, TMP_Text noLbl, Button closeBtn)
        {
            rootPanel = root;
            titleText = title;
            messageText = msg;
            confirmButton = yesBtn;
            confirmLabel = yesLbl;
            cancelButton = noBtn;
            cancelLabel = noLbl;
            closeButton = closeBtn;
            if (confirmButton != null)
                confirmIcon = confirmButton.transform.Find("Visual/Content/Icon")?.GetComponent<Image>();
        }
    }
}
