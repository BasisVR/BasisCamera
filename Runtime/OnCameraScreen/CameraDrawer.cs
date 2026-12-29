using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>A panel that slides out from the side of the screen, and is switched off once it has slid away.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class CameraDrawer : MonoBehaviour
    {
        private const float Slide = -70f, ClosedScale = 0.94f;

        [SerializeField] private CanvasGroup _group;

        private ScreenSpring _move = new ScreenSpring(1f);
        private float _alpha, _laidOut, _turned, _shown = 1f;
        private Vector2 _rest;
        private bool _hasRest;

        public bool IsOpen { get; private set; }
        /// <summary>Its contents are arranged for a camera held on its side.</summary>
        internal bool IsUpright => Mathf.Abs(_laidOut) == 90f;

        /// <summary>Turns the drawer as a whole for whoever looks at it.</summary>
        /// <param name="laidOut">The angle its contents are arranged for, one of the four quarter turns.</param>
        /// <param name="turned">Where it is on its way there.</param>
        /// <param name="shown">How much of it shows while the arrangement changes.</param>
        internal void Turn(float laidOut, float turned, float shown)
        {
            _laidOut = laidOut;
            _turned = turned;
            _shown = shown;
            Apply();
        }
        internal void Resize(Vector2 size)
        {
            ((RectTransform)transform).sizeDelta = size;
            Apply();
        }
        public void SetOpen(bool open)
        {
            IsOpen = open;
            _group.blocksRaycasts = open;
            if (open && !gameObject.activeSelf)
            {
                _move = new ScreenSpring(0f);
                _alpha = 0f;
                Apply();
                gameObject.SetActive(true);
            }
        }
        public void Tick(float deltaTime)
        {
            if (!gameObject.activeSelf)
            {
                return;
            }
            float target = IsOpen ? 1f : 0f;
            if (_alpha == target && _move.Value == target)
            {
                if (!IsOpen)
                {
                    gameObject.SetActive(false);
                }
                return;
            }
            _alpha = ScreenMotion.Approach(_alpha, target, ScreenMotion.Fast, deltaTime);
            _move.Step(target, deltaTime, 340f, 30f);
            Apply();
            if (!IsOpen && _alpha == 0f)
            {
                gameObject.SetActive(false);
            }
        }
        /// <summary>Whichever way it is turned, its corner on the camera stays beside the tabs.</summary>
        private void Apply()
        {
            RectTransform rect = (RectTransform)transform;
            if (!_hasRest)
            {
                _rest = rect.anchoredPosition;
                _hasRest = true;
            }
            _group.alpha = _alpha * _shown;
            float scale = Mathf.LerpUnclamped(ClosedScale, 1f, _move.Value);
            Quaternion turn = Quaternion.Euler(0f, 0f, _turned);
            Vector2 half = new Vector2(rect.sizeDelta.x, -rect.sizeDelta.y) * (0.5f * scale), onCamera = IsUpright ? new Vector2(-half.y, -half.x) : half;
            rect.anchoredPosition = _rest + new Vector2(Slide * (1f - _move.Value), 0f) + onCamera - (Vector2)(turn * half);
            rect.localRotation = turn;
            rect.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
