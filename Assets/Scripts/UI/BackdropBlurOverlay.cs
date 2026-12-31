using UnityEngine;
using UnityEngine.UI;

namespace Overdrive.UI
{
    /// <summary>
    /// Lightweight frosted blur + ~40% darken backdrop shown behind Settings, Pause Menu, and popups.
    /// Captures and downsamples the screen once on show (zero ongoing GPU cost during driving).
    /// Falls back cleanly to a semi-transparent navy/ink tint if capture is unavailable.
    /// </summary>
    public class BackdropBlurOverlay : MonoBehaviour
    {
        [SerializeField] private RawImage blurredImage;
        [SerializeField] private Image darkenTint;
        [SerializeField] private Color tintColor = new Color(0.075f, 0.118f, 0.243f, 0.44f);
        [SerializeField] private int downsampleSteps = 4;

        private RenderTexture _rtA;
        private RenderTexture _rtB;

        private void Awake()
        {
            if (darkenTint != null) darkenTint.color = tintColor;
            if (blurredImage != null) blurredImage.enabled = false;
        }

        public void Show(bool captureBlur = true)
        {
            gameObject.SetActive(true);
            if (darkenTint != null) darkenTint.color = tintColor;

            if (!captureBlur || blurredImage == null)
            {
                if (blurredImage != null) blurredImage.enabled = false;
                return;
            }

            StartCaptureBlur();
        }

        public void Hide()
        {
            if (blurredImage != null) blurredImage.enabled = false;
            gameObject.SetActive(false);
        }

        private void StartCaptureBlur()
        {
            if (!isActiveAndEnabled) return;
            StopAllCoroutines();
            StartCoroutine(CaptureRoutine());
        }

        private System.Collections.IEnumerator CaptureRoutine()
        {
            // Hide self during capture so we capture the clean scene behind it.
            if (blurredImage != null) blurredImage.enabled = false;
            Color savedTint = darkenTint != null ? darkenTint.color : tintColor;
            if (darkenTint != null) darkenTint.enabled = false;

            yield return new WaitForEndOfFrame();

            int w = Mathf.Max(64, Screen.width / 8);
            int h = Mathf.Max(36, Screen.height / 8);

            EnsureRT(ref _rtA, w, h);
            EnsureRT(ref _rtB, w, h);

            try
            {
                // Capture screen into a temporary full-res RT, then iteratively downsample for soft box/kawase blur
                var fullRT = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(fullRT);

                Graphics.Blit(fullRT, _rtA);
                RenderTexture.ReleaseTemporary(fullRT);

                for (int i = 0; i < Mathf.Clamp(downsampleSteps, 1, 6); i++)
                {
                    int nw = Mathf.Max(24, w >> 1);
                    int nh = Mathf.Max(14, h >> 1);
                    var mid = RenderTexture.GetTemporary(nw, nh, 0, RenderTextureFormat.ARGB32);
                    mid.filterMode = FilterMode.Bilinear;
                    Graphics.Blit(_rtA, mid);
                    Graphics.Blit(mid, _rtB);
                    RenderTexture.ReleaseTemporary(mid);
                    var tmp = _rtA; _rtA = _rtB; _rtB = tmp;
                }

                _rtA.filterMode = FilterMode.Bilinear;
                blurredImage.texture = _rtA;
                blurredImage.color = Color.white;
                blurredImage.enabled = true;
            }
            catch
            {
                blurredImage.enabled = false;
            }

            if (darkenTint != null)
            {
                darkenTint.enabled = true;
                darkenTint.color = savedTint;
            }
        }

        private static void EnsureRT(ref RenderTexture rt, int w, int h)
        {
            if (rt != null && (rt.width != w || rt.height != h))
            {
                rt.Release();
                Destroy(rt);
                rt = null;
            }
            if (rt == null)
            {
                rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                rt.Create();
            }
        }

        private void OnDestroy()
        {
            if (_rtA != null) { _rtA.Release(); Destroy(_rtA); }
            if (_rtB != null) { _rtB.Release(); Destroy(_rtB); }
        }

        public void Bind(RawImage blurImg, Image tintImg)
        {
            blurredImage = blurImg;
            darkenTint = tintImg;
            if (darkenTint != null) darkenTint.color = tintColor;
        }
    }
}
