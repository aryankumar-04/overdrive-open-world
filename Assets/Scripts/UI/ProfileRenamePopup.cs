using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Overdrive.Settings;

namespace Overdrive.UI
{
    /// <summary>
    /// Small glossy window to rename the player profile (1 to 16 characters, saved immediately).
    /// </summary>
    public class ProfileRenamePopup : MonoBehaviour
    {
        [SerializeField] private PlayerProfileManager profile;
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private TMP_InputField nameInput;
        [SerializeField] private TMP_Text errorText;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button closeButton;

        private Action _onClosed;
        private int _openedFrame = -1;

        public bool IsOpen => rootPanel != null && rootPanel.activeSelf;

        private void Awake()
        {
            if (profile == null) profile = FindAnyObjectByType<PlayerProfileManager>();
            if (nameInput != null)
            {
                nameInput.characterLimit = PlayerProfileManager.MaxNameLength;
                nameInput.onSubmit.AddListener(_ => HandleSave());
            }
            if (saveButton != null) saveButton.onClick.AddListener(HandleSave);
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        public void Open(Action onClosed = null)
        {
            if (profile == null) profile = FindAnyObjectByType<PlayerProfileManager>();
            _onClosed = onClosed;
            _openedFrame = Time.frameCount;

            if (errorText != null) errorText.text = string.Empty;
            if (nameInput != null)
            {
                nameInput.text = profile != null ? profile.PlayerName : PlayerProfileManager.DefaultName;
                nameInput.characterLimit = PlayerProfileManager.MaxNameLength;
            }

            if (rootPanel != null)
            {
                rootPanel.SetActive(true);
                rootPanel.transform.SetAsLastSibling();
            }

            if (nameInput != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(nameInput.gameObject);
                nameInput.ActivateInputField();
                nameInput.Select();
            }
        }

        public void Close()
        {
            var cb = _onClosed;
            _onClosed = null;
            if (rootPanel != null) rootPanel.SetActive(false);
            cb?.Invoke();
        }

        private void Update()
        {
            if (!IsOpen || Time.frameCount == _openedFrame) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) Close();
        }

        private void HandleSave()
        {
            string val = nameInput != null ? nameInput.text : string.Empty;
            if (profile != null && profile.TrySetName(val))
            {
                Close();
            }
            else if (errorText != null)
            {
                errorText.text = "ENTER 1 TO 16 CHARACTERS";
            }
        }

        public void Bind(PlayerProfileManager prof, GameObject root, TMP_InputField input, TMP_Text err, Button save, Button cancel, Button close)
        {
            profile = prof;
            rootPanel = root;
            nameInput = input;
            errorText = err;
            saveButton = save;
            cancelButton = cancel;
            closeButton = close;
        }
    }
}
