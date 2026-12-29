using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Basis.BasisUI;
using TMPro;
using Basis.Scripts.Settings;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// The controls drawn over the picture on the back of the handheld camera. It holds no settings:
    /// each tick it shows whatever the camera says, so the settings panel and the fly button on the
    /// menu stay in step with it. Left alone it fades back and closes its drawers, to leave the picture clear.
    /// </summary>
    public partial class HandheldCameraScreen : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private const int ZoomTab = 0, FocusTab = 1, ExposureTab = 2;
        private const float AnnounceSeconds = 1.8f, HintSeconds = 4f, FocusMarkSeconds = 1.5f, TooltipDelay = 0.25f, TooltipGap = 16f;
        private const float IntroSeconds = 0.45f, IntroSlide = 110f, HiddenGap = 1f, SideColumn = 800f, ZoomGlide = 9f;

        [Header("Shutter and modes")]
        [SerializeField] private CameraScreenTheme _theme;
        [SerializeField] private CameraSpriteSet _sprites;
        [SerializeField] private ShutterButton _shutter;
        [SerializeField] private RectTransform _modeContainer;
        [Tooltip("The accent coloured marker that slides to the current mode.")]
        [SerializeField] private RectTransform _modeMarker;
        [SerializeField] private RectTransform _featureContainer;
        [SerializeField] private FocusableButton _buttonPrefab;
        [SerializeField] private FocusableButton _settingsButton;
        [SerializeField] private FocusableButton _closeButton;

        [Header("Glass")]
        [SerializeField] private Material _shapeMaterial;
        [SerializeField] private Material _blurMaterial;

        [Header("Settings")]
        [SerializeField] private CameraTabGroup _tabs;
        [SerializeField] private SliderField _zoom;
        [Tooltip("One press fields of view, matching Zoom Step Angles.")]
        [SerializeField] private FocusableButton[] _zoomSteps = System.Array.Empty<FocusableButton>();
        [SerializeField] private float[] _zoomStepAngles = System.Array.Empty<float>();
        [SerializeField] private SliderField _focusDistance;
        [SerializeField] private SliderField _aperture;
        [SerializeField] private SliderField _exposure;
        [SerializeField] private FocusableButton _focusAuto;
        [SerializeField] private FocusableButton _focusManual;
        [SerializeField] private CameraSwitch _depthOfFieldSwitch;
        [SerializeField] private TMP_Text _depthOfFieldLabel;

        [Header("Readouts")]
        [SerializeField] private ScreenChip _status;
        [SerializeField] private ScreenChip _tooltip;
        [SerializeField] private TMP_Text _countdown;
        [SerializeField] private Graphic _blink;
        [SerializeField] private Graphic _focusCursor;
        [SerializeField] private CanvasGroup _focusMark;
        [SerializeField] private CameraLevel _level;
        [SerializeField] private ShotPreview _shotPreview;

        [Header("Layout")]
        [SerializeField] private RectTransform _leftSide;
        [SerializeField] private RectTransform _rightSide;
        [SerializeField] private RectTransform _dock;
        [SerializeField] private float _dockMaxWidth = 1420f;
        [Tooltip("Fades back while nobody is pointing at the screen.")]
        [SerializeField] private CanvasGroup[] _dimmed = System.Array.Empty<CanvasGroup>();
        [Tooltip("Areas a press belongs to the controls rather than to the picture, so it does not move the focus.")]
        [SerializeField] private RectTransform[] _controlAreas = System.Array.Empty<RectTransform>();
        [Tooltip("Turned upright when the camera is held on its side. What is in a drawer turns with the drawer.")]
        [SerializeField] private RectTransform[] _uprightElements = System.Array.Empty<RectTransform>();

        [Header("Recording light")]
        [SerializeField] private Renderer[] _lightRenderers = System.Array.Empty<Renderer>();
        [SerializeField] private Material _lightIdle;
        [SerializeField] private Material _lightRecording;

        private readonly List<FocusableButton> _modeButtons = new List<FocusableButton>(), _featureButtons = new List<FocusableButton>();
        private BasisHandHeldCamera _camera;
        private ScreenBackdrop _backdrop;
        private CaptureMode _shownMode;
        private FocusableButton _tooltipButton;
        private ScreenSpring _markerX, _markerY;
        private Vector2 _leftRest, _rightRest, _dockRest, _cursorSeen;
        private string[] _zoomStepLabels;
        private float _zoomGoal, _zoomLast;
        private string _zoomText, _focusText, _exposureText;
        private bool _exposureAuto;
        private int _shownVersion = -1, _shownSeconds = -1, _shownShots, _shownCount;
        private BasisHandHeldCameraUI.DepthMode _markedDepthMode;
        private float _markLeft, _markedDistance;
        private bool _wasMarking;
        private readonly PointersOver _pointers = new PointersOver();
        private float _ringFill, _idleFor, _presence = 1f, _intro, _dockWidth, _announceFor, _tooltipFor, _blinkAlpha, _countPop, _cursorPop;
        private float _zoomShown = float.NaN, _exposureShown = float.NaN, _lastTick;
        private StatusKind _statusKind = StatusKind.None;
        private int _shownClips;
        private bool _lightOn, _markerPlaced, _clipRunning;
        private CameraDrawerParts _zoomParts, _focusParts, _exposureParts;

        private enum StatusKind { None, Announce, Recording, Saving }

        public void Bind(BasisHandHeldCamera camera)
        {
            _camera = camera;
            CaptureModes.RefreshPhotogrammetry();
            _backdrop ??= new ScreenBackdrop(_shapeMaterial, _blurMaterial);
            _backdrop.Assign(this);
            _leftRest = _leftSide.anchoredPosition;
            _rightRest = _rightSide.anchoredPosition;
            _dockRest = _dock.anchoredPosition;
            _shownShots = camera.ShotsTaken;
            _cursorSeen = _focusCursor.rectTransform.anchoredPosition;
            _shutter.onClick.AddListener(camera.PrimaryAction);
            _theme.ApplyActiveStyle();
            _tabs.Bind();
            _shotPreview.Bind(camera);
            _shownClips = camera.ClipsSaved;
            _zoom.Bind(_sprites);
            for (int Index = 0; Index < _zoomSteps.Length; Index++)
            {
                float angle = _zoomStepAngles[Index];
                _zoomSteps[Index].onClick.AddListener(() => ZoomTo(angle));
            }
            _focusDistance.Bind(_sprites);
            _aperture.Bind(_sprites);
            _exposure.Bind(_sprites);
            BindParts();
            BindReset();
            _settingsButton.ApplyState(new FocusableButtonState { labelKey = "menu.provider.cameraSettings", spriteName = "Action/Settings" }, _sprites);
            _closeButton.ApplyState(new FocusableButtonState { labelKey = "ui.close", spriteName = "Action/Close" }, _sprites);
            BasisLocalization.OnLanguageChanged += RefreshLabels;
            BasisSettingsSystem.OnSettingsFinishedChanges -= _backdrop.ApplyMenuGradient;
            BasisSettingsSystem.OnSettingsFinishedChanges += _backdrop.ApplyMenuGradient;
            _backdrop.ApplyMenuGradient();
            RefreshLabels();
            _lastTick = Time.unscaledTime;
            Tick(0f);
        }
        private void BindParts()
        {
            _zoomParts = new CameraDrawerParts((RectTransform)_zoom.transform.parent);
            _zoomParts.Add(_zoom);
            _zoomParts.AddColumn((RectTransform)_zoomSteps[0].transform.parent);
            for (int Index = 0; Index < _zoomSteps.Length; Index++)
            {
                _zoomParts.Add(_zoomSteps[Index], CameraDrawerLayout.Kind.Small);
            }
            _focusParts = new CameraDrawerParts((RectTransform)_focusDistance.transform.parent);
            _focusParts.AddColumn((RectTransform)_depthOfFieldSwitch.transform.parent);
            _focusParts.Add((RectTransform)_depthOfFieldSwitch.transform, CameraDrawerLayout.Kind.Small);
            _focusParts.NextGroup();
            _focusParts.Add(_focusAuto, CameraDrawerLayout.Kind.Small);
            _focusParts.Add(_focusManual, CameraDrawerLayout.Kind.Small);
            _focusParts.NextGroup();
            _focusParts.Add(_focusDistance);
            _focusParts.NextGroup();
            _focusParts.Add(_aperture);
            _exposureParts = new CameraDrawerParts((RectTransform)_exposure.transform.parent);
            _exposureParts.Add(_exposure);
        }
        private void OnDestroy()
        {
            BasisLocalization.OnLanguageChanged -= RefreshLabels;
            if (_backdrop != null)
            {
                BasisSettingsSystem.OnSettingsFinishedChanges -= _backdrop.ApplyMenuGradient;
                _backdrop.Release();
            }
        }
        public void OnPointerEnter(PointerEventData eventData) => _pointers.Enter(eventData);
        public void OnPointerExit(PointerEventData eventData) => _pointers.Exit(eventData);

        private void RefreshLabels()
        {
            _zoom.label.text = BasisLocalization.Get("camera.ui.fov");
            _focusDistance.label.text = BasisLocalization.Get("camera.focusDistance");
            _aperture.label.text = BasisLocalization.Get("camera.aperture");
            _exposure.label.text = BasisLocalization.Get("camera.exposure");
            _depthOfFieldLabel.text = BasisLocalization.Get("camera.depthOfField");
            _shownDrawerVersion = NoDrawers;
            _tooltipButton = null;
            _statusKind = StatusKind.None;
            _question.Close();
        }

        public void Tick()
        {
            if (_camera == null)
            {
                return;
            }
            float now = Time.unscaledTime;
            // Hiding the screen stops the ticks. Well past any hitch, so a slow frame does not replay the arrival.
            if (now - _lastTick > HiddenGap)
            {
                WakeUp();
            }
            _lastTick = now;
            Tick(Time.unscaledDeltaTime);
        }
        private void WakeUp()
        {
            _intro = 0f;
            _idleFor = 0f;
            FinishTurn();
            _question.Close();
            ForEachButton(ButtonPass.Reset, 0f);
            _shutter.ResetPointer();
            _zoom.ResetPointer();
            _focusDistance.ResetPointer();
            _aperture.ResetPointer();
            _exposure.ResetPointer();
            RefreshAddedDrawers(true);
        }
        public void Tick(float deltaTime)
        {
            CaptureMode mode = _camera.CaptureMode;
            if (_shownMode != mode || _shownVersion != CaptureModes.Version)
            {
                Rebuild(mode);
            }
            // The row may get its width only after it was filled, as when the camera was not in the scene yet.
            if (_dock.rect.width != _dockWidth && CaptureModes.All.Count > 0)
            {
                PlaceDock(mode);
            }
            SyncAddedDrawers();
            _backdrop.Render(_camera.ViewfinderMaterial, _camera.IsCapturing || _shownShots != _camera.ShotsTaken);
            TickPresence(deltaTime);
            TickTurn(deltaTime);
            TickButtons(mode, deltaTime);
            TickMarker(mode, deltaTime);
            TickShutter(mode, deltaTime);
            TickSettings(deltaTime);
            TickTooltip(deltaTime);
            TickQuestion(deltaTime);
            TickCountdown(deltaTime);
            TickPicture(deltaTime);
            TickZoomGlide(deltaTime);
            _shotPreview.Tick(_camera, _theme, _sprites, deltaTime);
            _level.Tick(_theme, _camera.viewfinderGridEnabled, _camera.captureCamera.transform.rotation, _camera.HandHeld.IsSelfieMode, deltaTime);
        }

        private void Rebuild(CaptureMode mode)
        {
            if (_shownMode != null && _shownMode != mode)
            {
                string hint = mode.TakeHint(_camera);
                ShowMessage(hint ?? mode.ButtonState.DisplayName, hint == null ? AnnounceSeconds : HintSeconds);
            }
            _shownMode = mode;
            _shownVersion = CaptureModes.Version;
            if (CaptureModes.All.Count == 0)
            {
                return;
            }
            Fill(_modeButtons, _modeContainer, CaptureModes.All.Count, PressMode, false);
            Fill(_featureButtons, _featureContainer, mode.Features.Count, PressFeature, true);
            _featureContainer.gameObject.SetActive(mode.Features.Count > 0);
            SetFeatureDefaults(mode);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_dock);
            PlaceDock(mode);
        }
        private void PlaceDock(CaptureMode mode)
        {
            _dockWidth = _dock.rect.width;
            // Centred for the mode with the most buttons, so the mode buttons stay under the pointer that pressed them.
            int most = 0;
            for (int Index = 0; Index < CaptureModes.All.Count; Index++)
            {
                most = Mathf.Max(most, CaptureModes.All[Index].Features.Count);
            }
            float slot = LayoutUtility.GetPreferredWidth((RectTransform)_modeButtons[0].transform) + _featureContainer.GetComponent<HorizontalLayoutGroup>().spacing;
            float width = _dockWidth + slot * Mathf.Max(0, most - mode.Features.Count), scale = width > _dockMaxWidth ? _dockMaxWidth / width : 1f;
            _dock.localScale = new Vector3(scale, scale, 1f);
            _dockRest.x = -width * scale * 0.5f;
        }
        /// <summary>Shows <paramref name="count"/> buttons, keeping the ones already made.</summary>
        private void Fill(List<FocusableButton> buttons, RectTransform parent, int count, System.Action<int> pressed, bool fillWhenFocused)
        {
            for (int Index = buttons.Count; Index < count; Index++)
            {
                int slot = Index;
                FocusableButton button = Instantiate(_buttonPrefab, parent);
                _backdrop.Assign(button);
                button.FillWhenFocused = fillWhenFocused;
                button.SetContentRotation(Quaternion.Euler(0f, 0f, _angle));
                button.onClick.AddListener(() => pressed(slot));
                buttons.Add(button);
            }
            for (int Index = 0; Index < buttons.Count; Index++)
            {
                buttons[Index].gameObject.SetActive(Index < count);
            }
        }
        private void PressMode(int index) => _camera.SetCaptureMode(CaptureModes.All[index]);
        private void PressFeature(int index) => _camera.CaptureMode.Features[index].Use(_camera);

        private bool DrawersHaveRested => BasisCameraTimes.IsPast(_camera.DrawerCloseAfter, _idleFor);
        private void TickPresence(float deltaTime)
        {
            bool inUse = _pointers.Any(gameObject) || _camera.CaptureMode.IsBusy(_camera);
            _idleFor = inUse ? 0f : _idleFor + deltaTime;
            if (DrawersHaveRested && _tabs.Current != CameraTabGroup.None)
            {
                _tabs.Select(CameraTabGroup.None);
            }
            bool fades = BasisCameraTimes.IsPast(_camera.ButtonFadeAfter, _idleFor);
            _presence = ScreenMotion.Approach(_presence, fades ? _camera.ButtonFadeTo * 0.01f : 1f, fades ? ScreenMotion.Slow : ScreenMotion.Fast, deltaTime);
            _intro = Mathf.MoveTowards(_intro, 1f, deltaTime / IntroSeconds);
            float eased = 1f - (1f - _intro) * (1f - _intro) * (1f - _intro), away = IntroSlide * (1f - eased);
            for (int Index = 0; Index < _dimmed.Length; Index++)
            {
                _dimmed[Index].alpha = _presence * eased;
            }
            _leftSide.anchoredPosition = _leftRest + new Vector2(-away, 0f);
            _rightSide.anchoredPosition = _rightRest + new Vector2(away, 0f);
            _dock.anchoredPosition = _dockRest + new Vector2(0f, -away);
        }
        private void TickButtons(CaptureMode mode, float deltaTime)
        {
            bool busy = mode.IsBusy(_camera);
            IReadOnlyList<CaptureMode> modes = CaptureModes.All;
            for (int Index = 0; Index < modes.Count; Index++)
            {
                CaptureMode choice = modes[Index];
                if (!TryGetState(choice, out FocusableButtonState state))
                {
                    return;
                }
                state.isFocused = choice == mode;
                _modeButtons[Index].ApplyState(state, _sprites);
                _modeButtons[Index].SetInteractable(!busy || choice == mode);
            }
            IReadOnlyList<CaptureFeature> features = mode.Features;
            for (int Index = 0; Index < features.Count; Index++)
            {
                if (!TryGetState(mode, features[Index], out FocusableButtonState state, out bool usable))
                {
                    return;
                }
                _featureButtons[Index].ApplyState(state, _sprites);
                _featureButtons[Index].SetInteractable(usable);
            }
            ForEachButton(ButtonPass.Tick, deltaTime);
        }
        private enum ButtonPass { Tick, Reset, Repaint }
        private void ForEachButton(ButtonPass pass, float deltaTime)
        {
            for (int Index = 0; Index < _modeButtons.Count; Index++)
            {
                Run(_modeButtons[Index], pass, deltaTime);
            }
            for (int Index = 0; Index < _featureButtons.Count; Index++)
            {
                Run(_featureButtons[Index], pass, deltaTime);
            }
            for (int Index = 0; Index < _tabs.Count; Index++)
            {
                if (pass != ButtonPass.Tick)
                {
                    Run(_tabs.ButtonAt(Index), pass, deltaTime);
                }
            }
            Run(_settingsButton, pass, deltaTime);
            Run(_closeButton, pass, deltaTime);
            for (int Index = 0; Index < _zoomSteps.Length; Index++)
            {
                Run(_zoomSteps[Index], pass, deltaTime);
            }
            Run(_focusAuto, pass, deltaTime);
            Run(_focusManual, pass, deltaTime);
        }
        private void Run(FocusableButton button, ButtonPass pass, float deltaTime)
        {
            switch (pass)
            {
                case ButtonPass.Tick:
                    button.Tick(_theme, deltaTime);
                    break;
                case ButtonPass.Reset:
                    button.ResetPointer();
                    break;
                case ButtonPass.Repaint:
                    button.Repaint();
                    break;
            }
        }
        /// <summary>Called by the theme when the menu's colours change.</summary>
        public void Repaint()
        {
            if (_camera == null)
            {
                return;
            }
            ForEachButton(ButtonPass.Repaint, 0f);
            _zoom.Repaint();
            _focusDistance.Repaint();
            _aperture.Repaint();
            _exposure.Repaint();
            // The first colours come while the screen is still being bound, before there is a question.
            if (_question != null)
            {
                _question.Repaint();
            }
            RefreshAddedDrawers(false);
        }
        private void TickMarker(CaptureMode mode, float deltaTime)
        {
            IReadOnlyList<CaptureMode> modes = CaptureModes.All;
            for (int Index = 0; Index < modes.Count; Index++)
            {
                if (modes[Index] != mode)
                {
                    continue;
                }
                Vector3 target = _modeButtons[Index].transform.localPosition;
                if (!_markerPlaced)
                {
                    _markerPlaced = true;
                    _markerX = new ScreenSpring(target.x);
                    _markerY = new ScreenSpring(target.y);
                }
                float x = _markerX.Step(target.x, deltaTime, 360f, 28f), y = _markerY.Step(target.y, deltaTime, 360f, 28f);
                float stretch = Mathf.Min(Mathf.Abs(_markerX.Velocity) * 0.0002f, 0.25f);
                _modeMarker.localPosition = new Vector3(x, y, 0f);
                _modeMarker.localScale = new Vector3(1f + stretch, 1f - stretch * 0.4f, 1f);
                return;
            }
        }

        private void TickShutter(CaptureMode mode, float deltaTime)
        {
            bool running = mode.TryGetProgress(_camera, out float seconds, out float fraction), recording = running && mode.Records;

            // A countdown only reports whole seconds, so the ring runs down between them.
            float turnsPerSecond = 1f / _camera.CountdownLength;
            _ringFill = !running ? 0f : _ringFill <= 0f || mode.Records ? fraction : Mathf.MoveTowards(_ringFill, Mathf.Max(0f, fraction - turnsPerSecond), turnsPerSecond * deltaTime);
            _shutter.Tick(_theme, mode.Records, recording, mode.CanUsePrimary(_camera), _ringFill, deltaTime);
            if (_shownShots != _camera.ShotsTaken)
            {
                _shownShots = _camera.ShotsTaken;
                _blinkAlpha = 0.85f;
                _shutter.Kick();
                if (!mode.Records)
                {
                    _backdrop.KeepPhoto();
                    _shotPreview.Play();
                }
            }
            bool clipRunning = _camera.IsVideoRecording || _camera.IsGifRecording || _camera.PhotogrammetryState == BasisCameraRecordingState.Recording;
            if (_clipRunning && !clipRunning)
            {
                _backdrop.KeepPhoto();
            }
            _clipRunning = clipRunning;
            if (!clipRunning && _shownClips != _camera.ClipsSaved)
            {
                _shownClips = _camera.ClipsSaved;
                _shotPreview.Play();
                if (_camera.LastClipFolder != null)
                {
                    ShowMessage(BasisLocalization.Get("camera.gif.status.saved").Replace("{0}", Path.GetFileName(_camera.LastClipFolder)), HintSeconds);
                }
            }
            SetLight(recording);
            TickStatus(mode, recording, seconds, deltaTime);
        }
        private void TickStatus(CaptureMode mode, bool recording, float seconds, float deltaTime)
        {
            _announceFor -= deltaTime;
            StatusKind kind = recording ? StatusKind.Recording : mode.IsSaving(_camera) ? StatusKind.Saving : _announceFor > 0f ? StatusKind.Announce : StatusKind.None;
            bool changed = kind != _statusKind;
            _statusKind = kind;
            switch (kind)
            {
                case StatusKind.Recording:
                    bool counts = mode.TryGetCount(_camera, out int count);
                    int whole = counts ? count : Mathf.CeilToInt(seconds);
                    if (changed || whole != _shownSeconds)
                    {
                        _shownSeconds = whole;
                        if (counts)
                        {
                            _status.Label.SetText("{0}", whole);
                        }
                        else
                        {
                            _status.Label.SetText("{0:00}:{1:00}", whole / 60, whole % 60);
                        }
                        _status.Measure();
                    }
                    break;
                case StatusKind.Saving:
                    if (changed)
                    {
                        _status.SetText(BasisLocalization.Get("camera.video.saving"));
                    }
                    break;
                case StatusKind.Announce:
                    if (changed)
                    {
                        _status.SetText(_announceText);
                    }
                    break;
            }
            if (changed && kind != StatusKind.None)
            {
                _status.Pop();
            }
            _status.Tick(_theme, kind != StatusKind.None, recording, deltaTime);
        }
        private void SetLight(bool recording)
        {
            if (_lightOn == recording || _lightRecording == null)
            {
                return;
            }
            _lightOn = recording;
            Material from = recording ? _lightIdle : _lightRecording, to = recording ? _lightRecording : _lightIdle;
            for (int Index = 0; Index < _lightRenderers.Length; Index++)
            {
                Material[] materials = _lightRenderers[Index].sharedMaterials;
                for (int Slot = 0; Slot < materials.Length; Slot++)
                {
                    if (materials[Slot] == from)
                    {
                        materials[Slot] = to;
                    }
                }
                _lightRenderers[Index].sharedMaterials = materials;
            }
        }

        private void TickSettings(float deltaTime)
        {
            BasisHandHeldCameraUI ui = _camera.HandHeld;
            _tabs.SetTabVisible(ExposureTab, ui.ShowExposureOnCamera);

            float fieldOfView = Mathf.Round(_camera.captureCamera.fieldOfView);
            if (fieldOfView != _zoomShown)
            {
                _zoomShown = fieldOfView;
                _zoomText = fieldOfView.ToString("0\u00b0", CultureInfo.InvariantCulture);
            }
            float stop = BasisHandHeldCameraUI.ExposureStopAt(ui.ExposureIndex);
            if (stop != _exposureShown || _exposureAuto != _camera.autoBrightnessEnabled)
            {
                _exposureShown = stop;
                _exposureAuto = _camera.autoBrightnessEnabled;
                _exposureText = _exposureAuto ? stop.ToString("A+0.0;A\u22120.0;A", CultureInfo.InvariantCulture) : stop.ToString("+0.0;\u22120.0;0", CultureInfo.InvariantCulture);
            }
            UnityEngine.Rendering.Universal.DepthOfField depthOfField = _camera.MetaData.depthOfField;
            bool automatic = ui.currentDepthMode == BasisHandHeldCameraUI.DepthMode.Auto, blurred = depthOfField != null && depthOfField.active;
            _focusText = !blurred ? null : automatic ? "AF" : "MF";

            _tabs.ShowTab(ZoomTab, _zoomText, _sprites);
            _tabs.ShowTab(FocusTab, _focusText, _sprites);
            _tabs.ShowTab(ExposureTab, _exposureText, _sprites);
            TickAddedDrawers(deltaTime);
            _tabs.Tick(_theme, deltaTime);
            if (_tabs.Current != FocusTab)
            {
                CloseApertureList();
            }

            switch (_tabs.Current)
            {
                case ZoomTab:
                    ShowSlider(_zoom, _camera.captureCamera.fieldOfView, _camera.captureCamera.fieldOfView, deltaTime);
                    for (int Index = 0; Index < _zoomSteps.Length; Index++)
                    {
                        _zoomSteps[Index].ApplyState(new FocusableButtonState { label = ZoomStepLabel(Index), isFocused = Mathf.Abs(fieldOfView - _zoomStepAngles[Index]) < 0.5f }, _sprites);
                    }
                    _zoomParts.Place();
                    break;
                case ExposureTab:
                    ShowSlider(_exposure, ui.ExposureIndex, stop, deltaTime);
                    _exposureContent.Tick(deltaTime);
                    break;
                case FocusTab:
                    _depthOfFieldSwitch.Tick(_theme, deltaTime);
                    _focusAuto.ApplyState(new FocusableButtonState { label = "AF", labelKey = "camera.focusAuto", isFocused = automatic }, _sprites);
                    _focusManual.ApplyState(new FocusableButtonState { label = "MF", labelKey = "camera.focusManual", isFocused = !automatic }, _sprites);
                    _focusAuto.SetInteractable(blurred);
                    _focusManual.SetInteractable(blurred);
                    if (depthOfField != null)
                    {
                        ShowSlider(_focusDistance, depthOfField.focusDistance.value, depthOfField.focusDistance.value, deltaTime);
                        ShowSlider(_aperture, depthOfField.aperture.value, depthOfField.aperture.value, deltaTime);
                    }
                    TickFocusContent(deltaTime);
                    break;
            }
        }
        private string ZoomStepLabel(int index)
        {
            if (_zoomStepLabels == null)
            {
                _zoomStepLabels = new string[_zoomStepAngles.Length];
                for (int Index = 0; Index < _zoomStepLabels.Length; Index++)
                {
                    _zoomStepLabels[Index] = _zoomStepAngles[Index].ToString("0\u00b0", CultureInfo.InvariantCulture);
                }
            }
            return _zoomStepLabels[index];
        }
        private void ZoomTo(float angle)
        {
            _zoomGoal = angle;
            _zoomLast = _camera.captureCamera.fieldOfView;
        }
        /// <summary>Glides to a zoom step rather than jumping, and lets go as soon as anything else changes the zoom.</summary>
        private void TickZoomGlide(float deltaTime)
        {
            if (_zoomGoal <= 0f)
            {
                return;
            }
            float now = _camera.captureCamera.fieldOfView;
            if (Mathf.Abs(now - _zoomLast) > 0.01f)
            {
                _zoomGoal = 0f;
                return;
            }
            float next = ScreenMotion.Approach(now, _zoomGoal, ZoomGlide, deltaTime);
            if (Mathf.Abs(next - _zoomGoal) < 0.05f)
            {
                next = _zoomGoal;
            }
            _zoom.slider.value = next;
            _zoomLast = _camera.captureCamera.fieldOfView;
            if (next == _zoomGoal || _zoomLast == now)
            {
                _zoomGoal = 0f;
            }
        }
        private void ShowSlider(SliderField field, float value, float shown, float deltaTime)
        {
            field.slider.SetValueWithoutNotify(value);
            field.Show(shown);
            field.Tick(_theme, deltaTime);
        }

        private void TickTooltip(float deltaTime)
        {
            FocusableButton hovered = FindHovered();
            _tooltipFor = hovered != null ? _tooltipFor + deltaTime : 0f;
            if (hovered != null && hovered != _tooltipButton)
            {
                _tooltipButton = hovered;
                _tooltip.SetText(hovered.TooltipText);
                _tooltip.Snap();
            }
            if (hovered != null)
            {
                PlaceTooltip(hovered);
            }
            _tooltip.Tick(_theme, _tooltipFor > TooltipDelay, false, deltaTime);
        }
        private FocusableButton FindHovered()
        {
            if (!_pointers.Any(gameObject))
            {
                return null;
            }
            for (int Index = 0; Index < _modeButtons.Count; Index++)
            {
                if (Named(_modeButtons[Index]))
                {
                    return _modeButtons[Index];
                }
            }
            for (int Index = 0; Index < _featureButtons.Count; Index++)
            {
                if (Named(_featureButtons[Index]))
                {
                    return _featureButtons[Index];
                }
            }
            for (int Index = 0; Index < _tabs.Count; Index++)
            {
                // Its name would only cover the drawer it has just opened.
                if (Index != _tabs.Current && Named(_tabs.ButtonAt(Index)))
                {
                    return _tabs.ButtonAt(Index);
                }
            }
            FocusableButton added = FindHoveredInAddedDrawer();
            if (added != null)
            {
                return added;
            }
            if (_shotPreview.IsVisible && Named(_shotPreview.SpawnButton))
            {
                return _shotPreview.SpawnButton;
            }
            return Named(_settingsButton) ? _settingsButton : Named(_closeButton) ? _closeButton : null;
        }
        private static bool Named(FocusableButton button) => button.IsHovered && !string.IsNullOrEmpty(button.TooltipText);
        /// <summary>Beside the button, on whichever side faces the middle of the screen.</summary>
        private void PlaceTooltip(FocusableButton button)
        {
            RectTransform tip = (RectTransform)_tooltip.transform, source = (RectTransform)button.transform;
            Vector3 centre = transform.InverseTransformPoint(source.position);
            Vector2 half = IsUpright ? new Vector2(_tooltip.Height, _tooltip.Width) * 0.5f : new Vector2(_tooltip.Width, _tooltip.Height) * 0.5f;
            Vector2 reach = source.rect.size * 0.5f + half + new Vector2(TooltipGap, TooltipGap);
            Vector2 offset = centre.x < -SideColumn ? new Vector2(reach.x, 0f) : centre.x > SideColumn ? new Vector2(-reach.x, 0f) : new Vector2(0f, reach.y);
            tip.localPosition = (Vector2)centre + offset;
            tip.localRotation = Quaternion.Euler(0f, 0f, _laidOut);
        }

        private void TickCountdown(float deltaTime)
        {
            int count = _camera.CountdownRemaining;
            if (count != _shownCount)
            {
                _shownCount = count;
                _countPop = count > 0 ? 1f : 0f;
                _countdown.enabled = count > 0;
                if (count > 0)
                {
                    _countdown.SetText("{0}", count);
                }
            }
            if (count <= 0)
            {
                return;
            }
            _countPop = ScreenMotion.Approach(_countPop, 0f, 6f, deltaTime);
            float scale = 1f + 0.45f * _countPop;
            _countdown.rectTransform.localScale = new Vector3(scale, scale, 1f);
            _countdown.color = ScreenMotion.WithAlpha(_theme.Text, 0.55f + 0.45f * _countPop);
        }
        /// <summary>The dark blink of a shutter closing, and the focus mark tightening where it lands.</summary>
        private void TickPicture(float deltaTime)
        {
            if (_blinkAlpha > 0f || _blink.enabled)
            {
                _blink.enabled = _blinkAlpha > 0f;
                _blink.color = new Color(0f, 0f, 0f, _blinkAlpha);
                _blinkAlpha = Mathf.MoveTowards(_blinkAlpha, 0f, deltaTime * 5f);
            }
            RectTransform cursor = _focusCursor.rectTransform;
            bool marking = cursor.gameObject.activeInHierarchy;
            if (marking && (!_wasMarking || cursor.anchoredPosition != _cursorSeen || _camera.HandHeld.currentDepthMode != _markedDepthMode || _camera.HandHeld.DepthFocusDistanceSlider.value != _markedDistance))
            {
                _markLeft = FocusMarkSeconds;
                _markedDepthMode = _camera.HandHeld.currentDepthMode;
                _markedDistance = _camera.HandHeld.DepthFocusDistanceSlider.value;
            }
            _wasMarking = marking;
            _markLeft -= deltaTime;
            float mark = ScreenMotion.Approach(_focusMark.alpha, _markLeft > 0f, _markLeft > 0f ? ScreenMotion.Fast : ScreenMotion.Slow, deltaTime);
            if (_focusMark.alpha != mark)
            {
                _focusMark.alpha = mark;
            }
            if (cursor.anchoredPosition != _cursorSeen)
            {
                _cursorSeen = cursor.anchoredPosition;
                _cursorPop = 1f;
            }
            if (_cursorPop > 0f)
            {
                _cursorPop = ScreenMotion.Approach(_cursorPop, 0f, 7f, deltaTime);
                float scale = 1f + 0.5f * _cursorPop;
                cursor.localScale = new Vector3(scale, scale, 1f);
                _focusCursor.color = Color.Lerp(_theme.Text, _theme.Accent, _cursorPop);
            }
        }

        /// <summary>True when a press lands on a control, or on the panels around them.</summary>
        public bool IsOverControl(Vector2 screenPosition, Camera eventCamera)
        {
            for (int Index = 0; Index < _controlAreas.Length; Index++)
            {
                RectTransform area = _controlAreas[Index];
                if (area.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(area, screenPosition, eventCamera))
                {
                    return true;
                }
            }
            // A press can come while the camera is still reading its settings, before the screen is bound.
            return _question != null && _question.IsOpen && Covers((RectTransform)_question.transform, screenPosition, eventCamera) || IsOverAddedControl(screenPosition, eventCamera) || _shotPreview.IsVisible && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_shotPreview.transform, screenPosition, eventCamera);
        }
    }
}
