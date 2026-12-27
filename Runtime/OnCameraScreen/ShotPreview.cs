using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// The photo or video just taken, shrinking from the full picture into the corner, where it rests for a
    /// while. Pressing it places the shot in the world, unless the camera has already done so.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class ShotPreview : MonoBehaviour
    {
        private const float RestSeconds = 6f, AfterPress = 0.7f, StartScale = 3.2f, LeaveSlide = -90f;

        [SerializeField] private CanvasGroup _group;
        [Tooltip("Reaches over the whole picture, so a press anywhere on it counts.")]
        [SerializeField] private FocusableButton _spawnButton;

        private ScreenSpring _arrive = new ScreenSpring(1f);
        private Vector2 _rest;
        private float _left, _alpha;
        private int _shownPercent = -1;
        private bool _hasRest, _wasConverting;
        private string _percent;

        public bool IsVisible => _alpha > 0f;
        public FocusableButton SpawnButton => _spawnButton;

        public void Bind(BasisHandHeldCamera camera) => _spawnButton.onClick.AddListener(() => Press(camera));

        public void Play()
        {
            if (!_hasRest)
            {
                _rest = ((RectTransform)transform).anchoredPosition;
                _hasRest = true;
            }
            _arrive = new ScreenSpring(0f);
            _left = RestSeconds;
            _alpha = 1f;
            Apply(0f);
        }
        private void Press(BasisHandHeldCamera camera)
        {
            if (camera.SpawnLastShot() && !camera.IsConvertingLastShot)
            {
                _left = AfterPress;
            }
        }
        public void Tick(BasisHandHeldCamera camera, CameraScreenTheme theme, CameraSpriteSet sprites, float deltaTime)
        {
            if (_alpha == 0f)
            {
                return;
            }
            bool converting = camera.IsConvertingLastShot, offered = camera.CanSpawnLastShot;
            if (_wasConverting && !converting && !offered)
            {
                _left = AfterPress;
            }
            _wasConverting = converting;
            if (!converting && !(offered && _spawnButton.IsHovered))
            {
                _left -= deltaTime;
            }
            TickButton(camera, theme, sprites, converting, offered, deltaTime);
            _alpha = ScreenMotion.Approach(_alpha, _left > 0f ? 1f : 0f, ScreenMotion.Medium, deltaTime);
            Apply(_arrive.Step(1f, deltaTime, 190f, 24f));
        }
        private void TickButton(BasisHandHeldCamera camera, CameraScreenTheme theme, CameraSpriteSet sprites, bool converting, bool offered, float deltaTime)
        {
            _spawnButton.gameObject.SetActive(converting || offered);
            _spawnButton.SetInteractable(offered);
            _group.blocksRaycasts = _group.interactable = offered && _left > 0f;
            if (converting)
            {
                int percent = Mathf.RoundToInt(camera.LastShotProgress * 100f);
                if (percent != _shownPercent)
                {
                    _shownPercent = percent;
                    _percent = percent + "%";
                }
                _spawnButton.ApplyState(new FocusableButtonState { label = _percent, isFocused = true }, sprites);
            }
            else
            {
                _spawnButton.ApplyState(new FocusableButtonState { labelKey = camera.LastShot == BasisHandHeldCamera.LastShotKind.Photo ? "camera.printPhoto" : null, spriteName = "Action/More" }, sprites);
            }
            _spawnButton.Tick(theme, deltaTime);
        }
        private void Apply(float arrived)
        {
            RectTransform rect = (RectTransform)transform;
            _group.alpha = _alpha;
            if (_alpha == 0f)
            {
                _group.blocksRaycasts = _group.interactable = false;
                _spawnButton.gameObject.SetActive(false);
            }
            float scale = Mathf.LerpUnclamped(StartScale, 1f, arrived);
            rect.localScale = new Vector3(scale, scale, 1f);
            rect.anchoredPosition = _rest + new Vector2(_left > 0f ? 0f : LeaveSlide * (1f - _alpha), 0f);
        }
    }
}
