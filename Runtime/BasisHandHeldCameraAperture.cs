using UnityEngine;
using UnityEngine.Rendering.Universal;
public partial class BasisHandHeldCamera
{
    private float ownAperture = BasisHandHeldCameraUI.MinAperture, apertureLightStops;
    public BasisCameraApertureMode ApertureMode { get; private set; }
    /// <summary>The blur Even Blur holds on to, see <see cref="BasisCameraAperture.FarBlur"/>.</summary>
    public float HeldFarBlur { get; private set; }
    /// <summary>The f-number the player chose. The one in use is on the effect, and is another while the camera moves it.</summary>
    public float OwnAperture => ApertureMode != BasisCameraApertureMode.Manual ? ownAperture : HasBlur ? MetaData.depthOfField.aperture.value : ownAperture;
    /// <summary>Only the bokeh blur has an aperture.</summary>
    public bool BlurHasAperture => HasBlur && MetaData.depthOfField.active && MetaData.depthOfField.mode.value == DepthOfFieldMode.Bokeh;
    public bool ApertureIsAutomatic => ApertureMode != BasisCameraApertureMode.Manual && BlurHasAperture;
    private bool ApertureNeedsLight => ApertureMode == BasisCameraApertureMode.FollowLight && BlurHasAperture;
    private bool HasBlur => MetaData != null && MetaData.depthOfField != null;

    public void SetApertureMode(BasisCameraApertureMode mode)
    {
        if (ApertureMode == mode || !HasBlur)
        {
            return;
        }
        ownAperture = OwnAperture;
        ApertureMode = mode;
        apertureLightStops = 0f;
        meterCountdown = 0f;
        DepthOfField blur = MetaData.depthOfField;
        if (mode == BasisCameraApertureMode.Manual)
        {
            blur.aperture.value = ownAperture;
        }
        HoldFarBlur();
    }
    /// <summary>Chooses the f-number itself, which in Follow Light is the one for ordinary light.</summary>
    public void SetOwnAperture(float aperture)
    {
        if (!HasBlur)
        {
            return;
        }
        ownAperture = BasisCameraAperture.Clamp(aperture);
        MetaData.depthOfField.aperture.value = BasisCameraAperture.Clamp(BasisCameraAperture.Shift(ownAperture, apertureLightStops));
        HoldFarBlur();
    }
    /// <summary>Moves the aperture in use, as its slider does. In Follow Light the f-number for ordinary light moves along with it.</summary>
    public void MoveAperture(float aperture) => SetOwnAperture(BasisCameraAperture.Shift(BasisCameraAperture.Clamp(aperture), -apertureLightStops));
    /// <summary>Takes up what was saved, once the focal length and the focus are in place.</summary>
    internal void RestoreAperture(int mode, float aperture, float farBlur)
    {
        ApertureMode = BasisCameraAperture.Sanitize(mode);
        apertureLightStops = 0f;
        meterCountdown = 0f;
        SetOwnAperture(aperture);
        if (ApertureMode == BasisCameraApertureMode.EvenBlur && farBlur > 0f && !float.IsInfinity(farBlur))
        {
            HeldFarBlur = farBlur;
            DepthOfField blur = MetaData.depthOfField;
            blur.aperture.value = BasisCameraAperture.ForFarBlur(blur.focalLength.value, farBlur, blur.focusDistance.value);
        }
    }
    private void HoldFarBlur()
    {
        DepthOfField blur = MetaData.depthOfField;
        HeldFarBlur = ApertureMode == BasisCameraApertureMode.EvenBlur ? BasisCameraAperture.FarBlur(blur.focalLength.value, ownAperture, blur.focusDistance.value) : 0f;
    }
    /// <summary>Takes the light from a reading of the picture and the exposure it was drawn with, so that neither auto exposure nor the exposure slider moves the aperture.</summary>
    private void MeterAperture(float brightness, float exposure)
    {
        float stops = BasisCameraAperture.StopsForLight(BasisCameraAperture.SceneStops(brightness, exposure));
        if (Mathf.Abs(stops - apertureLightStops) > BasisCameraAperture.LightDeadBand)
        {
            apertureLightStops = stops;
        }
    }
    private void TickAperture(float deltaTime)
    {
        if (!ApertureIsAutomatic || captureInFlight || deltaTime <= 0f)
        {
            return;
        }
        DepthOfField blur = MetaData.depthOfField;
        bool even = ApertureMode == BasisCameraApertureMode.EvenBlur;
        if (!even && autoBrightnessMeteringHeld)
        {
            return;
        }
        float goal = even ? BasisCameraAperture.ForFarBlur(blur.focalLength.value, HeldFarBlur, blur.focusDistance.value) : BasisCameraAperture.Clamp(BasisCameraAperture.Shift(ownAperture, apertureLightStops));
        float now = blur.aperture.value, next = BasisCameraAperture.Approach(now, goal, even ? BasisCameraAperture.EvenBlurSpeed : BasisCameraAperture.FollowLightSpeed, deltaTime);
        if (next != now)
        {
            blur.aperture.value = next;
        }
    }
#if UNITY_INCLUDE_TESTS
    public void MeterApertureForTest(float brightness, float exposure) => MeterAperture(brightness, exposure);
    public void TickApertureForTest(float deltaTime) => TickAperture(deltaTime);
#endif
}
