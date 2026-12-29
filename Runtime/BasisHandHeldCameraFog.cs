using UnityEngine;
public partial class BasisHandHeldCamera
{
    public const string FogKey = "camera.section.fog";
    /// <summary>In the order they are saved: 0 the world's, 1 none.</summary>
    public static readonly string[] FogKeys = { "camera.fog.world", "ui.option.off" };
    private bool worldFogHeld;

    /// <summary>Whether this camera leaves out all fog: the world's, volumetric fog, and the fog of its own from the settings panel.</summary>
    public bool FogOff { get; private set; }
    public void SetFogOff(bool off)
    {
        if (FogOff == off) return;
        FogOff = off;
        UpdateVolumetricFogSource();
    }

    // The world's fog has no switch for one camera, so it is off for everything only while this one renders.
    private void HoldWorldFog()
    {
        if (!FogOff || worldFogHeld || !RenderSettings.fog) return;
        worldFogHeld = true;
        RenderSettings.fog = false;
    }
    private void ReleaseWorldFog()
    {
        if (!worldFogHeld) return;
        worldFogHeld = false;
        RenderSettings.fog = true;
    }
#if UNITY_INCLUDE_TESTS
    public void HoldWorldFogForTest() => HoldWorldFog();
    public void ReleaseWorldFogForTest() => ReleaseWorldFog();
#endif
}
