using Basis;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>
    /// The video section on the Recording tab: record the camera feed to a video file beside the photos. Advanced Settings opens the Picture
    /// section below it, with the codec, how its bits are spent and what else an encoder is told.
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
        private PanelSectionToggle _pictureSection;
        private PanelElementDescriptor _pictureGroup;
        private PanelToggle _videoAdvancedToggle;
        private PanelDropdown _videoSizeDropdown, _videoRateDropdown, _videoQualityDropdown, _videoCodecDropdown, _videoControlDropdown, _videoPresetDropdown, _videoKeyframesDropdown, _videoTimingDropdown;
        private PanelSlider _videoWidthSlider, _videoQuantizerSlider, _videoBitRateSlider;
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
        private bool? _lastVideoAdvanced;
        private float _lastVideoWidth = float.NaN, _lastVideoQuantizer = float.NaN, _lastVideoBitRate = float.NaN;
        private bool _videoOwnWidth;
        private int _videoRatesForHz = -1;
        private System.Collections.Generic.List<int> _videoRatesShown = new System.Collections.Generic.List<int>();
        private string _videoQualityTold, _lastVideoSize, _lastVideoRate, _lastVideoControl, _lastVideoPreset, _lastVideoKeyframes, _lastVideoTiming;
        private int _videoCodecsTold = -1;
        private float _videoLookAt;
        private string _videoIdleNote;
        private const string CustomQualityKey = "camera.video.quality.custom";
        private int _videoMinuteMegabytes = -1;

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

            _videoSizeDropdown = VideoList(content, BasisVideoMenu.SizeKey, index =>
            {
                _videoOwnWidth = index >= BasisCameraRecordingLimits.VideoWidthPresets.Length;
                if (!_videoOwnWidth) _activeCamera.SetVideoRecordingWidth(BasisCameraRecordingLimits.VideoWidthPresets[index]);
                RefreshVideoRows();
            });
            var sizes = new System.Collections.Generic.List<string>();
            foreach (int width in BasisCameraRecordingLimits.VideoWidthPresets) sizes.Add(BasisVideoMenu.SizeName(width));
            var sizeLabels = new System.Collections.Generic.List<string>(sizes) { BasisLocalization.Get(BasisVideoMenu.CustomKey) };
            sizes.Add(BasisVideoMenu.CustomKey);
            _videoSizeDropdown.AssignEntries(sizes, sizeLabels);
            _videoSizeDropdown.SetResetDefault(BasisVideoMenu.SizeName(defaults.videoWidth));

            _videoWidthSlider = VideoSlider(content, BasisVideoMenu.WidthKey, BasisVideoMenu.SizeKey, BasisCameraRecordingLimits.MinVideoWidth, BasisCameraRecordingLimits.MaxVideoWidth, defaults.videoWidth,
                v => _activeCamera?.SetVideoRecordingWidth((int)v & ~1));

            _videoRateDropdown = VideoList(content, BasisVideoMenu.RateKey, index =>
            {
                if (index < _videoRatesShown.Count) _activeCamera.SetVideoRecordingFrameRate(_videoRatesShown[index]);
            });
            _videoRateDropdown.SetResetDefault(defaults.videoFrameRate.ToString());
            _videoRatesForHz = -1;

            _videoQualityDropdown = VideoList(content, BasisVideoMenu.QualityKey, index =>
            {
                if (index < BasisVideoEncoding.Levels) _activeCamera.SetVideoRecordingLevel((BasisVideoQualityLevel)index);
                RefreshVideoRows();
            });
            _videoQualityDropdown.SetResetDefault(BasisVideoMenu.LevelKeys[(int)BasisVideoEncoding.LevelOf(defaults.videoQuantizer)]);
            _videoQualityTold = null;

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

            _videoTimeLimitToggle = Favouritable(PanelToggle.CreateNewEntry(content), "camera.video.timeLimit");
            _videoTimeLimitToggle.Descriptor.SetTitle(BasisLocalization.Get("camera.video.timeLimit"));
            _videoTimeLimitToggle.Descriptor.SetTooltip(BasisLocalization.Get("camera.video.timeLimit.description"));
            _videoTimeLimitToggle.OnValueChanged = v =>
            {
                if (_activeCamera != null) _activeCamera.VideoRecordingTimeLimit = v;
                RefreshVideoRows();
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

            _videoAdvancedToggle = Favouritable(PanelToggle.CreateNewEntry(content), BasisVideoMenu.AdvancedKey);
            _videoAdvancedToggle.Descriptor.SetTitle(BasisLocalization.Get(BasisVideoMenu.AdvancedKey));
            _videoAdvancedToggle.Descriptor.SetTooltip(BasisLocalization.Get(BasisVideoMenu.AdvancedKey + ".description"));
            _videoAdvancedToggle.OnValueChanged = v =>
            {
                if (_activeCamera != null) _activeCamera.VideoRecordingAdvanced = v;
                RefreshVideoRows();
            };

            if (BasisCameraPhotoFolder.CanOpen)
            {
                RectTransform folderRow = PanelElementDescriptor.BuildActionRow(content, "CameraVideoFolderRow");
                PanelButton openFolderButton = PanelButton.CreateNew(folderRow);
                openFolderButton.Descriptor.SetTitle(BasisLocalization.Get("camera.openPhotosFolder"));
                openFolderButton.OnClicked += () => BasisCameraPhotoFolder.Open();
            }
        }

        /// <summary>What an encoder is told, for those who want to say it themselves. Shown with Advanced Settings.</summary>
        private void BuildPictureGroup(RectTransform parent)
        {
            _pictureSection = PanelSectionToggle.CreateNewEntry(parent);
            _pictureGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(_pictureSection, parent, BasisLocalization.Get(BasisVideoMenu.PictureKey), false);
            RectTransform content = _pictureGroup.ContentParent;
            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();

            if (BasisVideoFormats.HasChoice)
            {
                _videoCodecDropdown = VideoList(content, BasisVideoMenu.CodecKey, index => _activeCamera.VideoRecordingCodec = (BasisVideoCodec)System.Array.IndexOf(CodecEntries, _videoCodecDropdown.Entries[index]));
                _videoCodecDropdown.SetResetDefault(CodecEntries[defaults.videoCodec]);
                _videoCodecsTold = -1;
            }
            _videoControlDropdown = VideoList(content, BasisVideoMenu.ControlKey, index =>
            {
                _activeCamera.VideoRecordingRateControl = (BasisVideoRateControl)index;
                RefreshVideoRows();
            });
            FillVideoList(_videoControlDropdown, BasisVideoMenu.ControlKeys, defaults.videoRateControl);
            _videoQuantizerSlider = VideoSlider(content, BasisVideoMenu.QuantizerKey, BasisVideoMenu.QuantizerKey, BasisVideoEncoding.LeastQuantizer, BasisVideoEncoding.MostQuantizer, defaults.videoQuantizer,
                v => _activeCamera?.SetVideoRecordingQuantizer((int)v));
            _videoBitRateSlider = VideoSlider(content, BasisVideoMenu.BitRateKey, BasisVideoMenu.BitRateKey, BasisVideoEncoding.LeastMegabits, BasisVideoEncoding.MostMegabits, null,
                v => _activeCamera?.SetVideoRecordingMegabits((int)v));
            _videoPresetDropdown = VideoList(content, BasisVideoMenu.PresetKey, index => _activeCamera.VideoRecordingPreset = (BasisVideoPreset)index);
            FillVideoList(_videoPresetDropdown, BasisVideoMenu.PresetKeys, defaults.videoPreset);

            _videoKeyframesDropdown = VideoList(content, BasisVideoMenu.KeyframesKey, index => _activeCamera.SetVideoRecordingKeySeconds(BasisVideoMenu.KeySeconds[index]));
            var seconds = new System.Collections.Generic.List<string>();
            foreach (float each in BasisVideoMenu.KeySeconds) seconds.Add(KeySecondsText(each));
            _videoKeyframesDropdown.AssignEntries(seconds);
            _videoKeyframesDropdown.SetResetDefault(KeySecondsText(defaults.videoKeySeconds));

            _videoTimingDropdown = VideoList(content, BasisVideoMenu.TimingKey, index => _activeCamera.VideoRecordingUneven = index == 1);
            FillVideoList(_videoTimingDropdown, BasisVideoMenu.TimingKeys, 0);
        }

        /// <summary>In the order of <see cref="BasisVideoCodec"/>.</summary>
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] private static readonly string[] CodecEntries = { "camera.video.codec.auto", "H.264", "HEVC", "AV1" };

        private static string KeySecondsText(float seconds) => seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";

        private PanelDropdown VideoList(RectTransform content, string key, System.Action<int> picked)
        {
            PanelDropdown list = PanelDropdown.CreateNewEntry(content);
            list.Descriptor.SetTitle(BasisLocalization.Get(key));
            list.Descriptor.SetTooltip(BasisLocalization.Get(key + ".description"));
            list.OnValueChanged = _ =>
            {
                if (_activeCamera != null && list.Index >= 0) picked(list.Index);
            };
            return list;
        }

        private static void FillVideoList(PanelDropdown list, string[] keys, int standard)
        {
            var labels = new System.Collections.Generic.List<string>(keys.Length);
            foreach (string key in keys) labels.Add(BasisLocalization.Get(key));
            list.AssignEntries(new System.Collections.Generic.List<string>(keys), labels);
            list.SetResetDefault(keys[standard]);
        }

        private static PanelSlider VideoSlider(RectTransform content, string key, string helpKey, int least, int most, int? standard, System.Action<float> moved)
        {
            PanelSlider slider = PanelSlider.CreateNew(content);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(key), least, most, true, 0, ValueDisplayMode.Raw));
            slider.Descriptor.SetTooltip(BasisLocalization.Get(helpKey + ".description"));
            if (standard != null) slider.SetResetDefault(standard.Value);
            slider.OnValueChanged = v => moved(v);
            return slider;
        }

        private static void SyncList(PanelDropdown list, string value, ref string cached)
        {
            if (list == null || value == cached || list.DropdownComponent != null && list.DropdownComponent.IsExpanded) return;
            cached = value;
            list.SetValueWithoutNotify(value);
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
            _lastVideoDuration = _activeCamera.VideoRecordingDurationSeconds;
            _videoOwnWidth = false;
            _lastVideoWidth = _lastVideoQuantizer = _lastVideoBitRate = float.NaN;
            _lastVideoAdvanced = null;
            _lastVideoSize = _lastVideoRate = _lastVideoControl = _lastVideoPreset = _lastVideoKeyframes = _lastVideoTiming = null;
            _videoRatesForHz = -1;
            _videoQualityTold = null;
            _videoCodecsTold = -1;
            _videoLookAt = 0f;
            _lastVideoFormat = null;
            ShowVideoFormats();
            _lastVideoTimeLimit = null;
            _lastVideoAutoNewClip = null;
            SyncToggle(_videoTimeLimitToggle, _activeCamera.VideoRecordingTimeLimit, ref _lastVideoTimeLimit);
            SyncToggle(_videoAutoNewClipToggle, _activeCamera.VideoContinuousClips, ref _lastVideoAutoNewClip);
            _lastVideoButtonLabel = null;
            _lastVideoStatusText = null;
            _lastVideoInteractable = null;
            TickVideoSection();
        }

        /// <summary>
        /// Brings every row in step with the camera and takes away the ones that say nothing now: the length without a limit, a width while one of
        /// the usual sizes is picked, a bit rate beside constant quality.
        /// </summary>
        private void RefreshVideoRows()
        {
            if (_activeCamera == null || _videoSizeDropdown == null) return;

            string size = BasisVideoMenu.SizeName(_activeCamera.VideoRecordingWidth);
            bool ownWidth = _videoOwnWidth || size == null, byQuality = _activeCamera.VideoRecordingRateControl == BasisVideoRateControl.Quality;
            SyncList(_videoSizeDropdown, ownWidth ? BasisVideoMenu.CustomKey : size, ref _lastVideoSize);
            SyncSlider(_videoWidthSlider, _activeCamera.VideoRecordingWidth, ref _lastVideoWidth);
            SyncSlider(_videoQuantizerSlider, _activeCamera.VideoRecordingQuantizer, ref _lastVideoQuantizer);
            SyncSlider(_videoBitRateSlider, _activeCamera.VideoMegabitsNow, ref _lastVideoBitRate);
            SyncToggle(_videoAdvancedToggle, _activeCamera.VideoRecordingAdvanced, ref _lastVideoAdvanced);
            SyncList(_videoControlDropdown, BasisVideoMenu.ControlKeys[(int)_activeCamera.VideoRecordingRateControl], ref _lastVideoControl);
            SyncList(_videoPresetDropdown, BasisVideoMenu.PresetKeys[(int)_activeCamera.VideoRecordingPreset], ref _lastVideoPreset);
            SyncList(_videoKeyframesDropdown, _videoKeyframesDropdown?.Entries[BasisVideoMenu.KeySecondsAt(_activeCamera.VideoRecordingKeySeconds)], ref _lastVideoKeyframes);
            SyncList(_videoTimingDropdown, BasisVideoMenu.TimingKeys[_activeCamera.VideoRecordingUneven ? 1 : 0], ref _lastVideoTiming);
            ShowFrameRates();
            ShowQuality();

            bool limited = _activeCamera.VideoRecordingTimeLimit;
            bool changed = SetRowActive(_videoDurationSlider, limited);
            changed |= SetRowActive(_videoAutoNewClipToggle, limited);
            changed |= SetRowActive(_videoWidthSlider, ownWidth);
            bool pictureChanged = SetRowActive(_videoQuantizerSlider, byQuality);
            pictureChanged |= SetRowActive(_videoBitRateSlider, !byQuality);
            if (_pictureSection != null && _pictureSection.gameObject.activeSelf != _activeCamera.VideoRecordingAdvanced)
            {
                PanelSectionToggleHelpers.SetSectionVisible(_pictureSection, _pictureGroup, _activeCamera.VideoRecordingAdvanced);
                pictureChanged = true;
            }
            if (!changed && !pictureChanged) return;

            RefreshSearch();
            if (pictureChanged && _pictureGroup != null) ForceLayoutRebuild(_pictureGroup);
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
            SyncToggle(_videoTimeLimitToggle, _activeCamera.VideoRecordingTimeLimit, ref _lastVideoTimeLimit);
            SyncToggle(_videoAutoNewClipToggle, _activeCamera.VideoContinuousClips, ref _lastVideoAutoNewClip);
            RefreshVideoRows();
            ShowVideoFormats();
            ShowCodecs();
            // The disk and a codec's try answer in their own time.
            if (Time.unscaledTime >= _videoLookAt)
            {
                _videoLookAt = Time.unscaledTime + 1f;
                _videoIdleNote = VideoFormatText();
            }

            TickRecordingControls(
                _activeCamera.VideoRecordingState, _activeCamera.VideoSecondsRemaining,
                _activeCamera.VideoFramesCaptured, _activeCamera.VideoFramesEncoded,
                _activeCamera.VideoClipNumber,
                _activeCamera.LastVideoFileName, _activeCamera.LastVideoFailure,
                "camera.video", _videoRecordButton, _videoStatus,
                ref _lastVideoButtonLabel, ref _lastVideoStatusText, ref _lastVideoInteractable,
                idleNote: _videoIdleNote, savedNote: VideoRateText(), recordingNote: _activeCamera.VideoFramesLost > 0 ? BasisLocalization.Get("camera.video.dropped", _activeCamera.VideoFramesLost) : null);
        }

        /// <summary>The usual frame rates, and in VR the ones that come out even at the headset's own, marked.</summary>
        private void ShowFrameRates()
        {
            int saved = _activeCamera.VideoRecordingFrameRate, hz = BasisCameraRenderRate.TryGetHeadsetHz(out float headsetHz) ? Mathf.RoundToInt(headsetHz) : 0;
            if (hz != _videoRatesForHz || !_videoRatesShown.Contains(saved))
            {
                _videoRatesForHz = hz;
                _videoRatesShown = BasisVideoMenu.RatesFor(hz, saved);
                var entries = new System.Collections.Generic.List<string>(_videoRatesShown.Count);
                var labels = new System.Collections.Generic.List<string>(_videoRatesShown.Count);
                foreach (int rate in _videoRatesShown)
                {
                    entries.Add(rate.ToString());
                    labels.Add(BasisVideoMenu.IsEven(rate, hz) ? BasisLocalization.Get("camera.video.evenRate", rate) : rate.ToString());
                }
                _videoRateDropdown.AssignEntries(entries, labels);
                for (int Index = 0; Index < _videoRatesShown.Count; Index++)
                {
                    if (BasisVideoMenu.IsEven(_videoRatesShown[Index], hz)) _videoRateDropdown.SetOptionTooltip(Index, BasisLocalization.Get("camera.video.evenRate.description", hz));
                }
                _lastVideoRate = null;
            }
            int at = _videoRatesShown.IndexOf(saved);
            SyncList(_videoRateDropdown, _videoRateDropdown.Entries[at], ref _lastVideoRate);
        }

        /// <summary>The level the settings stand for. A number or a bit rate of its own is an entry after the levels.</summary>
        private void ShowQuality()
        {
            BasisVideoQualityLevel? level = _activeCamera.VideoRecordingLevel;
            string told = level != null ? BasisVideoMenu.LevelKeys[(int)level.Value] : _activeCamera.VideoRecordingRateControl == BasisVideoRateControl.Quality ? _activeCamera.VideoRecordingQuantizer.ToString() : _activeCamera.VideoMegabitsNow + " Mbit/s";
            if (told == _videoQualityTold || _videoQualityDropdown.DropdownComponent != null && _videoQualityDropdown.DropdownComponent.IsExpanded) return;

            _videoQualityTold = told;
            var entries = new System.Collections.Generic.List<string>(BasisVideoMenu.LevelKeys);
            var labels = new System.Collections.Generic.List<string>(entries.Count + 1);
            foreach (string key in BasisVideoMenu.LevelKeys) labels.Add(BasisLocalization.Get(key));
            if (level == null)
            {
                entries.Add(CustomQualityKey);
                labels.Add(BasisLocalization.Get(CustomQualityKey, told));
            }
            _videoQualityDropdown.AssignEntries(entries, labels);
            _videoQualityDropdown.SetValueWithoutNotify(level != null ? told : CustomQualityKey);
        }

        /// <summary>What this computer writes at the chosen size and rate. Each codec is tried once, and only while the list can be seen.</summary>
        private void ShowCodecs()
        {
            if (_videoCodecDropdown == null || !_activeCamera.VideoRecordingAdvanced) return;

            BasisVideoCodec wanted = _activeCamera.VideoRecordingCodec;
            bool mp4 = _activeCamera.VideoRecordingFormat == BasisVideoFormat.Mp4;
            BasisVideoCodec best = mp4 ? BasisVideoCodec.H264 : _activeCamera.VideoCodecFor(BasisVideoCodec.Auto);
            int mask = 1 << (int)BasisVideoCodec.Auto | 1 << (int)BasisVideoCodec.H264;
            for (BasisVideoCodec each = BasisVideoCodec.Hevc; each <= BasisVideoCodec.Av1 && !mp4; each++)
            {
                if (wanted == each || _activeCamera.VideoCodecFor(each) == each) mask |= 1 << (int)each;
            }
            int state = mask | (int)best << 8 | (int)wanted << 16;
            if (state == _videoCodecsTold || _videoCodecDropdown.DropdownComponent != null && _videoCodecDropdown.DropdownComponent.IsExpanded) return;

            _videoCodecsTold = state;
            var entries = new System.Collections.Generic.List<string>(4);
            var labels = new System.Collections.Generic.List<string>(4);
            for (int Index = 0; Index < CodecEntries.Length; Index++)
            {
                if ((mask & 1 << Index) == 0) continue;
                entries.Add(CodecEntries[Index]);
                labels.Add(Index > 0 ? CodecEntries[Index] : best == BasisVideoCodec.Auto ? BasisLocalization.Get(CodecEntries[0]) : BasisLocalization.Get("camera.video.codec.autoNow", BasisVideoMenu.CodecName(best)));
            }
            _videoCodecDropdown.AssignEntries(entries, labels);
            _videoCodecDropdown.SetValueWithoutNotify(CodecEntries[(int)(mp4 && wanted != BasisVideoCodec.Auto ? BasisVideoCodec.H264 : wanted)]);
        }

        /// <summary>
        /// Offers what this computer can write at the chosen size and rate. An answer can come in a moment later, and then the list grows. A saved
        /// choice that does not work here shows as AVI and is left alone.
        /// </summary>
        private void ShowVideoFormats()
        {
            if (_videoFormatDropdown == null) return;

            BasisVideoFormat wanted = _activeCamera != null ? _activeCamera.VideoRecordingFormat : BasisVideoFormat.Avi;
            int mask = 1;
            for (int Index = 1; Index < BasisVideoFormats.NameKeys.Length && _activeCamera != null; Index++)
            {
                BasisVideoFormatState state = _activeCamera.VideoFormatState((BasisVideoFormat)Index);
                bool asking = state == BasisVideoFormatState.Unknown && (Index == (int)wanted || (_videoFormatsMask & 1 << Index) != 0);
                if (asking || state == BasisVideoFormatState.Good || state == BasisVideoFormatState.Refused)
                {
                    mask |= 1 << Index;
                }
            }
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

        /// <summary>What the video is written as, and before it why a chosen format is not used.</summary>
        private string VideoFormatText()
        {
            string written = VideoWrittenText();
            TellMinute();
            BasisVideoFormat wanted = _activeCamera.VideoRecordingFormat;
            string key = _activeCamera.VideoFormatState(wanted) switch
            {
                BasisVideoFormatState.NoSystemParts => "camera.video.status.noSystemParts",
                BasisVideoFormatState.NoEncoder => "camera.video.status.noEncoder",
                BasisVideoFormatState.Refused => "camera.video.status.refused",
                _ => null
            };
            if (key == null && _activeCamera.VideoFitsOnlyAt(out int width, out int height)) return BasisLocalization.Get("camera.video.status.smaller", width, height) + "\n" + written;
            return key == null ? written : BasisLocalization.Get(key, wanted.ToString().ToUpperInvariant()) + "\n" + written;
        }

        /// <summary>What writes the video and how long the disk lasts with it, before that a codec this computer does not write.</summary>
        private string VideoWrittenText()
        {
            BasisVideoFormat format = _activeCamera.VideoRecordingFormat;
            BasisVideoCodec codec = _activeCamera.VideoCodecNow, wanted = _activeCamera.VideoRecordingCodec;
            string text = string.Empty;
            if (codec != BasisVideoCodec.Auto && format != BasisVideoFormat.Avi && _activeCamera.VideoFormatState(format) == BasisVideoFormatState.Good)
            {
                if (format == BasisVideoFormat.Mkv && wanted != BasisVideoCodec.Auto && wanted != codec) text = BasisLocalization.Get("camera.video.status.noCodec", BasisVideoMenu.CodecName(wanted)) + "\n";
                text += BasisLocalization.Get(BasisVideoFormats.OnGraphicsCard(codec) ? "camera.video.status.onCard" : "camera.video.status.onProcessor", BasisVideoMenu.CodecName(codec));
            }
            long free = BasisHandHeldCamera.VideoBytesFree;
            double left = BasisRecordingDisk.SecondsLeft(free, _activeCamera.VideoMegabytesPerMinute);
            if (left < 0) return text;

            (bool hours, int count) = BasisVideoMenu.Lasts(left);
            string room = BasisLocalization.Get(hours ? "camera.video.status.roomHours" : "camera.video.status.roomMinutes", BasisVideoMenu.Gigabytes(free), count);
            return text.Length > 0 ? text + " " + room : room;
        }

        /// <summary>How large a minute gets, in steps of ten so that it does not flicker while a slider moves: under the quality's help.</summary>
        private void TellMinute()
        {
            int megabytes = Mathf.Max(10, Mathf.RoundToInt(_activeCamera.VideoMegabytesPerMinute / 10f) * 10);
            if (megabytes == _videoMinuteMegabytes) return;

            _videoMinuteMegabytes = megabytes;
            _videoQualityDropdown?.Descriptor.SetTooltip(BasisLocalization.Get(BasisVideoMenu.QualityKey + ".description") + "\n" + BasisLocalization.Get("camera.video.minuteSize", megabytes));
        }

        /// <summary>A game slower than the chosen rate cannot fill the video, so the finished one says what it got.</summary>
        private string VideoRateText()
        {
            if (_activeCamera.LastVideoSwitchedFrom is BasisVideoFormat stopped) return BasisLocalization.Get("camera.video.status.switched", stopped.ToString().ToUpperInvariant()) + VideoStopText();
            if (_activeCamera.LastVideoWentOnIn != null) return BasisLocalization.Get("camera.video.status.wentOn", _activeCamera.LastVideoWentOnIn) + VideoStopText();
            if (_activeCamera.LastVideoCodecMissed != BasisVideoCodec.Auto && _activeCamera.LastVideoCodec != BasisVideoCodec.Auto)
            {
                return BasisLocalization.Get("camera.video.status.codecMissed", BasisVideoMenu.CodecName(_activeCamera.LastVideoCodecMissed), BasisVideoMenu.CodecName(_activeCamera.LastVideoCodec));
            }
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
            _pictureSection = null;
            _pictureGroup = null;
            _videoAdvancedToggle = null;
            _videoSizeDropdown = _videoRateDropdown = _videoQualityDropdown = _videoCodecDropdown = _videoControlDropdown = _videoPresetDropdown = _videoKeyframesDropdown = _videoTimingDropdown = null;
            _videoWidthSlider = _videoQuantizerSlider = _videoBitRateSlider = null;
            _videoFormatDropdown = null;
            _videoFormatsMask = 0;
            _lastVideoFormat = null;
            _lastVideoButtonLabel = null;
            _lastVideoStatusText = null;
            _lastVideoInteractable = null;
            _lastVideoDuration = float.NaN;
            _videoMinuteMegabytes = -1;
            _videoIdleNote = null;
        }
    }
}
