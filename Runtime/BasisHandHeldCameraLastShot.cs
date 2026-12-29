using Basis;
using Basis.ImagePickup;
using Basis.Scripts.Platform;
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
    /// <summary>Videos, GIFs and photogrammetry sessions saved so far.</summary>
    public int ClipsSaved { get; private set; }
    /// <summary>The folder of the last clip when it was a photogrammetry session, else null.</summary>
    public string LastClipFolder { get; private set; }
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
    /// Places the last photo or GIF in the world as a shared image card, and a video as a player with its sound.
    /// A photo still being saved follows once it is. An AVI, or a video with no media
    /// player to take it, is turned into a silent moving picture instead.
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
            if (CanShareAsVideo(lastShotPath))
            {
                // The media player takes it like a file dropped on the window, and says why where it is not allowed.
                BasisDesktopFileDrop.SubmitDroppedFiles(new[] { lastShotPath });
                if (!BasisNetworkModeration.MediaPlayerBlockedLocally && !BasisNetworkModeration.VideoClipsBlockedLocally && FitsTheClipLimit(lastShotPath)) lastShotState = LastShotState.Spawned;
                return true;
            }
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
    private static bool CanShareAsVideo(string path)
    {
        // The media player has no decoder for the Motion JPEG pictures of an AVI.
        if (path.EndsWith(".avi", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (!BasisDesktopFileDrop.IsAcceptedFile(path)) return false;
        return File.Exists(path);
    }
    private static bool FitsTheClipLimit(string path)
    {
        FileInfo file = new FileInfo(path);
        return file.Exists && file.Length <= BasisNetworkModeration.GlobalVideoClipMaxMegabytes * 1024L * 1024L;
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
        LastClipFolder = null;
        FinishLastShot(kind, path);
    }
    /// <summary>A photogrammetry session is written: a clip like the others, but nothing that can become an image card.</summary>
    private void FinishLastSession(string folder)
    {
        ClipsSaved++;
        LastClipFolder = folder;
        if (lastShotState != LastShotState.Saving)
        {
            LastShot = LastShotKind.None;
        }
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
