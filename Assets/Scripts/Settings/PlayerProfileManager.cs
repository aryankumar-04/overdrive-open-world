using System;
using UnityEngine;
using Overdrive.UI;

namespace Overdrive.Settings
{
    /// <summary>
    /// Manages the player's local profile (name + persistent random 5-digit ID),
    /// Diamonds (always 0, no earning system), and real-time driving XP:
    /// - 60 seconds of active driving (including parked in-game) = 1 XP.
    /// - Does NOT count main menu, loading, pause, map, popups, or unfocused window.
    /// - Keeps leftover seconds across sessions and saves every 30s, on pause, Main Menu, and Quit.
    /// - Remembers LastShownXp so Main Menu plays a smooth count-up animation when XP increases.
    /// - Never reset by NEW GAME or Reset Settings.
    /// </summary>
    [DefaultExecutionOrder(-190)]
    public class PlayerProfileManager : MonoBehaviour
    {
        private const string KeyPlayerName = "od_player_name";
        private const string KeyPlayerId = "od_player_id";
        private const string KeyXp = "od_player_xp";
        private const string KeyXpRemainder = "od_player_xp_remainder";
        private const string KeyXpLastShown = "od_player_xp_last_shown";

        /// <summary>Real seconds of active in-game time required to earn 1 XP.</summary>
        public const float SecondsPerXp = 60f;
        private const float AutoSaveIntervalSeconds = 30f;

        public const int MinNameLength = 1;
        public const int MaxNameLength = 16;
        public const string DefaultName = "PLAYER";

        public static PlayerProfileManager Instance { get; private set; }

        public string PlayerName { get; private set; } = DefaultName;
        public int PlayerId { get; private set; } = 10000;
        public int Xp { get; private set; }
        public float XpRemainderSeconds { get; private set; }
        public int LastShownXp { get; private set; }
        public int Diamonds => 0;

        public string FormattedXp => FormatNumber(Xp);
        public string FormattedDiamonds => "0";
        public string FormattedId => $"ID: {PlayerId}";

        public event Action OnProfileChanged;

        private GameFlowManager _gameFlow;
        private GtaPauseMenuUI _pauseMenu;
        private float _saveTimer;
        private bool _dirty;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            _gameFlow = FindAnyObjectByType<GameFlowManager>();
            _pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();
            LoadOrCreate();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnApplicationQuit()
        {
            SaveXp();
        }

        private void Update()
        {
            // Lazy resolve if scene objects initialized after Awake
            if (_gameFlow == null) _gameFlow = FindAnyObjectByType<GameFlowManager>();
            if (_pauseMenu == null) _pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();

            // Count ONLY during active driving (parked in-game counts; menus/loading/pause/map/popups/unfocused do NOT).
            bool playing = _gameFlow != null && _gameFlow.CurrentState == GameFlowState.Playing;
            bool paused = _pauseMenu != null && _pauseMenu.IsOpen;
            if (!playing || paused || !Application.isFocused || Time.timeScale <= 0f) return;

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            // Guard against huge OS hitch spikes while keeping real time accurate
            if (dt > 1.0f) dt = 1.0f;

            XpRemainderSeconds += dt;
            _dirty = true;

            float rate = Mathf.Max(1f, SecondsPerXp);
            if (XpRemainderSeconds >= rate)
            {
                int gained = Mathf.FloorToInt(XpRemainderSeconds / rate);
                XpRemainderSeconds -= gained * rate;
                Xp += gained;
                OnProfileChanged?.Invoke();
            }

            _saveTimer += dt;
            if (_saveTimer >= AutoSaveIntervalSeconds)
            {
                _saveTimer = 0f;
                SaveXp();
            }
        }

        public void LoadOrCreate()
        {
            string savedName = PlayerPrefs.GetString(KeyPlayerName, DefaultName);
            PlayerName = SanitizeName(savedName);

            if (!PlayerPrefs.HasKey(KeyPlayerId))
            {
                PlayerId = UnityEngine.Random.Range(10000, 100000);
                PlayerPrefs.SetInt(KeyPlayerId, PlayerId);
            }
            else
            {
                int id = PlayerPrefs.GetInt(KeyPlayerId, 0);
                if (id < 10000 || id > 99999)
                {
                    id = UnityEngine.Random.Range(10000, 100000);
                    PlayerPrefs.SetInt(KeyPlayerId, id);
                }
                PlayerId = id;
            }

            if (!PlayerPrefs.HasKey(KeyPlayerName))
                PlayerPrefs.SetString(KeyPlayerName, PlayerName);

            // Real XP starts at 0 (no sample value). Leftover seconds persist cleanly.
            Xp = Mathf.Max(0, PlayerPrefs.GetInt(KeyXp, 0));
            XpRemainderSeconds = Mathf.Max(0f, PlayerPrefs.GetFloat(KeyXpRemainder, 0f));
            LastShownXp = Mathf.Clamp(PlayerPrefs.GetInt(KeyXpLastShown, Xp), 0, Xp);
            PlayerPrefs.Save();
        }

        public void SaveXp()
        {
            if (!_dirty && PlayerPrefs.HasKey(KeyXp)) return;
            PlayerPrefs.SetInt(KeyXp, Xp);
            PlayerPrefs.SetFloat(KeyXpRemainder, XpRemainderSeconds);
            PlayerPrefs.Save();
            _saveTimer = 0f;
            _dirty = false;
        }

        public void SaveXpForce()
        {
            PlayerPrefs.SetInt(KeyXp, Xp);
            PlayerPrefs.SetFloat(KeyXpRemainder, XpRemainderSeconds);
            PlayerPrefs.SetInt(KeyXpLastShown, LastShownXp);
            PlayerPrefs.Save();
            _saveTimer = 0f;
            _dirty = false;
        }

        public void MarkXpShown(int shownValue)
        {
            LastShownXp = Mathf.Clamp(shownValue, 0, Xp);
            PlayerPrefs.SetInt(KeyXpLastShown, LastShownXp);
            PlayerPrefs.Save();
        }

        public bool TrySetName(string rawName)
        {
            string cleaned = rawName == null ? string.Empty : rawName.Trim();
            if (cleaned.Length < MinNameLength) return false;
            if (cleaned.Length > MaxNameLength) cleaned = cleaned.Substring(0, MaxNameLength);

            PlayerName = cleaned.ToUpperInvariant();
            PlayerPrefs.SetString(KeyPlayerName, PlayerName);
            PlayerPrefs.Save();
            OnProfileChanged?.Invoke();
            return true;
        }

        public static string FormatNumber(int value)
        {
            if (value < 0) value = 0;
            // Space thousands separator: 0 -> "0", 1250 -> "1 250", 25000 -> "25 000"
            return value.ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');
        }

        public static string SanitizeName(string raw)
        {
            string s = string.IsNullOrWhiteSpace(raw) ? DefaultName : raw.Trim();
            if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength);
            return s.ToUpperInvariant();
        }
    }
}
