using Basis.BasisUI;
using Basis.Cinematics;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.UI;
public partial class BasisHandHeldCamera
{
    private const float SpawnForwardOffset = 0.5f;
    private Canvas onPropUICanvas;
    private GraphicRaycaster onPropUIRaycaster;
    private Collider onPropUICollider;
    private Renderer[] cameraBodyRenderers;
    private bool onPropUIHidden, cameraHidden, dismissed, bodyInTheWay;
    public bool IsCameraHidden => cameraHidden;
    /// <summary>True while the camera's body is hidden from this player because it is right up against their view.</summary>
    public bool IsBodyInTheWay => bodyInTheWay;
    public bool IsClosedHidden => dismissed && cameraHidden;
    public void CloseToHidden()
    {
        dismissed = true;
        SetCameraHidden(true);
    }
    public void SetCameraHidden(bool hidden)
    {
        if (cameraHidden == hidden) return;
        cameraHidden = hidden;

        if (!hidden) dismissed = false;

        ApplyBodyVisibility();

        UpdateRenderGate();
        UpdateOnPropUIVisibility();
        UpdateHiddenInputLocks();
    }
    private void ApplyBodyVisibility() => BasisCameraDetachedMarkers.SetRenderersEnabled(cameraBodyRenderers, !cameraHidden && !bodyInTheWay);
    /// <summary>On desktop the body is held in front of the eye as the controls, so only a headset can have it in the way.</summary>
    private void UpdateBodyInTheWay()
    {
        bool inTheWay = !BasisDeviceManagement.IsUserInDesktop() && IsInTheWay(BasisCameraDetachedMarkers.DistanceToRenderers(BasisLocalCameraDriver.Position, cameraBodyRenderers), bodyInTheWay);
        if (inTheWay == bodyInTheWay) return;
        bodyInTheWay = inTheWay;
        ApplyBodyVisibility();
    }
    public void RevealAsFreshSpawn()
    {
        SetCameraHidden(false);
        ClearModifiers();
        PinSpace = CameraPinSpace.HandHeld;
        AcquireCursorLock();
    }
    public void TeleportInFrontOfPlayer()
    {
        if (!BasisLocalCameraDriver.HasInstance || captureCamera == null) return;

        SetCameraHidden(false);

        Vector3 headPos = BasisLocalCameraDriver.HeadPosition, forward = BasisLocalCameraDriver.HeadForward();
        forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;

        Modifiers.follow.positionOffset = BasisCameraFollowSettings.Default.positionOffset;
        PlaceWorldPinned(headPos + forward * SpawnForwardOffset, Quaternion.LookRotation(forward, Vector3.up));
    }
    public void SetOnPropUIHidden(bool hidden)
    {
        if (onPropUIHidden == hidden || onPropUICanvas == null) return;
        onPropUIHidden = hidden;
        onPropUICanvas.enabled = !hidden;
        if (onPropUIRaycaster != null) onPropUIRaycaster.enabled = !hidden;
        if (onPropUICollider != null) onPropUICollider.enabled = !hidden;
    }
    private void CacheOnPropUI()
    {
        cameraBodyRenderers = GetComponentsInChildren<Renderer>(true);

        onPropUICanvas = GetComponentInChildren<Canvas>(true);
        if (onPropUICanvas == null) return;
        onPropUICanvas.TryGetComponent(out onPropUIRaycaster);
        onPropUICanvas.TryGetComponent(out onPropUICollider);
    }
    private void UpdateHiddenInputLocks()
    {
        if (!BasisDeviceManagement.IsUserInDesktop() || IsFlying) return;

        if (cameraHidden)
        {
            ReleasePlayerLocks();
            ReleaseCursorLock();
            return;
        }

        AcquireCursorLock();
    }
    private void UpdateOnPropUIVisibility() => SetOnPropUIHidden(cameraHidden || bodyInTheWay || (BasisDeviceManagement.IsUserInDesktop() && BasisMainMenu.Instance != null));
}
