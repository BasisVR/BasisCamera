using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Rendering;
using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
public partial class BasisHandHeldCamera
{
    private Texture2D pooledScreenshot;
    private RenderTexture srgbResolveTexture;
    private Coroutine countdownRoutine;
    private Vector2Int lastResizeNoticeFor;
    private const float CaptureLightSeconds = 2f, CaptureHoldDistance = 0.5f;
    private float captureLightUntil;
    private bool WaitingForCaptureLight => Time.unscaledTime < captureLightUntil;
    public int CountdownRemaining { get; private set; }
    public bool IsCountingDown => CountdownRemaining > 0;
    public string LastPhotoPath { get; private set; }
    public string LastPhotoFileName => LastPhotoPath == null ? null : Path.GetFileName(LastPhotoPath);
    public string LastPhotoFailure { get; private set; }
    public bool RevealLastPhoto() => BasisCameraPhotoFolder.Reveal(LastPhotoPath);
    public void CapturePhoto()
    {
        if (WaitingForCaptureLight || BasisCameraShutter.CaptureBlocked("CapturePhoto") || !TryTakeFrame()) return;

        BasisCameraShutter.Announce(captureCamera);
        StartCapture();
    }
    public void Timer()
    {
        if (IsCountingDown)
        {
            CancelTimer();
            return;
        }

        if (BasisCameraShutter.CaptureBlocked("Timer")) return;

        CountdownLength = PhotoCountdownSeconds;
        if (BasisNetworkConnection.LocalPlayerIsConnected) BasisNetworkPIPCameraDriver.SendCountdown((byte)CountdownLength);
        countdownRoutine = StartCoroutine(DelayedAction(CountdownLength));
    }
    public void CancelTimer()
    {
        if (countdownRoutine != null)
        {
            StopCoroutine(countdownRoutine);
            countdownRoutine = null;
            if (BasisNetworkConnection.LocalPlayerIsConnected) BasisNetworkPIPCameraDriver.SendCountdown(0);
        }
        CountdownRemaining = 0;
        if (countdownText != null) countdownText.text = string.Empty;
    }
    public IEnumerator TakeScreenshot(TextureFormat textureFormat, RenderTextureFormat renderFormat = RenderTextureFormat.ARGBFloat)
    {
        captureInFlight = true;
        float liveAspect = captureCamera.aspect;
        SetResolution(captureWidth, captureHeight, AntialiasingQuality.High, renderFormat);
        yield return new WaitForEndOfFrame();
        if (HasMotionBlur && captureCamera.aspect != liveAspect)
        {
            // The first frame in another shape has no frame before it, and so no movement to blur.
            captureCamera.transform.GetPositionAndRotation(out Vector3 firstPosition, out Quaternion firstRotation);
            RenderCapture(firstPosition, firstRotation, false);
            yield return new WaitForEndOfFrame();
        }

        captureCamera.transform.GetPositionAndRotation(out Vector3 heldPosition, out Quaternion heldRotation);
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        if (SMModuleGlobalIlluminationURP.CaptureIsPathTraced(captureCamera, CaptureGlobalIllumination, WantedEffect(BasisCameraEffect.GlobalIllumination))) yield return WaitForCaptureLight(heldPosition, heldRotation);
#endif
        ToggleToneMapping(CaptureTonemapping);
        RenderCapture(heldPosition, heldRotation, true);

        BasisHandHeldCameraPhotoMetadata.PhotoMetadata photoMetadata = BasisHandHeldCameraPhotoMetadata.CollectMetadata(captureCamera, transform);
        if (photoMetadata != null && ApertureIsAutomatic) photoMetadata.FNumber = MetaData.depthOfField.aperture.value;
        string stamp = BasisCameraPhotoFolder.Timestamp();
        RenderTexture shot = CaptureOutputTexture;
        bool picture = ReferenceEquals(shot, renderTexture);
        int turns = PictureTurns;
        photoMetadata?.Turn(turns, (float)shot.width / shot.height);
        RenderTexture upright = turns != 0 ? BasisCameraUpright.TurnedCopy(shot, turns) : null;
        if (upright != null) shot = upright;
        bool resolved = BasisCameraCaptureFormats.NeedsSrgbResolve(textureFormat, shot);
        if (resolved)
        {
            BasisCameraRenderTargets.Release(ref srgbResolveTexture);
            srgbResolveTexture = BasisCameraCaptureFormats.ResolveToSrgb(shot);
        }
        RenderTexture readbackSource = resolved ? srgbResolveTexture : shot;

        BasisCameraRenderTargets.EnsureReadback(ref pooledScreenshot, readbackSource.width, readbackSource.height, textureFormat);
        SaveSeparatePasses(stamp, photoMetadata, turns);

        AsyncGPUReadback.Request(readbackSource, 0, request =>
        {
            if (resolved) BasisCameraRenderTargets.Release(ref srgbResolveTexture);
            BasisCameraRenderTargets.Release(ref upright);
            BasisRayTracedPhoto.Finished();

            if (request.hasError)
            {
                BasisDebug.LogError("GPU Readback failed.");
                SetNormalAfterCapture();
                return;
            }

            pooledScreenshot.LoadRawTextureData(request.GetData<byte>());
            pooledScreenshot.Apply(false);

            Texture2D finished = picture ? FinishPicture(pooledScreenshot) : pooledScreenshot;

            SetNormalAfterCapture();
            SaveScreenshotAsync(finished, photoMetadata, stamp);
        });
    }
    private void RenderCapture(Vector3 heldPosition, Quaternion heldRotation, bool picture)
    {
        Transform lens = captureCamera.transform;
        lens.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
        bool hold = (position != heldPosition || rotation != heldRotation) && (position - heldPosition).sqrMagnitude < CaptureHoldDistance * CaptureHoldDistance;
        if (hold) lens.SetPositionAndRotation(heldPosition, heldRotation);

        bool headWasNormal = BasisLocalAvatarDriver.IsNormalHead;
        BasisLocalAvatarDriver.ScaleHeadToNormal();
        BeginOwnEffects();
        captureHoldsEffects = ownEffectsOpen;
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        SMModuleGlobalIlluminationURP.BeginCapture(captureCamera, CaptureGlobalIllumination);
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
        BasisRTAOIntegration.BeginCapture(captureCamera, CaptureRTAO);
#endif
        if (picture) BeginPassCapture();
        try
        {
            BasisRayTracedPhoto.Begin(RayTracedPhotoQuality, captureCamera.pixelWidth, captureCamera.pixelHeight, picture);
            captureCamera.Render();
        }
        finally
        {
            BasisRayTracedPhoto.Close();
            if (picture) EndPassCapture();
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            SMModuleGlobalIlluminationURP.EndCapture();
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            BasisRTAOIntegration.EndCapture();
#endif
            captureHoldsEffects = false;
            EndOwnEffects();
            if (!headWasNormal) BasisLocalAvatarDriver.ScaleHeadToZero();
            if (hold) lens.SetPositionAndRotation(position, rotation);
        }
    }
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
    private BasisGlobalIlluminationCaptureOverride? CaptureGlobalIllumination => OverrideGlobalIllumination && EffectUse(BasisCameraEffect.GlobalIllumination) != BasisCameraEffectUse.Off ? GlobalIlluminationOverride : (BasisGlobalIlluminationCaptureOverride?)null;
    private IEnumerator WaitForCaptureLight(Vector3 heldPosition, Quaternion heldRotation)
    {
        // The live view stands still meanwhile: rendered at its own trace size it would take the photo's targets away again.
        captureLightUntil = Time.unscaledTime + CaptureLightSeconds;
        captureCamera.enabled = false;
        RenderCapture(heldPosition, heldRotation, false);
        bool pending = SMModuleGlobalIlluminationURP.CaptureLightPending(captureCamera, out bool _);
        while (pending && WaitingForCaptureLight)
        {
            yield return new WaitForEndOfFrame();
            pending = SMModuleGlobalIlluminationURP.CaptureLightPending(captureCamera, out bool render);
            if (render) RenderCapture(heldPosition, heldRotation, false);
        }
        if (pending) BasisDebug.LogWarning("The photo's traced light was not ready in time.", BasisDebug.LogTag.Camera);
        captureLightUntil = 0f;
    }
#endif
    public async void SaveScreenshotAsync(Texture2D screenshot, BasisHandHeldCameraPhotoMetadata.PhotoMetadata photoMetadata, string stamp = null)
    {
        int savedWidth = screenshot != null ? screenshot.width : captureWidth, savedHeight = screenshot != null ? screenshot.height : captureHeight;
        string path = BasisCameraPhotoFolder.PathFor($"Screenshot_{stamp ?? BasisCameraPhotoFolder.Timestamp()}_{savedWidth}x{savedHeight}.{BasisCameraCaptureFormats.Extension(captureFormat)}");
        BasisCameraPrintResize.PrintCopy printCopy = default;

        try
        {
            int width = screenshot.width, height = screenshot.height;
            var pixelFormat = screenshot.graphicsFormat;
            bool exr = BasisCameraCaptureFormats.IsExr(captureFormat), printable = (printPhotoEnabled || !IsPhotogrammetryActive) && !exr && screenshot.format == TextureFormat.RGBA32;
            string format = captureFormat;
            Unity.Collections.NativeArray<byte> raw = screenshot.GetRawTextureData<byte>();
            byte[] pixels = new byte[raw.Length];
            Unity.Collections.NativeArray<byte>.Copy(raw, pixels, raw.Length);

            (byte[] imageData, BasisCameraPrintResize.PrintCopy print) = await BasisTasks.Run(() =>
            {
                byte[] encoded = exr ? ImageConversion.EncodeArrayToEXR(pixels, pixelFormat, (uint)width, (uint)height, 0, Texture2D.EXRFlags.CompressZIP) : ImageConversion.EncodeArrayToPNG(pixels, pixelFormat, (uint)width, (uint)height, 0);
                if (photoMetadata != null) encoded = BasisHandHeldCameraPhotoMetadata.Embed(encoded, format, photoMetadata, width, height);
                return (encoded, printable ? BasisCameraPrintPhoto.BuildCopy(pixels, width, height, encoded.LongLength) : default);
            });
            printCopy = print;

            await BasisFiles.WriteAllBytesAsync(path, imageData);
        }
        catch (Exception e)
        {
            RecordPhotoFailed(e);
            return;
        }

        RecordPhotoSaved(path);
        FinishLastShot(LastShotKind.Photo, path, printCopy);
    }
    public void ChangeResolution(int index)
    {
        if (index < 0 || index >= MetaData.resolutions.Length) return;
        (captureWidth, captureHeight) = MetaData.resolutions[index];
        ApplyViewfinderCrop();
    }
    public void SetNormalAfterCapture()
    {
        ReleaseCapturePasses();
        captureInFlight = false;
        ToggleToneMapping(PreviewTonemapping);
        ApplyPreviewResolution();
    }
    private IEnumerator DelayedAction(float delaySeconds)
    {
        for (int i = (int)delaySeconds; i > 0; i--)
        {
            CountdownRemaining = i;
            countdownText.text = i.ToString();
            BasisCameraShutter.PlayCountdownTick(captureCamera);
            yield return new WaitForSeconds(1f);
        }

        CountdownRemaining = 0;
        countdownText.text = "!";
        yield return new WaitForSeconds(BasisCameraCountdownRing.CaptureLead);

        countdownRoutine = null;

        if (WaitingForCaptureLight || BasisCameraShutter.CaptureBlocked("Timer capture") || !TryTakeFrame())
        {
            countdownText.text = string.Empty;
            yield break;
        }

        BasisCameraShutter.PlayShutter(captureCamera);
        StartCapture();
        if (!frameCountShowing) countdownText.text = string.Empty;
    }
    private void StartCapture()
    {
        ShotsTaken++;
        BeginLastShot();
        if (capture360Enabled)
        {
            StartCoroutine(TakeScreenshot360(BasisCameraCaptureFormats.IsExr(captureFormat)));
            return;
        }

        BasisCameraCaptureFormats.Get(captureFormat, out TextureFormat textureFormat, out RenderTextureFormat renderFormat);
        StartCoroutine(TakeScreenshot(textureFormat, renderFormat));
    }
    private void RecordPhotoSaved(string path)
    {
        LastPhotoPath = path;
        LastPhotoFailure = null;
    }
    private void RecordPhotoFailed(Exception e)
    {
        LastPhotoFailure = $"{e.GetType().Name}: {e.Message}";
        BasisDebug.LogError($"Could not save photo: {LastPhotoFailure}", BasisDebug.LogTag.Camera);
    }
}
