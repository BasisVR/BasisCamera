using System;
using System.Collections.Generic;
using Basis.BasisUI;
using Basis.HandheldCameraSystem;
using UnityEngine;

namespace Basis.Camera.Samples
{
    /// <summary>Takes a photo every few seconds until it is stopped.</summary>
    public static class IntervalPhotos
    {
        public const string Id = "com.basis.camera.samples.interval";

        [RuntimeInitializeOnLoadMethod]
        public static void Register()
        {
            CameraExtensions.Add(Id, () => new IntervalExtension());
            CaptureModes.AddMode(new IntervalMode());
            CameraDrawers.Add(new IntervalDrawer());
            CameraPanelSections.Add(new IntervalSection());
        }
        public static void Unregister()
        {
            CameraExtensions.Remove(Id);
            CaptureModes.RemoveMode("Interval");
            CameraDrawers.Remove("Interval");
            CameraPanelSections.Remove("Interval");
        }
    }

    /// <summary>The state for one camera.</summary>
    public class IntervalExtension : CameraExtension
    {
        public const float Shortest = 2f, Longest = 60f, Default = 5f;

        [Serializable]
        private class Saved
        {
            public float interval;
        }
        private float _interval = Default;

        public float Interval
        {
            get => _interval;
            set => _interval = Mathf.Clamp(value, Shortest, Longest);
        }
        public bool IsRunning { get; private set; }
        public float Elapsed { get; private set; }
        public float UntilNext { get; private set; }

        public void Toggle()
        {
            IsRunning = !IsRunning;
            Elapsed = 0f;
            UntilNext = 0f;
        }
        protected override void Tick(float deltaTime)
        {
            if (!IsRunning)
            {
                return;
            }
            Elapsed += deltaTime;
            UntilNext -= deltaTime;
            if (UntilNext <= 0f)
            {
                UntilNext = Interval;
                Camera.CapturePhoto();
            }
        }
        protected override string SaveSettings() => JsonUtility.ToJson(new Saved { interval = Interval });
        protected override void LoadSettings(string saved) => Interval = string.IsNullOrEmpty(saved) ? Default : JsonUtility.FromJson<Saved>(saved).interval;
    }

    public class IntervalMode : CaptureMode
    {
        public IntervalMode()
        {
            AddFeature(CaptureModes.Selfie);
            AddFeature(CaptureModes.Flight);
            AddFeature(CaptureModes.Grid);
        }
        public override string Name => "Interval";
        public override int Order => 30;
        public override bool Records => true;
        public override FocusableButtonState ButtonState => new FocusableButtonState { name = "Interval Photos", spriteName = "Feature/Timer" };
        public override void PrimaryAction(BasisHandHeldCamera camera) => camera.GetExtension<IntervalExtension>()?.Toggle();
        public override bool CanUsePrimary(BasisHandHeldCamera camera) => camera.GetExtension<IntervalExtension>() != null;
        public override bool IsBusy(BasisHandHeldCamera camera) => camera.GetExtension<IntervalExtension>()?.IsRunning ?? false;
        public override bool TryGetProgress(BasisHandHeldCamera camera, out float seconds, out float fraction)
        {
            IntervalExtension interval = camera.GetExtension<IntervalExtension>();
            seconds = interval != null ? interval.Elapsed : 0f;
            fraction = interval != null ? Mathf.Clamp01(interval.UntilNext / interval.Interval) : 0f;
            return interval != null && interval.IsRunning;
        }
    }

    public class IntervalDrawer : CameraDrawerPage
    {
        private static readonly float[] Steps = { 30f, 10f, 5f };
        private readonly Dictionary<int, string> _labels = new Dictionary<int, string>();

        public override string Name => "Interval";
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.CaptureMode is IntervalMode;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { name = "Seconds between photos", label = Label(camera.GetExtension<IntervalExtension>()?.Interval ?? 0f), spriteName = "Feature/Timer" };
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            content.AddSlider("Every", IntervalExtension.Shortest, IntervalExtension.Longest, 1f,
                () => camera.GetExtension<IntervalExtension>()?.Interval ?? IntervalExtension.Default,
                value => Set(camera, value), true);
            foreach (float step in Steps)
            {
                content.AddButton(() => new FocusableButtonState { label = Label(step), isFocused = camera.GetExtension<IntervalExtension>()?.Interval == step }, () => Set(camera, step));
            }
        }
        private static void Set(BasisHandHeldCamera camera, float value)
        {
            IntervalExtension interval = camera.GetExtension<IntervalExtension>();
            if (interval != null)
            {
                interval.Interval = value;
            }
        }
        /// <summary>Kept rather than made afresh, since the screen asks every frame.</summary>
        private string Label(float seconds)
        {
            int whole = Mathf.RoundToInt(seconds);
            if (!_labels.TryGetValue(whole, out string label))
            {
                label = whole + "s";
                _labels.Add(whole, label);
            }
            return label;
        }
    }

    public class IntervalSection : CameraPanelSection
    {
        private PanelSlider _slider;

        public override string Name => "Interval";
        public override string Title => "Interval Photos";
        public override string Tab => CameraPanelTabs.Recording;
        public override void Build(RectTransform content)
        {
            _slider = PanelSlider.CreateNew(content);
            _slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced("Seconds between photos", IntervalExtension.Shortest, IntervalExtension.Longest, true, 0, ValueDisplayMode.Raw));
            _slider.SetResetDefault(IntervalExtension.Default);
            _slider.OnValueChanged = value =>
            {
                IntervalExtension interval = Camera != null ? Camera.GetExtension<IntervalExtension>() : null;
                if (interval != null)
                {
                    interval.Interval = value;
                }
            };
        }
        /// <summary>The drawer on the camera moves the same value.</summary>
        public override void Tick() => Refresh();
        public override void Refresh()
        {
            IntervalExtension interval = Camera != null ? Camera.GetExtension<IntervalExtension>() : null;
            if (interval != null && _slider != null && !Mathf.Approximately(_slider.Value, interval.Interval))
            {
                _slider.SetValueWithoutNotify(interval.Interval);
            }
        }
        public override void OnClosed() => _slider = null;
    }
}
