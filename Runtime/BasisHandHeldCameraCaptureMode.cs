using Basis.HandheldCameraSystem;
using UnityEngine;
public partial class BasisHandHeldCamera
{
    public const int TimerSeconds = 5;
    [Header("On-camera Screen")]
    public HandheldCameraScreen OnCameraScreen;
    [Tooltip("Which material on the Renderer is the picture. The body is one mesh, so the screen is one of several.")]
    [SerializeField] private int screenMaterialIndex;
    /// <summary>Counts every shutter release, so the screen can blink for one however it was set off.</summary>
    public int ShotsTaken { get; private set; }
    internal bool IsCapturing => captureInFlight;
    public CaptureMode CaptureMode { get; private set; } = CaptureModes.Photo;
    /// <summary>Changes what the shutter does. Ignored while the current mode is counting down or recording.</summary>
    public bool SetCaptureMode(CaptureMode mode)
    {
        if (mode == null || mode == CaptureMode || CaptureMode.IsBusy(this)) return false;
        CaptureMode = mode;
        return true;
    }
    public void PrimaryAction()
    {
        if (CaptureMode.CanUsePrimary(this)) CaptureMode.PrimaryAction(this);
    }
    private void TickOnCameraScreen()
    {
        RefreshCaptureMode();
        if (OnCameraScreen == null || onPropUIHidden) return;
        try
        {
            OnCameraScreen.Tick();
        }
        catch (System.Exception e) when (!CaptureModes.IsBuiltIn(CaptureMode))
        {
            BasisDebug.LogError($"Camera mode '{CaptureMode.Name}' failed and was removed: {e}", BasisDebug.LogTag.Camera);
            CaptureModes.RemoveMode(CaptureMode.Name);
            CaptureMode = CaptureModes.Photo;
        }
    }
    /// <summary>Moves off a mode that has been removed or replaced, once it has finished what it was doing.</summary>
    public void RefreshCaptureMode()
    {
        CaptureMode current = CaptureModes.Find(CaptureMode.Name);
        if (current == CaptureMode || CaptureModes.All.Count == 0 || CaptureMode.IsBusy(this)) return;
        CaptureMode = current ?? CaptureModes.All[0];
    }
    private void AssignViewfinderMaterial()
    {
        Material[] materials = Renderer.sharedMaterials;
        if (screenMaterialIndex < 0 || screenMaterialIndex >= materials.Length)
        {
            Renderer.sharedMaterial = actualMaterial;
            return;
        }
        materials[screenMaterialIndex] = actualMaterial;
        Renderer.sharedMaterials = materials;
    }
}
