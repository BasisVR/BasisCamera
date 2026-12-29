using UnityEngine;
public partial class BasisHandHeldCamera
{
    /// <summary>What On starts with when neither the look nor the last use of it says how much.</summary>
    private const float MotionBlurStart = 50f;
    public const string MotionBlurKey = "camera.section.motionBlur";
    public static readonly string[] OffOnKeys = { "ui.option.off", "ui.option.on" };
    private float lastMotionBlur;

    /// <summary>In percent. It is the camera's own: the motion blur in Graphics is for the player's view and never gets here.</summary>
    public float MotionBlurAmount => MetaData != null && MetaData.motionBlur != null && MetaData.motionBlur.active ? MetaData.motionBlur.intensity.value * 100f : 0f;
    public bool HasMotionBlur => MotionBlurAmount > 0f;
    /// <summary>What On stands at untouched, and where the amount goes back to.</summary>
    public float MotionBlurStandard
    {
        get
        {
            float ofLook = EffectStandard(BasisCameraEffectSliders.Find(BasisCameraEffectSliders.MotionBlur));
            return ofLook > 0f ? ofLook : MotionBlurStart;
        }
    }
    public void SetMotionBlur(bool on)
    {
        if (on == HasMotionBlur || HandHeld == null) return;
        if (!on) lastMotionBlur = MotionBlurAmount;
        HandHeld.ChangeMotionBlur(on ? (lastMotionBlur > 0f ? lastMotionBlur : MotionBlurStandard) / 100f : 0f);
    }
}
