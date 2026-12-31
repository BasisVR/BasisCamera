using System.Globalization;
using Basis.BasisUI;
using TMPro;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// What a running video says about itself, in the corner beside the close button: how long it is, what it is written as and the room on the disk, and
    /// under that the pictures that were lost, once there are any. Part of the camera's screen, never of the video.
    /// </summary>
    internal sealed class RecordingSigns
    {
        /// <summary>From the right edge, clear of the buttons there, and from the top.</summary>
        private const float FromRight = 184f, FromTop = 22f, Gap = 14f;
        private static readonly Color Warning = new Color(1f, 0.79f, 0.32f);

        private readonly RectTransform _root;
        private readonly SignBox _facts, _losses;
        private int _seconds = -1, _gigabytes = -1, _lost = -1, _width, _rate;
        private string _written;

        private RecordingSigns(HandheldCameraScreen screen)
        {
            GameObject root = new GameObject("Recording Signs", typeof(RectTransform)) { layer = screen.gameObject.layer };
            _root = (RectTransform)root.transform;
            _root.SetParent(screen.transform, false);
            _root.anchorMin = _root.anchorMax = Vector2.one;
            _facts = new SignBox(screen, _root, "Facts", 3, true, null);
            _losses = new SignBox(screen, _root, "Losses", 2, false, Warning);
            screen.Adopt(_root);
        }

        internal static RecordingSigns Make(HandheldCameraScreen screen) => new RecordingSigns(screen);

        /// <summary>How much of them shows while they change places.</summary>
        internal float Shown { get; set; } = 1f;
        internal SignBox Facts => _facts;
        internal SignBox Losses => _losses;

        internal void Tick(CameraScreenTheme theme, BasisHandHeldCamera camera, bool visible, float deltaTime)
        {
            if (visible)
            {
                Tell(camera);
            }
            _facts.Tick(theme, visible, Shown, deltaTime);
            _losses.Tick(theme, visible && _lost > 0, Shown, deltaTime);
        }

        private void Tell(BasisHandHeldCamera camera)
        {
            if (_seconds != camera.VideoSecondsRecorded)
            {
                _seconds = camera.VideoSecondsRecorded;
                _facts.SetLine(0, BasisVideoMenu.Clock(_seconds));
                long bytes = BasisHandHeldCamera.VideoBytesFree;
                int gigabytes = bytes >= 0 ? BasisVideoMenu.Gigabytes(bytes) : -1;
                if (_gigabytes != gigabytes)
                {
                    _gigabytes = gigabytes;
                    _facts.SetLine(2, gigabytes >= 0 ? BasisLocalization.Get("camera.video.free", gigabytes) : null);
                }
            }
            if (_width != camera.VideoWidthNow || _rate != camera.LastVideoFrameRate || _written != camera.VideoWrittenAs)
            {
                _width = camera.VideoWidthNow;
                _rate = camera.LastVideoFrameRate;
                _written = camera.VideoWrittenAs;
                string size = BasisVideoMenu.SizeName(_width) ?? _width.ToString(CultureInfo.InvariantCulture) + " px";
                _facts.SetLine(1, size + " " + _rate.ToString(CultureInfo.InvariantCulture) + " \u00b7 " + _written);
            }
            if (_lost != camera.VideoFramesLost)
            {
                _lost = camera.VideoFramesLost;
                _losses.SetLine(0, _lost > 0 ? BasisLocalization.Get("camera.video.dropped", _lost) : null);
            }
            _losses.SetLine(1, camera.VideoIsBehind ? BasisLocalization.Get("camera.video.overloaded") : null);
        }

        /// <summary>Always in the same corner of the camera, turned to be read.</summary>
        internal void Place(float angle, bool upright)
        {
            Vector2 facts = _facts.Size, losses = _losses.Size;
            Vector2 size = new Vector2(Mathf.Max(facts.x, losses.x), facts.y + Gap + losses.y);
            Vector2 half = (upright ? new Vector2(size.y, size.x) : size) * 0.5f;
            _root.sizeDelta = size;
            _root.localRotation = Quaternion.Euler(0f, 0f, angle);
            _root.anchoredPosition = new Vector2(-FromRight, -FromTop) - half;
            _facts.Move(new Vector2((size.x - facts.x) * 0.5f, (size.y - facts.y) * 0.5f));
            _losses.Move(new Vector2((size.x - losses.x) * 0.5f, (losses.y - size.y) * 0.5f));
        }

        /// <summary>A few lines on glass, set against its right side.</summary>
        internal sealed class SignBox
        {
            private const float FontSize = 28f, LineHeight = 40f, Side = 22f, Edge = 12f, DotRoom = 30f, DotSize = 18f, PulsesPerSecond = 0.8f;
            private readonly RectTransform _box;
            private readonly CanvasGroup _group;
            private readonly TMP_Text[] _lines;
            private readonly ScreenShape _dot;
            private float _alpha;

            internal SignBox(HandheldCameraScreen screen, RectTransform parent, string name, int lines, bool dot, Color? color)
            {
                GameObject box = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup)) { layer = parent.gameObject.layer };
                _box = (RectTransform)box.transform;
                _box.SetParent(parent, false);
                _group = box.GetComponent<CanvasGroup>();
                _group.alpha = 0f;
                _group.blocksRaycasts = _group.interactable = false;
                ScreenShape shape = box.AddComponent<ScreenShape>();
                shape.Style(22f, 26f, 0.8f, ScreenShape.Fill.Glass);
                shape.raycastTarget = false;
                screen.Theme.Add(shape, CameraScreenTheme.Role.Panel);
                _lines = new TMP_Text[lines];
                for (int Index = 0; Index < lines; Index++)
                {
                    _lines[Index] = screen.MakeText("Line " + Index, _box);
                    _lines[Index].fontSize = FontSize;
                    _lines[Index].alignment = TextAlignmentOptions.Midline;
                    if (color != null)
                    {
                        _lines[Index].color = color.Value;
                    }
                    else
                    {
                        screen.Theme.Add(_lines[Index]);
                    }
                }
                if (dot)
                {
                    GameObject light = new GameObject("Dot", typeof(RectTransform), typeof(CanvasRenderer)) { layer = parent.gameObject.layer };
                    light.transform.SetParent(_box, false);
                    _dot = light.AddComponent<ScreenShape>();
                    _dot.Style(DotSize * 0.5f, 0f, 0f, ScreenShape.Fill.Plain);
                    _dot.raycastTarget = false;
                    _dot.rectTransform.sizeDelta = new Vector2(DotSize, DotSize);
                }
                Fit();
            }

            internal string Line(int index) => _lines[index].text;
            internal bool IsUp => _alpha > 0f;
            internal Vector2 Size { get; private set; }
            internal RectTransform Rect => _box;
            internal void Move(Vector2 to) => _box.anchoredPosition = to;

            internal void SetLine(int index, string text)
            {
                text ??= string.Empty;
                if (_lines[index].text == text)
                {
                    return;
                }
                _lines[index].text = text;
                Fit();
            }

            private void Fit()
            {
                float width = 0f;
                int shown = 0;
                for (int Index = 0; Index < _lines.Length; Index++)
                {
                    if (_lines[Index].text.Length == 0)
                    {
                        continue;
                    }
                    width = Mathf.Max(width, _lines[Index].preferredWidth + (Index == 0 && _dot != null ? DotRoom : 0f));
                    shown++;
                }
                Size = new Vector2(width + 2f * Side, Mathf.Max(1, shown) * LineHeight + 2f * Edge);
                _box.sizeDelta = Size;
                float down = Size.y * 0.5f - Edge - LineHeight * 0.5f;
                for (int Index = 0; Index < _lines.Length; Index++)
                {
                    if (_lines[Index].text.Length == 0)
                    {
                        continue;
                    }
                    float wide = _lines[Index].preferredWidth;
                    _lines[Index].rectTransform.sizeDelta = new Vector2(wide + 4f, LineHeight);
                    _lines[Index].rectTransform.anchoredPosition = new Vector2(Size.x * 0.5f - Side - wide * 0.5f, down);
                    if (Index == 0 && _dot != null)
                    {
                        _dot.rectTransform.anchoredPosition = new Vector2(Size.x * 0.5f - Side - wide - DotRoom * 0.6f, down);
                    }
                    down -= LineHeight;
                }
            }

            internal void Tick(CameraScreenTheme theme, bool visible, float shown, float deltaTime)
            {
                _alpha = ScreenMotion.Approach(_alpha, visible, ScreenMotion.Fast, deltaTime);
                if (_group.alpha != _alpha * shown)
                {
                    _group.alpha = _alpha * shown;
                }
                if (_dot != null && _alpha > 0f)
                {
                    _dot.color = ScreenMotion.WithAlpha(theme.Danger, 0.55f + 0.45f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f * PulsesPerSecond));
                }
            }
        }
    }
}
