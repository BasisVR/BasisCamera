using Basis;
using System;
using UnityEngine;
public partial class BasisHandHeldCamera
{
    [NonSerialized] public bool VideoRecordingTimeLimit = true, VideoContinuousClips;
    private readonly BasisCameraFrameRecorder videoRecorder = new BasisCameraFrameRecorder("Video");
    private BasisVideoAudioTap videoAudioTap;
    private BasisVideoPartNames videoSegmentNames;
    private BasisRecordingAudioBuffer preparedAudio, recordedAudio;
    private float videoDurationSeconds = 30f;
    private int videoFrameRate = 60, videoWidth = 1920, videoQuality = 90;
    private int videoSegmentWidth, videoSegmentHeight, videoAskedWidth, videoAskedHeight;
    /// <summary>How long before a clip ends the next one's encoder opens. A second one is open that long and no longer.</summary>
    private const float SecondsToPrepareVideo = 5f;
    private BasisVideoFormat videoFormat = BasisVideoFormat.Mkv, videoSegmentFormat;
    private BasisEncodedVideoSession encodedVideo, preparedVideo;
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
    /// <summary>The last video began in this format and went on as an AVI because no encoder was left. Null when nothing like that happened.</summary>
    public BasisVideoFormat? LastVideoSwitchedFrom { get; private set; }
    /// <summary>What an encoder of the last video stopped with, null when none did.</summary>
    public string LastVideoStopReason { get; private set; }
    /// <summary>The file the last video went on in when another encoder took over, null while it is in one.</summary>
    public string LastVideoWentOnIn { get; private set; }
    /// <summary>Whether no encoder takes the chosen size, and the largest one that is used instead.</summary>
    public bool VideoFitsOnlyAt(out int width, out int height)
    {
        VideoClipSize(out width, out height);
        return BasisVideoFormats.Fit(videoFormat, videoFrameRate, ref width, ref height);
    }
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
            if (BasisVideoFormats.Usable(videoFormat, width, height, videoFrameRate) != BasisVideoFormat.Avi)
            {
                BasisVideoFormats.Fit(videoFormat, videoFrameRate, ref width, ref height);
                return (BasisEncodedVideoSession.BitRate(width, height, videoFrameRate, videoQuality) + 192000f) * 60f / 8000000f;
            }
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
        videoSegmentFormat = BasisVideoFormats.Usable(videoFormat, width, height, videoFrameRate);
        videoAskedWidth = width;
        videoAskedHeight = height;
        BasisVideoFormats.Fit(videoSegmentFormat, videoFrameRate, ref width, ref height);
        videoSegmentWidth = width;
        videoSegmentHeight = height;
        videoSegmentNumbered = continuous;
        videoSegmentNames = new BasisVideoPartNames(BasisCameraPhotoFolder.PathFor($"Video_{timestamp}_{width}x{height}"), BasisVideoFormats.Extension(videoSegmentFormat), continuous);
        encodedVideo = null;
        LastVideoSwitchedFrom = null;
        LastVideoStopReason = LastVideoWentOnIn = null;

        IBasisFrameRecorderSession session = BeginVideoSegment();
        if (session == null)
        {
            BasisVideoAudioTap.Detach(ref videoAudioTap);
            return false;
        }

