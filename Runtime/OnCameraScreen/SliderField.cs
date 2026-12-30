using System;
using System.Globalization;
using Basis.BasisUI;
using Basis.Scripts.TransformBinders.BoneControl;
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
        private const float RepeatDelay = 0.4f, RepeatEvery = 0.07f, BesideTrack = 306f, SecondWidth = 116f, SecondFontSize = 28f;

        [field: SerializeField] public TMP_Text label { get; private set; }
        [field: SerializeField] public Slider slider { get; private set; }
        [field: SerializeField] public TMP_InputField input { get; private set; }
        [Tooltip("Holds the name and the number.")]
        [SerializeField] private RectTransform _header;
        [SerializeField] private FocusableButton _less;
        [SerializeField] private FocusableButton _more;
        [SerializeField] private ScreenShape _track;
        [SerializeField] private float _step = 1f;

        /// <summary>Some scripts draw a little past the ends of a line, which the size that fits is not chosen for.</summary>
        private const float CaptionMargin = 1f;
        private float _shownValue = float.NaN, _heldFor;
        private bool _bound, _repeated;
        private SliderGrip _grip;

        /// <summary>What says the slider's value another way, beside the number.</summary>
        internal TMP_InputField second { get; private set; }

        /// <summary>Below this value the two buttons move it in fifths of a step.</summary>
        internal float FineBelow { get; set; } = float.NegativeInfinity;

        /// <summary>A pointer has hold of the slider itself.</summary>
        internal bool IsHeld => _grip != null && _grip.IsHeld;

        public void Configure(string title, float min, float max, float step, bool wholeNumbers)
        {
            label.text = title;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;
            _step = step;
        }
        /// <summary>What it goes back to when its reset is asked for.</summary>
        /// <param name="shown">How the number box writes a value, when that is not the value itself.</param>
        internal ControlDefault SetDefault(string name, Func<float?> standard, Func<float, string> shown = null)
        {
            ControlDefault control = ControlDefault.Slider(name, () => slider.value, standard, value => slider.value = value, shown);
            control.Field = this;
            ResetTarget.Set(this, control);
            return control;
        }
        /// <summary>The track takes what the name, the number and the two buttons leave.</summary>
        internal void SetSize(float width, float height)
        {
            float length = height - BesideTrack;
            RectTransform fillArea = (RectTransform)slider.fillRect.parent, handleArea = (RectTransform)slider.handleRect.parent;
            ((RectTransform)transform).sizeDelta = new Vector2(width, height);
            label.rectTransform.sizeDelta = new Vector2(width, label.rectTransform.sizeDelta.y);
            SetLength((RectTransform)slider.transform, length);
            SetLength((RectTransform)_track.transform, length);
            SetLength(fillArea, length - fillArea.sizeDelta.x);
            SetLength(handleArea, length - handleArea.sizeDelta.x);
        }
        private static void SetLength(RectTransform rect, float length) => rect.sizeDelta = new Vector2(rect.sizeDelta.x, length);
        /// <summary>Hands its parts to a theme, for a slider made while the camera is open.</summary>
        internal void AddTo(CameraScreenTheme theme)
        {
            theme.Add(_track, CameraScreenTheme.Role.Track);
            theme.Add(input.GetComponent<ScreenShape>(), CameraScreenTheme.Role.Track);
            theme.Add(slider.fillRect.GetComponent<ScreenShape>(), CameraScreenTheme.Role.Accent);
            theme.Add(label);
            theme.Add(input.textComponent);
        }
        /// <summary>Puts a second number beside the first, which may be typed with a unit. Its drawer gives the field the room of two sliders.</summary>
        internal TMP_InputField AddSecond(string name, CameraScreenTheme theme)
        {
            RectTransform first = (RectTransform)input.transform;
            second = Instantiate(input, _header);
            second.name = name;
            TMP_SelectionCaret caret = second.GetComponentInChildren<TMP_SelectionCaret>(true);
            if (caret != null)
            {
                // The copy makes its own.
                Destroy(caret.gameObject);
            }
            second.contentType = TMP_InputField.ContentType.Standard;
            second.keyboardType = TouchScreenKeyboardType.NumbersAndPunctuation;
            second.pointSize = SecondFontSize;
            RectTransform rect = (RectTransform)second.transform;
            rect.sizeDelta = new Vector2(SecondWidth, first.sizeDelta.y);
            first.anchoredPosition = new Vector2(-(SecondWidth + CameraDrawerLayout.BlockGap) * 0.5f, 0f);
            rect.anchoredPosition = new Vector2((first.sizeDelta.x + CameraDrawerLayout.BlockGap) * 0.5f, 0f);
            _header.sizeDelta = new Vector2(first.sizeDelta.x + CameraDrawerLayout.BlockGap + SecondWidth, _header.sizeDelta.y);
            theme.Add(second.GetComponent<ScreenShape>(), CameraScreenTheme.Role.Track);
            theme.Add(second.textComponent);
            return second;
        }
        public void Bind(CameraSpriteSet sprites)
        {
            if (_bound)
            {
                return;
            }
            _bound = true;
            label.margin = new Vector4(CaptionMargin, 0f, CaptionMargin, 0f);
            _grip = slider.gameObject.AddComponent<SliderGrip>();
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
            Nudge(amount);
        }
        private void Nudge(float amount)
        {
            bool fine = slider.value < FineBelow || (amount < 0f && slider.value <= FineBelow);
            slider.value += fine ? amount * 0.2f : amount;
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
            ShowStick(CameraStickTarget.BindOf(this));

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
                Nudge(less ? -_step : _step);
            }
        }
        private static readonly Color SignColor = new Color(0.1f, 0.11f, 0.13f);
        private TMP_Text _stick;
        /// <summary>The value itself, which the slider only follows while its drawer is open.</summary>
        internal Func<float> Source { get; set; }
        /// <summary>Whether it can be used now, for a slider that comes and goes.</summary>
        internal Func<bool> CanMove { get; set; }
        /// <summary>The hand whose thumbstick moves it, written on the handle. Empty for none.</summary>
        public string Stick => _stick != null && _stick.enabled ? _stick.text : string.Empty;

        private void ShowStick(BasisJoystickBinding bind)
        {
            if (bind == null)
            {
                if (_stick != null)
                {
                    _stick.enabled = false;
                }
                return;
            }
            if (_stick == null)
            {
                _stick = Instantiate(label, slider.handleRect);
                _stick.name = "Stick";
                RectTransform rect = _stick.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = rect.sizeDelta = Vector2.zero;
                rect.localRotation = Quaternion.identity;
                rect.localScale = Vector3.one;
                _stick.margin = Vector4.zero;
                _stick.alignment = TextAlignmentOptions.Center;
                _stick.enableAutoSizing = false;
                _stick.fontSize = 38f;
                _stick.color = SignColor;
                _stick.raycastTarget = false;
            }
            _stick.text = bind.Role == BasisBoneTrackedRole.LeftHand ? "L" : "R";
            _stick.enabled = true;
        }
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
