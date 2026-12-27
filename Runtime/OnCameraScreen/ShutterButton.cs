using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// The shutter. White for a photo, red for a recording, and while recording the disc closes into the
    /// square that means stop. The ring around it runs down over a countdown or a time limit.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class ShutterButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        private const float DiscSize = 112f, StopSize = 58f, DiscCorner = 56f, StopCorner = 14f, RecordingGlow = 0.8f;

        [SerializeField] private Button _button;
        [SerializeField] private RectTransform _content;
        [SerializeField] private ScreenShape _ringTrack;
        [SerializeField] private ScreenShape _ring;
        [SerializeField] private ScreenShape _disc;
        [SerializeField] private TMP_Text _label;

        private ScreenSpring _scale = new ScreenSpring(1f), _stop = new ScreenSpring(0f);
        private float _records, _press, _enabled = 1f;
        private readonly PointersOver _pointers = new PointersOver();
        private bool _pressed;

        public Button.ButtonClickedEvent onClick => _button.onClick;
        public bool IsHovered => _pointers.Any(gameObject);

        public void OnPointerEnter(PointerEventData eventData) => _pointers.Enter(eventData);
        public void OnPointerExit(PointerEventData eventData) => _pointers.Exit(eventData);
        public void OnPointerDown(PointerEventData eventData) => _pressed = _button.interactable;
        public void OnPointerUp(PointerEventData eventData) => _pressed = false;
        private void OnDisable()
        {
            _pointers.Clear();
            ResetPointer();
        }
        public void ResetPointer()
        {
            _pressed = false;
        }
        /// <summary>A knock felt when the shutter goes off, however it was set off.</summary>
        public void Kick() => _scale.Velocity -= 3.5f;
        public void SetContentRotation(Quaternion rotation) => _content.localRotation = rotation;

        public void Tick(CameraScreenTheme theme, bool records, bool recording, bool usable, float ringFraction, float deltaTime)
        {
            if (_button.interactable != usable)
            {
                _button.interactable = usable;
            }
            _records = ScreenMotion.Approach(_records, records, ScreenMotion.Medium, deltaTime);
            _press = ScreenMotion.Approach(_press, _pressed, ScreenMotion.Fast * 1.6f, deltaTime);
            _enabled = ScreenMotion.Approach(_enabled, usable, ScreenMotion.Medium, deltaTime);
            float stop = _stop.Step(recording ? 1f : 0f, deltaTime, 300f, 24f);
            float scale = _scale.Step(1f + (IsHovered && usable ? 0.05f : 0f), deltaTime);

            Vector3 whole = new Vector3(scale, scale, 1f);
            if (transform.localScale != whole)
            {
                transform.localScale = whole;
            }
            float size = Mathf.LerpUnclamped(DiscSize, StopSize, stop) * (1f - 0.12f * _press);
            _disc.rectTransform.sizeDelta = new Vector2(size, size);
            _disc.Radius = Mathf.Lerp(DiscCorner, StopCorner, stop);
            _disc.Glow = Mathf.Clamp01(stop) * RecordingGlow;
            float alpha = Mathf.Lerp(0.35f, 1f, _enabled);
            _disc.color = ScreenMotion.WithAlpha(Color.Lerp(theme.Text, theme.Danger, _records), alpha);
            _label.color = theme.Panel;

            _ring.Arc = ringFraction;
            _ring.color = Color.Lerp(theme.Accent, theme.Danger, _records);
            _ringTrack.color = ScreenMotion.WithAlpha(theme.Text, Mathf.Lerp(0.9f, 0.25f, ringFraction > 0f ? 1f : 0f) * alpha);
        }
    }
}
