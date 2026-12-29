using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
[AutoStaticsCleanup]
public static partial class BasisCameraRenderRate
{
    public const float MinHz = 1f, MaxHz = 120f;
    private static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
    private static int pinHolders;
    private static bool savedLimit;
    private static float savedHz, appliedHz;
    public static bool IsPinnedByRecording => pinHolders > 0;
    /// <summary>The display's own rate while a recording holds the camera to it, which may lie above the slider's range.</summary>
    public static float RecordingHz { get; private set; }
    public static float Floor(float hz, bool consuming, float consumerHz) => consuming && consumerHz > 0f ? Mathf.Max(hz, consumerHz) : hz;
    public static void Pin()
    {
        if (pinHolders++ != 0) return;

        savedLimit = BasisSettingsDefaults.LimitHandHeldCameraRate.RawValue;
        savedHz = BasisSettingsDefaults.HandHeldCameraRenderHz.RawValue;
        RecordingHz = DisplayRefreshHz();
        appliedHz = Mathf.Clamp(RecordingHz, MinHz, MaxHz);
        BasisSettingsDefaults.HandHeldCameraRenderHz.SetValueWithoutNotify(appliedHz);
        BasisSettingsDefaults.LimitHandHeldCameraRate.SetValueWithoutNotify(true);
    }
    public static void Unpin()
    {
        if (--pinHolders > 0) return;

        BasisSettingsDefaults.LimitHandHeldCameraRate.SetValueWithoutNotify(savedLimit);
        if (Mathf.Approximately(BasisSettingsDefaults.HandHeldCameraRenderHz.RawValue, appliedHz)) BasisSettingsDefaults.HandHeldCameraRenderHz.SetValueWithoutNotify(savedHz);
    }
    /// <summary>The headset's refresh rate, false outside VR or while it is not known.</summary>
    public static bool TryGetHeadsetHz(out float headsetHz)
    {
        headsetHz = 0f;
        if (XRSettings.isDeviceActive)
        {
            SubsystemManager.GetSubsystems(displays);
            for (int Index = 0; Index < displays.Count; Index++)
            {
                XRDisplaySubsystem display = displays[Index];
                if (display == null || !display.running) continue;
                if (display.TryGetDisplayRefreshRate(out headsetHz) && headsetHz > 0f) return true;
            }
        }
        return false;
    }
    private static float DisplayRefreshHz()
    {
        if (TryGetHeadsetHz(out float headsetHz)) return headsetHz;

        double screenHz = Screen.currentResolution.refreshRateRatio.value;
        return screenHz > 0.0 ? (float)screenHz : 60f;
    }
}
