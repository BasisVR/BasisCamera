using Basis.Scripts.Rendering;
using Unity.Scripting.LifecycleManagement;

/// <summary>How long a photo with ray tracing in it may take.</summary>
public partial class BasisHandHeldCamera
{
    /// <summary>In the order of <see cref="BasisRayTracedPhotoQuality"/>, which begins at one.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] RayTracedPhotoKeys = { "camera.rayTracedPhoto.fast", "camera.rayTracedPhoto.good", "camera.rayTracedPhoto.best" };

    public BasisRayTracedPhotoQuality RayTracedPhotoQuality { get; private set; } = BasisRayTracedPhotoQuality.Good;
    public void SetRayTracedPhotoQuality(BasisRayTracedPhotoQuality quality) => RayTracedPhotoQuality = BasisRayTracedPhoto.Sanitize((int)quality);

    /// <summary>Whether anything in a photo from this camera is traced as things stand. A 360 photo has none of it.</summary>
    public bool PhotoIsRayTraced
    {
        get
        {
            if (capture360Enabled) return false;
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            if (SMModuleGlobalIlluminationURP.CaptureIsTraced(CaptureGlobalIllumination, WantedEffect(BasisCameraEffect.GlobalIllumination), WantedEffect(BasisCameraEffect.Reflections))) return true;
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            if (BasisRTAOIntegration.CaptureIsTraced(CaptureRTAO, WantedEffect(BasisCameraEffect.AmbientOcclusion))) return true;
#endif
            return false;
        }
    }
}
