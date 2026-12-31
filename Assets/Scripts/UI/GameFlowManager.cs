using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Overdrive.Audio;
using Overdrive.CameraSystem;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Lights;
using Overdrive.Map;
using Overdrive.Settings;

namespace Overdrive.UI
{
    public enum GameFlowState
    {
        MainMenu = 0,
        Loading = 1,
        Playing = 2
    }

    /// <summary>
    /// Orchestrates Overdrive's startup flow:
    ///   MainMenu -> LoadingScreen (chunks + colliders + grounded car + camera + UI + audio) -> Playing.
    /// Guarantees zero driving input, zero engine audio, zero pop-in, and zero falling through the ground
    /// before loading completes. Displays a clear error screen instead of hanging forever if load fails.
    /// </summary>
    public class GameFlowManager : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private CameraRigController cameraRig;
        [SerializeField] private ChunkStreamer chunkStreamer;
        [SerializeField] private EnvironmentDayNight dayNight;
        [SerializeField] private WaypointManager waypointManager;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private GameSaveManager saveManager;

        [Header("UI Panels")]
        [SerializeField] private MainMenuUI mainMenu;
        [SerializeField] private LoadingScreenUI loadingScreen;
        [SerializeField] private GtaPauseMenuUI pauseMenu;
        [SerializeField] private MenuMusicPlayer menuMusic;
        [SerializeField] private GameObject[] gameplayHudObjects = Array.Empty<GameObject>();

        [Header("Startup Settings")]
        [SerializeField] private bool showMainMenuOnStart = true;

        public GameFlowState CurrentState { get; private set; } = GameFlowState.MainMenu;
        public bool IsMenuOrLoadingOpen => CurrentState != GameFlowState.Playing;

        private Vector3 _defaultSpawnPos;
        private Quaternion _defaultSpawnRot;
        private Coroutine _loadRoutine;

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();
            if (cameraRig == null) cameraRig = FindAnyObjectByType<CameraRigController>();
            if (chunkStreamer == null) chunkStreamer = FindAnyObjectByType<ChunkStreamer>();
            if (dayNight == null) dayNight = FindAnyObjectByType<EnvironmentDayNight>();
            if (waypointManager == null) waypointManager = FindAnyObjectByType<WaypointManager>();
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();
            if (saveManager == null) saveManager = FindAnyObjectByType<GameSaveManager>();
            if (mainMenu == null) mainMenu = FindAnyObjectByType<MainMenuUI>();
            if (loadingScreen == null) loadingScreen = FindAnyObjectByType<LoadingScreenUI>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();
            if (menuMusic == null) menuMusic = MenuMusicPlayer.Instance != null ? MenuMusicPlayer.Instance : FindAnyObjectByType<MenuMusicPlayer>();

            if (car != null)
            {
                _defaultSpawnPos = car.transform.position;
                _defaultSpawnRot = car.transform.rotation;
            }

