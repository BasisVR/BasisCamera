using System;
using System.Collections.Generic;
using System.Globalization;
using Basis.BasisUI;
using UnityEngine;
using UnityEngine.Rendering.Universal;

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
            fraction = seconds / camera.CountdownLength;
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

    public sealed class PhotogrammetryCaptureMode : CaptureMode
    {
        private bool _hinted;

        public override string Name => "Photogrammetry";
        public override int Order => 25;
        public override bool Records => true;
        public override FocusableButtonState ButtonState => new FocusableButtonState { labelKey = "camera.photogrammetry", spriteName = "Mode/Photogrammetry" };
        public override void PrimaryAction(BasisHandHeldCamera camera)
        {
            if (camera.IsReplayingPhotogrammetryPath)
            {
                camera.StopPhotogrammetryPathReplay();
                return;
            }
            if (camera.PhotogrammetryState == BasisCameraRecordingState.Recording)
            {
                camera.StopPhotogrammetrySession();
                return;
            }
            camera.StartPhotogrammetrySession();
        }
        public override bool IsBusy(BasisHandHeldCamera camera) => camera.PhotogrammetryState == BasisCameraRecordingState.Recording;
        public override bool IsSaving(BasisHandHeldCamera camera) => camera.PhotogrammetryState == BasisCameraRecordingState.Saving;
        public override bool CanUsePrimary(BasisHandHeldCamera camera) => !IsSaving(camera) && !camera.IsRecordingPhotogrammetryPath;
        public override bool TryGetProgress(BasisHandHeldCamera camera, out float seconds, out float fraction)
        {
            seconds = 0f;
            fraction = 1f;
            return IsBusy(camera);
        }
        public override bool TryGetCount(BasisHandHeldCamera camera, out int count)
        {
            count = camera.PhotogrammetryFramesCaptured;
            return true;
        }
        public override string TakeHint(BasisHandHeldCamera camera)
        {
            DepthOfField depthOfField = camera.MetaData?.depthOfField;
            MotionBlur motionBlur = camera.MetaData?.motionBlur;
            bool blurs = (depthOfField != null && depthOfField.active) || (motionBlur != null && motionBlur.active && motionBlur.intensity.value > 0f);
            if (_hinted || !blurs)
            {
                return null;
            }
            _hinted = true;
            return BasisLocalization.Get("camera.photogrammetry.blurHint");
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

    /// <summary>Turns the camera a quarter further each time, sideways to upright and on, as a wrist would.</summary>
    public sealed class RotateFeature : CaptureFeature
    {
        public override string Name => "Rotate";
        public override int Order => 100;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.rotate", spriteName = "Feature/Rotate", isFocused = camera.QuarterTurns != 0 };
        public override void Use(BasisHandHeldCamera camera) => camera.RotateQuarterTurn();
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => new ControlDefault("camera.rotate", () => BasisHandHeldCameraInteractable.QuarterTurnNames[camera.QuarterTurns], () => BasisHandHeldCameraInteractable.QuarterTurnNames[0], () => camera.SetQuarterTurns(0));
    }

    /// <summary>Puts the picture on the monitor in place of the headset's view. Offered in VR only: on the desktop that window is the player's own view.</summary>
    public sealed class DirectToScreenFeature : CaptureFeature
    {
        public override string Name => "DirectToScreen";
        public override int Order => 90;
        public override bool CanUse(BasisHandHeldCamera camera) => camera.BodyAllowsLiveFeed;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.directToScreen", spriteName = "Feature/DirectToScreen", isFocused = camera.DirectToScreen };
        public override void Use(BasisHandHeldCamera camera) => camera.SetDirectToScreen(!camera.DirectToScreen);
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => ControlDefault.Switch("camera.directToScreen", () => camera.DirectToScreen, new BasisHandHeldCameraUI.CameraSettings().directToScreen, camera.SetDirectToScreen);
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
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => ControlDefault.Switch("camera.grid", () => camera.viewfinderGridEnabled, new BasisHandHeldCameraUI.CameraSettings().viewfinderGrid, camera.SetViewfinderGridEnabled);
    }

    public sealed class ResolutionFeature : CaptureFeature
    {
        private static readonly string[] Labels = { "720p", "1080p", "4K", "8K" };

        public override string Name => "Resolution";
        public override int Order => 30;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = Labels[Mathf.Clamp(camera.HandHeld.ResolutionIndex, 0, Labels.Length - 1)], labelKey = "camera.photoResolution", spriteName = "Feature/Resolution" };
        public override void Use(BasisHandHeldCamera camera) => camera.HandHeld.CycleResolution();
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera)
        {
            int standard = new BasisHandHeldCameraUI.CameraSettings().resolutionIndex;
            return new ControlDefault("camera.photoResolution", () => Labels[Mathf.Clamp(camera.HandHeld.ResolutionIndex, 0, Labels.Length - 1)], () => Labels[standard], () => camera.HandHeld.SetResolutionIndex(standard));
        }
    }

    /// <summary>A clip setting that steps through a few presets. The settings panel offers every value in between.</summary>
    public abstract class ClipSettingFeature : CaptureFeature
    {
        private readonly Dictionary<int, string> labels = new Dictionary<int, string>();

        public override bool CanUse(BasisHandHeldCamera camera) => !camera.IsVideoRecording && !camera.IsGifRecording;
        protected abstract string Describe(int value);
        protected ControlDefault Standard(string label, Func<int> now, int standard, Action<int> set) => new ControlDefault(label, () => LabelFor(now()), () => LabelFor(standard), () => set(standard));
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

    /// <summary>Beside the timer it is for.</summary>
    public sealed class PhotoCountdownFeature : ClipSettingFeature
    {
        public override string Name => "Countdown";
        public override int Order => 45;
        protected override string Describe(int seconds) => seconds + "s";
        public override bool CanUse(BasisHandHeldCamera camera) => !camera.IsCountingDown;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(camera.PhotoCountdownSeconds), labelKey = "camera.photoCountdown" };
        public override void Use(BasisHandHeldCamera camera) => camera.SetPhotoCountdown(BasisCameraTimes.NextCountdown(camera.PhotoCountdownSeconds));
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.photoCountdown", () => camera.PhotoCountdownSeconds, new BasisHandHeldCameraUI.CameraSettings().photoCountdownSeconds, camera.SetPhotoCountdown);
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
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.video.size", () => camera.VideoRecordingWidth, new BasisHandHeldCameraUI.CameraSettings().videoWidth, value => camera.SetVideoRecordingWidth(value));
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
        private static int Seconds(bool limited, float seconds) => limited ? Mathf.RoundToInt(seconds) : 0;
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera)
        {
            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();
            return Standard("camera.video.length", () => Seconds(camera.VideoRecordingTimeLimit, camera.VideoRecordingDurationSeconds), Seconds(defaults.videoTimeLimit, defaults.videoDurationSeconds), seconds =>
            {
                camera.VideoRecordingTimeLimit = defaults.videoTimeLimit;
                camera.SetVideoRecordingDuration(defaults.videoDurationSeconds);
            });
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
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.gif.size", () => camera.GifWidth, new BasisHandHeldCameraUI.CameraSettings().gifWidth, value => camera.SetGifWidth(value));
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
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.gif.length", () => Mathf.RoundToInt(camera.GifDurationSeconds), Mathf.RoundToInt(new BasisHandHeldCameraUI.CameraSettings().gifDurationSeconds), seconds => camera.SetGifDuration(seconds));
    }

    public sealed class PhotogrammetrySizeFeature : ClipSettingFeature
    {
        public override string Name => "Size";
        public override int Order => 30;
        public override bool CanUse(BasisHandHeldCamera camera) => !camera.IsPhotogrammetryActive;
        protected override string Describe(int width) => width switch
        {
            854 => "480p",
            1280 => "720p",
            _ => width + "px",
        };
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(camera.PhotogrammetryWidth), labelKey = "camera.photogrammetry.resolution", spriteName = "Feature/Resolution" };
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = NextPreset(BasisCameraRecordingLimits.PhotogrammetryWidthPresets, camera.PhotogrammetryWidth);
            camera.SetPhotogrammetryWidth(next > 0 ? next : BasisCameraRecordingLimits.PhotogrammetryWidthPresets[0]);
        }
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.photogrammetry.resolution", () => camera.PhotogrammetryWidth, new BasisHandHeldCameraUI.CameraSettings().photogrammetryWidth, value => camera.SetPhotogrammetryWidth(value));
    }

    public sealed class PhotogrammetryDistanceFeature : ClipSettingFeature
    {
        private static readonly int[] PresetCentimeters = { 10, 20, 30, 50, 100 };

        public override string Name => "Distance";
        public override int Order => 40;
        public override bool CanUse(BasisHandHeldCamera camera) => !camera.IsPhotogrammetryActive;
        protected override string Describe(int centimeters) => (centimeters / 100f).ToString("0.##", CultureInfo.InvariantCulture) + "m";
        private static int Centimeters(BasisHandHeldCamera camera) => Mathf.RoundToInt(camera.PhotogrammetryDistanceMeters * 100f);
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(Centimeters(camera)), labelKey = "camera.photogrammetry.distance", spriteName = "Feature/Distance" };
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = NextPreset(PresetCentimeters, Centimeters(camera));
            camera.SetPhotogrammetryDistance((next > 0 ? next : PresetCentimeters[0]) / 100f);
        }
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.photogrammetry.distance", () => Centimeters(camera), Mathf.RoundToInt(new BasisHandHeldCameraUI.CameraSettings().photogrammetryDistanceMeters * 100f), centimeters => camera.SetPhotogrammetryDistance(centimeters / 100f));
    }

    public sealed class PhotogrammetryAngleFeature : ClipSettingFeature
    {
        private static readonly int[] Presets = { 5, 10, 15, 30, 45 };

        public override string Name => "Angle";
        public override int Order => 50;
        public override bool CanUse(BasisHandHeldCamera camera) => !camera.IsPhotogrammetryActive;
        protected override string Describe(int degrees) => degrees + "\u00b0";
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = LabelFor(Mathf.RoundToInt(camera.PhotogrammetryAngleDegrees)), labelKey = "camera.photogrammetry.angle", spriteName = "Feature/Angle" };
        public override void Use(BasisHandHeldCamera camera)
        {
            int next = NextPreset(Presets, camera.PhotogrammetryAngleDegrees);
            camera.SetPhotogrammetryAngle(next > 0 ? next : Presets[0]);
        }
        public override ControlDefault DefaultFor(BasisHandHeldCamera camera) => Standard("camera.photogrammetry.angle", () => Mathf.RoundToInt(camera.PhotogrammetryAngleDegrees), Mathf.RoundToInt(new BasisHandHeldCameraUI.CameraSettings().photogrammetryAngleDegrees), degrees => camera.SetPhotogrammetryAngle(degrees));
    }

    public sealed class PhotogrammetryCaptureNowFeature : CaptureFeature
    {
        public override string Name => "CaptureNow";
        public override int Order => 60;
        public override bool CanUse(BasisHandHeldCamera camera) => camera.PhotogrammetryState == BasisCameraRecordingState.Recording && !camera.IsReplayingPhotogrammetryPath;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.photogrammetry.captureNow", spriteName = "Mode/Photo" };
        public override void Use(BasisHandHeldCamera camera) => camera.CapturePhotogrammetryFrameNow();
    }
}
