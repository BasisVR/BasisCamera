using System;
using System.Collections.Generic;

/// <summary>
/// The photo countdown, and what the controls on the camera's screen do while nobody points at them. Whole numbers, and none of them may be 0:
/// that is what a file from before them can hold, and it stands for the default.
/// </summary>
public static class BasisCameraTimes
{
    public const int DefaultCountdown = 5, DefaultFadeAfter = 3, DefaultFadeTo = 25, DefaultCloseAfter = 6;
    public const int MinFadeTo = 5, MaxFadeTo = 90;
    /// <summary>Off for the fading, Never for the drawers.</summary>
    public const int Never = -1;

    public static readonly int[] Countdowns = { 3, 5, 10, 15, 30 };
    public static readonly int[] FadeAfter = { Never, 1, 3, 5, 10, 30 };
    public static readonly int[] CloseAfter = { Never, 3, 6, 10, 20, 60 };

    public static int SanitizeCountdown(int seconds) => OneOf(Countdowns, seconds, DefaultCountdown);
    public static int SanitizeFadeAfter(int seconds) => OneOf(FadeAfter, seconds, DefaultFadeAfter);
    public static int SanitizeCloseAfter(int seconds) => OneOf(CloseAfter, seconds, DefaultCloseAfter);
    public static int SanitizeFadeTo(int percent) => percent == 0 ? DefaultFadeTo : Math.Clamp(percent, MinFadeTo, MaxFadeTo);

    /// <summary>The next longer countdown, and after the longest the shortest.</summary>
    public static int NextCountdown(int seconds)
    {
        for (int Index = 0; Index < Countdowns.Length; Index++)
        {
            if (Countdowns[Index] > seconds)
            {
                return Countdowns[Index];
            }
        }
        return Countdowns[0];
    }
    /// <summary>Whether this long without a pointer is long enough.</summary>
    public static bool IsPast(int after, float idle) => after != Never && idle > after;

    /// <param name="neverKey">The text for <see cref="Never"/>.</param>
    public static string Label(int seconds, string neverKey) => seconds == Never ? Basis.BasisUI.BasisLocalization.Get(neverKey) : seconds + " s";
    public static List<string> Entries(int[] seconds)
    {
        List<string> entries = new List<string>(seconds.Length);
        for (int Index = 0; Index < seconds.Length; Index++)
        {
            entries.Add(Entry(seconds[Index]));
        }
        return entries;
    }
    public static string Entry(int seconds) => seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static int OneOf(int[] offered, int seconds, int otherwise) => Array.IndexOf(offered, seconds) >= 0 ? seconds : otherwise;
}
