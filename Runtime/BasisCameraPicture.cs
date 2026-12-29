using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>Everything a look sets: the grading, the motion blur, and what is printed on the photo.</summary>
[NoAutoStaticsCleanup]
internal readonly struct BasisCameraPicture
{
    public readonly BasisCameraLook Grading;
    public readonly float MotionBlur;
    public readonly BasisCameraStamp Stamp;
    public readonly BasisCameraPrintBorder Border;

    /// <summary>A camera nobody has touched.</summary>
    public static readonly BasisCameraPicture Shipped = new BasisCameraPicture(BasisCameraModePresets.Shipped(), 0f, BasisCameraStamp.None, BasisCameraPrintBorder.None);

    public BasisCameraPicture(in BasisCameraLook grading, float motionBlur, BasisCameraStamp stamp, BasisCameraPrintBorder border)
    {
        Grading = grading;
        MotionBlur = motionBlur;
        Stamp = stamp;
        Border = border;
    }

    public static BasisCameraPicture Of(BasisCameraMode mode)
    {
        if (!BasisCameraModePresets.TryGet(mode, out BasisCameraModePreset preset))
        {
            return Shipped;
        }
        BasisCameraBodyTraits body = BasisCameraBodies.Get(preset.Body);
        return new BasisCameraPicture(preset.Look.Active ? preset.Look : Shipped.Grading, preset.MotionBlur, body.Stamp, body.PrintBorder);
    }

    /// <summary>Part of the way from <paramref name="from"/> to <paramref name="to"/>. What has no middle changes at once, the tonemapping half way.</summary>
    public static BasisCameraPicture Lerp(in BasisCameraPicture from, in BasisCameraPicture to, float part)
    {
        bool any = part > 0f;
        return new BasisCameraPicture(Lerp(from.Grading, to.Grading, part), Mathf.Lerp(from.MotionBlur, to.MotionBlur, part), any ? to.Stamp : from.Stamp, any ? to.Border : from.Border);
    }
    private static BasisCameraLook Lerp(in BasisCameraLook from, in BasisCameraLook to, float part)
    {
        bool any = part > 0f;
        return new BasisCameraLook(
            Mathf.Lerp(from.FilmGrain, to.FilmGrain, part), any ? to.GrainType : from.GrainType, Mathf.Lerp(from.GrainResponse, to.GrainResponse, part),
            Mathf.Lerp(from.Vignette, to.Vignette, part), Mathf.Lerp(from.VignetteSmoothness, to.VignetteSmoothness, part), Color.Lerp(from.VignetteColour, to.VignetteColour, part), any ? to.VignetteRounded : from.VignetteRounded,
            Mathf.Lerp(from.ChromaticAberration, to.ChromaticAberration, part), Mathf.Lerp(from.WhiteBalanceTemperature, to.WhiteBalanceTemperature, part), Mathf.Lerp(from.WhiteBalanceTint, to.WhiteBalanceTint, part),
            Mathf.Lerp(from.Contrast, to.Contrast, part), Mathf.Lerp(from.Saturation, to.Saturation, part), Mathf.Lerp(from.Lift, to.Lift, part),
            Color.Lerp(from.SplitShadows, to.SplitShadows, part), Color.Lerp(from.SplitHighlights, to.SplitHighlights, part), Mathf.Lerp(from.SplitBalance, to.SplitBalance, part),
            Mathf.Lerp(from.BloomIntensity, to.BloomIntensity, part), Mathf.Lerp(from.BloomThreshold, to.BloomThreshold, part), Color.Lerp(from.BloomTint, to.BloomTint, part),
            Mathf.Lerp(from.LensDistortion, to.LensDistortion, part), Mathf.Lerp(from.LensDistortionScale, to.LensDistortionScale, part), part >= 0.5f ? to.Tonemapping : from.Tonemapping);
    }

    /// <summary><paramref name="next"/>, but with every value of <paramref name="now"/> that is not <paramref name="before"/>'s any more: somebody chose it.</summary>
    public static BasisCameraPicture Follow(in BasisCameraPicture now, in BasisCameraPicture before, in BasisCameraPicture next)
    {
        BasisCameraLook n = now.Grading, b = before.Grading, x = next.Grading;
        return new BasisCameraPicture(new BasisCameraLook(
            Follow(n.FilmGrain, b.FilmGrain, x.FilmGrain), n.GrainType == b.GrainType ? x.GrainType : n.GrainType, Follow(n.GrainResponse, b.GrainResponse, x.GrainResponse),
            Follow(n.Vignette, b.Vignette, x.Vignette), Follow(n.VignetteSmoothness, b.VignetteSmoothness, x.VignetteSmoothness), Follow(n.VignetteColour, b.VignetteColour, x.VignetteColour), n.VignetteRounded == b.VignetteRounded ? x.VignetteRounded : n.VignetteRounded,
            Follow(n.ChromaticAberration, b.ChromaticAberration, x.ChromaticAberration), Follow(n.WhiteBalanceTemperature, b.WhiteBalanceTemperature, x.WhiteBalanceTemperature), Follow(n.WhiteBalanceTint, b.WhiteBalanceTint, x.WhiteBalanceTint),
            Follow(n.Contrast, b.Contrast, x.Contrast), Follow(n.Saturation, b.Saturation, x.Saturation), Follow(n.Lift, b.Lift, x.Lift),
            Follow(n.SplitShadows, b.SplitShadows, x.SplitShadows), Follow(n.SplitHighlights, b.SplitHighlights, x.SplitHighlights), Follow(n.SplitBalance, b.SplitBalance, x.SplitBalance),
            Follow(n.BloomIntensity, b.BloomIntensity, x.BloomIntensity), Follow(n.BloomThreshold, b.BloomThreshold, x.BloomThreshold), Follow(n.BloomTint, b.BloomTint, x.BloomTint),
            Follow(n.LensDistortion, b.LensDistortion, x.LensDistortion), Follow(n.LensDistortionScale, b.LensDistortionScale, x.LensDistortionScale), n.Tonemapping == b.Tonemapping ? x.Tonemapping : n.Tonemapping),
            Follow(now.MotionBlur, before.MotionBlur, next.MotionBlur), now.Stamp == before.Stamp ? next.Stamp : now.Stamp, now.Border == before.Border ? next.Border : now.Border);
    }
    private static float Follow(float now, float before, float next) => Near(now, before) ? next : now;
    private static Color Follow(Color now, Color before, Color next) => Near(now, before) ? next : now;

    /// <summary>Whether two pictures come out alike. Values that only shape an effect are not asked while it is off.</summary>
    public static bool Same(in BasisCameraPicture a, in BasisCameraPicture b)
    {
        BasisCameraLook x = a.Grading, y = b.Grading;
        bool grain = x.FilmGrain > 0f, vignette = x.Vignette > 0f, bloom = x.BloomIntensity > 0f, distortion = x.LensDistortion != 0f;
        return a.Stamp == b.Stamp && a.Border == b.Border && Near(a.MotionBlur, b.MotionBlur)
            && Near(x.FilmGrain, y.FilmGrain) && (!grain || (x.GrainType == y.GrainType && Near(x.GrainResponse, y.GrainResponse)))
            && Near(x.Vignette, y.Vignette) && (!vignette || (x.VignetteRounded == y.VignetteRounded && Near(x.VignetteSmoothness, y.VignetteSmoothness) && Near(x.VignetteColour, y.VignetteColour)))
            && Near(x.ChromaticAberration, y.ChromaticAberration) && Near(x.WhiteBalanceTemperature, y.WhiteBalanceTemperature) && Near(x.WhiteBalanceTint, y.WhiteBalanceTint)
            && Near(x.Contrast, y.Contrast) && Near(x.Saturation, y.Saturation) && Near(x.Lift, y.Lift)
            && Near(x.SplitShadows, y.SplitShadows) && Near(x.SplitHighlights, y.SplitHighlights) && Near(x.SplitBalance, y.SplitBalance)
            && Near(x.BloomIntensity, y.BloomIntensity) && (!bloom || (Near(x.BloomThreshold, y.BloomThreshold) && Near(x.BloomTint, y.BloomTint)))
            && Near(x.LensDistortion, y.LensDistortion) && (!distortion || Near(x.LensDistortionScale, y.LensDistortionScale));
    }

    /// <summary>Tight enough that one step of any slider is a change.</summary>
    public static bool Near(float a, float b) => Mathf.Abs(a - b) <= 0.0005f * Mathf.Max(1f, Mathf.Abs(b));
    private static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) <= ColourStep && Mathf.Abs(a.g - b.g) <= ColourStep && Mathf.Abs(a.b - b.b) <= ColourStep;
    private const float ColourStep = 0.002f;
}
