using System.Collections.Generic;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    public sealed class PhotoCaptureMode : CaptureMode
    {
        public override string Name => "Photo";
        public override int Order => 0;
        public override FocusableButtonState ButtonState => new FocusableButtonState { labelKey = "camera.modePreset.photo", spriteName = "Mode/Photo" };
        public override void PrimaryAction(BasisHandHeldCamera camera) => camera.CapturePhoto();
        public override bool IsBusy(BasisHandHeldCamera camera) => camera.IsCountingDown;
        public override bool TryGetProgress(BasisHandHeldCamera camera, out float seconds, out float fraction)
        {
            seconds = camera.CountdownRemaining;
            fraction = seconds / BasisHandHeldCamera.TimerSeconds;
            return camera.IsCountingDown;
        }
    }

    public sealed class VideoCaptureMode : CaptureMode
    {
        public override string Name => "Video";
        public override int Order => 10;
        public override bool Records => true;
        public override FocusableButtonState ButtonState => new FocusableButtonState { labelKey = "camera.video", spriteName = "Mode/Video" };
        public override void PrimaryAction(BasisHandHeldCamera camera)
        {
            if (camera.IsVideoRecording)
            {
                camera.StopVideoRecording();
                return;
            }
            camera.StartVideoRecording();
        }
        public override bool IsBusy(BasisHandHeldCamera camera) => camera.IsVideoRecording;
        public override bool IsSaving(BasisHandHeldCamera camera) => camera.VideoRecordingState == BasisCameraRecordingState.Saving;
        public override bool TryGetProgress(BasisHandHeldCamera camera, out float seconds, out float fraction)
        {
            if (camera.VideoRecordingTimeLimit)
            {
                seconds = camera.VideoSecondsRemaining;
                fraction = Mathf.Clamp01(seconds / Mathf.Max(0.01f, camera.VideoRecordingDurationSeconds));
            }
            else
            {
                seconds = camera.VideoFramesCaptured / (float)Mathf.Max(1, camera.VideoRecordingFrameRate);
                fraction = 1f;
            }
            return camera.IsVideoRecording;
        }
    }

    public sealed class GifCaptureMode : CaptureMode
    {
        public override string Name => "Gif";
        public override int Order => 20;
        public override bool Records => true;
        public override FocusableButtonState ButtonState => new FocusableButtonState { label = "GIF", labelKey = "camera.gif" };
        public override void PrimaryAction(BasisHandHeldCamera camera)
        {
            if (camera.IsGifRecording)
            {
                camera.StopGifRecording();
                return;
            }
            camera.StartGifRecording();
        }
        public override bool IsBusy(BasisHandHeldCamera camera) => camera.IsGifRecording;
        public override bool IsSaving(BasisHandHeldCamera camera) => camera.GifState == BasisCameraRecordingState.Saving;
        public override bool TryGetProgress(BasisHandHeldCamera camera, out float seconds, out float fraction)
        {
            seconds = camera.GifSecondsRemaining;
            fraction = Mathf.Clamp01(seconds / Mathf.Max(0.01f, camera.GifDurationSeconds));
            return camera.IsGifRecording;
        }
    }

    public sealed class TimerFeature : CaptureFeature
    {
        public override string Name => "Timer";
        public override int Order => 40;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.timer", spriteName = "Feature/Timer", isFocused = camera.IsCountingDown };
        public override void Use(BasisHandHeldCamera camera) => camera.Timer();
    }

    public sealed class SelfieFeature : CaptureFeature
    {
        public override string Name => "Selfie";
        public override int Order => 10;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.selfie", spriteName = "Feature/Selfie", isFocused = camera.HandHeld.IsSelfieMode };
        public override void Use(BasisHandHeldCamera camera) => camera.HandHeld.ToggleSelfie();
    }

    public sealed class FlightFeature : CaptureFeature
    {
        public override string Name => "Flight";
        public override int Order => 20;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.flyMode", spriteName = "Feature/Flight", isFocused = camera.IsFlyModeEnabled };
        public override void Use(BasisHandHeldCamera camera) => camera.SetFlyModeEnabled(!camera.IsFlyModeEnabled);
    }

    public sealed class GridFeature : CaptureFeature
    {
        public override string Name => "Grid";
        public override int Order => 25;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.grid", spriteName = "Feature/Grid", isFocused = camera.viewfinderGridEnabled };
        public override void Use(BasisHandHeldCamera camera) => camera.SetViewfinderGridEnabled(!camera.viewfinderGridEnabled);
    }

    public sealed class ResolutionFeature : CaptureFeature
    {
        private static readonly string[] Labels = { "720p", "1080p", "4K", "8K" };

        public override string Name => "Resolution";
        public override int Order => 30;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = Labels[Mathf.Clamp(camera.HandHeld.ResolutionIndex, 0, Labels.Length - 1)], labelKey = "camera.photoResolution", spriteName = "Feature/Resolution" };
        public override void Use(BasisHandHeldCamera camera) => camera.HandHeld.CycleResolution();
    }

    /// <summary>A clip setting that steps through a few presets. The settings panel offers every value in between.</summary>
    public abstract class ClipSettingFeature : CaptureFeature
    {
        private readonly Dictionary<int, string> labels = new Dictionary<int, string>();

        public override bool CanUse(BasisHandHeldCamera camera) => !camera.IsVideoRecording && !camera.IsGifRecording;
        protected abstract string Describe(int value);
        protected string LabelFor(int value)
        {
            if (!labels.TryGetValue(value, out string label))
            {
                label = Describe(value);
                labels.Add(value, label);
            }
            return label;
        }
        /// <summary>The first preset above <paramref name="value"/>, or 0 past the last one.</summary>
        protected static int NextPreset(int[] presets, float value)
        {
            for (int Index = 0; Index < presets.Length; Index++)
            {
                if (presets[Index] > value + 0.5f)
                {
                    return presets[Index];
                }
            }
            return 0;
        }
    }

    public sealed class VideoSizeFeature : ClipSettingFeature
    {
        public override string Name => "Size";
        public override int Order => 30;
        protected override string Describe(int width) => width switch
        {
            1280 => "720p",
            1920 => "1080p",
            2560 => "1440p",
            3840 => "4K",
            _ => width + "px",
        };
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(camera.VideoRecordingWidth), labelKey = "camera.video.size", spriteName = "Feature/Resolution" };
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = NextPreset(BasisCameraRecordingLimits.VideoWidthPresets, camera.VideoRecordingWidth);
            camera.SetVideoRecordingWidth(next > 0 ? next : BasisCameraRecordingLimits.VideoWidthPresets[0]);
        }
    }

    public sealed class VideoLengthFeature : ClipSettingFeature
    {
        private static readonly int[] Presets = { 10, 30, 60, 120 };

        public override string Name => "Length";
        public override int Order => 40;
        protected override string Describe(int seconds) => seconds == 0 ? "\u221e" : seconds + "s";
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(camera.VideoRecordingTimeLimit ? Mathf.RoundToInt(camera.VideoRecordingDurationSeconds) : 0), labelKey = "camera.video.length", spriteName = "Feature/Timer" };
        /// <summary>Past the longest preset comes no limit, and then the shortest again.</summary>
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = camera.VideoRecordingTimeLimit ? NextPreset(Presets, camera.VideoRecordingDurationSeconds) : Presets[0];
            camera.VideoRecordingTimeLimit = next > 0;
            if (next > 0)
            {
                camera.SetVideoRecordingDuration(next);
            }
        }
    }

    public sealed class GifSizeFeature : ClipSettingFeature
    {
        public override string Name => "Size";
        public override int Order => 30;
        protected override string Describe(int width) => width + "px";
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(camera.GifWidth), labelKey = "camera.gif.size", spriteName = "Feature/Resolution" };
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = NextPreset(BasisCameraRecordingLimits.GifWidthPresets, camera.GifWidth);
            camera.SetGifWidth(next > 0 ? next : BasisCameraRecordingLimits.GifWidthPresets[0]);
        }
    }

    public sealed class GifLengthFeature : ClipSettingFeature
    {
        private static readonly int[] Presets = { 3, 5, 10, 15 };

        public override string Name => "Length";
        public override int Order => 40;
        protected override string Describe(int seconds) => seconds + "s";
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(Mathf.RoundToInt(camera.GifDurationSeconds)), labelKey = "camera.gif.length", spriteName = "Feature/Timer" };
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = NextPreset(Presets, camera.GifDurationSeconds);
            camera.SetGifDuration(next > 0 ? next : Presets[0]);
        }
    }
}
