using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Overdrive.Audio;

namespace Overdrive.UI
{
    /// <summary>
    /// Adds playful chunky button feedback per DESIGN.md:
    /// - Hover / keyboard focus: scale 1.06, white glow, 0.1s unscaled
    /// - Pressed: scale 0.96, move content down 4 px
    /// - Disabled: 50% opacity + greyed tint
    /// Also triggers the project's button_click.wav cleanly via UISoundPlayer.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class OverdriveUIButton : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler,
        ISelectHandler, IDeselectHandler
    {
        [SerializeField] private RectTransform visualRoot;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private GameObject focusGlow;
        [SerializeField] private Image faceImage;
        [SerializeField] private Sprite normalSprite;
        [SerializeField] private Sprite disabledSprite;
        [SerializeField] private bool playClickSound = true;

        [Header("Motion Tuning (Unscaled)")]
        [SerializeField] private float hoverScale = 1.06f;
        [SerializeField] private float pressedScale = 0.96f;
        [SerializeField] private float pressedDropPx = 4f;
        [SerializeField] private float transitionDuration = 0.1f;
        [SerializeField] private float disabledAlpha = 0.5f;

        private Button _button;
        private UISoundPlayer _uiSound;
        private bool _hovered;
        private bool _selected;
        private bool _pressed;
        private Vector2 _baseAnchoredPos;
        private Vector3 _baseScale = Vector3.one;
        private bool _initialized;

        private void Awake()
        {
            InitIfNeeded();
            if (_button != null && playClickSound)
                _button.onClick.AddListener(HandleClick);
        }

        private void InitIfNeeded()
        {
            if (_initialized) return;
            _initialized = true;
            _button = GetComponent<Button>();
            if (visualRoot == null) visualRoot = transform as RectTransform;
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (visualRoot != null)
            {
                _baseAnchoredPos = visualRoot.anchoredPosition;
                _baseScale = visualRoot.localScale;
            }
            if (faceImage != null && normalSprite == null) normalSprite = faceImage.sprite;
            _uiSound = FindAnyObjectByType<UISoundPlayer>();
        }

        private void OnEnable()
        {
            InitIfNeeded();
            _hovered = false;
            _selected = false;
            _pressed = false;
            ApplyInstantState();
        }

        private void OnDisable()
        {
            if (visualRoot != null && _initialized)
            {
                visualRoot.localScale = _baseScale;
                visualRoot.anchoredPosition = _baseAnchoredPos;
            }
            if (focusGlow != null) focusGlow.SetActive(false);
        }

        private void Update()
        {
            if (!_initialized || visualRoot == null) return;

            bool interactable = _button == null || _button.interactable;
            float speed = transitionDuration > 0.001f ? (1f / transitionDuration) : 100f;
            float dt = Time.unscaledDeltaTime;

            float targetMul = 1f;
            float targetY = _baseAnchoredPos.y;
            bool showGlow = false;

            if (interactable)
            {
                if (_pressed)
                {
                    targetMul = pressedScale;
                    targetY = _baseAnchoredPos.y - pressedDropPx;
                    showGlow = _hovered || _selected;
                }
                else if (_hovered || _selected)
                {
                    targetMul = hoverScale;
                    showGlow = true;
                }
            }

            Vector3 targetScale = _baseScale * targetMul;
            visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, targetScale, Mathf.Clamp01(dt * speed * 1.4f));
            Vector2 pos = visualRoot.anchoredPosition;
            pos.y = Mathf.Lerp(pos.y, targetY, Mathf.Clamp01(dt * speed * 1.8f));
            visualRoot.anchoredPosition = pos;

            if (focusGlow != null && focusGlow.activeSelf != showGlow)
                focusGlow.SetActive(showGlow);

            if (canvasGroup != null)
            {
                float targetAlpha = interactable ? 1f : disabledAlpha;
                if (!Mathf.Approximately(canvasGroup.alpha, targetAlpha))
                    canvasGroup.alpha = targetAlpha;
            }

            if (faceImage != null && normalSprite != null && disabledSprite != null)
            {
                Sprite want = interactable ? normalSprite : disabledSprite;
                if (faceImage.sprite != want) faceImage.sprite = want;
            }
        }

        private void ApplyInstantState()
        {
            bool interactable = _button == null || _button.interactable;
            if (visualRoot != null)
            {
                visualRoot.localScale = _baseScale;
                visualRoot.anchoredPosition = _baseAnchoredPos;
            }
            if (focusGlow != null) focusGlow.SetActive(false);
            if (canvasGroup != null) canvasGroup.alpha = interactable ? 1f : disabledAlpha;
            if (faceImage != null && normalSprite != null && disabledSprite != null)
                faceImage.sprite = interactable ? normalSprite : disabledSprite;
        }

        public void SetForceSelected(bool selected)
        {
            _selected = selected;
        }

        public void OnPointerEnter(PointerEventData eventData) => _hovered = true;
        public void OnPointerExit(PointerEventData eventData) { _hovered = false; _pressed = false; }
        public void OnPointerDown(PointerEventData eventData) { if (_button == null || _button.interactable) _pressed = true; }
        public void OnPointerUp(PointerEventData eventData) => _pressed = false;
        public void OnSelect(BaseEventData eventData) => _selected = true;
        public void OnDeselect(BaseEventData eventData) { _selected = false; _pressed = false; }

        private void HandleClick()
        {
            if (_uiSound == null) _uiSound = FindAnyObjectByType<UISoundPlayer>();
            if (_uiSound != null) _uiSound.PlayClick();
        }
    }
}
