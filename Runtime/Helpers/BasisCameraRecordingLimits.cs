using UnityEngine;
public static class BasisCameraRecordingLimits
{
    public const int MinGifFrameRate = 5, MaxGifFrameRate = 30, MinGifWidth = 160, MaxGifWidth = 1280;
    public const float MinGifDurationSeconds = 1f, MaxGifDurationSeconds = 15f;
    /// <summary>The slowest rate offered as an even one, and the most of them a headset up to 144 Hz has.</summary>
    public const int MinEvenFrameRate = 24, MaxEvenFrameRates = 5;
    /// <summary>
    /// The frame rates that take every picture the same number of headset frames apart, slowest first. Others alternate between two gaps.
    /// </summary>
    /// <returns>How many were written.</returns>
    public static int EvenFrameRates(float headsetHz, int[] rates)
    {
        int hz = Mathf.RoundToInt(headsetHz), count = 0;
        for (int Apart = hz / MinEvenFrameRate; Apart > 0 && count < rates.Length; Apart--)
        {
            if (hz % Apart == 0 && hz / Apart <= MaxVideoFrameRate) rates[count++] = hz / Apart;
        }
        return count;
    }
    public const int MinVideoFrameRate = 10, MaxVideoFrameRate = 120, MinVideoWidth = 320, MaxVideoWidth = 3840;
    public const int MinVideoQuality = 30, MaxVideoQuality = 95;
    public const float MinVideoDurationSeconds = 1f, MaxVideoDurationSeconds = 120f;
    public const int MinPhotogrammetryWidth = 640, MaxPhotogrammetryWidth = 1920;
    public const float MinPhotogrammetryDistanceMeters = 0.05f, MaxPhotogrammetryDistanceMeters = 2f;
    public const float MinPhotogrammetryAngleDegrees = 2f, MaxPhotogrammetryAngleDegrees = 60f;
    public const float MinPhotogrammetryPathSettleSeconds = 0.1f, MaxPhotogrammetryPathSettleSeconds = 10f;
    public static readonly int[] GifWidthPresets = { 320, 480, 640, 960 };
    public static readonly int[] VideoWidthPresets = { 1280, 1920, 2560, 3840 };
    public static readonly int[] PhotogrammetryWidthPresets = { 854, 1280 };
    /// <summary>Roughly what a minute takes, sound included. A busy picture needs more, a calm one less.</summary>
    public static float VideoMegabytesPerMinute(int width, int height, int framesPerSecond, int quality)
    {
        float bytesPerPixel = quality <= 80 ? Mathf.Lerp(0.04f, 0.08f, (quality - 30f) / 50f) : quality <= 95 ? Mathf.Lerp(0.08f, 0.17f, (quality - 80f) / 15f) : Mathf.Lerp(0.17f, 0.4f, (quality - 95f) / 5f);
        return (width * (float)height * bytesPerPixel * framesPerSecond + 192000f) * 60f / 1000000f;
    }
    public static void ClipSize(int requestedWidth, int minWidth, int maxWidth, int captureWidth, int captureHeight, out int width, out int height)
    {
        width = Mathf.Clamp(requestedWidth, minWidth, maxWidth);
        height = Mathf.Clamp(captureWidth > 0 && captureHeight > 0 ? Mathf.RoundToInt(width * (float)captureHeight / captureWidth) : width * 9 / 16, 16, maxWidth);
    }
}
