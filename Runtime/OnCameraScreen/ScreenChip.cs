using TMPro;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>A small rounded label that sizes itself to its text and eases to its new width.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class ScreenChip : MonoBehaviour
    {
        private const float Padding = 22f, DotSpace = 28f;

        [SerializeField] private CanvasGroup _group;
        [SerializeField] private TMP_Text _label;
        [Tooltip("Optional. Pulses while something is being recorded.")]
        [SerializeField] private ScreenShape _dot;

        private ScreenSpring _width, _scale = new ScreenSpring(1f);
        private float _alpha, _dotSpace;

        public TMP_Text Label => _label;
        /// <summary>How much of it shows while it changes places.</summary>
        internal float Shown { get; set; } = 1f;
        public float Width { get; private set; }
        public float Height => ((RectTransform)transform).rect.height;

        public void SetText(string text)
        {
            _label.text = text;
            Measure();
        }
        public void Measure() => Width = _label.preferredWidth + Padding * 2f;
        public void Pop() => _scale.Velocity += 2.2f;
        /// <summary>Goes straight to the measured width, for a chip that is not on screen yet.</summary>
        public void Snap() => _width = new ScreenSpring(Width);

        public void Tick(CameraScreenTheme theme, bool visible, bool recording, float deltaTime)
        {
            _alpha = ScreenMotion.Approach(_alpha, visible, ScreenMotion.Fast, deltaTime);
            if (_group.alpha != _alpha * Shown)
            {
                _group.alpha = _alpha * Shown;
            }
            if (_alpha == 0f)
            {
                return;
            }
            _dotSpace = ScreenMotion.Approach(_dotSpace, _dot != null && recording ? DotSpace : 0f, ScreenMotion.Medium, deltaTime);
            RectTransform rect = (RectTransform)transform;
            float width = _width.Step(Width + _dotSpace, deltaTime, 380f, 32f), scale = _scale.Step(1f, deltaTime);
            if (rect.sizeDelta.x != width)
            {
                rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
            }
            rect.localScale = new Vector3(scale, scale, 1f);
            _label.rectTransform.anchoredPosition = new Vector2(_dotSpace * 0.5f, 0f);
            if (_dot == null)
            {
                return;
            }
            float pulse = 0.55f + 0.45f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f * 0.8f);
            _dot.enabled = _dotSpace > 1f;
            _dot.color = ScreenMotion.WithAlpha(theme.Danger, pulse * _dotSpace / DotSpace);
        }
    }
}
