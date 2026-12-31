using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overdrive.Input
{
    /// <summary>
    /// Reads player driving input using Unity's New Input System (supports keyboard now, gamepad later).
    /// Produces crisp, smoothed values without noticeable lag.
    /// </summary>
    public class CarInputReader : MonoBehaviour
    {
        [Header("Input Actions Asset (optional — falls back to default bindings if unset)")]
        [SerializeField] private InputActionAsset inputActionsAsset;

        public InputActionAsset InputActionsAsset => inputActionsAsset;

        [Header("Keyboard Smoothing")]
        [SerializeField] private float throttleRiseSpeed = 12f;
        [SerializeField] private float throttleFallSpeed = 15f;
        [SerializeField] private float brakeRiseSpeed = 16f;
        [SerializeField] private float brakeFallSpeed = 18f;

        private InputAction _throttleAction;
        private InputAction _brakeAction;
        private InputAction _steerAction;
        private InputAction _handbrakeAction;
        private InputAction _resetAction;

        // Stub actions reserved for Phase 2 controls so InputActions can be wired cleanly.
        private InputAction _headlightsAction;
        private InputAction _highBeamAction;
        private InputAction _cameraAction;
        private InputAction _mapAction;
        private InputAction _pauseAction;
        private InputAction _hornAction;
        private InputAction _engineToggleAction;
        private InputAction _lookAction;

        public float RawThrottle { get; private set; }
        public float RawBrake { get; private set; }
        public float RawSteer { get; private set; }
        public bool IsUsingGamepadSteering { get; private set; }
        public Vector2 LookDelta { get; private set; }
        public bool IsUsingGamepadLook { get; private set; }

        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        public bool Handbrake { get; private set; }
        public bool HighBeamHeld { get; private set; }
        public bool HornHeld { get; private set; }

        public event Action OnResetPressed;
        public event Action OnHeadlightsToggle;
        public event Action OnCameraToggle;
        public event Action OnMapToggle;
        public event Action OnPauseToggle;
        public event Action OnEngineToggle;

        /// <summary>
        /// When true (e.g., Full Map is open), driving controls and hotkeys like C/R/L/I are suppressed
        /// while Map (M) and Pause (Esc) continue working normally.
        /// </summary>
        public bool GameplayInputBlocked { get; private set; }

        public void SetGameplayBlocked(bool blocked)
        {
            GameplayInputBlocked = blocked;
            if (blocked)
            {
                RawThrottle = 0f;
                RawBrake = 0f;
                RawSteer = 0f;
                Handbrake = false;
                HighBeamHeld = false;
                HornHeld = false;
                LookDelta = Vector2.zero;
                IsUsingGamepadLook = false;
            }
        }

        private bool _ownsRuntimeActions;

        private void Awake()
        {
            SetupActions();
        }

        private void OnEnable()
        {
            EnableAll(true);
        }

        private void OnDisable()
        {
            EnableAll(false);
        }

        private void OnDestroy()
        {
            if (_ownsRuntimeActions)
            {
                _throttleAction?.Dispose();
                _brakeAction?.Dispose();
                _steerAction?.Dispose();
                _handbrakeAction?.Dispose();
                _resetAction?.Dispose();
                _headlightsAction?.Dispose();
                _highBeamAction?.Dispose();
                _cameraAction?.Dispose();
                _mapAction?.Dispose();
                _pauseAction?.Dispose();
                _hornAction?.Dispose();
                _engineToggleAction?.Dispose();
                _lookAction?.Dispose();
            }
        }

        private void SetupActions()
        {
            if (inputActionsAsset != null)
            {
                var map = inputActionsAsset.FindActionMap("Driving", false);
                if (map != null)
                {
                    _throttleAction = map.FindAction("Throttle", false);
                    _brakeAction = map.FindAction("Brake", false);
                    _steerAction = map.FindAction("Steer", false);
                    _handbrakeAction = map.FindAction("Handbrake", false);
                    _resetAction = map.FindAction("Reset", false);
                    _headlightsAction = map.FindAction("Headlights", false);
                    _highBeamAction = map.FindAction("HighBeam", false);
                    _cameraAction = map.FindAction("Camera", false);
                    _mapAction = map.FindAction("Map", false);
                    _pauseAction = map.FindAction("Pause", false);
                    _hornAction = map.FindAction("Horn", false);
                    _engineToggleAction = map.FindAction("EngineToggle", false);
                    _lookAction = map.FindAction("Look", false);
                }
            }

            // Fallback runtime bindings if asset not yet assigned (keeps test scenes functional immediately).
            if (_throttleAction == null)
            {
                _ownsRuntimeActions = true;
                _throttleAction = new InputAction("Throttle", InputActionType.Value);
                _throttleAction.AddBinding("<Keyboard>/w");
                _throttleAction.AddBinding("<Keyboard>/upArrow");
                _throttleAction.AddBinding("<Gamepad>/rightTrigger");

                _brakeAction = new InputAction("Brake", InputActionType.Value);
                _brakeAction.AddBinding("<Keyboard>/s");
                _brakeAction.AddBinding("<Keyboard>/downArrow");
                _brakeAction.AddBinding("<Gamepad>/leftTrigger");

                _steerAction = new InputAction("Steer", InputActionType.Value);
                _steerAction.AddCompositeBinding("1DAxis")
                    .With("Negative", "<Keyboard>/a")
                    .With("Positive", "<Keyboard>/d");
                _steerAction.AddCompositeBinding("1DAxis")
                    .With("Negative", "<Keyboard>/leftArrow")
                    .With("Positive", "<Keyboard>/rightArrow");
                _steerAction.AddBinding("<Gamepad>/leftStick/x");

                _handbrakeAction = new InputAction("Handbrake", InputActionType.Button);
                _handbrakeAction.AddBinding("<Keyboard>/space");
                _handbrakeAction.AddBinding("<Gamepad>/buttonSouth");

                _resetAction = new InputAction("Reset", InputActionType.Button);
                _resetAction.AddBinding("<Keyboard>/r");
                _resetAction.AddBinding("<Gamepad>/select");

                _headlightsAction = new InputAction("Headlights", InputActionType.Button);
                _headlightsAction.AddBinding("<Keyboard>/l");

                _highBeamAction = new InputAction("HighBeam", InputActionType.Button);
                _highBeamAction.AddBinding("<Keyboard>/f");

                _cameraAction = new InputAction("Camera", InputActionType.Button);
                _cameraAction.AddBinding("<Keyboard>/c");

                _mapAction = new InputAction("Map", InputActionType.Button);
                _mapAction.AddBinding("<Keyboard>/m");

                _pauseAction = new InputAction("Pause", InputActionType.Button);
                _pauseAction.AddBinding("<Keyboard>/escape");

                _hornAction = new InputAction("Horn", InputActionType.Button);
                _hornAction.AddBinding("<Keyboard>/h");

                _engineToggleAction = new InputAction("EngineToggle", InputActionType.Button);
                _engineToggleAction.AddBinding("<Keyboard>/i");

                _lookAction = new InputAction("Look", InputActionType.Value, expectedControlType: "Vector2");
                _lookAction.AddBinding("<Mouse>/delta");
                _lookAction.AddBinding("<Gamepad>/rightStick");
            }

            if (_resetAction != null) _resetAction.performed += HandleReset;
            if (_headlightsAction != null) _headlightsAction.performed += HandleHeadlights;
            if (_cameraAction != null) _cameraAction.performed += HandleCamera;
            if (_mapAction != null) _mapAction.performed += HandleMap;
            if (_pauseAction != null) _pauseAction.performed += HandlePause;
            if (_engineToggleAction != null) _engineToggleAction.performed += HandleEngineToggle;
        }

        private void EnableAll(bool enable)
        {
            void Set(InputAction a) { if (a == null) return; if (enable) a.Enable(); else a.Disable(); }
            Set(_throttleAction);
            Set(_brakeAction);
            Set(_steerAction);
            Set(_handbrakeAction);
            Set(_resetAction);
            Set(_headlightsAction);
            Set(_highBeamAction);
            Set(_cameraAction);
            Set(_mapAction);
            Set(_pauseAction);
            Set(_hornAction);
            Set(_engineToggleAction);
            Set(_lookAction);
        }

        private void HandleReset(InputAction.CallbackContext ctx) { if (!GameplayInputBlocked && Time.timeScale > 0f) OnResetPressed?.Invoke(); }
        private void HandleHeadlights(InputAction.CallbackContext ctx) { if (!GameplayInputBlocked && Time.timeScale > 0f) OnHeadlightsToggle?.Invoke(); }
        private void HandleCamera(InputAction.CallbackContext ctx) { if (!GameplayInputBlocked && Time.timeScale > 0f) OnCameraToggle?.Invoke(); }
        private void HandleMap(InputAction.CallbackContext ctx) => OnMapToggle?.Invoke();
        private void HandlePause(InputAction.CallbackContext ctx) => OnPauseToggle?.Invoke();
        private void HandleEngineToggle(InputAction.CallbackContext ctx) { if (!GameplayInputBlocked && Time.timeScale > 0f) OnEngineToggle?.Invoke(); }

        private void Update()
        {
            if (GameplayInputBlocked)
            {
                RawThrottle = 0f;
                RawBrake = 0f;
                RawSteer = 0f;
                IsUsingGamepadSteering = false;
                Handbrake = false;
                HighBeamHeld = false;
                HornHeld = false;
                LookDelta = Vector2.zero;
                IsUsingGamepadLook = false;
                Throttle = 0f;
                Brake = 0f;
                return;
            }

            RawThrottle = _throttleAction != null ? Mathf.Clamp01(_throttleAction.ReadValue<float>()) : 0f;
            RawBrake = _brakeAction != null ? Mathf.Clamp01(_brakeAction.ReadValue<float>()) : 0f;
            RawSteer = _steerAction != null ? Mathf.Clamp(_steerAction.ReadValue<float>(), -1f, 1f) : 0f;
            IsUsingGamepadSteering = _steerAction != null && _steerAction.activeControl != null && _steerAction.activeControl.device is Gamepad;
            Handbrake = _handbrakeAction != null && _handbrakeAction.IsPressed();
            HighBeamHeld = _highBeamAction != null && _highBeamAction.IsPressed();
            HornHeld = _hornAction != null && _hornAction.IsPressed();

            if (Time.timeScale <= 0f || _lookAction == null)
            {
                LookDelta = Vector2.zero;
                IsUsingGamepadLook = false;
            }
            else
            {
                LookDelta = _lookAction.ReadValue<Vector2>();
                IsUsingGamepadLook = _lookAction.activeControl != null && _lookAction.activeControl.device is Gamepad;
            }

            float dt = Time.unscaledDeltaTime;
            float tRate = RawThrottle > Throttle ? throttleRiseSpeed : throttleFallSpeed;
            Throttle = Mathf.MoveTowards(Throttle, RawThrottle, tRate * dt);

            float bRate = RawBrake > Brake ? brakeRiseSpeed : brakeFallSpeed;
            Brake = Mathf.MoveTowards(Brake, RawBrake, bRate * dt);
        }

        public void SetActionsAsset(InputActionAsset asset)
        {
            inputActionsAsset = asset;
        }
    }
}
