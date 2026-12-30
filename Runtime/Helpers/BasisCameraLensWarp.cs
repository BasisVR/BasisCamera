using UnityEngine;
/// <summary>
/// What lens distortion does to a picture's frame, and how to draw it without running out of picture. The middle of each edge stays where it is while
/// the scale is 1. A barrel lens reaches past the corners, which then have to be drawn too.
/// </summary>
public readonly struct BasisCameraLensWarp
{
    /// <summary>At the most this much more is drawn. Past it the outermost pixels fill the corners, as they do without any of this.</summary>
    public const float MostExtra = 1.25f;
    private const float WidestDegrees = 160f, LeastDegrees = 1.6f, Corner = 0.70710678f, Edge = 0.5f;

    /// <summary>How high the finished picture is against the lens's own, at the middle of its edges.</summary>
    public readonly float Seen;
    /// <summary>How much higher than the lens's own the picture has to be drawn.</summary>
    public readonly float Extra;
    /// <summary>What to distort the larger picture with, so that the result is the same.</summary>
    public readonly float Distortion, Scale;

    private BasisCameraLensWarp(float seen, float extra, float distortion, float scale)
    {
        Seen = seen;
        Extra = extra;
        Distortion = distortion;
        Scale = scale;
    }

    /// <param name="widen">Whether more may be drawn.</param>
    public static BasisCameraLensWarp For(float distortion, float scale, bool widen = true)
    {
        if (distortion == 0f || !(scale > 0f))
        {
            return new BasisCameraLensWarp(1f, 1f, distortion, scale);
        }
        bool barrel = distortion > 0f;
        float widest = WidestDegrees * Mathf.Deg2Rad, angle = Mathf.Clamp(Mathf.Abs(distortion) * WidestDegrees, LeastDegrees, WidestDegrees) * Mathf.Deg2Rad;
        float edge = Reads(barrel, angle, Edge / scale) / Edge, corner = Reads(barrel, angle, Corner / scale) / Corner;
        float wanted = widen ? Mathf.Clamp(Mathf.Max(edge, corner), 1f, MostExtra) : 1f;
        if (wanted == 1f)
        {
            return new BasisCameraLensWarp(Mathf.Min(edge, 1f), 1f, distortion, scale);
        }
        float bend = Mathf.Tan(angle * 0.5f), stronger = Mathf.Min(widest, barrel ? 2f * Mathf.Atan(wanted * bend) : wanted * angle);
        float extra = stronger < widest ? wanted : barrel ? Mathf.Tan(stronger * 0.5f) / bend : stronger / angle;
        float zoom = barrel ? stronger / angle : Mathf.Tan(stronger * 0.5f) / bend;
        return new BasisCameraLensWarp(Mathf.Min(edge, extra), extra, (barrel ? stronger : -stronger) / widest, scale * zoom);
    }

    /// <summary>How far from the middle the distortion reads for a point this far from it, both in heights of the picture.</summary>
    private static float Reads(bool barrel, float angle, float radius)
    {
        float bend = 2f * Mathf.Tan(angle * 0.5f);
        if (!barrel)
        {
            return Mathf.Atan(radius * bend) / angle;
        }
        return radius * angle < Mathf.PI * 0.5f ? Mathf.Tan(radius * angle) / bend : float.MaxValue;
    }
}
