using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Overdrive.Input;

namespace Overdrive.UI
{
    /// <summary>
    /// Glossy Controls window displaying real keyboard bindings read from CarInputReader's
    /// InputActionAsset as white rounded keycaps next to each action. Esc/X goes back one level.
    /// </summary>
    public class ControlsWindowUI : MonoBehaviour
    {
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button backButton;
        [SerializeField] private GameObject[] rowObjects = Array.Empty<GameObject>();
        [SerializeField] private TMP_Text[] keycapTexts = Array.Empty<TMP_Text>();
        [SerializeField] private TMP_Text[] actionTexts = Array.Empty<TMP_Text>();

        private Action _onClose;
        private int _openedFrame = -1;

        public bool IsOpen => rootPanel != null && rootPanel.activeSelf;

        private void Awake()
        {
            if (inputReader == null) inputReader = FindAnyObjectByType<CarInputReader>();
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (backButton != null) backButton.onClick.AddListener(Close);
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        public void Open(Action onClose = null)
        {
            if (inputReader == null) inputReader = FindAnyObjectByType<CarInputReader>();
            _onClose = onClose;
            _openedFrame = Time.frameCount;

            PopulateBindings();

            if (rootPanel != null)
            {
                rootPanel.SetActive(true);
                rootPanel.transform.SetAsLastSibling();
            }

            if (EventSystem.current != null && backButton != null)
                EventSystem.current.SetSelectedGameObject(backButton.gameObject);
            else if (EventSystem.current != null && closeButton != null)
                EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
        }

        public void Close()
        {
            var cb = _onClose;
            _onClose = null;
            if (rootPanel != null) rootPanel.SetActive(false);
            cb?.Invoke();
        }

        public void PopulateBindings()
        {
            List<UIControlsBinder.BindingEntry> entries = UIControlsBinder.GetBindings(inputReader);
            for (int i = 0; i < rowObjects.Length; i++)
            {
                bool active = i < entries.Count;
                if (rowObjects[i] != null) rowObjects[i].SetActive(active);
                if (!active) continue;

                if (i < keycapTexts.Length && keycapTexts[i] != null)
                    keycapTexts[i].text = entries[i].Keycaps;
                if (i < actionTexts.Length && actionTexts[i] != null)
                    actionTexts[i].text = entries[i].ActionLabel;
            }
        }

        private void Update()
        {
            if (!IsOpen || Time.frameCount == _openedFrame) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
                Close();
        }

        public void Bind(CarInputReader reader, GameObject root, Button close, Button back, GameObject[] rows, TMP_Text[] keys, TMP_Text[] actions)
        {
            inputReader = reader;
            rootPanel = root;
            closeButton = close;
            backButton = back;
            rowObjects = rows;
            keycapTexts = keys;
            actionTexts = actions;
        }
    }
}
