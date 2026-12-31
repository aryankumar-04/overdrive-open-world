using UnityEngine;
using TMPro;

namespace Overdrive.UI
{
    /// <summary>
    /// Short unscaled toast banner used for "COMING SOON" when clicking XP/Diamond plus buttons.
    /// </summary>
    public class ComingSoonToast : MonoBehaviour
    {
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private float holdSeconds = 1.4f;
        [SerializeField] private float fadeSeconds = 0.3f;

        private float _timer;
        private bool _showing;

        private void Awake()
        {
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        public void Show(string message = "COMING SOON")
        {
            if (messageText != null) messageText.text = message.ToUpperInvariant();
            if (rootPanel != null)
            {
                rootPanel.SetActive(true);
                rootPanel.transform.SetAsLastSibling();
            }
            if (canvasGroup != null) canvasGroup.alpha = 1f;
            _timer = 0f;
            _showing = true;
        }

        private void Update()
        {
            if (!_showing) return;
            _timer += Time.unscaledDeltaTime;
            if (_timer <= holdSeconds) return;

            float t = (_timer - holdSeconds) / Mathf.Max(0.05f, fadeSeconds);
            if (canvasGroup != null) canvasGroup.alpha = 1f - Mathf.Clamp01(t);

            if (t >= 1f)
            {
                _showing = false;
                if (rootPanel != null) rootPanel.SetActive(false);
            }
        }

        public void Bind(GameObject root, CanvasGroup cg, TMP_Text msg)
        {
            rootPanel = root;
            canvasGroup = cg;
            messageText = msg;
        }
    }
}
