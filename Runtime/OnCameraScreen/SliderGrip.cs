using UnityEngine;
using UnityEngine.EventSystems;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Sits beside a slider and knows whether a pointer has hold of it, also when that pointer has long left the screen.</summary>
    public sealed class SliderGrip : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool IsHeld { get; private set; }

        public void OnPointerDown(PointerEventData eventData) => IsHeld = true;
        public void OnPointerUp(PointerEventData eventData) => IsHeld = false;
        private void OnDisable() => IsHeld = false;
    }
}
