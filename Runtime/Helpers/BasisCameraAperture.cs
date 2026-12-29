using Unity.Scripting.LifecycleManagement;
using UnityEngine;
public enum BasisCameraApertureMode
{
    Manual = 0,
    EvenBlur = 1,
    FollowLight = 2,
}
/// <summary>What sets the aperture of the blur, and the sums behind the two that set it themselves. A stop doubles or halves the light, and the f-number grows by the square root of that.</summary>
public static class BasisCameraAperture
{
    public const string TitleKey = "camera.apertureMode";
    [NoAutoStaticsCleanup] public static readonly string[] ModeKeys = { "camera.apertureMode.manual", "camera.apertureMode.even", "camera.apertureMode.light" };
    /// <summary>How far light may move the aperture, how much of a change in light it takes up, and what is too small a change to act on, all in stops.</summary>
    public const float MaxLightStops = 2f, LightShare = 0.5f, LightDeadBand = 0.2f;
    public const float EvenBlurSpeed = 8f, FollowLightSpeed = 1.5f;
    /// <summary>The brightness of an ordinary picture, where the aperture stays as the player set it.</summary>
    private const float NormalBrightness = BasisCameraMetering.DefaultTarget, DisplayGamma = 2.2f, LeastBrightness = 1f / 255f, CloseEnough = 0.02f;
    public static BasisCameraApertureMode Sanitize(int mode) => System.Enum.IsDefined(typeof(BasisCameraApertureMode), mode) ? (BasisCameraApertureMode)mode : BasisCameraApertureMode.Manual;
    public static float Clamp(float aperture) => Mathf.Clamp(aperture, BasisHandHeldCameraUI.MinAperture, BasisHandHeldCameraUI.MaxAperture);
    /// <summary>How large a point far behind the focus is drawn, by the formula of the blur itself. It does not hold the field of view, so zooming leaves the blur as it is.</summary>
    /// <param name="focalLength">Of the blur, in millimetres.</param>
    /// <param name="focus">In metres.</param>
    public static float FarBlur(float focalLength, float aperture, float focus) => focalLength * focalLength / (aperture * BehindLens(focalLength, focus));
    /// <summary>The aperture that draws a far point at <paramref name="farBlur"/>.</summary>
    public static float ForFarBlur(float focalLength, float farBlur, float focus) => Clamp(focalLength * focalLength / (farBlur * BehindLens(focalLength, focus)));
    /// <summary>How many stops lighter than ordinary the scene is, whatever exposure its picture was taken with.</summary>
    public static float SceneStops(float brightness, float exposure) => DisplayGamma * Mathf.Log(Mathf.Max(brightness, LeastBrightness) / NormalBrightness, 2f) - exposure;
    public static float StopsForLight(float sceneStops) => Mathf.Clamp(sceneStops * LightShare, -MaxLightStops, MaxLightStops);
    public static float Shift(float aperture, float stops) => aperture * Mathf.Pow(2f, stops * 0.5f);
    public static float Approach(float current, float goal, float speed, float deltaTime)
    {
        float stops = 2f * Mathf.Log(goal / current, 2f);
        return Mathf.Abs(stops) < CloseEnough ? current : Shift(current, stops * (1f - Mathf.Exp(-speed * deltaTime)));
    }
    private static float BehindLens(float focalLength, float focus) => Mathf.Max(focus * 1000f - focalLength, 1f);
}
