using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Overdrive.UI
{
    /// <summary>
    /// Full-screen opaque loading screen with a real progress bar, rotating short driving tips,
    /// and a clear error state with a button to return to the Main Menu if loading ever fails.
    /// </summary>
    public class LoadingScreenUI : MonoBehaviour
    {
        [SerializeField] private GameFlowManager gameFlow;
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private CanvasGroup rootCanvasGroup;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text percentText;
        [SerializeField] private TMP_Text tipText;
        [SerializeField] private Image progressFill;

        [Header("Error Fallback")]
        [SerializeField] private GameObject errorGroup;
        [SerializeField] private TMP_Text errorMessageText;
        [SerializeField] private Button errorReturnButton;

        [Header("Tip Rotation")]
        [SerializeField] private float tipIntervalSeconds = 4.0f;

        private static readonly string[] Tips =
        {
            "TIP: Press M to open the full map and right-click to set a road-following waypoint.",
            "TIP: Press C to switch between Chase, Free Orbit, and Interior cockpit cameras.",
            "TIP: Hold F to flash your high beams, or press L to toggle headlights.",
            "TIP: Hold Space for the handbrake when entering tight city corners.",
            "TIP: Press R anytime to reset your car cleanly back onto the nearest road.",
            "TIP: Press Esc to open the pause menu and switch between Day, Night, Dry, or Wet roads.",
            "TIP: Your progress saves automatically every 30 seconds while safely on the road.",
            "TIP: Press F3 to toggle the live FPS and frame-time counter during gameplay."
        };

        private int _tipIndex;
        private float _tipTimer;

        private void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlowManager>();
            if (errorReturnButton != null)
                errorReturnButton.onClick.AddListener(() => gameFlow?.EnterMainMenu(saveFirst: false));
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        public void Show(string title, string status)
        {
            if (rootPanel != null) rootPanel.SetActive(true);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 1f;
            if (errorGroup != null) errorGroup.SetActive(false);

            if (titleText != null) titleText.text = title;
            if (statusText != null) statusText.text = status;
            SetProgress(0f, status);

            _tipIndex = Random.Range(0, Tips.Length);
            _tipTimer = 0f;
            if (tipText != null) tipText.text = Tips[_tipIndex];
        }

        public void SetProgress(float value01, string status)
        {
            float clamped = Mathf.Clamp01(value01);
            if (progressFill != null) progressFill.fillAmount = clamped;
            if (percentText != null) percentText.text = $"{Mathf.RoundToInt(clamped * 100f)}%";
            if (statusText != null && !string.IsNullOrEmpty(status)) statusText.text = status;
        }

        public void ShowError(string message)
        {
            if (rootPanel != null) rootPanel.SetActive(true);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 1f;
            if (statusText != null) statusText.text = "LOADING FAILED";
            if (errorGroup != null) errorGroup.SetActive(true);
            if (errorMessageText != null) errorMessageText.text = message;
        }

        public IEnumerator FadeOutCoroutine(float duration)
        {
            if (rootCanvasGroup == null)
            {
                Hide();
                yield break;
            }
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                rootCanvasGroup.alpha = 1f - Mathf.Clamp01(t / Mathf.Max(0.01f, duration));
                yield return null;
            }
            Hide();
        }

        public void Hide()
        {
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        private void Update()
        {
            if (rootPanel == null || !rootPanel.activeSelf) return;
            if (errorGroup != null && errorGroup.activeSelf) return;

            _tipTimer += Time.unscaledDeltaTime;
            if (_tipTimer >= tipIntervalSeconds)
            {
                _tipTimer = 0f;
                _tipIndex = (_tipIndex + 1) % Tips.Length;
                if (tipText != null) tipText.text = Tips[_tipIndex];
            }
        }
    }
}
