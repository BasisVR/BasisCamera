using System.Collections.Generic;
using UnityEngine;
public partial class BasisHandHeldCamera
{
    /// <summary>A window being dragged is followed once it has rested this long, so the feed is not made anew on every frame of the drag.</summary>
    private const float DirectToScreenWindowRestSeconds = 0.25f;
    private BasisCameraDirectToScreenOutput directToScreenOutput;
    private Vector2Int directToScreenWindow, directToScreenWindowNow;
    private float directToScreenWindowSince;
    public bool DirectToScreen { get; private set; }
    public BasisCameraDirectToScreenFit DirectToScreenFit { get; private set; }
    public BasisCameraDirectToScreenResolution DirectToScreenResolution { get; private set; }
    public int DirectToScreenDisplay { get; private set; }
    public Vector2 DirectToScreenAlignment { get; private set; } = BasisCameraDirectToScreen.DefaultAlignment;
    public bool IsDirectToScreenPresenting => directToScreenOutput != null && directToScreenOutput.IsPresenting;
    public bool DirectToScreenFeedFollowsWindow => DirectToScreenFit == BasisCameraDirectToScreenFit.MatchWindow && IsDirectToScreenPresenting;
    public BasisCameraDirectToScreenState DirectToScreenState
    {
        get
        {
            if (!DirectToScreen) return BasisCameraDirectToScreenState.Off;
            if (!BasisCameraDirectToScreen.IsSupported) return BasisCameraDirectToScreenState.Unsupported;
            if (!BodyAllowsLiveFeed) return BasisCameraDirectToScreenState.NoOutputSocket;
            if (!BasisCameraDirectToScreen.IsDisplayConnected(DirectToScreenDisplay)) return BasisCameraDirectToScreenState.DisplayNotConnected;
            if (DirectToScreenDisplay == 0 && !BasisCameraDirectToScreen.IsInVR) return BasisCameraDirectToScreenState.WaitingForVR;
            return IsDirectToScreenPresenting ? BasisCameraDirectToScreenState.Presenting : BasisCameraDirectToScreenState.WaitingForVR;
        }
    }
    public void SetDirectToScreen(bool enabled)
    {
        if (DirectToScreen == enabled) return;
        DirectToScreen = enabled;

        if (enabled)
        {
            IReadOnlyList<BasisHandHeldCamera> cameras = BasisHandHeldCameraRegistry.Cameras;
            for (int Index = 0; Index < cameras.Count; Index++)
            {
                BasisHandHeldCamera other = cameras[Index];
                if (other != null && !ReferenceEquals(other, this) && other.DirectToScreen) other.SetDirectToScreen(false);
            }
        }

        RefreshDirectToScreen();
    }
    public void SetDirectToScreenFit(BasisCameraDirectToScreenFit fit)
    {
        fit = BasisCameraDirectToScreen.SanitizeFit((int)fit);
        if (DirectToScreenFit == fit) return;
        DirectToScreenFit = fit;
        if (PreviewFeedSizeIsStale()) ApplyPreviewResolution();
    }
    public void SetDirectToScreenResolution(BasisCameraDirectToScreenResolution resolution)
    {
        resolution = BasisCameraDirectToScreen.SanitizeResolution((int)resolution);
        if (DirectToScreenResolution == resolution) return;
        DirectToScreenResolution = resolution;
        if (PreviewFeedSizeIsStale()) ApplyPreviewResolution();
    }
    public void SetDirectToScreenDisplay(int display)
    {
        display = BasisCameraDirectToScreen.SanitizeDisplay(display);
        if (DirectToScreenDisplay == display) return;
        DirectToScreenDisplay = display;
        if (IsDirectToScreenPresenting) directToScreenOutput.Stop();
        RefreshDirectToScreen();
    }
    public void SetDirectToScreenAlignment(float horizontal, float vertical) => DirectToScreenAlignment = new Vector2(Mathf.Clamp01(horizontal), Mathf.Clamp01(vertical));
    public void RefreshDirectToScreen()
    {
        if (WantsDirectToScreenNow())
        {
            if (directToScreenOutput == null) directToScreenOutput = BasisCameraDirectToScreenOutput.Create(this);
            directToScreenOutput.Present(renderTexture, DirectToScreenDisplay);
            FollowDirectToScreenWindow(true);
        }
        else if (directToScreenOutput != null)
        {
            directToScreenOutput.Stop();
        }

        if (PreviewFeedSizeIsStale()) ApplyPreviewResolution();
        UpdateRenderGate();
    }
    private void FollowDirectToScreenWindow(bool atOnce)
    {
        if (!directToScreenOutput.TryGetWindowSize(out int width, out int height)) return;

        Vector2Int window = new Vector2Int(width, height);
        float now = Time.unscaledTime;
        if (window != directToScreenWindowNow)
        {
            directToScreenWindowNow = window;
            directToScreenWindowSince = now;
        }
        if (atOnce || directToScreenWindow.x <= 0 || now - directToScreenWindowSince >= DirectToScreenWindowRestSeconds) directToScreenWindow = window;
    }
    private bool WantsDirectToScreenNow() => BasisCameraDirectToScreen.ShouldPresent(DirectToScreen, BasisCameraDirectToScreen.IsInVR, BodyAllowsLiveFeed, BasisCameraDirectToScreen.IsSupported, DirectToScreenDisplay, BasisCameraDirectToScreen.IsDisplayConnected(DirectToScreenDisplay)) && captureCamera != null && isActiveAndEnabled;
    private void TickDirectToScreen()
    {
        if (WantsDirectToScreenNow() != IsDirectToScreenPresenting)
        {
            RefreshDirectToScreen();
            return;
        }
        if (IsDirectToScreenPresenting) FollowDirectToScreenWindow(false);
        if (PreviewFeedSizeIsStale()) ApplyPreviewResolution();
    }
    private void ShutdownDirectToScreen()
    {
        if (directToScreenOutput == null) return;
        directToScreenOutput.Stop();
        directToScreenOutput = null;
    }
}
