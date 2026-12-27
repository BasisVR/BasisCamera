using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// A tall slider with its name, a number that can be typed into, and buttons that nudge it by one
    /// step for the small changes a pointer held in the air is too shaky for. The slider holds the
    /// value; the number only shows it, because the settings panel and autofocus also move the slider.
    /// </summary>
    public class SliderField : MonoBehaviour
    {
        private const float RepeatDelay = 0.4f, RepeatEvery = 0.07f;

        [field: SerializeField] public TMP_Text label { get; private set; }
        [field: SerializeField] public Slider slider { get; private set; }
        [field: SerializeField] public TMP_InputField input { get; private set; }
        [Tooltip("Holds the name and the number, and turns while the camera is held on its side.")]
        [SerializeField] private RectTransform _header;
        [SerializeField] private FocusableButton _less;
        [SerializeField] private FocusableButton _more;
        [SerializeField] private ScreenShape _track;
        [SerializeField] private float _step = 1f;

        private float _shownValue = float.NaN, _heldFor;
        private bool _bound, _repeated;

        public void Configure(string title, float min, float max, float step, bool wholeNumbers)
        {
            label.text = title;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;
            _step = step;
        }
        /// <summary>Hands its parts to a theme, for a slider made while the camera is open.</summary>
        internal void AddTo(CameraScreenTheme theme)
        {
            theme.Add(_track, CameraScreenTheme.Role.Track);
            theme.Add(input.GetComponent<ScreenShape>(), CameraScreenTheme.Role.Track);
            theme.Add(slider.fillRect.GetComponent<ScreenShape>(), CameraScreenTheme.Role.Accent);
            theme.Add(label);
            theme.Add(input.textComponent);
        }
        public void Bind(CameraSpriteSet sprites)
        {
            if (_bound)
            {
                return;
            }
            _bound = true;
            input.onEndEdit.AddListener(OnTyped);
            _less.onClick.AddListener(() => OnClicked(-_step));
            _more.onClick.AddListener(() => OnClicked(_step));
            _less.ApplyState(new FocusableButtonState { spriteName = "Action/Less" }, sprites);
            _more.ApplyState(new FocusableButtonState { spriteName = "Action/More" }, sprites);
        }
        private void OnTyped(string text)
        {
            if (!input.readOnly && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed) && !float.IsNaN(typed))
            {
                slider.value = typed;
            }
            _shownValue = float.NaN;
        }
        private void OnClicked(float amount)
        {
            // Holding the button has already moved the value, and letting go also counts as a click.
            if (_repeated)
            {
                _repeated = false;
                return;
            }
            slider.value += amount;
        }
        /// <summary>Shows <paramref name="value"/> in the number box, unless it is being typed into or already shows it.</summary>
        public void Show(float value)
        {
            if (value == _shownValue || input.isFocused)
            {
                return;
            }
            _shownValue = value;
            input.SetTextWithoutNotify(value.ToString("0.##", CultureInfo.InvariantCulture));
        }
        public void Tick(CameraScreenTheme theme, float deltaTime)
        {
            _less.SetInteractable(slider.value > slider.minValue);
            _more.SetInteractable(slider.value < slider.maxValue);
            _less.Tick(theme, deltaTime);
            _more.Tick(theme, deltaTime);

            bool less = _less.IsPressed, more = _more.IsPressed;
            if (!less && !more)
            {
                _heldFor = 0f;
                return;
            }
            if (_heldFor == 0f)
            {
                _repeated = false;
            }
            _heldFor += deltaTime;
            if (_heldFor >= RepeatDelay)
            {
                _heldFor -= RepeatEvery;
                _repeated = true;
                slider.value += less ? -_step : _step;
            }
        }
        /// <summary>Only the header turns. A minus sign on its side would read as a bar.</summary>
        public void SetContentRotation(Quaternion rotation) => _header.localRotation = rotation;
        public void ResetPointer()
        {
            _less.ResetPointer();
            _more.ResetPointer();
        }
        public void Repaint()
        {
            _less.Repaint();
            _more.Repaint();
        }

        /// <summary>The object to show or hide for a slider: its whole field when it sits in one, otherwise the slider.</summary>
        public static GameObject RootOf(Slider slider)
        {
            Transform parent = slider.transform.parent;
            return parent != null && parent.TryGetComponent(out SliderField field) ? field.gameObject : slider.gameObject;
        }
    }
}
