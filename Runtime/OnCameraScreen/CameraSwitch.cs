using UnityEngine;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>An on/off switch drawn like the ones in the settings menu, with a knob that slides across.</summary>
    [RequireComponent(typeof(Toggle))]
    public class CameraSwitch : MonoBehaviour
    {
        [SerializeField] private Toggle _toggle;
        [SerializeField] private ScreenShape _background;
        [SerializeField] private ScreenShape _knob;
        [SerializeField] private float _travel = 34f;

        private ScreenSpring _position;
        private float _on;

        public void Tick(CameraScreenTheme theme, float deltaTime)
        {
            float target = _toggle.isOn ? 1f : 0f;
            _on = ScreenMotion.Approach(_on, target, ScreenMotion.Fast, deltaTime);
            float position = _position.Step(target, deltaTime);
            _knob.rectTransform.anchoredPosition = new Vector2(Mathf.LerpUnclamped(-_travel, _travel, position), 0f);
            _knob.color = theme.Text;
            _background.color = Color.Lerp(theme.Track, theme.Accent, _on);
        }
    }
}
