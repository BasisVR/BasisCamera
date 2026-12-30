using Basis;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>
    /// The video section on the Image tab, directly under the GIF section it shares its
    /// plumbing with: record the camera feed to a video file beside the photos. Distinct
    /// from Output's live streaming — this writes a file to keep, that publishes a feed.
    /// </summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelSectionToggle _videoSection;
        private PanelElementDescriptor _videoGroup;
        private PanelButton _videoRecordButton;
        private PanelElementDescriptor _videoStatus;
        private PanelToggle _videoTimeLimitToggle;
        private PanelToggle _videoAutoNewClipToggle;
        private PanelSlider _videoDurationSlider;
        private PanelSlider _videoRecordFrameRateSlider;
        private PanelDropdown _videoSizeDropdown;
        private PanelSlider _videoQualitySlider;
        private PanelDropdown _videoFormatDropdown;
        private readonly System.Collections.Generic.List<BasisVideoFormat> _videoFormatsShown = new System.Collections.Generic.List<BasisVideoFormat>(3);
        private int _videoFormatsMask;
        private BasisVideoFormat? _lastVideoFormat;

        private string _lastVideoButtonLabel;
        private string _lastVideoStatusText;
        private bool? _lastVideoInteractable;
        private bool? _lastVideoTimeLimit;
        private bool? _lastVideoAutoNewClip;
        private float _lastVideoDuration = float.NaN;
        private float _lastVideoFrameRate = float.NaN;
        private RectTransform _evenRatesRow;
        private readonly PanelButton[] _evenRateButtons = new PanelButton[BasisCameraRecordingLimits.MaxEvenFrameRates];
        private readonly int[] _evenRates = new int[BasisCameraRecordingLimits.MaxEvenFrameRates];
        private int _evenRatesForHz;
        private int _lastVideoWidth = -1;
        private float _lastVideoQuality = float.NaN;
        private int _videoMinuteMegabytes = -1;
        private string _videoMinuteText;

        private void BuildVideoGroup(RectTransform parent)
        {
            _videoSection = PanelSectionToggle.CreateNewEntry(parent);
            _videoGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                _videoSection, parent, BasisLocalization.Get("camera.video"), false);
            RectTransform content = _videoGroup.ContentParent;

            RectTransform recordRow = PanelElementDescriptor.BuildActionRow(content, "CameraVideoRecordRow");
            _videoRecordButton = PanelButton.CreateNew(recordRow);
            _videoRecordButton.Descriptor.SetTitle(BasisLocalization.Get("camera.video.record"));
            _videoRecordButton.OnClicked += OnVideoRecordClicked;

            _videoStatus = BuildRecordingStatusCard(content, "camera.video.status", "camera.video.status.idle");

            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();

            _videoTimeLimitToggle = Favouritable(PanelToggle.CreateNewEntry(content), "camera.video.timeLimit");
            _videoTimeLimitToggle.Descriptor.SetTitle(BasisLocalization.Get("camera.video.timeLimit"));
            _videoTimeLimitToggle.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.timeLimit.description"));
            _videoTimeLimitToggle.OnValueChanged = v =>
            {
                if (_activeCamera != null) _activeCamera.VideoRecordingTimeLimit = v;
                RefreshVideoLimitVisibility();
            };

            _videoDurationSlider = PanelSlider.CreateNew(content);
            _videoDurationSlider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(
                BasisLocalization.Get("camera.video.length"),
                BasisCameraRecordingLimits.MinVideoDurationSeconds, BasisCameraRecordingLimits.MaxVideoDurationSeconds,
                true, 0, ValueDisplayMode.Raw));
            _videoDurationSlider.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.length.description"));
            _videoDurationSlider.SetResetDefault(defaults.videoDurationSeconds);
            _videoDurationSlider.OnValueChanged = v => _activeCamera?.SetVideoRecordingDuration(v);

            _videoAutoNewClipToggle = Favouritable(PanelToggle.CreateNewEntry(content), "camera.video.autoNewClip");
            _videoAutoNewClipToggle.Descriptor.SetTitle(BasisLocalization.Get("camera.video.autoNewClip"));
            _videoAutoNewClipToggle.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.autoNewClip.description"));
            _videoAutoNewClipToggle.OnValueChanged = v =>
            {
                if (_activeCamera != null) _activeCamera.VideoContinuousClips = v;
            };

            if (BasisVideoFormats.HasChoice)
            {
                _videoFormatDropdown = PanelDropdown.CreateNewEntry(content);
                _videoFormatDropdown.Descriptor.SetTitle(BasisLocalization.Get("camera.video.format"));
                _videoFormatDropdown.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.format.description"));
                _videoFormatsMask = 0;
                BasisVideoFormats.AskAgain();
                ShowVideoFormats();
                _videoFormatDropdown.OnValueChanged = _ =>
                {
                    int index = _videoFormatDropdown.Index;
                    if (_activeCamera != null && index >= 0 && index < _videoFormatsShown.Count) _activeCamera.SetVideoRecordingFormat(_videoFormatsShown[index]);
                };
            }

            _videoRecordFrameRateSlider = PanelSlider.CreateNew(content);
            _videoRecordFrameRateSlider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(
                BasisLocalization.Get("camera.video.frameRate"),
                BasisCameraRecordingLimits.MinVideoFrameRate, BasisCameraRecordingLimits.MaxVideoFrameRate,
                true, 0, ValueDisplayMode.Hz));
            _videoRecordFrameRateSlider.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.frameRate.description"));
            _videoRecordFrameRateSlider.SetResetDefault(defaults.videoFrameRate);
            _videoRecordFrameRateSlider.OnValueChanged = v => _activeCamera?.SetVideoRecordingFrameRate((int)v);

            _evenRatesRow = PanelElementDescriptor.BuildActionRow(content, "CameraVideoEvenRatesRow");
            for (int Index = 0; Index < _evenRateButtons.Length; Index++)
            {
                int at = Index;
                _evenRateButtons[Index] = PanelButton.CreateNew(_evenRatesRow);
                _evenRateButtons[Index].OnClicked += () => _activeCamera?.SetVideoRecordingFrameRate(_evenRates[at]);
            }
            _evenRatesRow.gameObject.SetActive(false);
            _evenRatesForHz = 0;
            ShowEvenRates();

            _videoSizeDropdown = PanelDropdown.CreateNewEntry(content);
            _videoSizeDropdown.Descriptor.SetTitle(BasisLocalization.Get("camera.video.size"));
            _videoSizeDropdown.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.size.description"));
            _videoSizeDropdown.AssignEntries(BuildWidthLabels(BasisCameraRecordingLimits.VideoWidthPresets));
            _videoSizeDropdown.OnValueChanged = _ =>
            {
                if (_activeCamera == null || _videoSizeDropdown == null) return;
                int index = _videoSizeDropdown.Index;
                if (index >= 0 && index < BasisCameraRecordingLimits.VideoWidthPresets.Length)
                {
                    _activeCamera.SetVideoRecordingWidth(BasisCameraRecordingLimits.VideoWidthPresets[index]);
                }
            };

            _videoQualitySlider = PanelSlider.CreateNew(content);
            _videoQualitySlider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(
                BasisLocalization.Get("camera.video.quality"),
                BasisCameraRecordingLimits.MinVideoQuality, BasisCameraRecordingLimits.MaxVideoQuality,
                true, 0, ValueDisplayMode.Raw));
            _videoQualitySlider.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.quality.description"));
            _videoQualitySlider.SetResetDefault(defaults.videoQuality);
            _videoQualitySlider.OnValueChanged = v => _activeCamera?.SetVideoRecordingQuality((int)v);

            if (BasisCameraPhotoFolder.CanOpen)
            {
                RectTransform folderRow = PanelElementDescriptor.BuildActionRow(content, "CameraVideoFolderRow");
                PanelButton openFolderButton = PanelButton.CreateNew(folderRow);
                openFolderButton.Descriptor.SetTitle(BasisLocalization.Get("camera.openPhotosFolder"));
                openFolderButton.OnClicked += () => BasisCameraPhotoFolder.Open();
            }
        }

        private void OnVideoRecordClicked()
        {
            if (_activeCamera == null) return;

            if (_activeCamera.VideoRecordingState == BasisCameraRecordingState.Recording)
            {
                _activeCamera.StopVideoRecording();
            }
            else if (_activeCamera.VideoRecordingState == BasisCameraRecordingState.Idle)
            {
                _activeCamera.StartVideoRecording();
            }

            _lastVideoButtonLabel = null;
            _lastVideoStatusText = null;
            TickVideoSection();
        }

        /// <summary>Seeds the video controls from a camera the panel just bound.</summary>
        private void SeedVideoControls()
        {
            if (_activeCamera == null) return;

            _videoDurationSlider?.SetValueWithoutNotify(_activeCamera.VideoRecordingDurationSeconds);
            _videoRecordFrameRateSlider?.SetValueWithoutNotify(_activeCamera.VideoRecordingFrameRate);
            _videoQualitySlider?.SetValueWithoutNotify(_activeCamera.VideoRecordingQuality);
            _lastVideoDuration = _activeCamera.VideoRecordingDurationSeconds;
            _lastVideoFrameRate = _activeCamera.VideoRecordingFrameRate;
            _lastVideoQuality = _activeCamera.VideoRecordingQuality;
            _lastVideoWidth = -1;
            SyncWidthDropdown(_videoSizeDropdown, BasisCameraRecordingLimits.VideoWidthPresets, _activeCamera.VideoRecordingWidth, ref _lastVideoWidth);
            _lastVideoFormat = null;
            ShowVideoFormats();
            _lastVideoTimeLimit = null;
            _lastVideoAutoNewClip = null;
            SyncToggle(_videoTimeLimitToggle, _activeCamera.VideoRecordingTimeLimit, ref _lastVideoTimeLimit);
            SyncToggle(_videoAutoNewClipToggle, _activeCamera.VideoContinuousClips, ref _lastVideoAutoNewClip);
            RefreshVideoLimitVisibility();

            _lastVideoButtonLabel = null;
            _lastVideoStatusText = null;
            _lastVideoInteractable = null;
            TickVideoSection();
        }

        /// <summary>
        /// The length slider and the auto-new-clip toggle only exist while there is a limit for
        /// them to act on — the one sets it, the other says what reaching it does.
        /// </summary>
        private void RefreshVideoLimitVisibility()
        {
            if (_activeCamera == null) return;

            bool limited = _activeCamera.VideoRecordingTimeLimit;
            bool changed = SetRowActive(_videoDurationSlider, limited);
            changed |= SetRowActive(_videoAutoNewClipToggle, limited);
            if (!changed) return;

            RefreshSearch();
            ForceLayoutRebuild(_videoGroup);
        }

        /// <summary>Shows or hides one row, reporting whether that was a change worth a rebuild.</summary>
        private static bool SetRowActive(PanelComponent row, bool active)
        {
            if (row == null || row.gameObject.activeSelf == active) return false;
            row.gameObject.SetActive(active);
            return true;
        }

        /// <summary>Per-tick sync, same shape and reasoning as the GIF section's.</summary>
        private void TickVideoSection()
        {
            if (_activeCamera == null || _videoRecordButton == null) return;

            SyncSlider(_videoDurationSlider, _activeCamera.VideoRecordingDurationSeconds, ref _lastVideoDuration);
            SyncSlider(_videoRecordFrameRateSlider, _activeCamera.VideoRecordingFrameRate, ref _lastVideoFrameRate);
            SyncSlider(_videoQualitySlider, _activeCamera.VideoRecordingQuality, ref _lastVideoQuality);
            SyncWidthDropdown(_videoSizeDropdown, BasisCameraRecordingLimits.VideoWidthPresets, _activeCamera.VideoRecordingWidth, ref _lastVideoWidth);
            SyncToggle(_videoTimeLimitToggle, _activeCamera.VideoRecordingTimeLimit, ref _lastVideoTimeLimit);
            SyncToggle(_videoAutoNewClipToggle, _activeCamera.VideoContinuousClips, ref _lastVideoAutoNewClip);
            RefreshVideoLimitVisibility();
            ShowVideoFormats();
            ShowEvenRates();

            TickRecordingControls(
                _activeCamera.VideoRecordingState, _activeCamera.VideoSecondsRemaining,
                _activeCamera.VideoFramesCaptured, _activeCamera.VideoFramesEncoded,
                _activeCamera.VideoClipNumber,
                _activeCamera.LastVideoFileName, _activeCamera.LastVideoFailure,
                "camera.video", _videoRecordButton, _videoStatus,
                ref _lastVideoButtonLabel, ref _lastVideoStatusText, ref _lastVideoInteractable,
                idleNote: VideoFormatText(), savedNote: VideoRateText());
        }

        /// <summary>In VR, buttons for the rates that come out even at the headset's own.</summary>
        private void ShowEvenRates()
        {
            if (_evenRatesRow == null)
            {
                return;
            }
            int hz = BasisCameraRenderRate.TryGetHeadsetHz(out float headsetHz) ? Mathf.RoundToInt(headsetHz) : 0;
            if (hz == _evenRatesForHz)
            {
                return;
            }
            _evenRatesForHz = hz;
            int count = BasisCameraRecordingLimits.EvenFrameRates(hz, _evenRates);
            for (int Index = 0; Index < _evenRateButtons.Length; Index++)
            {
                PanelButton button = _evenRateButtons[Index];
                button.gameObject.SetActive(Index < count);
                if (Index < count)
                {
                    button.Descriptor.SetTitle(_evenRates[Index] + " Hz");
                    button.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.evenRate.description", hz));
                }
            }
            _evenRatesRow.gameObject.SetActive(count > 0);
        }

        /// <summary>
        /// Offers what this computer can write at the chosen size and rate. An answer can come in a moment later, and then the list grows. A saved
        /// choice that does not work here shows as AVI and is left alone.
        /// </summary>
        private void ShowVideoFormats()
        {
            if (_videoFormatDropdown == null) return;

            int mask = 1;
            for (int Index = 1; Index < BasisVideoFormats.NameKeys.Length && _activeCamera != null; Index++)
            {
                BasisVideoFormatState state = _activeCamera.VideoFormatState((BasisVideoFormat)Index);
                if (state == BasisVideoFormatState.Good || state == BasisVideoFormatState.Refused || state == BasisVideoFormatState.Unknown && (_videoFormatsMask & 1 << Index) != 0) mask |= 1 << Index;
            }
            BasisVideoFormat wanted = _activeCamera != null ? _activeCamera.VideoRecordingFormat : BasisVideoFormat.Avi;
            if (mask == _videoFormatsMask && wanted == _lastVideoFormat) return;

            if (mask != _videoFormatsMask)
            {
                _videoFormatsMask = mask;
                _videoFormatsShown.Clear();
                var labels = new System.Collections.Generic.List<string>(3);
                for (int Index = 0; Index < BasisVideoFormats.NameKeys.Length; Index++)
                {
                    if ((mask & 1 << Index) == 0) continue;
                    _videoFormatsShown.Add((BasisVideoFormat)Index);
                    labels.Add(BasisLocalization.Get(BasisVideoFormats.NameKeys[Index]));
                }
                _videoFormatDropdown.AssignEntries(labels);
                for (int Index = 0; Index < _videoFormatsShown.Count; Index++)
                {
                    _videoFormatDropdown.SetOptionTooltip(Index, BasisLocalization.Get(BasisVideoFormats.NameKeys[(int)_videoFormatsShown[Index]] + ".tooltip"));
                }
            }
            _lastVideoFormat = wanted;
            SelectVideoFormat(wanted);
        }

        private void SelectVideoFormat(BasisVideoFormat wanted)
        {
            int index = Mathf.Max(0, _videoFormatsShown.IndexOf(wanted));
            _videoFormatDropdown.SetValueWithoutNotify(BasisLocalization.Get(BasisVideoFormats.NameKeys[(int)_videoFormatsShown[index]]));
        }

        /// <summary>The size of a minute, and before it why a chosen format is not used.</summary>
        private string VideoFormatText()
        {
            string minute = VideoMinuteText();
            BasisVideoFormat wanted = _activeCamera.VideoRecordingFormat;
            string key = _activeCamera.VideoFormatState(wanted) switch
            {
                BasisVideoFormatState.NoSystemParts => "camera.video.status.noSystemParts",
                BasisVideoFormatState.NoEncoder => "camera.video.status.noEncoder",
                BasisVideoFormatState.Refused => "camera.video.status.refused",
                _ => null
            };
            if (key == null && _activeCamera.VideoFitsOnlyAt(out int width, out int height)) return BasisLocalization.Get("camera.video.status.smaller", width, height) + "\n" + minute;
            return key == null ? minute : BasisLocalization.Get(key, wanted.ToString().ToUpperInvariant()) + "\n" + minute;
        }

        /// <summary>How large a minute gets, in steps of ten so that it does not flicker while a slider moves.</summary>
        private string VideoMinuteText()
        {
            int megabytes = Mathf.Max(10, Mathf.RoundToInt(_activeCamera.VideoMegabytesPerMinute / 10f) * 10);
            if (megabytes == _videoMinuteMegabytes && _videoMinuteText != null) return _videoMinuteText;

            _videoMinuteMegabytes = megabytes;
            _videoMinuteText = BasisLocalization.Get("camera.video.minuteSize", megabytes);
            _videoQualitySlider?.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.quality.description") + "\n" + _videoMinuteText);
            return _videoMinuteText;
        }

        /// <summary>A game slower than the chosen rate cannot fill the video, so the finished one says what it got.</summary>
        private string VideoRateText()
        {
            if (_activeCamera.LastVideoSwitchedFrom is BasisVideoFormat stopped) return BasisLocalization.Get("camera.video.status.switched", stopped.ToString().ToUpperInvariant()) + VideoStopText();
            if (_activeCamera.LastVideoWentOnIn != null) return BasisLocalization.Get("camera.video.status.wentOn", _activeCamera.LastVideoWentOnIn) + VideoStopText();
            float measured = _activeCamera.LastVideoMeasuredRate;
            int wanted = _activeCamera.LastVideoFrameRate;
            return measured > 0f && measured < wanted * 0.97f ? BasisLocalization.Get("camera.video.status.rate", Mathf.RoundToInt(measured), wanted) : null;
        }

        private string VideoStopText() => _activeCamera.LastVideoStopReason == null ? string.Empty : "\n" + BasisLocalization.Get("camera.video.status.reason", _activeCamera.LastVideoStopReason);

        private void ClearVideoReferences()
        {
            _videoSection = null;
            _videoGroup = null;
            _videoRecordButton = null;
            _videoStatus = null;
            _videoTimeLimitToggle = null;
            _lastVideoTimeLimit = null;
            _videoAutoNewClipToggle = null;
            _lastVideoAutoNewClip = null;
            _videoDurationSlider = null;
            _videoRecordFrameRateSlider = null;
            _evenRatesRow = null;
            _evenRatesForHz = 0;
            System.Array.Clear(_evenRateButtons, 0, _evenRateButtons.Length);
            _videoSizeDropdown = null;
            _videoQualitySlider = null;
            _videoFormatDropdown = null;
            _videoFormatsMask = 0;
            _lastVideoFormat = null;
            _lastVideoButtonLabel = null;
            _lastVideoStatusText = null;
            _lastVideoInteractable = null;
            _lastVideoDuration = float.NaN;
            _lastVideoFrameRate = float.NaN;
            _lastVideoWidth = -1;
            _lastVideoQuality = float.NaN;
            _videoMinuteText = null;
        }
    }
}