        float duration = VideoRecordingTimeLimit ? Mathf.Clamp(videoDurationSeconds, BasisCameraRecordingLimits.MinVideoDurationSeconds, BasisCameraRecordingLimits.MaxVideoDurationSeconds) : float.PositiveInfinity;
        videoRecorder.Saved = path =>
        {
            if (path.EndsWith(BasisVideoFormats.Extension(videoSegmentFormat), StringComparison.OrdinalIgnoreCase)) BasisVideoFormats.Worked(videoSegmentFormat, videoAskedWidth, videoAskedHeight, LastVideoFrameRate);
            FinishLastClip(LastShotKind.Video, path);
        };
        LastVideoFrameRate = videoFrameRate;
        videoRecorder.Start(session, width, height, videoFrameRate, duration, flip: false, BeginVideoSegment, continuous, NextVideoSegmentReady);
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
        NoteVideoSwitch();
        string path = videoSegmentNames.Next();
        if (BasisVideoFormats.Backend(videoSegmentFormat) != null)
        {
            BasisEncodedVideoSession next = preparedVideo ?? PrepareVideoSegment();
            encodedVideo = next;
            if (next != null)
            {
                next.Begin(path, Time.unscaledTimeAsDouble);
                recordedAudio = preparedAudio;
                recordedAudio?.Mark(Time.unscaledTimeAsDouble);
                if (videoAudioTap != null) videoAudioTap.Target = preparedAudio;
            }
            preparedVideo = null;
            preparedAudio = null;
            return next;
        }
        BasisRecordingAudioBuffer audioBuffer = new BasisRecordingAudioBuffer(AudioSettings.outputSampleRate);
        recordedAudio = audioBuffer;
        recordedAudio.Mark(Time.unscaledTimeAsDouble);
        if (videoAudioTap == null) videoAudioTap = BasisVideoAudioTap.Attach(audioBuffer);
        else videoAudioTap.Target = audioBuffer;
        BasisVideoRecorderSession session = new BasisVideoRecorderSession(videoSegmentWidth, videoSegmentHeight, videoQuality, VideoSegmentRate, path, videoAudioTap != null ? audioBuffer : null, Time.unscaledTimeAsDouble);
        return session.Start() ? session : null;
    }
    private int VideoSegmentRate => videoRecorder.IsRecording ? videoRecorder.FrameRate : videoFrameRate;
    /// <summary>Opens a clip's encoder before the clip begins. <see cref="BasisEncodedVideoSession.Begin"/> gives it its file.</summary>
    private BasisEncodedVideoSession PrepareVideoSegment()
    {
        preparedAudio = new BasisRecordingAudioBuffer(AudioSettings.outputSampleRate);
        if (videoAudioTap == null) videoAudioTap = BasisVideoAudioTap.Attach(preparedAudio);
        if (videoAudioTap == null) preparedAudio = null;
        BasisEncodedVideoSession session = new BasisEncodedVideoSession(BasisVideoFormats.Backend(videoSegmentFormat), videoSegmentWidth, videoSegmentHeight, videoQuality, VideoSegmentRate, string.Empty, preparedAudio, 0, videoSegmentNames);
        preparedVideo = session.Start() ? session : null;
        return preparedVideo;
    }
    /// <summary>Whether the next clip can take pictures at once. The first question opens its encoder.</summary>
    private bool NextVideoSegmentReady()
    {
        if (BasisVideoFormats.Backend(videoSegmentFormat) == null) return true;
        BasisEncodedVideoSession next = preparedVideo ?? PrepareVideoSegment();
        return next == null || next.IsReady;
    }
    private void DropPreparedVideo()
    {
        preparedVideo?.CompleteAdding();
        preparedVideo = null;
        preparedAudio = null;
    }
    private void VideoClipSize(out int width, out int height) => BasisCameraRecordingLimits.ClipSize(videoWidth, BasisCameraRecordingLimits.MinVideoWidth, BasisCameraRecordingLimits.MaxVideoWidth, captureWidth, captureHeight, out width, out height);
    private void NoteVideoSwitch()
    {
        if (encodedVideo == null) return;
        LastVideoStopReason = encodedVideo.SwitchedBecause ?? encodedVideo.MovedOnBecause ?? LastVideoStopReason;
        if (encodedVideo.MovedOnTo != null) LastVideoWentOnIn = System.IO.Path.GetFileName(encodedVideo.MovedOnTo);
        if (encodedVideo.SwitchedBecause != null) LastVideoSwitchedFrom ??= videoSegmentFormat;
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
        if (videoRecorder.IsRecording)
        {
            recordedAudio?.Mark(Time.unscaledTimeAsDouble);
        }
        videoRecorder.Tick(OutputTexture, BasisNetworkModeration.CameraCaptureBlockedLocally, PictureTurns, feedRenderedAt);
        SyncRenderRatePin(videoRecorder.IsRecording);
        if (!videoRecorder.IsRecording)
        {
            ReleaseRecordingFeed();
            DropPreparedVideo();
        }
        else if (videoSegmentNumbered && videoRecorder.SecondsRemaining < SecondsToPrepareVideo)
        {
            NextVideoSegmentReady();
        }
        if (videoAudioTap != null && videoRecorder.State == BasisCameraRecordingState.Idle) BasisVideoAudioTap.Detach(ref videoAudioTap);
    }
    private void ShutdownVideoRecorder()
    {
        SyncRenderRatePin(false);
        recordingFeedHeld = false;
        feedNeeds.Set(BasisCameraFeedUser.Video, 0, 0);
        BasisVideoAudioTap.Detach(ref videoAudioTap);
        DropPreparedVideo();
        videoRecorder.Shutdown();
    }
}
