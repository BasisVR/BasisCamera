using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
namespace Basis
{
    /// <summary>What the recording choices are called and which there are, for the settings page, the drawer on the camera and the signs beside a recording.</summary>
    [NoAutoStaticsCleanup]
    public static class BasisVideoMenu
    {
        public const string SizeKey = "camera.video.size", RateKey = "camera.video.frameRate", QualityKey = "camera.video.quality", FormatKey = "camera.video.format", CodecKey = "camera.video.codec",
            ControlKey = "camera.video.rateControl", PresetKey = "camera.video.preset", QuantizerKey = "camera.video.quantizer", BitRateKey = "camera.video.bitRate", KeyframesKey = "camera.video.keyframes",
            TimingKey = "camera.video.timing", WidthKey = "camera.video.width", CustomKey = "camera.video.custom", AdvancedKey = "camera.video.advanced", PictureKey = "camera.video.picture", MoreKey = "camera.video.more";

        /// <summary>In the order of <see cref="BasisVideoQualityLevel"/>.</summary>
        public static readonly string[] LevelKeys =
        {
            "camera.video.quality.maximum", "camera.video.quality.indistinguishable", "camera.video.quality.veryHigh", "camera.video.quality.high", "camera.video.quality.balanced", "camera.video.quality.smallerFiles",
        };

        /// <summary>In the order of <see cref="BasisVideoRateControl"/>.</summary>
        public static readonly string[] ControlKeys = { QualityKey, "camera.video.rateControl.variable", "camera.video.rateControl.constant" };

        /// <summary>In the order of <see cref="BasisVideoPreset"/>.</summary>
        public static readonly string[] PresetKeys = { "camera.video.preset.automatic", "camera.video.preset.performance", "camera.video.quality.balanced", QualityKey };

        public static readonly string[] TimingKeys = { "camera.video.timing.constant", "camera.video.timing.variable" };

        public static readonly int[] FrameRates = { 24, 30, 48, 60, 90, 120 };
        public static readonly int[] DrawerFrameRates = { 30, 60, 90, 120 };
        public static readonly float[] KeySeconds = { 0.5f, 1f, 2f, 4f, 10f };

        /// <summary>The name of one of the usual widths, or null for any other.</summary>
        public static string SizeName(int width) => width switch { 1280 => "720p", 1920 => "1080p", 2560 => "1440p", 3840 => "2160p", _ => null };

        public static string CodecName(BasisVideoCodec codec) => codec switch { BasisVideoCodec.H264 => "H.264", BasisVideoCodec.Hevc => "HEVC", BasisVideoCodec.Av1 => "AV1", _ => string.Empty };

        /// <summary>
        /// The frame rates to choose from: the usual ones, then those that come out even at a headset's own rate, then <paramref name="saved"/> when it is
        /// none of them. The usual ones never change places.
        /// </summary>
        public static List<int> RatesFor(float headsetHz, int saved)
        {
            var rates = new List<int>(FrameRates);
            var even = new int[BasisCameraRecordingLimits.MaxEvenFrameRates];
            int count = BasisCameraRecordingLimits.EvenFrameRates(headsetHz, even);
            for (int Index = 0; Index < count; Index++)
            {
                if (!rates.Contains(even[Index]))
                {
                    rates.Add(even[Index]);
                }
            }
            if (!rates.Contains(saved))
            {
                rates.Add(saved);
            }
            return rates;
        }

        /// <summary>Whether every picture is the same number of headset frames after the last.</summary>
        public static bool IsEven(int rate, float headsetHz) => rate > 0 && headsetHz >= rate && (int)Math.Round(headsetHz) % rate == 0;

        /// <summary>The nearest of the keyframe choices.</summary>
        public static int KeySecondsAt(float seconds)
        {
            int nearest = 0;
            for (int Index = 1; Index < KeySeconds.Length; Index++)
            {
                if (Math.Abs(KeySeconds[Index] - seconds) < Math.Abs(KeySeconds[nearest] - seconds))
                {
                    nearest = Index;
                }
            }
            return nearest;
        }

        /// <summary>Hours, minutes and seconds of a recording.</summary>
        public static string Clock(int seconds) => $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";

        /// <summary>How long the room on the disk lasts: whole hours, or minutes while it is less than two hours.</summary>
        public static (bool Hours, int Count) Lasts(double secondsLeft) => secondsLeft >= 7200 ? (true, (int)Math.Min(9999, secondsLeft / 3600)) : (false, (int)Math.Max(0, secondsLeft / 60));

        public static int Gigabytes(long bytes) => (int)(bytes / 1000000000L);
    }
}
