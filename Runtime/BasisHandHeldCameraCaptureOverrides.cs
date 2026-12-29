using Basis.Scripts.Rendering;
using UnityEngine;
public partial class BasisHandHeldCamera
{
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
    private BasisGlobalIlluminationCaptureOverride giOverride = BasisCameraCaptureOverrides.DefaultGlobalIllumination();
    public bool OverrideGlobalIllumination { get; private set; }
    public BasisGlobalIlluminationCaptureOverride GlobalIlluminationOverride => giOverride;
    public void SetOverrideGlobalIllumination(bool enabled)
    {
        OverrideGlobalIllumination = enabled;
        ForgetOwnEffects();
    }
    private ref BasisGlobalIlluminationCaptureOverride ChangedGlobalIllumination()
    {
        ForgetOwnEffects();
        return ref giOverride;
    }
    public void SetGlobalIlluminationOverrideMode(int index) => ChangedGlobalIllumination().Mode = BasisCameraCaptureOverrides.Option(SMModuleGlobalIlluminationURP.ModeOptions, index);
    public void SetGlobalIlluminationOverrideSkinnedMeshes(int index) => ChangedGlobalIllumination().SkinnedMeshes = BasisCameraCaptureOverrides.Option(SMModuleGlobalIlluminationURP.SkinnedMeshesOptions, index);
    public void SetGlobalIlluminationOverrideLayers(int index) => ChangedGlobalIllumination().Layers = BasisCameraCaptureOverrides.Option(SMModuleGlobalIlluminationURP.LayersOptions, index);
    public void SetGlobalIlluminationOverrideQuality(int index) => ChangedGlobalIllumination().Quality = BasisCameraCaptureOverrides.Option(SMModuleGlobalIlluminationURP.QualityOptions, index);
    public void SetGlobalIlluminationOverrideFallback(int index) => ChangedGlobalIllumination().Fallback = BasisCameraCaptureOverrides.Option(SMModuleGlobalIlluminationURP.FallbackOptions, index);
    public void SetGlobalIlluminationOverrideIgnoreBakedEmission(bool value) => ChangedGlobalIllumination().IgnoreBakedEmission = value;
    public void SetGlobalIlluminationOverrideIntensity(float value) => ChangedGlobalIllumination().Intensity = value;
    public void SetGlobalIlluminationOverrideSaturation(float value) => ChangedGlobalIllumination().Saturation = value;
    public void SetGlobalIlluminationOverrideObscurance(float value) => ChangedGlobalIllumination().Obscurance = value;
    public void SetGlobalIlluminationOverrideRayLength(float value) => ChangedGlobalIllumination().RayLength = value;
    public void SetGlobalIlluminationOverrideWideBlur(bool value) => ChangedGlobalIllumination().WideBlur = value;
    public void SetGlobalIlluminationOverrideRayReuse(bool value) => ChangedGlobalIllumination().RayReuse = value;
    public void SetGlobalIlluminationOverrideEmitters(bool value) => ChangedGlobalIllumination().Emitters = value;
    public void SetGlobalIlluminationOverrideEmitterIntensity(float value) => ChangedGlobalIllumination().EmitterIntensity = value;
    public void SetGlobalIlluminationOverrideSpecular(bool value) => ChangedGlobalIllumination().Specular = value;
    public void SetGlobalIlluminationOverrideObscuranceRadius(float value) => ChangedGlobalIllumination().ObscuranceRadius = value;
    public void SetGlobalIlluminationOverrideFadeDistance(float value) => ChangedGlobalIllumination().FadeDistance = value;
    public void SetGlobalIlluminationOverrideNormalBias(float value) => ChangedGlobalIllumination().NormalBias = value;
    public void SetGlobalIlluminationOverrideDistanceBias(float value) => ChangedGlobalIllumination().DistanceBias = value;
    public void SetGlobalIlluminationOverrideBounceThreshold(float value) => ChangedGlobalIllumination().BounceThreshold = value;
    public void SetGlobalIlluminationOverrideFireflyClamp(float value) => ChangedGlobalIllumination().FireflyClamp = value;
    public void SetGlobalIlluminationOverrideReflectionProbes(bool value) => ChangedGlobalIllumination().ReflectionProbes = value;
    public void SetGlobalIlluminationOverrideMirrors(bool value) => ChangedGlobalIllumination().Mirrors = value;
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
    private BasisRTAOCaptureOverride rtaoOverride = BasisCameraCaptureOverrides.DefaultRTAO();
    public bool OverrideRTAO { get; private set; }
    public BasisRTAOCaptureOverride RTAOOverride => rtaoOverride;
    public void SetOverrideRTAO(bool enabled)
    {
        OverrideRTAO = enabled;
        ForgetOwnEffects();
    }
    private BasisRTAOCaptureOverride? CaptureRTAO => OverrideRTAO && EffectUse(BasisCameraEffect.AmbientOcclusion) != BasisCameraEffectUse.Off ? RTAOOverride : (BasisRTAOCaptureOverride?)null;
    private ref BasisRTAOCaptureOverride ChangedRTAO()
    {
        ForgetOwnEffects();
        return ref rtaoOverride;
    }
    public void SetRTAOOverrideMode(int index) => ChangedRTAO().Mode = index == 1 ? BasisRTAOIntegration.ModeRayTraced : BasisRTAOIntegration.ModeScreenSpace;
    public void SetRTAOOverrideIntensity(float value) => ChangedRTAO().Intensity = value;
    public void SetRTAOOverrideRadius(float value) => ChangedRTAO().Radius = value;
    public void SetRTAOOverrideApplyMode(int index) => ChangedRTAO().ApplyMode = index == 1 ? BasisRTAOIntegration.ApplyFinalImage : BasisRTAOIntegration.ApplyLighting;
    public void SetRTAOOverrideDenoisePasses(int passes) => ChangedRTAO().DenoisePasses = Mathf.Clamp(passes, 0, 3);
    public void SetRTAOOverrideDirectStrength(float value) => ChangedRTAO().DirectStrength = value;
    public void SetRTAOOverrideLayers(int index) => ChangedRTAO().Layers = index switch { 1 => "World", 2 => "World And Avatars", _ => "Avatars" };
    public void SetRTAOOverrideSkinnedMeshes(int index) => ChangedRTAO().SkinnedMeshes = index == 1 ? "Proxy" : "Off";
    public void SetRTAOOverrideNormalBias(float value) => ChangedRTAO().NormalBias = value;
    public void SetRTAOOverrideDistanceBias(float value) => ChangedRTAO().DistanceBias = value;
    public void SetRTAOOverrideFalloff(float value) => ChangedRTAO().Falloff = value;
    public void SetRTAOOverridePower(float value) => ChangedRTAO().Power = value;
    public void SetRTAOOverrideFadeStart(float value) => ChangedRTAO().FadeStart = value;
    public void SetRTAOOverrideFadeEnd(float value) => ChangedRTAO().FadeEnd = value;
    public void SetRTAOOverrideSpecularRelief(float value) => ChangedRTAO().SpecularRelief = value;
#endif
}
