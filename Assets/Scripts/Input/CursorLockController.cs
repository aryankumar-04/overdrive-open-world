using UnityEngine;
using UnityEngine.InputSystem;
using Overdrive.UI;

namespace Overdrive.Input
{
    /// <summary>
    /// Single authoritative controller for mouse pointer visibility and lock state.
    /// - Hidden & locked in ALL camera views (Chase, Free, Interior) during gameplay.
    /// - Shown & unlocked ONLY when the Esc Pause Menu (or any sub-menu opened from it)
    ///   or the M Full Map is open.
    /// - Re-locks cleanly when returning to gameplay or clicking the Unity Editor Game view.
    /// </summary>
    public class CursorLockController : MonoBehaviour
    {
        [SerializeField] private GtaPauseMenuUI pauseMenu;
        [SerializeField] private FullMapUI fullMap;
        [SerializeField] private GameFlowManager gameFlow;

        public bool IsCursorAllowed =>
            (pauseMenu != null && pauseMenu.IsOpen) ||
            (fullMap != null && fullMap.IsOpen) ||
            (gameFlow != null && gameFlow.CurrentState == GameFlowState.MainMenu);

        private void Awake()
        {
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<GtaPauseMenuUI>();
            if (fullMap == null) fullMap = FindAnyObjectByType<FullMapUI>();
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlowManager>();
        }

        private void Start()
        {
            ApplyCursorState(force: true);
        }

        private void Update()
        {
            // Keep pointer synced every frame; in Editor, clicking Game view re-locks immediately.
            bool clickedGameView = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (!IsCursorAllowed && Application.isFocused)
            {
                if (Cursor.lockState != CursorLockMode.Locked || Cursor.visible || clickedGameView)
                    LockCursor();
            }
            else if (IsCursorAllowed)
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                    UnlockCursor();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                UnlockCursor();
            else
                ApplyCursorState(force: true);
        }

        private void OnApplicationQuit()
        {
            UnlockCursor();
        }

        private void OnDisable()
        {
            UnlockCursor();
        }

        public void ApplyCursorState(bool force = false)
        {
            if (IsCursorAllowed || !Application.isFocused)
                UnlockCursor();
            else
                LockCursor();
        }

        private static void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void BindReferences(GtaPauseMenuUI pause, FullMapUI map, GameFlowManager flow = null)
        {
            pauseMenu = pause;
            fullMap = map;
            if (flow != null) gameFlow = flow;
        }
    }
}
