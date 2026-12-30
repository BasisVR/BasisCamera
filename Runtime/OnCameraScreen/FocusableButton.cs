using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>A square button that looks and moves like one on the main menu: half filled under the pointer, solid while pressed, and flat accent colour while it is on.</summary>
    [RequireComponent(typeof(Button))]
    public class FocusableButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        private const float IconAlone = 72f, IconWithLabel = 58f, IconLift = 17f, LabelDrop = -36f, LabelAlone = 44f, LabelWithIcon = 34f, LabelWide = 32f, LeastWide = 18f, WideMargin = 20f, ArrowRoom = 26f, ArrowSide = 15f, ArrowWidth = 4f;
        private const float HoverScale = 1.0125f, PressScale = 0.92f, IconHoverScale = 1.1f, DisabledAlpha = 0.35f, DangerShade = 0.7f, DangerHoverShade = 0.82f, DangerPressedShade = 0.2f;

        [SerializeField] protected Button _button;
        [SerializeField] protected ScreenShape _background;
        [Tooltip("Holds the icon and label. Turns as one while the camera is held on its side, so it has to be square.")]
        [SerializeField] protected RectTransform _content;
        [SerializeField] protected Image _iconElement;
        [SerializeField] protected TMP_Text _labelElement;
        [Tooltip("Off when something else marks the button as on, such as the marker that slides between modes.")]
        [SerializeField] protected bool _fillWhenFocused = true;
        [Tooltip("Off for buttons that already sit on a panel.")]
        [SerializeField] protected bool _showIdleBackground = true;

        private FocusableButtonState _state;
        private ScreenSpring _scale = new ScreenSpring(1f);
        private float _hover, _press, _focus, _enabled = 1f;
        private readonly PointersOver _pointers = new PointersOver();
        private bool _hasState, _settled, _wide, _isDanger;
        private RectTransform _arrow;
        private readonly ScreenShape[] _arrowSides = new ScreenShape[2];

        public Button button => _button;
        public Button.ButtonClickedEvent onClick => _button.onClick;
        public string TooltipText => _state.DisplayName;
        public bool IsHovered => _pointers.Any(gameObject);
        public bool IsPressed { get; private set; }
        public bool FillWhenFocused
        {
            get => _fillWhenFocused;
            set => _fillWhenFocused = value;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _pointers.Enter(eventData);
            _settled = false;
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            _pointers.Exit(eventData);
            _settled = false;
        }
        public void OnPointerDown(PointerEventData eventData)
        {
            IsPressed = _button.interactable;
            _settled = false;
        }
        public void OnPointerUp(PointerEventData eventData)
        {
            IsPressed = false;
            _settled = false;
        }
        private void OnDisable()
        {
            _pointers.Clear();
            ResetPointer();
        }
        /// <summary>Lets go of a press whose release was never reported.</summary>
        public void ResetPointer()
        {
            IsPressed = false;
            _settled = false;
        }

        /// <summary>Applies a state, doing nothing when it is the one already shown. Safe to call every frame.</summary>
        public void ApplyState(in FocusableButtonState state, CameraSpriteSet sprites)
        {
            if (_hasState && _state.Equals(state))
            {
                return;
            }
            _state = state;
            _hasState = true;
            _settled = false;

            Sprite icon = state.sprite;
            if (icon == null && sprites != null)
            {
                sprites.TryGetSprite(state.spriteName, out icon);
            }
            bool hasIcon = icon != null, hasLabel = !string.IsNullOrEmpty(state.label);
            _iconElement.sprite = icon;
            _iconElement.enabled = hasIcon;
            _iconElement.rectTransform.sizeDelta = Vector2.one * (hasLabel ? IconWithLabel : IconAlone);
            _iconElement.rectTransform.anchoredPosition = new Vector2(0f, hasLabel ? IconLift : 0f);
            _labelElement.text = state.label;
            _labelElement.enabled = hasLabel;
            _labelElement.overflowMode = TextOverflowModes.Ellipsis;
            _labelElement.fontSizeMax = _wide ? LabelWide : hasIcon ? LabelWithIcon : LabelAlone;
            _labelElement.rectTransform.anchoredPosition = new Vector2(_arrow != null ? -ArrowRoom * 0.5f / _content.localScale.x : 0f, hasIcon ? LabelDrop : 0f);
        }
        public void SetInteractable(bool interactable)
        {
            if (_button.interactable == interactable)
            {
                return;
            }
            _button.interactable = interactable;
            _settled = false;
        }
        /// <summary>Makes room for words rather than a value. A wide button keeps its text level, as it has no room to turn it.</summary>
        internal void Widen(Vector2 size)
        {
            _wide = true;
            LayoutElement layout = GetComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = size.x;
            layout.minHeight = layout.preferredHeight = size.y;
            SizeLabel(size);
            _labelElement.textWrappingMode = TextWrappingModes.Normal;
            _labelElement.fontSizeMin = LeastWide;
        }
        /// <summary>A size of its own for this place. Unlike <see cref="Widen"/> it does not make room for words.</summary>
        internal void Resize(Vector2 size)
        {
            ((RectTransform)transform).sizeDelta = size;
            if (_wide)
            {
                SizeLabel(size);
            }
        }
        private void SizeLabel(Vector2 size) => _labelElement.rectTransform.sizeDelta = (size - new Vector2(_arrow != null ? WideMargin + ArrowRoom : WideMargin, WideMargin)) / _content.localScale.x;
        /// <summary>Marks a wide button as one that opens a list: an arrow at its end, pointing up while the list is open.</summary>
        internal void ShowArrow(bool open)
        {
            if (_arrow == null)
            {
                GameObject arrow = new GameObject("Arrow", typeof(RectTransform)) { layer = gameObject.layer };
                _arrow = (RectTransform)arrow.transform;
                _arrow.SetParent(transform, false);
                _arrow.anchorMin = _arrow.anchorMax = new Vector2(1f, 0.5f);
                _arrow.anchoredPosition = new Vector2(-ArrowRoom, 0f);
                _arrow.sizeDelta = Vector2.zero;
                for (int Index = 0; Index < _arrowSides.Length; Index++)
                {
                    float side = Index * 2f - 1f;
                    GameObject line = new GameObject("Line", typeof(RectTransform), typeof(CanvasRenderer)) { layer = gameObject.layer };
                    RectTransform rect = (RectTransform)line.transform;
                    rect.SetParent(_arrow, false);
                    rect.sizeDelta = new Vector2(ArrowSide, ArrowWidth);
                    rect.anchoredPosition = new Vector2(side * (ArrowSide - ArrowWidth) * 0.3536f, 0f);
                    rect.localRotation = Quaternion.Euler(0f, 0f, side * 45f);
                    _arrowSides[Index] = line.AddComponent<ScreenShape>();
                    _arrowSides[Index].Style(ArrowWidth * 0.5f, 0f, 0f, ScreenShape.Fill.Plain);
                    _arrowSides[Index].raycastTarget = false;
                }
                _settled = false;
            }
            _arrow.localScale = new Vector3(1f, open ? -1f : 1f, 1f);
        }
        public void SetContentRotation(Quaternion rotation)
        {
            if (!_wide)
            {
                _content.localRotation = rotation;
            }
        }
        public void Repaint() => _settled = false;
        /// <summary>Red, for a button that removes something.</summary>
        internal bool IsDanger
        {
            set
            {
                _isDanger = value;
                Repaint();
            }
        }

        public void Tick(CameraScreenTheme theme, float deltaTime)
        {
            if (_settled)
            {
                return;
            }
            bool interactable = _button.interactable, hovered = IsHovered && interactable;
            _hover = ScreenMotion.Approach(_hover, hovered, ScreenMotion.Fast, deltaTime);
            _press = ScreenMotion.Approach(_press, IsPressed, ScreenMotion.Fast * 1.6f, deltaTime);
            _focus = ScreenMotion.Approach(_focus, _state.isFocused, ScreenMotion.Medium, deltaTime);
            _enabled = ScreenMotion.Approach(_enabled, interactable, ScreenMotion.Medium, deltaTime);
            float target = IsPressed ? PressScale : hovered ? HoverScale : 1f;
            _scale.Step(target, deltaTime);
            transform.localScale = new Vector3(_scale.Value, _scale.Value, 1f);

            Color back = _showIdleBackground ? theme.Button : theme.BarButton;
            back = Color.Lerp(back, _showIdleBackground ? theme.ButtonHover : theme.BarButtonHover, _hover);
            back = Color.Lerp(back, _showIdleBackground ? theme.ButtonPressed : theme.BarButtonPressed, _press);
            back = Color.Lerp(back, _fillWhenFocused ? theme.Accent : theme.BarButton, _focus);
            if (_isDanger)
            {
                back = ScreenMotion.WithAlpha(theme.Danger * (Mathf.Lerp(DangerShade, DangerHoverShade, _hover) - DangerPressedShade * _press), 1f);
            }
            _background.color = back;
            float iconScale = Mathf.Lerp(1f, IconHoverScale, _hover);
            _iconElement.rectTransform.localScale = new Vector3(iconScale, iconScale, 1f);
            Color content = ScreenMotion.WithAlpha(theme.Text, Mathf.Lerp(DisabledAlpha, 1f, _enabled));
            _iconElement.color = content;
            _labelElement.color = content;
            if (_arrow != null)
            {
                _arrowSides[0].color = _arrowSides[1].color = content;
            }

            _settled = _scale.Value == target && _scale.Velocity == 0f && _hover == (hovered ? 1f : 0f) && _press == (IsPressed ? 1f : 0f) && _focus == (_state.isFocused ? 1f : 0f) && _enabled == (interactable ? 1f : 0f);
        }
    }
}
