using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Asks whether one control goes back to its default: its name, what it is and what it would be. Or whether to remove what it stands for.</summary>
    public sealed class ResetQuestion : MonoBehaviour
    {
        private const float ClosedScale = 0.94f, ButtonWidth = 256f, ButtonGap = 12f;
        private const string ChangeKey = "menu.panel.reset.changed.entry";

        private CanvasGroup _group;
        private TMP_Text _title, _change;
        private FocusableButton _reset, _cancel;
        private CameraSpriteSet _sprites;
        private ScreenSpring _scale = new ScreenSpring(1f);
        private float _alpha, _angle;
        private Action _action;

        public bool IsOpen { get; private set; }
        public string Title => _title.text;
        public string Change => _change.text;
        public FocusableButton ResetButton => _reset;
        public FocusableButton CancelButton => _cancel;

        internal static ResetQuestion Make(RectTransform screen, FocusableButton buttonPrefab, TMP_Text text, CameraScreenTheme theme, CameraSpriteSet sprites)
        {
            GameObject panel = new GameObject("Reset Question", typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup)) { layer = screen.gameObject.layer };
            RectTransform rect = (RectTransform)panel.transform;
            rect.SetParent(screen, false);
            rect.sizeDelta = new Vector2(560f, 268f);
            ScreenShape shape = panel.AddComponent<ScreenShape>();
            shape.Style(34f, 26f, 0.8f, ScreenShape.Fill.Glass);
            theme.Add(shape, CameraScreenTheme.Role.Panel);

            ResetQuestion question = panel.AddComponent<ResetQuestion>();
            question._sprites = sprites;
            question._group = panel.GetComponent<CanvasGroup>();
            question._title = question.Line("Title", text, 84f, 72f, 34f, theme);
            question._change = question.Line("Change", text, 16f, 60f, 42f, theme);
            question._reset = question.Button("Reset", buttonPrefab, -1f);
            question._cancel = question.Button("Cancel", buttonPrefab, 1f);
            Basis.Scripts.UI.BasisExactClick.Mark(question._reset);
            question._reset.onClick.AddListener(question.Accept);
            question._cancel.onClick.AddListener(question.Close);
            panel.SetActive(false);
            return question;
        }
        private TMP_Text Line(string lineName, TMP_Text like, float y, float height, float size, CameraScreenTheme theme)
        {
            TMP_Text line = Instantiate(like, transform);
            line.name = lineName;
            RectTransform rect = line.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.sizeDelta = new Vector2(524f, height);
            rect.anchoredPosition = new Vector2(0f, y);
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
        private FocusableButton Button(string buttonName, FocusableButton prefab, float side)
        {
            FocusableButton button = Instantiate(prefab, transform);
            button.name = buttonName;
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            Vector2 size = new Vector2(ButtonWidth, CameraDrawerLayout.WideHeight);
            button.Widen(size);
            button.Resize(size);
            rect.anchoredPosition = new Vector2(side * (ButtonWidth + ButtonGap) * 0.5f, -74f);
            return button;
        }

        /// <summary>Opens on a control whose value has moved.</summary>
        public bool Ask(ControlDefault control)
        {
            string change = control.Named?.Invoke();
            if (change == null)
            {
                if (control.Named != null || !control.TryDescribe(out string now, out string standard))
                {
                    return false;
                }
                change = string.Format(CultureInfo.InvariantCulture, CameraText.Of(ChangeKey), now, standard);
            }
            _action = control.Reset;
            _title.text = CameraText.Of(control.Label);
            _change.text = change;
            _reset.IsDanger = control.Named != null;
            _reset.ApplyState(new FocusableButtonState { label = CameraText.Of(control.Accept) }, _sprites);
            _cancel.ApplyState(new FocusableButtonState { label = CameraText.Of("ui.cancel") }, _sprites);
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
        }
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
            _reset.Repaint();
            _cancel.Repaint();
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
            _reset.Tick(theme, deltaTime);
            _cancel.Tick(theme, deltaTime);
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
