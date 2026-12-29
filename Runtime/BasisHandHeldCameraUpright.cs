using Basis.BasisUI;
using UnityEngine;

/// <summary>
/// Upright Pictures. The feed stays as the camera's own screen shows it, so turning the camera costs no new textures and does not change its zoom;
/// what goes into a file, a stream or onto a monitor is turned on the way there.
/// </summary>
public partial class BasisHandHeldCamera
{
    private const float UprightHold = 0.2f;

    private BasisCameraOrientation lensOrientation;
    private float lensOrientationCooldown;
    private RenderTexture uprightScreenTexture;

    public BasisCameraUprightPictures UprightPictures { get; private set; }
    public BasisCameraStreamFit StreamFit { get; private set; }

    public void SetUprightPictures(BasisCameraUprightPictures pictures) => UprightPictures = BasisCameraUpright.SanitizePictures((int)pictures);
    public void SetStreamFit(BasisCameraStreamFit fit) => StreamFit = BasisCameraUpright.SanitizeStreamFit((int)fit);

    /// <summary>Quarter turns the picture needs to stand upright, 0 to 3. A scan keeps every picture in one shape.</summary>
    public int PictureTurns
    {
        get
        {
            if (IsPhotogrammetryActive)
            {
                return 0;
            }
            return UprightPictures switch
            {
                BasisCameraUprightPictures.Wide => 0,
                BasisCameraUprightPictures.OnlyWithRotate => LensQuarterTurns,
                _ => BasisCameraUpright.TurnsOf(lensOrientation)
            };
        }
    }

    /// <summary>What a monitor shows: the feed, turned when it has to be.</summary>
    public RenderTexture ScreenTexture => PictureTurns != 0 && uprightScreenTexture != null ? uprightScreenTexture : OutputTexture;

    /// <summary>The way the lens is held, by the rule that turns the buttons on the camera's screen.</summary>
    private void TickUpright()
    {
        if (captureCamera != null && Time.time >= lensOrientationCooldown)
        {
            Transform lens = captureCamera.transform;
            BasisCameraOrientation held = BasisHandHeldCameraInteractable.PickOrientation(lensOrientation, lens.right.y, lens.up.y);
            if (held != lensOrientation)
            {
                lensOrientation = held;
                lensOrientationCooldown = Time.time + UprightHold;
            }
        }
        int turns = PictureTurns;
        if (turns == 0 || !IsDirectToScreenPresenting)
        {
            BasisCameraRenderTargets.Release(ref uprightScreenTexture);
            return;
        }
        RenderTexture feed = OutputTexture;
        if (feed != null)
        {
            BasisCameraUpright.EnsureTurned(ref uprightScreenTexture, feed, turns);
            BasisCameraUpright.Blit(feed, uprightScreenTexture, turns, false);
        }
    }

    /// <summary>A stream keeps its size. A picture that is tall in it, or the other way round, gets bars or is cut to fill it.</summary>
    private void BlitToStream(Texture source, RenderTexture target, bool flipRows)
    {
        int turns = PictureTurns;
        BasisCameraUpright.Blit(source, target, turns, StreamNeedsBars(source, target, turns), flipRows);
    }
    private bool StreamNeedsBars(Texture source, RenderTexture target, int turns)
    {
        return StreamFit == BasisCameraStreamFit.Fit && BasisCameraUpright.IsOnItsSide(turns) && source.width > source.height == target.width > target.height;
    }
    private void ReleaseUpright() => BasisCameraRenderTargets.Release(ref uprightScreenTexture);

#if UNITY_INCLUDE_TESTS
    public void TickUprightForTest() => TickUpright();
#endif
}
