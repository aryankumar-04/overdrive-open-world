using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Overdrive.UI
{
    /// <summary>
    /// Fires OnBackdropClick ONLY when a left-mouse press starts AND finishes on this backdrop.
    /// Drags that start inside a window, slider, button, or map and end outside never trigger it.
    /// </summary>
    public class BackdropClickHandler : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        public event Action OnBackdropClick;
        private bool _pressedOnSelf;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
            {
                _pressedOnSelf = false;
                return;
            }
            _pressedOnSelf = true;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (!_pressedOnSelf) return;
            _pressedOnSelf = false;
            OnBackdropClick?.Invoke();
        }
    }
}
