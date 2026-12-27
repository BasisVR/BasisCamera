using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// The horizon as it lies in the picture, drawn while the camera is a few degrees off level. It takes the
    /// accent colour when the shot is straight, then gets out of the way.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class CameraLevel : MonoBehaviour
    {
        private const float Straight = 0.6f, StillStraight = 1.1f, Furthest = 14f, SteepestAim = 0.85f, LingerSeconds = 0.9f;

        [SerializeField] private CanvasGroup _group;
        [Tooltip("Turns with the horizon.")]
        [SerializeField] private RectTransform _line;
        [SerializeField] private ScreenShape[] _marks = System.Array.Empty<ScreenShape>();

        private float _alpha, _straight, _linger;
        private bool _level = true;

        public bool IsVisible => _alpha > 0f;

        /// <summary>Degrees the camera is rolled away from the nearest quarter turn, so a shot held on its side is levelled too.</summary>
        public static float RollOf(Quaternion rotation)
        {
            float roll = Mathf.Atan2((rotation * Vector3.right).y, (rotation * Vector3.up).y) * Mathf.Rad2Deg;
            return roll - Mathf.Round(roll / 90f) * 90f;
        }
        public void Tick(CameraScreenTheme theme, bool wanted, Quaternion camera, bool mirrored, float deltaTime)
        {
            float roll = RollOf(camera), off = Mathf.Abs(roll);
            bool level = off < (_level ? StillStraight : Straight);
            if (level && !_level)
            {
                _linger = LingerSeconds;
            }
            _level = level;
            _linger -= deltaTime;
            // Pointing nearly straight up or down there is no horizon to line up with.
            bool aimed = Mathf.Abs((camera * Vector3.forward).y) < SteepestAim;
            bool show = wanted && aimed && off < Furthest && (!level || _linger > 0f);

            _alpha = ScreenMotion.Approach(_alpha, show, ScreenMotion.Medium, deltaTime);
            if (_group.alpha != _alpha)
            {
                _group.alpha = _alpha;
            }
            if (_alpha == 0f)
            {
                return;
            }
            _straight = ScreenMotion.Approach(_straight, level, ScreenMotion.Fast, deltaTime);
            _line.localRotation = Quaternion.Euler(0f, 0f, level ? 0f : mirrored ? roll : -roll);
            Color color = Color.Lerp(theme.Text, theme.Accent, _straight);
            for (int Index = 0; Index < _marks.Length; Index++)
            {
                _marks[Index].color = color;
                _marks[Index].Glow = _straight * 0.8f;
            }
        }
    }
}
