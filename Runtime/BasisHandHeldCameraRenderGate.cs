using Basis.Scripts.UI.NamePlate;
using Basis;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Helpers;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
public partial class BasisHandHeldCamera
{
    private BasisRenderRateLimiter renderRateLimiter;
    private BasisMeshRendererCheck basisMeshRendererCheck;
    private bool rendererVisible = true, panelPreviewActive;
    private readonly BasisCameraGrain grain = new BasisCameraGrain();
    private readonly BasisCameraBlur blur = new BasisCameraBlur();
    private bool HasOffPropFeedConsumer => IsAnyVideoOutputActive || IsGifRecording || IsVideoRecording || IsPhotogrammetryActive || panelPreviewActive || IsPuckPreviewVisible || IsDirectToScreenPresenting;
    public void SetPanelPreviewActive(bool active)
    {
        if (panelPreviewActive == active) return;
        panelPreviewActive = active;
        UpdateRenderGate();
    }
    private void InitializeMeshRendererCheck()
    {
        basisMeshRendererCheck = BasisHelpers.GetOrAddComponent<BasisMeshRendererCheck>(Renderer.gameObject);
        basisMeshRendererCheck.Check += VisibilityFlag;
    }
    private void UnsubscribeMeshRendererCheck()
    {
        if (basisMeshRendererCheck != null) basisMeshRendererCheck.Check -= VisibilityFlag;
    }
    private void UpdateRenderGate()
    {
        // Left open only when a render broke off half way.
        EndOwnEffects();
        EndLens();
        grain.End();
        blur.End();
        ReleaseWorldFog();
        if (captureCamera == null) return;

        if (WaitingForCaptureLight || (!rendererVisible && !cameraHidden && !HasOffPropFeedConsumer))
        {
            captureCamera.enabled = false;
            return;
        }

        float targetHz = BasisSettingsDefaults.HandHeldCameraRenderHz.RawValue;
        targetHz = BasisCameraRenderRate.Floor(targetHz, IsAnyVideoOutputActive, VideoOutputSettings.FrameRate);
        targetHz = BasisCameraRenderRate.Floor(targetHz, IsGifRecording, gifRecorder.FrameRate);
        targetHz = BasisCameraRenderRate.Floor(targetHz, IsVideoRecording, videoRecorder.FrameRate);
        targetHz = BasisCameraRenderRate.Floor(targetHz, BasisCameraRenderRate.IsPinnedByRecording, BasisCameraRenderRate.RecordingHz);
        bool limitEnabled = BasisSettingsDefaults.LimitHandHeldCameraRate.RawValue && !IsDirectToScreenPresenting;

        captureCamera.enabled = renderRateLimiter.AllowThisFrame(Time.unscaledDeltaTime, targetHz, limitEnabled);
    }
    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera renderingCamera)
    {
        if (!ReferenceEquals(renderingCamera, captureCamera)) return;
        BasisLocalAvatarDriver.ScaleHeadToNormal();
        BeginOwnEffects();
        BeginLens();
        BasisNamePlateViews.Begin(captureCamera, ShowNamePlates);
        grain.Begin(MetaData?.filmGrain, Mathf.Min(captureCamera.pixelWidth, captureCamera.pixelHeight));
        EnqueueBlur();
        HoldWorldFog();
        EnqueueRenderPasses();
    }
    private void OnEndCameraRendering(ScriptableRenderContext context, Camera renderingCamera)
    {
        if (!ReferenceEquals(renderingCamera, captureCamera)) return;
        focusPick?.Draw();
        lookAtPick?.Draw();
        BasisNamePlateViews.End();
        EndOwnEffects();
        EndLens();
        grain.End();
        blur.End();
        ReleaseWorldFog();
        MarkStreamFrameFresh();
        feedRenderedAt = Time.unscaledTimeAsDouble;
        NotePhotogrammetryRender();
        MarkRenderPassesRendered();
    }
    private void EnqueueBlur()
    {
        ScriptableRenderer renderer = CameraData != null && CameraData.renderPostProcessing ? CameraData.scriptableRenderer : null;
        if (renderer != null && blur.Begin(MetaData?.depthOfField, MetaData?.bloom, Mathf.Min(captureCamera.pixelWidth, captureCamera.pixelHeight), SharpZone, BlurFocalLength, PhysicalCamera ? BasisCameraFilm.CircleScale(FilmHeight) / drawnWider : 1f, out ScriptableRenderPass pass))
        {
            renderer.EnqueuePass(pass);
        }
    }
    private void VisibilityFlag(bool isVisible)
    {
        if (BasisLocalPlayer.Instance == null) return;

        rendererVisible = isVisible;
        UpdateRenderGate();
    }
#if UNITY_INCLUDE_TESTS
    public void SetRendererVisibleForTest(bool visible)
    {
        rendererVisible = visible;
        UpdateRenderGate();
    }
#endif
}
