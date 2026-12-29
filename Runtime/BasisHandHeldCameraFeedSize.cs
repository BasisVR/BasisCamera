using UnityEngine;
public partial class BasisHandHeldCamera
{
    private readonly BasisCameraFeedNeeds feedNeeds = new BasisCameraFeedNeeds();
    private Vector2Int feedSize;

    /// <summary>
    /// Asks for a feed at least this large while <paramref name="user"/> runs; call it before the first frame is taken and take it back
    /// with <see cref="ReleaseFeedSize"/>. The feed grows at once if it has to. As long as anyone asks, a size that covers every need
    /// stays: the window, the fit or the resolution changing on the way waits for the last one to finish.
    /// </summary>
    internal void RequestFeedSize(BasisCameraFeedUser user, int width, int height)
    {
        if (feedNeeds.Set(user, width, height) && PreviewFeedSizeIsStale()) ApplyPreviewResolution();
    }
    internal void ReleaseFeedSize(BasisCameraFeedUser user) => RequestFeedSize(user, 0, 0);

    /// <summary>The size the feed is made at outside a photo: the preview's or, on a window, Direct To Screen's, raised to what was asked for.</summary>
    internal void GetPreviewFeedSize(out int width, out int height)
    {
        width = PreviewCaptureWidth;
        height = PreviewCaptureHeight;
        if (feedNeeds.Any && feedSize.x > 0 && feedNeeds.CoveredBy(feedSize))
        {
            (width, height) = (feedSize.x, feedSize.y);
            return;
        }
        if (IsDirectToScreenPresenting && directToScreenWindow.x > 0)
        {
            BasisCameraDirectToScreen.FeedSize(DirectToScreenResolution, DirectToScreenFit, PreviewCaptureWidth, PreviewCaptureHeight, directToScreenWindow.x, directToScreenWindow.y, BasisCameraUpright.IsOnItsSide(PictureTurns), out width, out height);
        }
        Vector2Int raised = feedNeeds.Raise(new Vector2Int(width, height));
        (width, height) = (raised.x, raised.y);
    }
#if UNITY_INCLUDE_TESTS
    public void RequestFeedSizeForTest(BasisCameraFeedUser user, int width, int height) => RequestFeedSize(user, width, height);
    public Vector2Int PreviewFeedSizeForTest
    {
        get
        {
            GetPreviewFeedSize(out int width, out int height);
            return new Vector2Int(width, height);
        }
    }
#endif
    private bool PreviewFeedSizeIsStale()
    {
        if (captureInFlight || renderTexture == null) return false;
        GetPreviewFeedSize(out int width, out int height);
        return renderTexture.width != width || renderTexture.height != height;
    }
}
