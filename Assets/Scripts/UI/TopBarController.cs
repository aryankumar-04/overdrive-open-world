using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Overdrive.Settings;

namespace Overdrive.UI
{
    /// <summary>
    /// Syncs the Main Menu top bar (Profile panel + Currency panel) with PlayerProfileManager.
    /// Animates XP smoothly upward (1.4s ease-out + subtle icon pop) when returning to the Main Menu
    /// with newly earned XP, and remembers the last shown value even after closing the game.
    /// </summary>
    public class TopBarController : MonoBehaviour
    {
        [SerializeField] private PlayerProfileManager profile;
        [SerializeField] private Button profileButton;
        [SerializeField] private TMP_Text playerNameText;
        [SerializeField] private TMP_Text playerIdText;
        [SerializeField] private RectTransform xpIconTransform;
        [SerializeField] private TMP_Text xpText;
        [SerializeField] private TMP_Text diamondsText;
        [SerializeField] private Button xpPlusButton;
        [SerializeField] private Button diamondsPlusButton;
        [SerializeField] private ProfileRenamePopup renamePopup;
        [SerializeField] private ComingSoonToast comingSoonToast;
        [SerializeField] private Button gearButton;

        [Header("XP Count-Up Animation")]
        [SerializeField] private float xpCountDuration = 1.4f;
        [SerializeField] private float xpPopDuration = 0.28f;
        [SerializeField] private float xpPopScale = 1.24f;

        private bool _animatingCount;
        private int _animFromXp;
        private int _animToXp;
        private float _animElapsed;

        private bool _animatingPop;
        private float _popElapsed;
        private Vector3 _xpIconBaseScale = Vector3.one;

        private void Awake()
        {
            if (profile == null) profile = FindAnyObjectByType<PlayerProfileManager>();
            if (xpIconTransform == null && xpText != null && xpText.transform.parent != null)
                xpIconTransform = xpText.transform.parent.Find("XPIcon") as RectTransform;
            if (xpIconTransform != null) _xpIconBaseScale = xpIconTransform.localScale;

            if (profileButton != null)
                profileButton.onClick.AddListener(HandleProfileClicked);
            if (xpPlusButton != null)
                xpPlusButton.onClick.AddListener(HandlePlusClicked);
            if (diamondsPlusButton != null)
                diamondsPlusButton.onClick.AddListener(HandlePlusClicked);
        }

        private void OnEnable()
        {
            if (profile == null) profile = FindAnyObjectByType<PlayerProfileManager>();
            if (profile != null)
            {
                profile.OnProfileChanged -= Refresh;
                profile.OnProfileChanged += Refresh;
            }
            Refresh(allowXpAnimation: false);
        }

        private void OnDisable()
        {
            if (profile != null) profile.OnProfileChanged -= Refresh;
            _animatingCount = false;
            _animatingPop = false;
            if (xpIconTransform != null) xpIconTransform.localScale = _xpIconBaseScale;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_animatingCount)
            {
                _animElapsed += dt;
                float t = Mathf.Clamp01(_animElapsed / Mathf.Max(0.1f, xpCountDuration));
                // Smooth cubic ease-out
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                int shown = Mathf.RoundToInt(Mathf.Lerp(_animFromXp, _animToXp, eased));
                if (xpText != null) xpText.text = PlayerProfileManager.FormatNumber(shown);

                if (t >= 1f)
                {
                    _animatingCount = false;
                    if (xpText != null) xpText.text = PlayerProfileManager.FormatNumber(_animToXp);
                    profile?.MarkXpShown(_animToXp);

                    // Small playful pop on the silver XP hexagon at the end
                    _animatingPop = true;
                    _popElapsed = 0f;
                }
            }

            if (_animatingPop && xpIconTransform != null)
            {
                _popElapsed += dt;
                float p = Mathf.Clamp01(_popElapsed / Mathf.Max(0.05f, xpPopDuration));
                // Smooth up-and-down bump: sin(pi * p)
                float s = 1f + (xpPopScale - 1f) * Mathf.Sin(p * Mathf.PI);
                xpIconTransform.localScale = _xpIconBaseScale * s;
                if (p >= 1f)
                {
                    _animatingPop = false;
                    xpIconTransform.localScale = _xpIconBaseScale;
                }
            }
        }

        public void Refresh() => Refresh(allowXpAnimation: false);

        public void RefreshWithXpAnimation() => Refresh(allowXpAnimation: true);

        public void Refresh(bool allowXpAnimation)
        {
            if (profile == null) profile = FindAnyObjectByType<PlayerProfileManager>();
            if (profile == null) return;

            if (playerNameText != null) playerNameText.text = profile.PlayerName;
            if (playerIdText != null) playerIdText.text = profile.FormattedId;
            if (diamondsText != null) diamondsText.text = "0";

            if (allowXpAnimation && profile.Xp > profile.LastShownXp)
            {
                _animFromXp = profile.LastShownXp;
                _animToXp = profile.Xp;
                _animElapsed = 0f;
                _animatingCount = true;
                _animatingPop = false;
                if (xpIconTransform != null) xpIconTransform.localScale = _xpIconBaseScale;
                if (xpText != null) xpText.text = PlayerProfileManager.FormatNumber(_animFromXp);
            }
            else
            {
                _animatingCount = false;
                _animatingPop = false;
                if (xpIconTransform != null) xpIconTransform.localScale = _xpIconBaseScale;
                if (xpText != null) xpText.text = profile.FormattedXp;
                if (allowXpAnimation && profile.LastShownXp != profile.Xp)
                    profile.MarkXpShown(profile.Xp);
            }
        }

        public void SetGearVisible(bool visible)
        {
            if (gearButton != null) gearButton.gameObject.SetActive(visible);
        }

        public void SetInteractive(bool allowProfileClick, bool allowGearClick)
        {
            if (profileButton != null) profileButton.interactable = allowProfileClick;
            if (xpPlusButton != null) xpPlusButton.interactable = allowProfileClick;
            if (diamondsPlusButton != null) diamondsPlusButton.interactable = allowProfileClick;
            if (gearButton != null) gearButton.interactable = allowGearClick;
        }

        private void HandleProfileClicked()
        {
            if (renamePopup != null) renamePopup.Open();
        }

        private void HandlePlusClicked()
        {
            if (comingSoonToast != null) comingSoonToast.Show("COMING SOON");
        }

        public void Bind(
            PlayerProfileManager prof,
            Button profBtn, TMP_Text nameTxt, TMP_Text idTxt,
            TMP_Text xpTxt, TMP_Text gemTxt,
            Button xpPlus, Button gemPlus,
            ProfileRenamePopup rename, ComingSoonToast toast,
            Button gear = null)
        {
            profile = prof;
            profileButton = profBtn;
            playerNameText = nameTxt;
            playerIdText = idTxt;
            xpText = xpTxt;
            diamondsText = gemTxt;
            xpPlusButton = xpPlus;
            diamondsPlusButton = gemPlus;
            renamePopup = rename;
            comingSoonToast = toast;
            gearButton = gear;
            if (xpTxt != null && xpTxt.transform.parent != null)
                xpIconTransform = xpTxt.transform.parent.Find("XPIcon") as RectTransform;
            Refresh(allowXpAnimation: false);
        }
    }
}
