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
    private float videoDurationSeconds = 30f, videoKeySeconds = BasisVideoEncoding.UsualKeySeconds;
    private int videoQuantizer = BasisVideoEncoding.UsualQuantizer, videoMegabits, videoLost;
    private double videoLostAt = double.NegativeInfinity, videoBeganAt;
    private BasisVideoCodec videoSegmentCodec;
    private const double SecondsBehindShows = 5;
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
    public BasisVideoCodec VideoRecordingCodec { get; set; } = BasisVideoCodec.Auto;
    public BasisVideoRateControl VideoRecordingRateControl { get; set; } = BasisVideoRateControl.Quality;
    public BasisVideoPreset VideoRecordingPreset { get; set; } = BasisVideoPreset.Quality;
    public int VideoRecordingQuantizer => videoQuantizer;
    public int VideoRecordingMegabits => videoMegabits;
    public float VideoRecordingKeySeconds => videoKeySeconds;
    /// <summary>Pictures keep the moment they were drawn at.</summary>
    public bool VideoRecordingUneven { get; set; }
    /// <summary>The recording page shows all it has.</summary>
    public bool VideoRecordingAdvanced { get; set; }
    public void SetVideoRecordingQuantizer(int quantizer) => videoQuantizer = Mathf.Clamp(quantizer, BasisVideoEncoding.LeastQuantizer, BasisVideoEncoding.MostQuantizer);
    public void SetVideoRecordingMegabits(int megabits) => videoMegabits = Mathf.Clamp(megabits, 0, BasisVideoEncoding.MostMegabits);
    public void SetVideoRecordingKeySeconds(float seconds) => videoKeySeconds = float.IsNaN(seconds) || float.IsInfinity(seconds) ? BasisVideoEncoding.UsualKeySeconds : Mathf.Clamp(seconds, BasisVideoEncoding.LeastKeySeconds, BasisVideoEncoding.MostKeySeconds);
    /// <summary>The named quality the video is recorded at, or null for one of its own.</summary>
    public BasisVideoQualityLevel? VideoRecordingLevel => VideoRecordingRateControl == BasisVideoRateControl.Quality ? BasisVideoEncoding.LevelOf(videoQuantizer) : null;
    public void SetVideoRecordingLevel(BasisVideoQualityLevel level)
    {
        VideoRecordingRateControl = BasisVideoRateControl.Quality;
        videoQuantizer = BasisVideoEncoding.QuantizerOf(level);
    }
    /// <summary>What an AVI's pictures are made with, and what a bit rate is worked out from.</summary>
    private int VideoPictureQuality => VideoRecordingRateControl == BasisVideoRateControl.Quality ? Mathf.Clamp(BasisVideoEncoding.SliderFor(videoQuantizer), BasisCameraRecordingLimits.MinVideoQuality, BasisCameraRecordingLimits.MaxVideoQuality) : videoQuality;
    /// <summary>The bit rate a recording without constant quality is made at, in Mbit/s.</summary>
    public int VideoMegabitsNow
    {
        get
        {
            VideoClipSize(out int width, out int height);
            int megabits = videoMegabits > 0 ? videoMegabits : Mathf.RoundToInt(BasisEncodedVideoSession.BitRate(width, height, videoFrameRate, videoQuality) / 1000000f);
            return Mathf.Clamp(megabits, BasisVideoEncoding.LeastMegabits, BasisVideoEncoding.MostMegabits);
        }
    }
    /// <summary>What the last video was written as. Auto for an AVI.</summary>
    public BasisVideoCodec LastVideoCodec { get; private set; }
    /// <summary>What the last video was to be written as, when its encoder did not start and another one took over. Auto otherwise.</summary>
    public BasisVideoCodec LastVideoCodecMissed { get; private set; }
    /// <summary>What the pictures are written as: by the encoder at work, else by the one a recording would start with. Auto while that is being tried.</summary>
    public BasisVideoCodec VideoCodecNow
    {
        get
        {
            if (encodedVideo != null && IsVideoRecording) return encodedVideo.Codec;
            VideoClipSize(out int width, out int height);
            return CodecFor(videoFormat, width, height);
        }
    }
    /// <summary>The width of the video that is recording, or of the last one.</summary>
    public int VideoWidthNow => videoSegmentWidth;
    /// <summary>The name of what the running video's pictures are written as.</summary>
    public string VideoWrittenAs
    {
        get
        {
            if (videoSegmentFormat == BasisVideoFormat.Avi || LastVideoSwitchedFrom != null) return "AVI";
            BasisVideoCodec now = VideoCodecNow;
            return BasisVideoMenu.CodecName(now != BasisVideoCodec.Auto ? now : videoSegmentCodec);
        }
    }
    /// <summary>What the graphics card, or whatever else there is, writes when this codec is asked for at the chosen size and rate. Auto while that is being tried.</summary>
    public BasisVideoCodec VideoCodecFor(BasisVideoCodec wanted)
    {
        VideoClipSize(out int width, out int height);
        BasisVideoFormats.Check(BasisVideoFormat.Mkv, width, height, videoFrameRate, wanted);
        return BasisVideoFormats.CodecOf(wanted, width, height, videoFrameRate);
    }
    private BasisVideoCodec CodecFor(BasisVideoFormat format, int width, int height) =>
        format == BasisVideoFormat.Mkv ? BasisVideoFormats.CodecOf(VideoRecordingCodec, width, height, videoFrameRate) : BasisVideoCodec.H264;
    /// <summary>Pictures of this recording that no encoder had time for.</summary>
    public int VideoFramesLost => IsVideoRecording ? videoLost : 0;
    /// <summary>One was lost a moment ago.</summary>
    public bool VideoIsBehind => IsVideoRecording && Time.unscaledTimeAsDouble - videoLostAt < SecondsBehindShows;
    /// <summary>Whole seconds since the recording began, over all its clips.</summary>
    public int VideoSecondsRecorded => IsVideoRecording ? (int)Math.Max(0, Time.unscaledTimeAsDouble - videoBeganAt) : 0;
    /// <summary>Bytes left where videos go, -1 while that is not known.</summary>
    public static long VideoBytesFree => BasisRecordingDisk.FreeBytes(BasisCameraPhotoFolder.Location);
    public BasisVideoFormat VideoRecordingFormat => videoFormat;
    /// <summary>Whether this computer writes the chosen format at the chosen size and rate. A video is an AVI where it does not.</summary>
    public BasisVideoFormatState VideoFormatState(BasisVideoFormat format)
    {
        VideoClipSize(out int width, out int height);
        return BasisVideoFormats.Check(format, width, height, videoFrameRate, VideoRecordingCodec);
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
        return BasisVideoFormats.Fit(videoFormat, videoFrameRate, ref width, ref height, VideoRecordingCodec);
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
            if (BasisVideoFormats.Usable(videoFormat, width, height, videoFrameRate, VideoRecordingCodec) == BasisVideoFormat.Avi)
            {
                return BasisCameraRecordingLimits.VideoMegabytesPerMinute(width, height, videoFrameRate, VideoPictureQuality);
            }
            BasisVideoCodec codec = CodecFor(videoFormat, width, height);
            BasisVideoFormats.Fit(videoFormat, videoFrameRate, ref width, ref height, VideoRecordingCodec);
            bool byQuality = VideoRecordingRateControl == BasisVideoRateControl.Quality;
            float bits = !byQuality && videoMegabits > 0 ? videoMegabits * 1000000f
                : BasisEncodedVideoSession.BitRate(width, height, videoFrameRate, VideoPictureQuality) * (byQuality ? BasisVideoEncoding.ShareOfH264(codec) : 1f);
            return (bits + 192000f) * 60f / 8000000f;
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
        videoSegmentFormat = BasisVideoFormats.Usable(videoFormat, width, height, videoFrameRate, VideoRecordingCodec);
        videoSegmentCodec = CodecFor(videoSegmentFormat, width, height);
        if (videoSegmentCodec == BasisVideoCodec.Auto) videoSegmentCodec = VideoRecordingCodec;
        LastVideoCodec = LastVideoCodecMissed = BasisVideoCodec.Auto;
        videoLost = 0;
        videoLostAt = double.NegativeInfinity;
        videoAskedWidth = width;
        videoAskedHeight = height;
        BasisVideoFormats.Fit(videoSegmentFormat, videoFrameRate, ref width, ref height, VideoRecordingCodec);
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
            if (path.EndsWith(BasisVideoFormats.Extension(videoSegmentFormat), StringComparison.OrdinalIgnoreCase)) BasisVideoFormats.Worked(videoSegmentFormat, videoAskedWidth, videoAskedHeight, LastVideoFrameRate, VideoRecordingCodec, LastVideoCodec);
            FinishLastClip(LastShotKind.Video, path);
        };
        LastVideoFrameRate = videoFrameRate;
        videoBeganAt = Time.unscaledTimeAsDouble;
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
        BasisVideoRecorderSession session = new BasisVideoRecorderSession(videoSegmentWidth, videoSegmentHeight, VideoPictureQuality, VideoSegmentRate, path, videoAudioTap != null ? audioBuffer : null, Time.unscaledTimeAsDouble);
        return session.Start() ? session : null;
    }
    private int VideoSegmentRate => videoRecorder.IsRecording ? videoRecorder.FrameRate : videoFrameRate;
    /// <summary>Opens a clip's encoder before the clip begins. <see cref="BasisEncodedVideoSession.Begin"/> gives it its file.</summary>
    private BasisEncodedVideoSession PrepareVideoSegment()
    {
        preparedAudio = new BasisRecordingAudioBuffer(AudioSettings.outputSampleRate);
        if (videoAudioTap == null) videoAudioTap = BasisVideoAudioTap.Attach(preparedAudio);
        if (videoAudioTap == null) preparedAudio = null;
        BasisVideoEncoding encoding = new BasisVideoEncoding
        {
            Codec = videoSegmentCodec, Control = VideoRecordingRateControl, Quantizer = videoQuantizer, BitRate = videoMegabits * 1000000,
            Care = BasisVideoEncoding.CareOf(VideoRecordingPreset), KeySeconds = videoKeySeconds, Uneven = VideoRecordingUneven
        };
        BasisEncodedVideoSession session = new BasisEncodedVideoSession(BasisVideoFormats.Backend(videoSegmentFormat), videoSegmentWidth, videoSegmentHeight, VideoPictureQuality, VideoSegmentRate, string.Empty, preparedAudio, 0, videoSegmentNames, encoding);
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
        BasisVideoCodec written = encodedVideo.Codec;
        if (written != BasisVideoCodec.Auto)
        {
            LastVideoCodec = written;
            if (written != videoSegmentCodec) LastVideoCodecMissed = videoSegmentCodec;
        }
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
        if (videoRecorder.FramesSkipped > videoLost)
        {
            videoLost = videoRecorder.FramesSkipped;
            videoLostAt = Time.unscaledTimeAsDouble;
        }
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
