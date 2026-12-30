using System;
using System.Globalization;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What a control of the camera's screen goes back to when its reset is asked for.</summary>
    public sealed class ControlDefault
    {
        /// <summary>A localization key, or the text itself.</summary>
        public readonly string Label;
        /// <summary>The value as it is shown.</summary>
        public readonly Func<string> Now;
        /// <summary>The default as it is shown, or null while there is none.</summary>
        public readonly Func<string> Standard;
        public readonly Action Reset;
        /// <summary>For a control that is taken away instead: what the question names, or null while there is nothing to ask.</summary>
        public readonly Func<string> Named;
        public readonly string Accept = "ui.reset";
        /// <summary>The slider it belongs to, which a thumbstick can move.</summary>
        internal SliderField Field { get; set; }

        private ControlDefault(string label, Func<string> named, string accept, Action action)
        {
            Label = label;
            Named = named;
            Accept = accept;
            Reset = action;
        }
        /// <summary>The same click asks whether to remove something.</summary>
        public static ControlDefault Question(string label, Func<string> named, string accept, Action action) => new ControlDefault(label, named, accept, action);

        public ControlDefault(string label, Func<string> now, Func<string> standard, Action reset)
        {
            Label = label;
            Now = now;
            Standard = standard;
            Reset = reset;
        }

        /// <summary>For something that is on or off.</summary>
        public static ControlDefault Switch(string label, Func<bool> get, bool standard, Action<bool> set)
        {
            return new ControlDefault(label, () => OnOff(get()), () => OnOff(standard), () => set(standard));
        }

        /// <summary>For a slider. <paramref name="shown"/> is how it writes a value, when that is not the value itself.</summary>
        public static ControlDefault Slider(string label, Func<float> get, Func<float?> standard, Action<float> set, Func<float, string> shown = null)
        {
            Func<float, string> text = shown ?? Number;
            return new ControlDefault(label, () => text(get()), () => standard() is float value ? text(value) : null, () =>
            {
                if (standard() is float value)
                {
                    set(value);
                }
            });
        }

        /// <summary>The value has moved, and there is something to put it back to.</summary>
        public bool TryDescribe(out string now, out string standard)
        {
            now = Now();
            standard = Standard();
            return now != null && standard != null && now != standard;
        }

        private static string OnOff(bool on) => CameraText.Of(on ? "ui.option.on" : "ui.option.off");
        public static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
