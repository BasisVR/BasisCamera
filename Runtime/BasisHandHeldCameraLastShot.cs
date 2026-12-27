using Basis;
using Basis.ImagePickup;
using System.IO;
using UnityEngine;
public partial class BasisHandHeldCamera
{
    public enum LastShotKind { None, Photo, Gif, Video }
    private enum LastShotState { Saving, Ready, Converting, Spawned }
    private LastShotState lastShotState;
    private BasisCameraPrintResize.PrintCopy lastShotCopy;
    private BasisVideoCardJob videoCard;
    private string lastShotPath, videoCardPath;
    private bool spawnOnceSaved;
    /// <summary>What the last thing taken with this camera was. None when it cannot become an image card.</summary>
    public LastShotKind LastShot { get; private set; }
    /// <summary>Videos and GIFs saved so far.</summary>
    public int ClipsSaved { get; private set; }
    /// <summary>True while the last shot can still be placed in the world by <see cref="SpawnLastShot"/>.</summary>
    public bool CanSpawnLastShot => LastShot switch
    {
        LastShotKind.None => false,
        LastShotKind.Video => lastShotState == LastShotState.Ready && videoCard == null,
        _ => lastShotState == LastShotState.Ready || (lastShotState == LastShotState.Saving && !spawnOnceSaved && !printPhotoEnabled),
    };
    /// <summary>True while the last video is being turned into a card.</summary>
    public bool IsConvertingLastShot => lastShotState == LastShotState.Converting;
    public float LastShotProgress => videoCard != null ? videoCard.Progress : 0f;

    /// <summary>
    /// Places the last photo, GIF or video in the world as a shared image card. A photo still being saved
    /// follows once it is, and a video is first turned into a silent moving picture.
    /// </summary>
    public bool SpawnLastShot()
    {
        if (!CanSpawnLastShot) return false;
        if (lastShotState == LastShotState.Saving)
        {
            spawnOnceSaved = true;
            return true;
        }
        if (LastShot == LastShotKind.Video)
        {
            // Refuses with its own notice, before the work of converting.
            if (BasisNetworkModeration.GlobalImagesLocked && !BasisNetworkModeration.LocalPlayerHasGlobalLockBypass()) return BasisImagePickupManager.SpawnFromFile(lastShotPath);
            lastShotState = LastShotState.Converting;
            videoCardPath = lastShotPath;
            videoCard = new BasisVideoCardJob(lastShotPath, Application.temporaryCachePath);
            videoCard.Start();
            return true;
        }
        lastShotState = LastShotState.Spawned;
        if (LastShot == LastShotKind.Photo) BasisCameraPrintPhoto.Spawn(lastShotPath, lastShotCopy, ref lastResizeNoticeFor);
        else BasisImagePickupManager.SpawnFromFile(lastShotPath);
        lastShotCopy = default;
        return true;
    }
    private void BeginLastShot()
    {
        LastShot = BasisCameraCaptureFormats.IsExr(captureFormat) ? LastShotKind.None : LastShotKind.Photo;
        lastShotState = LastShotState.Saving;
        lastShotPath = null;
        lastShotCopy = default;
        spawnOnceSaved = false;
    }
    private void FinishLastShot(LastShotKind kind, string path, BasisCameraPrintResize.PrintCopy copy = default)
    {
        bool spawn = kind != LastShotKind.Video && (printPhotoEnabled || (kind == LastShotKind.Photo && spawnOnceSaved));
        LastShot = path.EndsWith(".exr", System.StringComparison.OrdinalIgnoreCase) ? LastShotKind.None : kind;
        lastShotPath = path;
        lastShotCopy = copy;
        lastShotState = LastShotState.Ready;
        spawnOnceSaved = false;
        if (spawn) SpawnLastShot();
        TellExtensionsShotSaved(kind, path);
    }
    private void FinishLastClip(LastShotKind kind, string path)
    {
        ClipsSaved++;
        FinishLastShot(kind, path);
    }
    private void TickVideoCard()
    {
        if (videoCard == null || !videoCard.IsFinished) return;
        BasisVideoCardJob done = videoCard;
        videoCard = null;
        bool spawned = done.Gif != null && BasisImagePickupManager.SpawnFromImageData(done.Gif, Path.GetFileNameWithoutExtension(videoCardPath) + ".gif");
        if (done.Gif == null) BasisDebug.LogError($"Could not turn the video into an image card: {done.Failure}", BasisDebug.LogTag.Camera);
        if (lastShotPath == videoCardPath) lastShotState = spawned ? LastShotState.Spawned : LastShotState.Ready;
    }
    private void ShutdownVideoCard()
    {
        videoCard?.Cancel();
        videoCard = null;
    }
}
