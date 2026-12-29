using Basis;
using System;
using UnityEngine;
public partial class BasisHandHeldCamera
{
    [NonSerialized] public bool VideoRecordingTimeLimit = true, VideoContinuousClips;
    private readonly BasisCameraFrameRecorder videoRecorder = new BasisCameraFrameRecorder("Video");
    private BasisVideoAudioTap videoAudioTap;
    private string videoSegmentStamp;
    private float videoDurationSeconds = 30f;
    private int videoFrameRate = 60, videoWidth = 1920, videoQuality = 90;
    private int videoSegmentWidth, videoSegmentHeight, videoSegmentIndex;
    private BasisVideoFormat videoFormat = BasisVideoFormat.Mkv, videoSegmentFormat;
    private BasisEncodedVideoSession encodedVideo;
    private bool videoSegmentNumbered, ratePinHeld, recordingFeedHeld;
    private double feedRenderedAt = double.NegativeInfinity;
    public int VideoRecordingFrameRate => videoFrameRate;
    public float VideoRecordingDurationSeconds => videoDurationSeconds;
    public int VideoRecordingWidth => videoWidth;
    public int VideoRecordingQuality => videoQuality;
    public BasisVideoFormat VideoRecordingFormat => videoFormat;
    /// <summary>Whether this computer writes the chosen format at the chosen size and rate. A video is an AVI where it does not.</summary>
    public BasisVideoFormatState VideoFormatState(BasisVideoFormat format)
    {
        VideoClipSize(out int width, out int height);
        return BasisVideoFormats.Check(format, width, height, videoFrameRate);
    }
    /// <summary>The last video began in this format and went on as an AVI because its encoder stopped. Null when nothing like that happened.</summary>
    public BasisVideoFormat? LastVideoSwitchedFrom { get; private set; }
    public BasisCameraRecordingState VideoRecordingState => videoRecorder.State;
    public bool IsVideoRecording => videoRecorder.IsRecording;
    public string LastVideoFileName => videoRecorder.LastFileName;
    public string LastVideoFailure => videoRecorder.LastFailure;
    /// <summary>Pictures a second that reached the last video, next to the rate it was recorded for. Zero when it was too short to tell.</summary>
    public float LastVideoMeasuredRate => videoRecorder.LastMeasuredRate;
    public int LastVideoFrameRate { get; private set; }
    public float VideoMegabytesPerMinute
    {
        get
        {
            VideoClipSize(out int width, out int height);
            if (BasisVideoFormats.Usable(videoFormat, width, height, videoFrameRate) != BasisVideoFormat.Avi) return (BasisEncodedVideoSession.BitRate(width, height, videoFrameRate, videoQuality) + 192000f) * 60f / 8000000f;
            return BasisCameraRecordingLimits.VideoMegabytesPerMinute(width, height, videoFrameRate, videoQuality);
        }
    }
    public int VideoFramesCaptured => videoRecorder.FramesCaptured;
    public int VideoFramesEncoded => videoRecorder.FramesEncoded;
    public float VideoSecondsRemaining => videoRecorder.SecondsRemaining;
    public int VideoClipNumber => videoRecorder.SegmentNumber;
    public void SetVideoRecordingFrameRate(int framesPerSecond) => videoFrameRate = Mathf.Clamp(framesPerSecond, BasisCameraRecordingLimits.MinVideoFrameRate, BasisCameraRecordingLimits.MaxVideoFrameRate);
    public void SetVideoRecordingDuration(float seconds) => videoDurationSeconds = Mathf.Clamp(seconds, BasisCameraRecordingLimits.MinVideoDurationSeconds, BasisCameraRecordingLimits.MaxVideoDurationSeconds);
    public void SetVideoRecordingWidth(int width) => videoWidth = Mathf.Clamp(width, BasisCameraRecordingLimits.MinVideoWidth, BasisCameraRecordingLimits.MaxVideoWidth);
    public void SetVideoRecordingFormat(BasisVideoFormat format) => videoFormat = format;
    public void SetVideoRecordingQuality(int quality) => videoQuality = Mathf.Clamp(quality, BasisCameraRecordingLimits.MinVideoQuality, BasisCameraRecordingLimits.MaxVideoQuality);
    public bool StartVideoRecording()
    {
        if (videoRecorder.State != BasisCameraRecordingState.Idle) return false;
        if (!TryBeginClipRecording("Video", videoWidth, BasisCameraRecordingLimits.MinVideoWidth, BasisCameraRecordingLimits.MaxVideoWidth, out int width, out int height, out string timestamp)) return false;

        bool continuous = VideoRecordingTimeLimit && VideoContinuousClips;
        videoSegmentWidth = width;
        videoSegmentHeight = height;
        videoSegmentStamp = timestamp;
        videoSegmentIndex = 0;
        videoSegmentNumbered = continuous;
        videoSegmentFormat = BasisVideoFormats.Usable(videoFormat, width, height, videoFrameRate);
        encodedVideo = null;
        LastVideoSwitchedFrom = null;

        IBasisFrameRecorderSession session = BeginVideoSegment();
        if (session == null)
        {
            BasisVideoAudioTap.Detach(ref videoAudioTap);
            return false;
        }

        float duration = VideoRecordingTimeLimit ? Mathf.Clamp(videoDurationSeconds, BasisCameraRecordingLimits.MinVideoDurationSeconds, BasisCameraRecordingLimits.MaxVideoDurationSeconds) : float.PositiveInfinity;
        videoRecorder.Saved = path => FinishLastClip(LastShotKind.Video, path);
        LastVideoFrameRate = videoFrameRate;
        videoRecorder.Start(session, width, height, videoFrameRate, duration, flip: false, BeginVideoSegment, continuous);
        SyncRenderRatePin(true);
        HoldRecordingFeed(width, height);
        UpdateRenderGate();
        BasisCameraShutter.Announce(captureCamera);

        string length = !VideoRecordingTimeLimit ? "until stopped." : continuous ? $"in {videoDurationSeconds:0.#}s clips until stopped." : $"for up to {videoDurationSeconds:0.#}s.";
        BasisDebug.Log($"Video recording started: {width}x{height} @ {videoFrameRate}fps, {length}", BasisDebug.LogTag.Camera);
        return true;
    }
    public void StopVideoRecording()
    {
        videoRecorder.Stop();
        SyncRenderRatePin(false);
        ReleaseRecordingFeed();
        UpdateRenderGate();
    }
    private IBasisFrameRecorderSession BeginVideoSegment()
    {
        videoSegmentIndex++;
        NoteVideoSwitch();
        if (LastVideoSwitchedFrom != null) videoSegmentFormat = BasisVideoFormat.Avi;
        string extension = BasisVideoFormats.Extension(videoSegmentFormat);
        string fileName = videoSegmentNumbered || videoSegmentIndex > 1 ? $"Video_{videoSegmentStamp}_{videoSegmentWidth}x{videoSegmentHeight}_part{videoSegmentIndex:000}{extension}" : $"Video_{videoSegmentStamp}_{videoSegmentWidth}x{videoSegmentHeight}{extension}";

        BasisRecordingAudioBuffer audioBuffer = new BasisRecordingAudioBuffer(AudioSettings.outputSampleRate);
        if (videoAudioTap == null) videoAudioTap = BasisVideoAudioTap.Attach(audioBuffer);
        else videoAudioTap.Target = audioBuffer;

        IBasisVideoBackend backend = BasisVideoFormats.Backend(videoSegmentFormat);
        if (backend != null)
        {
            encodedVideo = new BasisEncodedVideoSession(backend, videoSegmentWidth, videoSegmentHeight, videoQuality, videoFrameRate, BasisCameraPhotoFolder.PathFor(fileName), videoAudioTap != null ? audioBuffer : null, Time.unscaledTimeAsDouble);
            return encodedVideo.Start() ? encodedVideo : null;
        }
        BasisVideoRecorderSession session = new BasisVideoRecorderSession(videoSegmentWidth, videoSegmentHeight, videoQuality, videoFrameRate, BasisCameraPhotoFolder.PathFor(fileName), videoAudioTap != null ? audioBuffer : null, Time.unscaledTimeAsDouble);
        return session.Start() ? session : null;
    }
    private void VideoClipSize(out int width, out int height) => BasisCameraRecordingLimits.ClipSize(videoWidth, BasisCameraRecordingLimits.MinVideoWidth, BasisCameraRecordingLimits.MaxVideoWidth, captureWidth, captureHeight, out width, out height);
    private void NoteVideoSwitch()
    {
        if (LastVideoSwitchedFrom != null || encodedVideo?.SwitchedBecause == null) return;
        LastVideoSwitchedFrom = videoSegmentFormat;
        BasisDebug.LogWarning($"The {videoSegmentFormat} encoder stopped ({encodedVideo.SwitchedBecause}), the video goes on as an AVI.", BasisDebug.LogTag.Camera);
    }
    [RuntimeInitializeOnLoadMethod]
    private static void FinishVideosOnQuit()
    {
        Application.quitting -= FinishVideos;
        Application.quitting += FinishVideos;
    }
    private static void FinishVideos() => BasisEncodedVideoSession.FinishAll(3000);
    private void SyncRenderRatePin(bool recording)
    {
        if (recording == ratePinHeld) return;
        ratePinHeld = recording;
        if (recording) BasisCameraRenderRate.Pin();
        else BasisCameraRenderRate.Unpin();
    }
    /// <summary>While a video runs the camera draws at the video's own size with its best edge smoothing. The screen and the streams show the same picture, scaled down.</summary>
    private void HoldRecordingFeed(int width, int height)
    {
        if (recordingFeedHeld) return;
        recordingFeedHeld = true;
        if (BasisCameraUpright.IsOnItsSide(PictureTurns)) (width, height) = (height, width);
        RequestFeedSize(BasisCameraFeedUser.Video, width, height);
        ApplyPreviewResolution();
        feedRenderedAt = double.NegativeInfinity;
    }
    private void ReleaseRecordingFeed()
    {
        if (!recordingFeedHeld) return;
        recordingFeedHeld = false;
        ReleaseFeedSize(BasisCameraFeedUser.Video);
        if (captureCamera != null) ApplyPreviewResolution();
    }
    private void TickVideoRecorder()
    {
        NoteVideoSwitch();
        videoRecorder.Tick(OutputTexture, BasisNetworkModeration.CameraCaptureBlockedLocally, PictureTurns, feedRenderedAt);
        SyncRenderRatePin(videoRecorder.IsRecording);
        if (!videoRecorder.IsRecording) ReleaseRecordingFeed();
        if (videoAudioTap != null && videoRecorder.State == BasisCameraRecordingState.Idle) BasisVideoAudioTap.Detach(ref videoAudioTap);
    }
    private void ShutdownVideoRecorder()
    {
        SyncRenderRatePin(false);
        recordingFeedHeld = false;
        feedNeeds.Set(BasisCameraFeedUser.Video, 0, 0);
        BasisVideoAudioTap.Detach(ref videoAudioTap);
        videoRecorder.Shutdown();
    }
}