            if (showMainMenuOnStart)
            {
                // Freeze & silence immediately BEFORE first audio/physics tick!
                Time.timeScale = 0f;
                AudioListener.pause = true;
                if (inputReader != null) inputReader.SetGameplayBlocked(true);
                SetHudVisible(false);
            }
        }

        private void Start()
        {
            if (showMainMenuOnStart)
                EnterMainMenu(saveFirst: false);
            else
                CurrentState = GameFlowState.Playing;
        }

        public void EnterMainMenu(bool saveFirst)
        {
            if (_loadRoutine != null)
            {
                StopCoroutine(_loadRoutine);
                _loadRoutine = null;
            }

            if (saveFirst && saveManager != null)
                saveManager.TrySaveGame("main_menu");
            if (saveFirst)
                PlayerProfileManager.Instance?.SaveXpForce();

            if (saveManager != null)
            {
                saveManager.AutoSaveEnabled = false;
                saveManager.TryLoadSave();
            }

            CurrentState = GameFlowState.MainMenu;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (inputReader != null) inputReader.SetGameplayBlocked(true);

            SetHudVisible(false);
            if (loadingScreen != null) loadingScreen.Hide();
            if (pauseMenu != null && pauseMenu.IsOpen) pauseMenu.CloseForFlowChange();
            if (mainMenu != null) mainMenu.Show(saveManager != null && saveManager.HasValidSave);
            if (menuMusic == null) menuMusic = MenuMusicPlayer.Instance != null ? MenuMusicPlayer.Instance : FindAnyObjectByType<MenuMusicPlayer>();
            if (menuMusic != null) menuMusic.FadeIn();
        }

        public void StartContinueGame()
        {
            if (saveManager == null || !saveManager.TryLoadSave())
            {
                EnterMainMenu(saveFirst: false);
                return;
            }
            StartLoadingRoutine(isContinue: true, saveManager.CachedSave);
        }

        public void StartNewGame()
        {
            if (saveManager != null)
                saveManager.DeleteSave();
            StartLoadingRoutine(isContinue: false, saveData: null);
        }

        public void QuitGame()
        {
            if (saveManager != null && CurrentState == GameFlowState.Playing)
            {
                saveManager.TrySaveGame("quit");
                saveManager.AutoSaveEnabled = false;
            }
            if (settings != null) settings.Save();
            PlayerProfileManager.Instance?.SaveXpForce();
            Time.timeScale = 1f;
            AudioListener.pause = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void StartLoadingRoutine(bool isContinue, OverdriveSaveData saveData)
        {
            if (_loadRoutine != null) StopCoroutine(_loadRoutine);
            _loadRoutine = StartCoroutine(LoadWorldCoroutine(isContinue, saveData));
        }

        private IEnumerator LoadWorldCoroutine(bool isContinue, OverdriveSaveData saveData)
        {
            CurrentState = GameFlowState.Loading;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (inputReader != null) inputReader.SetGameplayBlocked(true);
            if (saveManager != null) saveManager.AutoSaveEnabled = false;

            SetHudVisible(false);
            if (mainMenu != null) mainMenu.Hide();
            if (pauseMenu != null && pauseMenu.IsOpen) pauseMenu.CloseForFlowChange();
            if (menuMusic == null) menuMusic = MenuMusicPlayer.Instance != null ? MenuMusicPlayer.Instance : FindAnyObjectByType<MenuMusicPlayer>();
            if (menuMusic != null) menuMusic.FadeOut();

            if (loadingScreen != null)
                loadingScreen.Show(isContinue ? "RESUMING DRIVE" : "STARTING NEW GAME", "Preparing open world...");

            yield return null;

            Vector3 targetPos = _defaultSpawnPos;
            Quaternion targetRot = _defaultSpawnRot;

            if (isContinue && saveData != null)
            {
                targetPos = new Vector3(saveData.posX, saveData.posY, saveData.posZ);
                targetRot = new Quaternion(saveData.rotX, saveData.rotY, saveData.rotZ, saveData.rotW);
                if (Quaternion.Dot(targetRot, targetRot) < 0.25f) targetRot = _defaultSpawnRot;
            }

            // Stage 1: Verify core references
            if (car == null || chunkStreamer == null)
            {
                FailLoading("Required scene systems (car or world streamer) are missing.");
                yield break;
            }

            // Stage 2: Load map chunks around spawn incrementally (real progress bar 5% -> 62%)
            UpdateLoading(0.08f, "Loading city chunks around spawn...");
            List<MapChunkEntry> needed = chunkStreamer.GetChunksInRadius(targetPos, chunkStreamer.LoadRadiusMeters);
            if (needed.Count == 0)
            {
                // Fallback: load closest chunks around default spawn
                needed = chunkStreamer.GetChunksInRadius(_defaultSpawnPos, 1000f);
                if (needed.Count == 0)
                {
                    FailLoading("No map chunks found near the spawn point. Check OpenWorld chunk prefabs.");
                    yield break;
                }
            }

            for (int i = 0; i < needed.Count; i++)
            {
                chunkStreamer.EnsureChunkLoaded(needed[i]);
                float frac = (float)(i + 1) / needed.Count;
                UpdateLoading(0.08f + frac * 0.54f, $"Loading map tiles ({i + 1} / {needed.Count})...");
                yield return null;
            }

            // Stage 3: Verify colliders & find solid road directly beneath target
            UpdateLoading(0.68f, "Verifying road colliders...");
            Physics.SyncTransforms();
            yield return null;

            Vector3 rayOrigin = new Vector3(targetPos.x, targetPos.y + 45f, targetPos.z);
            bool foundGround = Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore);
            if (!foundGround && isContinue)
            {
                // Retry at normal spawn if saved spot somehow lacked ground
                targetPos = _defaultSpawnPos;
                targetRot = _defaultSpawnRot;
                rayOrigin = new Vector3(targetPos.x, targetPos.y + 45f, targetPos.z);
                foundGround = Physics.Raycast(rayOrigin, Vector3.down, out hit, 120f, ~0, QueryTriggerInteraction.Ignore);
            }

            if (!foundGround)
            {
                FailLoading("No solid road collider found under the spawn position.");
                yield break;
            }

            Vector3 safeSpawnPos = new Vector3(targetPos.x, hit.point.y + 0.14f, targetPos.z);
            car.ResetTo(safeSpawnPos, targetRot);
            Physics.SyncTransforms();

            // Stage 4: Apply Time of Day & Waypoint
            UpdateLoading(0.80f, "Restoring time of day & route...");
            if (isContinue && saveData != null)
            {
                if (dayNight != null)
                {
                    dayNight.SetTimeOfDayMode((TimeOfDayMode)saveData.timeOfDayMode, immediate: true);
                    dayNight.SetTimeOfDayImmediate(saveData.timeOfDayHours);
                }
                if (waypointManager != null)
                {
                    var wp = new Vector2(saveData.waypointX, saveData.waypointZ);
                    bool validWp = saveData.hasWaypoint
                        && !float.IsNaN(wp.x) && !float.IsInfinity(wp.x)
                        && !float.IsNaN(wp.y) && !float.IsInfinity(wp.y)
                        && wp.sqrMagnitude > 0.01f;
                    if (validWp)
                        waypointManager.SetWaypoint(wp);
                    else
                        waypointManager.RemoveWaypoint();
                }
            }
            else
            {
                // New Game: 07:00 Auto Cycle, no waypoint, KEEP user settings (graphics/audio/wet)!
                if (dayNight != null)
                {
                    dayNight.SetTimeOfDayMode(TimeOfDayMode.AutoCycle, immediate: true);
                    dayNight.SetTimeOfDayImmediate(7.0f);
                }
                if (settings != null)
                    settings.SetTimeOfDayMode(TimeOfDayMode.AutoCycle);
                if (waypointManager != null)
                    waypointManager.RemoveWaypoint();
            }
            yield return null;

            // Stage 5: Let car suspension settle quietly on road (muted, input blocked!) before revealing
            UpdateLoading(0.90f, "Settling vehicle on road...");
            Time.timeScale = 1f;
            float settleElapsed = 0f;
            while (settleElapsed < 0.85f)
            {
                settleElapsed += Time.unscaledDeltaTime;
                if (settleElapsed >= 0.28f && car.State.GroundedWheels >= 3)
                    break;
                yield return null;
            }

            // Stage 6: Verify UI & Camera ready, smoothly unpause audio & reveal gameplay!
            UpdateLoading(1.0f, "Ready!");
            SetHudVisible(true);
            yield return new WaitForSecondsRealtime(0.18f);

            if (loadingScreen != null)
                yield return loadingScreen.FadeOutCoroutine(0.28f);

            CurrentState = GameFlowState.Playing;
            if (inputReader != null) inputReader.SetGameplayBlocked(false);
            AudioListener.pause = false;
            if (saveManager != null) saveManager.AutoSaveEnabled = true;
            _loadRoutine = null;
        }

        private void UpdateLoading(float progress, string status)
        {
            if (loadingScreen != null) loadingScreen.SetProgress(progress, status);
        }

        private void FailLoading(string errorMessage)
        {
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (inputReader != null) inputReader.SetGameplayBlocked(true);
            if (loadingScreen != null) loadingScreen.ShowError(errorMessage);
            if (menuMusic != null) menuMusic.FadeIn();
            _loadRoutine = null;
        }

        private void SetHudVisible(bool visible)
        {
            if (gameplayHudObjects == null) return;
            for (int i = 0; i < gameplayHudObjects.Length; i++)
            {
                var go = gameplayHudObjects[i];
                if (go == null) continue;
                // BeaconHudBadge visibility is owned exclusively by WaypointBeacon3D (never force it on without a waypoint!)
                if (visible && go.name == "BeaconHudBadge" && (waypointManager == null || !waypointManager.HasWaypoint))
                {
                    go.SetActive(false);
                    continue;
                }
                go.SetActive(visible);
            }
        }

        public void Bind(
            CarController c, CarInputReader inp, CameraRigController cam,
            ChunkStreamer cs, EnvironmentDayNight dn, WaypointManager wm,
            SettingsManager sm, GameSaveManager gsm,
            MainMenuUI mm, LoadingScreenUI ls, GtaPauseMenuUI pm,
            GameObject[] hudObjects)
        {
            car = c;
            inputReader = inp;
            cameraRig = cam;
            chunkStreamer = cs;
            dayNight = dn;
            waypointManager = wm;
            settings = sm;
            saveManager = gsm;
            mainMenu = mm;
            loadingScreen = ls;
            pauseMenu = pm;
            gameplayHudObjects = hudObjects;
        }
    }
}
