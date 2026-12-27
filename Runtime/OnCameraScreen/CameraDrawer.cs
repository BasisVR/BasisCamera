using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>A panel that slides out from the side of the screen, and is switched off once it has slid away.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class CameraDrawer : MonoBehaviour
    {
        private const float Slide = -70f, ClosedScale = 0.94f;

        [SerializeField] private CanvasGroup _group;

        private ScreenSpring _move;
        private float _alpha;
        private Vector2 _rest;
        private bool _hasRest;

        public bool IsOpen { get; private set; }

        public void SetOpen(bool open)
        {
            RectTransform rect = (RectTransform)transform;
            if (!_hasRest)
            {
                _rest = rect.anchoredPosition;
                _hasRest = true;
            }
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
        private void Apply()
        {
            RectTransform rect = (RectTransform)transform;
            _group.alpha = _alpha;
            rect.anchoredPosition = _rest + new Vector2(Slide * (1f - _move.Value), 0f);
            float scale = Mathf.LerpUnclamped(ClosedScale, 1f, _move.Value);
            rect.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
