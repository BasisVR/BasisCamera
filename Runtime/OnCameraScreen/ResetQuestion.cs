using System;
using System.Globalization;
using Basis.BasisUI;
using Basis.Scripts.TransformBinders.BoneControl;
using TMPro;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Asks whether one control goes back to its default: its name, what it is and what it would be. Or whether to remove what it stands for. A
    /// slider can also be connected to the thumbstick of the hand that asked, on a second page, and taken off it again.
    /// </summary>
    public sealed class ResetQuestion : MonoBehaviour
    {
        private const float ClosedScale = 0.94f, ButtonWidth = 256f, ButtonGap = 12f, WideWidth = 2f * ButtonWidth + ButtonGap, RowHeight = CameraDrawerLayout.WideHeight + ButtonGap, OneRow = 268f;
        private const string ChangeKey = "menu.panel.reset.changed.entry";

        private CanvasGroup _group;
        /// <summary>What the two step buttons go through, within the range of the menu's own setting.</summary>
        private static readonly float[] SweepSteps = { 0.5f, 1f, 2f, 3f, 4f, 5f, 6f, 8f, 10f, 15f, 20f };

        private TMP_Text _title, _change, _sweepName, _sweepTime;
        private FocusableButton _reset, _cancel, _stick, _direction, _invertButton, _shorter, _longer, _connect, _back;
        private FocusableButton[] _buttons;
        private CameraSpriteSet _sprites;
        private ScreenSpring _scale = new ScreenSpring(1f);
        private float _alpha, _angle;
        private Action _action;
        private SliderField _slider;
        private string _asked;
        private BasisBoneTrackedRole _hand;
        private BasisStickAxis _axis;
        private float _sweep;
        private bool _invert, _canReset;

        public bool IsOpen { get; private set; }
        public string Title => _title.text;
        public string Change => _change.text;
        public FocusableButton ResetButton => _reset;
        public FocusableButton CancelButton => _cancel;
        /// <summary>Connects the slider to a thumbstick, or takes it off the one it is on.</summary>
        public FocusableButton StickButton => _stick;
        public FocusableButton DirectionButton => _direction;
        public FocusableButton InvertButton => _invertButton;
        public FocusableButton ConnectButton => _connect;
        public FocusableButton BackButton => _back;

        internal static ResetQuestion Make(RectTransform screen, FocusableButton buttonPrefab, TMP_Text text, CameraScreenTheme theme, CameraSpriteSet sprites)
        {
            GameObject panel = new GameObject("Reset Question", typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup)) { layer = screen.gameObject.layer };
            RectTransform rect = (RectTransform)panel.transform;
            rect.SetParent(screen, false);
            rect.sizeDelta = new Vector2(560f, OneRow);
            ScreenShape shape = panel.AddComponent<ScreenShape>();
            shape.Style(34f, 26f, 0.8f, ScreenShape.Fill.Glass);
            theme.Add(shape, CameraScreenTheme.Role.Panel);

            ResetQuestion question = panel.AddComponent<ResetQuestion>();
            question._sprites = sprites;
            question._group = panel.GetComponent<CanvasGroup>();
            Vector2 half = new Vector2(ButtonWidth, CameraDrawerLayout.WideHeight), wide = new Vector2(WideWidth, half.y), step = new Vector2(half.y, half.y);
            question._title = question.Line("Title", text, 524f, 72f, 34f, theme);
            question._change = question.Line("Change", text, 524f, 60f, 42f, theme);
            question._sweepName = question.Line("Sweep Name", text, 332f, 34f, 22f, theme);
            question._sweepName.fontSizeMin = 15f;
            question._sweepTime = question.Line("Sweep Time", text, 332f, 46f, 34f, theme);
            question._reset = question.Button("Reset", buttonPrefab, half);
            question._cancel = question.Button("Cancel", buttonPrefab, half);
            question._stick = question.Button("Stick", buttonPrefab, wide);
            question._direction = question.Button("Direction", buttonPrefab, half);
            question._invertButton = question.Button("Invert", buttonPrefab, half);
            question._shorter = question.Button("Shorter", buttonPrefab, step);
            question._longer = question.Button("Longer", buttonPrefab, step);
            question._connect = question.Button("Connect", buttonPrefab, half);
            question._back = question.Button("Back", buttonPrefab, half);
            question._buttons = new[] { question._reset, question._cancel, question._stick, question._direction, question._invertButton, question._shorter, question._longer, question._connect, question._back };
            Basis.Scripts.UI.BasisExactClick.Mark(question._reset);
            question._reset.onClick.AddListener(question.Accept);
            question._cancel.onClick.AddListener(question.Close);
            question._stick.onClick.AddListener(question.PressStick);
            question._direction.onClick.AddListener(question.TurnDirection);
            question._invertButton.onClick.AddListener(question.TurnInvert);
            question._shorter.onClick.AddListener(() => question.StepSweep(-1));
            question._longer.onClick.AddListener(() => question.StepSweep(1));
            question._connect.onClick.AddListener(question.Connect);
            question._back.onClick.AddListener(question.ShowQuestion);
            question._shorter.ApplyState(new FocusableButtonState { spriteName = "Action/Less" }, sprites);
            question._longer.ApplyState(new FocusableButtonState { spriteName = "Action/More" }, sprites);
            question.Arrange(1);
            panel.SetActive(false);
            return question;
        }
        private TMP_Text Line(string lineName, TMP_Text like, float width, float height, float size, CameraScreenTheme theme)
        {
            TMP_Text line = Instantiate(like, transform);
            line.name = lineName;
            RectTransform rect = line.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.sizeDelta = new Vector2(width, height);
            line.alignment = TextAlignmentOptions.Center;
            line.textWrappingMode = TextWrappingModes.Normal;
            line.overflowMode = TextOverflowModes.Ellipsis;
            line.enableAutoSizing = true;
            line.fontSizeMin = 20f;
            line.fontSizeMax = size;
            line.raycastTarget = false;
            theme.Add(line);
            return line;
        }
        private FocusableButton Button(string buttonName, FocusableButton prefab, Vector2 size)
        {
            FocusableButton button = Instantiate(prefab, transform);
            button.name = buttonName;
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            button.Widen(size);
            button.Resize(size);
            return button;
        }

        /// <summary>Opens on a control whose value has moved, and on any slider that has something to do with a thumbstick.</summary>
        /// <param name="hand">Whose thumbstick asked, or null for a mouse.</param>
        public bool Ask(ControlDefault control, BasisBoneTrackedRole? hand = null)
        {
            string change = control.Named?.Invoke();
            bool canReset = true, connected = control.Field != null && CameraStickTarget.BindOf(control.Field) != null;
            if (change == null)
            {
                if (control.Named != null)
                {
                    return false;
                }
                canReset = control.TryDescribe(out string now, out string standard);
                if (now == null || !canReset && !connected && (control.Field == null || hand == null))
                {
                    return false;
                }
                change = canReset ? string.Format(CultureInfo.InvariantCulture, CameraText.Of(ChangeKey), now, standard) : now;
            }
            _action = control.Reset;
            _asked = change;
            _canReset = canReset;
            _slider = connected || hand != null ? control.Field : null;
            _hand = hand ?? BasisBoneTrackedRole.RightHand;
            _title.text = CameraText.Of(control.Label);
            _reset.IsDanger = control.Named != null;
            _reset.ApplyState(new FocusableButtonState { label = CameraText.Of(control.Accept) }, _sprites);
            _cancel.ApplyState(new FocusableButtonState { label = CameraText.Of("ui.cancel") }, _sprites);
            _stick.IsDanger = connected;
            _stick.ApplyState(new FocusableButtonState { label = CameraText.Of(connected ? "ui.joystickBind.disconnect" : "ui.joystickBind.connect") }, _sprites);
            ShowQuestion();
            if (!gameObject.activeSelf)
            {
                _alpha = 0f;
                _scale = new ScreenSpring(ClosedScale);
                Apply();
                transform.SetAsLastSibling();
                gameObject.SetActive(true);
            }
            IsOpen = _group.blocksRaycasts = true;
            return true;
        }
        public void Close()
        {
            IsOpen = _group.blocksRaycasts = false;
            _action = null;
            _slider = null;
        }
        private void ShowQuestion()
        {
            _change.text = _asked;
            _reset.SetInteractable(_canReset);
            ShowPage(false);
        }
        private void PressStick()
        {
            SliderField slider = _slider;
            if (slider == null)
            {
                return;
            }
            if (CameraStickTarget.BindOf(slider) != null)
            {
                Close();
                CameraStickTarget.Disconnect(slider);
                return;
            }
            // The direction that is still free, so that a second slider does not push the first off the stick unasked.
            _axis = BasisPanelJoystickBind.IsTaken(_hand, BasisStickAxis.Vertical) && !BasisPanelJoystickBind.IsTaken(_hand, BasisStickAxis.Horizontal) ? BasisStickAxis.Horizontal : BasisStickAxis.Vertical;
            _invert = false;
            _sweep = BasisSettingsDefaults.JoystickBindSweepSeconds.RawValue;
            _change.text = BasisPanelJoystickBind.StickName(_hand);
            _sweepName.text = CameraText.Of("settings.controls.joystickBind.sweep");
            _connect.ApplyState(new FocusableButtonState { label = CameraText.Of("ui.joystickBind.accept") }, _sprites);
            _back.ApplyState(new FocusableButtonState { label = CameraText.Of("menu.players.back") }, _sprites);
            ShowChoices();
            ShowPage(true);
        }
        private void TurnDirection()
        {
            _axis = _axis == BasisStickAxis.Vertical ? BasisStickAxis.Horizontal : BasisStickAxis.Vertical;
            ShowChoices();
        }
        private void TurnInvert()
        {
            _invert = !_invert;
            ShowChoices();
        }
        /// <summary>To the next step from wherever the setting stands.</summary>
        private void StepSweep(int by)
        {
            float next = by > 0 ? Array.Find(SweepSteps, seconds => seconds > _sweep) : Array.FindLast(SweepSteps, seconds => seconds < _sweep);
            if (next > 0f)
            {
                _sweep = next;
            }
            ShowChoices();
        }
        private void Connect()
        {
            SliderField slider = _slider;
            Close();
            if (slider != null)
            {
                CameraStickTarget.Connect(slider, _hand, _axis, _invert, _sweep);
            }
        }
        private void ShowChoices()
        {
            _direction.ApplyState(new FocusableButtonState { label = Headed("ui.joystickBind.direction", BasisPanelJoystickBind.DirectionName(_axis)) }, _sprites);
            _invertButton.ApplyState(new FocusableButtonState { label = Headed("ui.joystickBind.invert", CameraText.Of(_invert ? "ui.option.on" : "ui.option.off")), isFocused = _invert }, _sprites);
            _sweepTime.text = ControlDefault.Number(_sweep);
            _shorter.SetInteractable(_sweep > SweepSteps[0]);
            _longer.SetInteractable(_sweep < SweepSteps[SweepSteps.Length - 1]);
        }
        private static string Headed(string titleKey, string choice) => "<alpha=#A0>" + CameraText.Of(titleKey) + "\n<alpha=#FF>" + choice;
        private void ShowPage(bool choices)
        {
            Show(_reset, !choices);
            Show(_cancel, !choices);
            Show(_stick, !choices && _slider != null);
            Show(_direction, choices);
            Show(_invertButton, choices);
            Show(_shorter, choices);
            Show(_longer, choices);
            Show(_sweepName, choices);
            Show(_sweepTime, choices);
            Show(_connect, choices);
            Show(_back, choices);
            Arrange(choices ? 3 : _slider != null ? 2 : 1);
        }
        private static void Show(Component part, bool shown)
        {
            if (part.gameObject.activeSelf != shown)
            {
                part.gameObject.SetActive(shown);
            }
        }
        private void Arrange(int rows)
        {
            float height = OneRow + (rows - 1) * RowHeight, top = height * 0.5f, first = top - 208f;
            float beside = (ButtonWidth + ButtonGap) * 0.5f, end = (WideWidth - CameraDrawerLayout.WideHeight) * 0.5f;
            ((RectTransform)transform).sizeDelta = new Vector2(560f, height);
            Place(_title, 0f, top - 50f);
            Place(_change, 0f, top - 118f);
            Place(_reset, -beside, first);
            Place(_cancel, beside, first);
            Place(_direction, -beside, first);
            Place(_invertButton, beside, first);
            Place(_stick, 0f, first - RowHeight);
            Place(_shorter, -end, first - RowHeight);
            Place(_longer, end, first - RowHeight);
            Place(_sweepName, 0f, first - RowHeight + 22f);
            Place(_sweepTime, 0f, first - RowHeight - 16f);
            Place(_connect, -beside, first - 2f * RowHeight);
            Place(_back, beside, first - 2f * RowHeight);
        }
        private static void Place(Component part, float x, float y) => ((RectTransform)part.transform).anchoredPosition = new Vector2(x, y);
        private void Accept()
        {
            Action action = _action;
            Close();
            action?.Invoke();
        }
        internal void SetAngle(float angle)
        {
            if (_angle != angle)
            {
                _angle = angle;
                transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }
        internal void Repaint()
        {
            for (int Index = 0; Index < _buttons.Length; Index++)
            {
                _buttons[Index].Repaint();
            }
        }
        internal void Tick(CameraScreenTheme theme, float deltaTime)
        {
            if (!gameObject.activeSelf)
            {
                return;
            }
            _alpha = ScreenMotion.Approach(_alpha, IsOpen, ScreenMotion.Fast, deltaTime);
            _scale.Step(IsOpen ? 1f : ClosedScale, deltaTime, 340f, 30f);
            Apply();
            for (int Index = 0; Index < _buttons.Length; Index++)
            {
                _buttons[Index].Tick(theme, deltaTime);
            }
            if (!IsOpen && _alpha == 0f)
            {
                gameObject.SetActive(false);
            }
        }
        private void Apply()
        {
            _group.alpha = _alpha;
            transform.localScale = new Vector3(_scale.Value, _scale.Value, 1f);
        }
    }
}
