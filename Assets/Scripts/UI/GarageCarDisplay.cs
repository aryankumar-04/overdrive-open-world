using UnityEngine;
using UnityEngine.EventSystems;

namespace Overdrive.UI
{
    /// <summary>
    /// Handles 360-degree horizontal-only mouse drag rotation for the display-only car
    /// on the Main Menu garage screen. Camera stays fixed (no tilt, no zoom).
    /// Rotation speed follows mouse drag speed with a short smooth glide after release.
    /// Placed behind UI buttons and windows so dragging on UI never rotates the car.
    /// </summary>
    public class GarageCarDisplay : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler
    {
        [SerializeField] private Transform carPivot;
        [SerializeField] private Camera renderCamera;
        [SerializeField] private GameObject stageRoot;
        [SerializeField] private float dragSensitivity = 0.38f;
        [SerializeField] private float glideDamping = 7.5f;
        [SerializeField] private float maxAngularSpeed = 720f;
        [SerializeField] private float startYawDegrees = -34f;

        private bool _dragging;
        private bool _dragAllowed = true;
        private float _currentYaw;
        private float _angularVelocity;
        private Canvas _rootCanvas;

        private void Awake()
        {
            _rootCanvas = GetComponentInParent<Canvas>();
            _currentYaw = startYawDegrees;
            _angularVelocity = 0f;
            ApplyYaw();
        }

        private void Update()
        {
            if (_dragging || !_dragAllowed || carPivot == null) return;
            if (Mathf.Abs(_angularVelocity) < 0.5f)
            {
                _angularVelocity = 0f;
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _currentYaw += _angularVelocity * dt;
            _angularVelocity *= Mathf.Exp(-glideDamping * dt);
            ApplyYaw();
        }

        public void SetActive(bool visible, bool dragAllowed)
        {
            _dragAllowed = dragAllowed && visible;
            if (!visible)
            {
                _dragging = false;
                _angularVelocity = 0f;
            }
            if (stageRoot != null && stageRoot.activeSelf != visible) stageRoot.SetActive(visible);
            if (renderCamera != null && renderCamera.enabled != visible) renderCamera.enabled = visible;
            if (visible) ApplyYaw();
        }

        public void SetDragAllowed(bool allowed)
        {
            _dragAllowed = allowed;
            if (!allowed)
            {
                _dragging = false;
                _angularVelocity = 0f;
            }
        }

        public void ResetRotation()
        {
            _currentYaw = startYawDegrees;
            _angularVelocity = 0f;
            ApplyYaw();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!_dragAllowed) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;
            _dragging = true;
            _angularVelocity = 0f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_dragAllowed || !_dragging || carPivot == null) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;

            float scale = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            float deltaYaw = -(eventData.delta.x / scale) * dragSensitivity;
            _currentYaw += deltaYaw;

            float dt = Mathf.Max(0.004f, Time.unscaledDeltaTime);
            float instantVel = Mathf.Clamp(deltaYaw / dt, -maxAngularSpeed, maxAngularSpeed);
            _angularVelocity = Mathf.Lerp(_angularVelocity, instantVel, 0.5f);

            ApplyYaw();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _dragging = false;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _dragging = false;
        }

        private void ApplyYaw()
        {
            if (carPivot != null)
                carPivot.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);
        }

        public void Bind(Transform pivot, Camera cam, GameObject stage, float initialYaw = -34f)
        {
            carPivot = pivot;
            renderCamera = cam;
            stageRoot = stage;
            startYawDegrees = initialYaw;
            _currentYaw = initialYaw;
            _angularVelocity = 0f;
            ApplyYaw();
        }
    }
}
