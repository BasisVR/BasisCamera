using Basis.Scripts.Rendering;
using System;
public partial class BasisHandHeldCamera
{
    private readonly BasisCameraEffectUse[] effectUses = new BasisCameraEffectUse[BasisCameraEffects.All.Length];
    private bool ownEffectsOpen, captureHoldsEffects;
    private BasisCameraEffectTexts effectTexts;

    /// <summary>Made when a drawer or the panel first shows them.</summary>
    public BasisCameraEffectTexts EffectTexts => effectTexts ??= new BasisCameraEffectTexts();

    /// <summary>Whether this camera draws the effect. The photo overrides only have the values it is drawn with.</summary>
    public BasisCameraEffectUse EffectUse(BasisCameraEffect effect) => effectUses[(int)effect];
    public void SetEffectUse(BasisCameraEffect effect, BasisCameraEffectUse use)
    {
        BasisCameraEffectUse before = effectUses[(int)effect];
        if (before == use) return;
        effectUses[(int)effect] = use;
        ForgetOwnEffects();
        if (before == BasisCameraEffectUse.On) ReleaseOwnEffects();
    }
    public static bool CanDrawEffect(BasisCameraEffect effect)
    {
        switch (effect)
        {
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            case BasisCameraEffect.AmbientOcclusion: return BasisRTAOIntegration.CanDraw;
#endif
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            case BasisCameraEffect.Reflections: return SMModuleGlobalIlluminationURP.CanDrawReflections;
            case BasisCameraEffect.GlobalIllumination: return SMModuleGlobalIlluminationURP.CanDrawLight;
#endif
            default: return false;
        }
    }

    private bool HasOwnEffects => Array.Exists(effectUses, own);
    private static readonly Predicate<BasisCameraEffectUse> own = use => use != BasisCameraEffectUse.LikeSettings;
    private bool? WantedEffect(BasisCameraEffect effect) => BasisCameraEffects.Wanted(EffectUse(effect));

    private void BeginOwnEffects()
    {
        if (ownEffectsOpen || !HasOwnEffects) return;
        ownEffectsOpen = true;
        bool? light = WantedEffect(BasisCameraEffect.GlobalIllumination), reflections = WantedEffect(BasisCameraEffect.Reflections), occlusion = WantedEffect(BasisCameraEffect.AmbientOcclusion);
        BasisLightingSolutions.BeginCamera(occlusion, light, reflections);
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        SMModuleGlobalIlluminationURP.BeginCamera(captureCamera, light, reflections, CaptureGlobalIllumination);
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
        if (occlusion.HasValue) BasisRTAOIntegration.BeginCamera(occlusion.Value, CaptureRTAO);
#endif
    }
    private void EndOwnEffects()
    {
        if (!ownEffectsOpen || captureHoldsEffects) return;
        ownEffectsOpen = false;
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
        BasisRTAOIntegration.EndCamera();
#endif
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        SMModuleGlobalIlluminationURP.EndCamera();
#endif
        BasisLightingSolutions.EndCamera();
    }
    private void ForgetOwnEffects()
    {
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
        BasisRTAOIntegration.ForgetCamera();
#endif
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        SMModuleGlobalIlluminationURP.ForgetCamera();
#endif
    }
    private void ReleaseOwnEffects(bool closing = false)
    {
        EndOwnEffects();
        bool light = !closing && EffectUse(BasisCameraEffect.GlobalIllumination) == BasisCameraEffectUse.On, reflections = !closing && EffectUse(BasisCameraEffect.Reflections) == BasisCameraEffectUse.On;
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
        if (closing || EffectUse(BasisCameraEffect.AmbientOcclusion) != BasisCameraEffectUse.On) BasisRTAOIntegration.ReleaseCamera();
#endif
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        if (!light && !reflections) SMModuleGlobalIlluminationURP.ReleaseCamera();
#endif
        if (!light) BasisLightingSolutions.ReleaseCamera();
    }
    // The choices themselves stay: the settings are saved after this.
    private void ShutdownOwnEffects()
    {
        effectTexts?.Dispose();
        effectTexts = null;
        captureHoldsEffects = false;
        EndOwnEffects();
        ForgetOwnEffects();
        if (Array.Exists(effectUses, on)) ReleaseOwnEffects(true);
    }
    private static readonly Predicate<BasisCameraEffectUse> on = use => use == BasisCameraEffectUse.On;
}
