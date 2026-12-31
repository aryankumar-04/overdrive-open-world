using UnityEngine;

namespace Overdrive.UI
{
    /// <summary>
    /// Plays the DESIGN.md window open animation: scale 0.9 -> 1.0 in 0.2s with a subtle bounce (unscaled).
    /// </summary>
    public class WindowBounceAnimator : MonoBehaviour
    {
        [SerializeField] private float startScale = 0.9f;
        [SerializeField] private float duration = 0.2f;

        private float _elapsed;
        private bool _animating;
        private Vector3 _baseScale = Vector3.one;

        private void Awake()
        {
            _baseScale = transform.localScale;
        }

        private void OnEnable()
        {
            _elapsed = 0f;
            _animating = true;
            transform.localScale = _baseScale * startScale;
        }

        private void Update()
        {
            if (!_animating) return;
            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.01f, duration));
            // Back-out ease for a gentle playful bounce
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            float eased = 1f + c3 * u * u * u + c1 * u * u;
            float s = Mathf.LerpUnclamped(startScale, 1f, eased);
            transform.localScale = _baseScale * s;

            if (t >= 1f)
            {
                transform.localScale = _baseScale;
                _animating = false;
            }
        }
    }
}
