using System.Collections.Generic;
using Basis.BasisUI.Styling;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Colours for the camera's screen, taken from the menu palette so the two always match, player colours included.</summary>
    public class CameraScreenTheme : BaseUiStyleComponent
    {
        // The menu's own "Highlight On Hover" and "Visible On Hover" button styles.
        private const float ButtonAlpha = 0.749f, PressedShade = 0.75f, BarHoverAlpha = 0.502f;

        [SerializeField] private HandheldCameraScreen _screen;
        [SerializeField] private ScreenShape[] _panels = System.Array.Empty<ScreenShape>();
        [SerializeField] private ScreenShape[] _tracks = System.Array.Empty<ScreenShape>();
        [SerializeField] private ScreenShape[] _accents = System.Array.Empty<ScreenShape>();
        [SerializeField] private TMP_Text[] _texts = System.Array.Empty<TMP_Text>();

        public enum Role { Panel, Track, Accent }
        private readonly List<(ScreenShape shape, Role role)> _addedShapes = new List<(ScreenShape, Role)>();
        private readonly List<TMP_Text> _addedTexts = new List<TMP_Text>();

        public Color Panel { get; private set; }
        public Color Button { get; private set; }
        public Color ButtonHover { get; private set; }
        public Color ButtonPressed { get; private set; }
        public Color BarButton { get; private set; }
        public Color BarButtonHover { get; private set; }
        public Color BarButtonPressed { get; private set; }
        public Color Accent { get; private set; }
        public Color Text { get; private set; }
        public Color Track { get; private set; }
        public Color Danger { get; private set; }

        public override void ApplyActiveStyle()
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            if (palette == null)
            {
                return;
            }
            Panel = Color.Lerp(palette.BlackColor, palette.InputFieldColor, 0.6f);
            Button = ScreenMotion.WithAlpha(palette.ButtonColor, ButtonAlpha);
            ButtonHover = ScreenMotion.WithAlpha(palette.ButtonColor, 1f);
            ButtonPressed = ScreenMotion.WithAlpha(palette.ButtonColor * PressedShade, 1f);
            BarButton = ScreenMotion.WithAlpha(palette.ButtonColor, 0f);
            BarButtonHover = ScreenMotion.WithAlpha(palette.ButtonColor, BarHoverAlpha);
            BarButtonPressed = ScreenMotion.WithAlpha(palette.ButtonColor, 1f);
            Accent = palette.AccentColor;
            Text = palette.FontColor1;
            Track = ScreenMotion.WithAlpha(palette.BlackColor, 0.6f);
            Danger = palette.DangerColor;

            Tint(_panels, Panel);
            Tint(_tracks, Track);
            Tint(_accents, Accent);
            for (int Index = 0; Index < _texts.Length; Index++)
            {
                _texts[Index].color = Text;
            }
            for (int Index = _addedShapes.Count - 1; Index >= 0; Index--)
            {
                (ScreenShape shape, Role role) = _addedShapes[Index];
                if (shape == null)
                {
                    _addedShapes.RemoveAt(Index);
                    continue;
                }
                shape.color = ColorOf(role);
            }
            for (int Index = _addedTexts.Count - 1; Index >= 0; Index--)
            {
                if (_addedTexts[Index] == null)
                {
                    _addedTexts.RemoveAt(Index);
                    continue;
                }
                _addedTexts[Index].color = Text;
            }
            if (_screen != null)
            {
                _screen.Repaint();
            }
        }
        /// <summary>Colours a shape added while the camera is open, now and whenever the menu's colours change.</summary>
        public void Add(ScreenShape shape, Role role)
        {
            _addedShapes.Add((shape, role));
            shape.color = ColorOf(role);
        }
        public void Add(TMP_Text text)
        {
            _addedTexts.Add(text);
            text.color = Text;
        }
        private Color ColorOf(Role role) => role switch
        {
            Role.Track => Track,
            Role.Accent => Accent,
            _ => Panel,
        };
        private static void Tint(ScreenShape[] shapes, Color color)
        {
            for (int Index = 0; Index < shapes.Length; Index++)
            {
                shapes[Index].color = color;
            }
        }
    }
}
