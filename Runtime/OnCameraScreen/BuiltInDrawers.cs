using System;
using System.Collections.Generic;
using System.Globalization;
using Basis.BasisUI;
using Basis.Cinematics;
using Basis.Scripts.Device_Management;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What a video is recorded as: the everyday choices of Video Recording in the settings panel. Shown while the camera makes videos.</summary>
    internal sealed class VideoDrawer : CameraDrawerPage
    {
        private const int ShortColumns = 4, NamedColumns = 3;

        public override string Name => "Video";
        public override int Order => -7;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.video", spriteName = "Mode/Video" };
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.CaptureMode is VideoCaptureMode;
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            BasisHandHeldCameraUI.CameraSettings standard = new BasisHandHeldCameraUI.CameraSettings();
            // What a recording is made with stays as it is until it is over.
            bool Free() => camera.VideoRecordingState == BasisCameraRecordingState.Idle;

            content.AddCaption(BasisVideoMenu.SizeKey);
            ControlDefault sizes = new ControlDefault(BasisVideoMenu.SizeKey, () => BasisVideoMenu.SizeName(camera.VideoRecordingWidth) ?? Text(camera.VideoRecordingWidth) + " px", () => BasisVideoMenu.SizeName(standard.videoWidth), () => camera.SetVideoRecordingWidth(standard.videoWidth));
            foreach (int width in BasisCameraRecordingLimits.VideoWidthPresets)
            {
                string name = BasisVideoMenu.SizeName(width);
                content.AddOption(ShortColumns, () => new FocusableButtonState { label = name, isFocused = camera.VideoRecordingWidth == width }, () => camera.SetVideoRecordingWidth(width), Free, standard: sizes);
            }

            content.AddCaption(BasisVideoMenu.RateKey);
            ControlDefault rates = new ControlDefault(BasisVideoMenu.RateKey, () => Text(camera.VideoRecordingFrameRate), () => Text(standard.videoFrameRate), () => camera.SetVideoRecordingFrameRate(standard.videoFrameRate));
            foreach (int rate in BasisVideoMenu.DrawerFrameRates)
            {
                string name = Text(rate);
                content.AddOption(ShortColumns, () => new FocusableButtonState { label = name, isFocused = camera.VideoRecordingFrameRate == rate }, () => camera.SetVideoRecordingFrameRate(rate), Free, standard: rates);
            }

            content.AddCaption(BasisVideoMenu.QualityKey);
            string[] levels = new string[BasisVideoEncoding.Levels];
            for (int Index = 0; Index < levels.Length; Index++)
            {
                levels[Index] = BasisLocalization.Get(BasisVideoMenu.LevelKeys[Index]);
            }
            string own = BasisLocalization.Get(BasisVideoMenu.CustomKey);
            BasisVideoQualityLevel usual = BasisVideoEncoding.LevelOf(standard.videoQuantizer).Value;
            ControlDefault qualities = new ControlDefault(BasisVideoMenu.QualityKey, () => camera.VideoRecordingLevel is BasisVideoQualityLevel level ? levels[(int)level] : own, () => levels[(int)usual], () => camera.SetVideoRecordingLevel(usual));
            for (int Index = 0; Index < levels.Length; Index++)
            {
                BasisVideoQualityLevel level = (BasisVideoQualityLevel)Index;
                string name = levels[Index];
                content.AddOption(NamedColumns, () => new FocusableButtonState { label = name, isFocused = camera.VideoRecordingLevel == level }, () => camera.SetVideoRecordingLevel(level), Free, standard: qualities);
            }

            content.AddCaption(BasisVideoMenu.FormatKey);
            ControlDefault formats = new ControlDefault(BasisVideoMenu.FormatKey, () => NameOf(camera.VideoRecordingFormat), () => NameOf((BasisVideoFormat)standard.videoFormat), () => camera.SetVideoRecordingFormat((BasisVideoFormat)standard.videoFormat));
            foreach (BasisVideoFormat format in new[] { BasisVideoFormat.Mkv, BasisVideoFormat.Mp4, BasisVideoFormat.Avi })
            {
                string name = NameOf(format);
                content.AddOption(ShortColumns, () => new FocusableButtonState { label = name, isFocused = camera.VideoRecordingFormat == format }, () => camera.SetVideoRecordingFormat(format), Free,
                    () => camera.VideoFormatState(format) is not (BasisVideoFormatState.NoSystemParts or BasisVideoFormatState.NoEncoder), formats);
            }
            string more = BasisLocalization.Get(BasisVideoMenu.MoreKey);
            content.AddOption(ShortColumns, () => new FocusableButtonState { label = more }, BasisHandHeldCameraUI.OpenRecordingPanel);
        }

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
        private static string NameOf(BasisVideoFormat format) => format == BasisVideoFormat.Mkv ? "MKV" : format == BasisVideoFormat.Mp4 ? "MP4" : "AVI";
    }

    /// <summary>What the camera can see. The same list as Render Layers in the settings panel.</summary>
    internal sealed class LayersDrawer : CameraDrawerPage
    {
        private const int LayerCount = 32;

        public override string Name => "Layers";
        public override int Order => -6;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.renderLayers", spriteName = "Setting/Layers" };
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            string names = BasisLocalization.Get("settings.tab.nameplates");
            content.AddWideButton(() => new FocusableButtonState { label = names, isFocused = camera.ShowNamePlates }, () => camera.ShowNamePlates = !camera.ShowNamePlates,
                standard: ControlDefault.Switch(names, () => camera.ShowNamePlates, false, on => camera.ShowNamePlates = on));
            for (int Index = 0; Index < LayerCount; Index++)
            {
                if (!BasisCameraCaptureLayers.IsUserTogglable(Index))
                {
                    continue;
                }
                int layer = Index;
                string title = BasisLocalization.GetLayerName(layer);
                content.AddWideButton(() => new FocusableButtonState { label = title, isFocused = camera.IsCaptureLayerEnabled(layer) }, () => camera.SetCaptureLayerEnabled(layer, !camera.IsCaptureLayerEnabled(layer)),
                    standard: ControlDefault.Switch(title, () => camera.IsCaptureLayerEnabled(layer), (content.Screen.UsualLayers & (1 << layer)) != 0, on => camera.SetCaptureLayerEnabled(layer, on)));
            }
        }
    }

    /// <summary>What the camera's place does. The same choices as Camera Position in the Movement tab.</summary>
    internal sealed class PositionDrawer : CameraDrawerPage
    {
        private const string Title = "camera.position";

        public override string Name => "Position";
        public override int Order => -5;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = Title, spriteName = "Setting/Position" };
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            IReadOnlyList<BasisCameraFollowMode> modes = BasisCameraFollowModes.Ordered;
            string[] names = new string[modes.Count];
            for (int Index = 0; Index < names.Length; Index++)
            {
                names[Index] = BasisLocalization.Get(BasisCameraFollowModes.NameKey(modes[Index]));
            }
            string custom = BasisLocalization.Get(BasisCameraModifiers.NameKey(BasisCameraPositionModifier.Custom));
            content.UseRows();
            content.AddChoice(Title, () => names.Length, at => at < 0 ? custom : names[at], () => IndexOf(modes, camera.FollowMode),
                at => camera.SetFollowMode(modes[at]), standard: () => 0);
            AnchorChoice.Add(content, () => camera.FollowMode == BasisCameraFollowMode.Anchor);
            FollowControls controls = new FollowControls(camera, BasisCameraFollowSliders.Position);
            controls.AddChoices(content);
            string track = BasisLocalization.Get("camera.placeWaypointHere"), play = BasisLocalization.Get("camera.dollyPlay"), restart = BasisLocalization.Get("camera.dollyRestart");
            bool OnTrack(bool withPoints) => camera.FollowMode == BasisCameraFollowMode.Dolly && camera.DollyWaypointCount > 0 == withPoints;
            content.AddWideButton(() => new FocusableButtonState { label = track }, () => camera.SpawnWaypointAtCamera(), null, () => OnTrack(false));
            content.AddWideButton(() => new FocusableButtonState { label = play, isFocused = camera.IsDollyPlaying }, () => camera.SetDollyPlaying(!camera.IsDollyPlaying), null, () => OnTrack(true) && camera.Modifiers.dolly.mode == BasisCameraDollyMode.Play);
            content.AddWideButton(() => new FocusableButtonState { label = restart }, camera.RestartDolly, null, () => OnTrack(true) && camera.Modifiers.dolly.mode == BasisCameraDollyMode.Play);
            controls.AddSliders(content);
        }
        private static int IndexOf(IReadOnlyList<BasisCameraFollowMode> modes, BasisCameraFollowMode? mode)
        {
            for (int Index = 0; Index < modes.Count; Index++)
            {
                if (modes[Index] == mode)
                {
                    return Index;
                }
            }
            return -1;
        }
    }

    /// <summary>What the camera points at. The same choices as Camera Rotation in the Movement tab.</summary>
    internal sealed class RotationDrawer : CameraDrawerPage
    {
        private const string Title = "camera.rotation";
        private static readonly BasisCameraRotationModifier[] Aims =
        {
            BasisCameraRotationModifier.Hold, BasisCameraRotationModifier.LookAtSubject, BasisCameraRotationModifier.MatchSubject, BasisCameraRotationModifier.LookAtAnchor, BasisCameraRotationModifier.AimAlongTrack,
        };

        public override string Name => "Rotation";
        public override int Order => -4;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = Title, spriteName = "Setting/Rotation" };
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            string[] names = Array.ConvertAll(Aims, aim => BasisLocalization.Get(BasisCameraModifiers.NameKey(aim)));
            string custom = BasisLocalization.Get(BasisCameraModifiers.NameKey(BasisCameraRotationModifier.Custom)), point = BasisLocalization.Get(BasisCameraModifiers.NameKey(BasisCameraSubjectModifier.FixedPoint));
            content.UseRows();
            content.AddChoice(Title, () => Aims.Length, at => at < 0 ? custom : names[at], () => Array.IndexOf(Aims, camera.Modifiers.rotationModifier), at => camera.SetAim(Aims[at]), standard: () => 0,
                missing: at => camera.CanUse(Aims[at]) ? null : point);
            AnchorChoice.Add(content, () => camera.Modifiers.rotationModifier == BasisCameraRotationModifier.LookAtAnchor);
            FollowControls controls = new FollowControls(camera, BasisCameraFollowSliders.Rotation);
            controls.AddChoices(content);
            controls.AddSliders(content);
        }
    }

    /// <summary>What the camera rides or looks at: nothing, or anything somebody has spawned.</summary>
    internal sealed class AnchorChoice
    {
        private readonly List<BasisCameraPropTargets.Entry> _props = new List<BasisCameraPropTargets.Entry>();
        private readonly BasisHandHeldCamera _camera;
        private readonly string _nothing = BasisLocalization.Get("camera.anchorTarget.none");
        private string _named, _name;

        private AnchorChoice(BasisHandHeldCamera camera) => _camera = camera;

        public static void Add(CameraDrawerContent content, Func<bool> shown)
        {
            AnchorChoice choice = new AnchorChoice(content.Camera);
            content.AddChoice("camera.anchorTarget", () => choice._props.Count + 1, choice.NameOf, choice.Now, choice.Pick, shown, () => 0, opening: () => BasisCameraPropTargets.Collect(choice._props));
        }
        private int Now()
        {
            string id = _camera.AnchorPropId;
            if (id == null)
            {
                return 0;
            }
            for (int Index = 0; Index < _props.Count; Index++)
            {
                if (_props[Index].Id == id)
                {
                    return Index + 1;
                }
            }
            return -1;
        }
        private string NameOf(int at)
        {
            if (at > 0)
            {
                return _props[at - 1].Label;
            }
            if (at == 0)
            {
                return _nothing;
            }
            // Attached before the list was ever gathered. Finding a prop walks all of it.
            if (_named != _camera.AnchorPropId)
            {
                _named = _camera.AnchorPropId;
                _name = BasisCameraPropTargets.TryResolve(_named, out _, out string label) ? label : _nothing;
            }
            return _name;
        }
        private void Pick(int at)
        {
            if (at == 0)
            {
                _camera.ClearAnchorTarget();
            }
            else
            {
                _camera.SetAnchorToProp(_props[at - 1].Id);
            }
            _camera.SettleAnchorFrame();
        }
    }

    /// <summary>The lists, switches and sliders of a drawer that has a table of them.</summary>
    internal sealed class FollowControls
    {
        private const string PageKey = "camera.sliders";
        private static readonly string[] PageKeys =
        {
            "camera.sliders.main", "camera.sliders.easing", "camera.sliders.offset", "camera.sliders.turning", "camera.sliders.lag", "camera.sliders.picture", "camera.sliders.freeArea",
            "camera.sliders.limits", "camera.sliders.room", "camera.sliders.style", "camera.modifier.rigWeight", "camera.modifier.lookAhead", "camera.modifier.steadySubject",
        };

        private readonly BasisHandHeldCamera _camera;
        private readonly BasisCameraFollowSliders.Table _table;
        private readonly IReadOnlyList<BasisCameraFollowSlider> _sliders;
        private readonly bool[] _shown;
        private readonly List<BasisCameraSliderPage> _pages = new List<BasisCameraSliderPage>();
        private readonly string[] _names = Array.ConvertAll(PageKeys, BasisLocalization.Get);
        private BasisCameraSliderPage _wanted, _page;

        public FollowControls(BasisHandHeldCamera camera, BasisCameraFollowSliders.Table table)
        {
            _camera = camera;
            _table = table;
            _sliders = table.Sliders;
            _shown = new bool[_sliders.Count];
        }

        public void AddChoices(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            foreach (BasisCameraFollowChoice choice in _table.Choices)
            {
                bool Shown() => choice.IsFor(camera.Modifiers) && IsWithPage(choice);
                if (choice.IsSwitch)
                {
                    string title = BasisLocalization.Get(choice.LabelKey);
                    content.AddWideButton(() => new FocusableButtonState { label = title, isFocused = choice.Get(camera.Modifiers) != 0 }, () => camera.SetFollowChoice(choice, 1 - choice.Get(camera.Modifiers)), null, Shown,
                        ControlDefault.Switch(title, () => choice.Get(camera.Modifiers) != 0, choice.Get(new BasisCameraModifierStack()) != 0, on => camera.SetFollowChoice(choice, on ? 1 : 0)));
                    continue;
                }
                string[] names = new string[choice.OptionKeys.Count];
                for (int Index = 0; Index < names.Length; Index++)
                {
                    names[Index] = BasisLocalization.Get(choice.OptionKeys[Index]);
                }
                content.AddChoice(choice.LabelKey, () => names.Length, at => names[at], () => choice.Get(camera.Modifiers), at => camera.SetFollowChoice(choice, at), Shown, () => camera.FollowChoiceStandard(choice));
            }
        }
        private bool IsWithPage(BasisCameraFollowChoice choice)
        {
            if (choice.OnlyWith == null && choice.NotWith == null)
            {
                return true;
            }
            bool any = Look() > 0;
            return choice.OnlyWith != null ? any && choice.OnlyWith == _page : !any || choice.NotWith != _page;
        }
        /// <summary>The sliders a few at a time, with a list of which, and the reset of the whole drawer.</summary>
        public void AddSliders(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            BasisCameraFollowSliders.Table table = _table;
            // Asked first, so that what it finds is there for the sliders after it.
            content.AddChoice(PageKey, () => _pages.Count, at => _names[at < 0 ? 0 : (int)_pages[at]], () => _pages.IndexOf(_page), at => _wanted = _pages[at], () => Look() > 1);
            for (int Index = 0; Index < table.Sliders.Count; Index++)
            {
                int at = Index;
                BasisCameraFollowSlider slider = table.Sliders[Index];
                content.AddSlider(slider.LabelKey, slider.Min * slider.Scale, slider.Max * slider.Scale, slider.Step * slider.Scale, () => camera.FollowValue(slider),
                    value => camera.SetFollowValue(slider, value), slider.Scale != 1f, () => _shown[at] && slider.Page == _page, () => camera.FollowStandard(table, slider));
            }
            content.AddReset(() => camera.FollowValuesChanged(table), () => camera.ResetFollowValues(table));
        }
        private int Look()
        {
            _pages.Clear();
            BasisCameraModifierStack stack = _camera.Modifiers;
            for (int Index = 0; Index < _shown.Length; Index++)
            {
                _shown[Index] = _sliders[Index].IsShown(stack);
                if (_shown[Index] && !_pages.Contains(_sliders[Index].Page))
                {
                    _pages.Add(_sliders[Index].Page);
                }
            }
            _page = _pages.Count == 0 || _pages.Contains(_wanted) ? _wanted : _pages[0];
            return _pages.Count;
        }
    }

    /// <summary>Who the camera follows and faces: you, everyone, whoever is talking, or anyone in the instance.</summary>
    internal sealed class WhoDrawer : CameraDrawerPage
    {
        private const int PlayerButtons = 2 * CameraDrawerContent.WideButtonsPerColumn - 3;

        public override string Name => "Who";
        public override int Order => -3;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.followWho", label = camera.FollowTargetName, spriteName = "Setting/Who" };
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.UsesFollowTarget && camera.HasFollowChoice;
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            string you = BasisLocalization.Get("camera.anchorTarget.local");
            ControlDefault usual = new ControlDefault("camera.followWho", () => camera.FollowsYou ? you : camera.FollowTargetName, () => you, camera.FollowYou);
            content.AddWideButton(() => new FocusableButtonState { label = you, isFocused = camera.FollowsYou }, camera.FollowYou, standard: usual);
            AddGroup(content, BasisCameraModifiers.NameKey(BasisCameraSubjectModifier.TargetGroup), BasisCameraGroupLook.WholeGroup, () => camera.FollowsWholeGroup, usual);
            AddGroup(content, BasisCameraFollowSliders.GroupLooks[(int)BasisCameraGroupLook.ActiveTalker], BasisCameraGroupLook.ActiveTalker, () => camera.LooksAtTalker, usual);
            Pager pager = new Pager(camera);
            for (int Index = 0; Index < PlayerButtons; Index++)
            {
                int slot = Index;
                content.AddWideButton(() => pager.StateOf(slot), () => pager.Press(slot, content.Screen), null, () => pager.IsShown(slot), usual);
            }
        }

        private static void AddGroup(CameraDrawerContent content, string labelKey, BasisCameraGroupLook look, Func<bool> chosen, ControlDefault usual)
        {
            string label = BasisLocalization.Get(labelKey);
            content.AddWideButton(() => new FocusableButtonState { label = label, isFocused = chosen() }, () =>
            {
                content.Camera.FollowGroup(look);
                content.Screen.ShowMessage(label);
            }, standard: usual);
        }

        /// <summary>The players on one camera's buttons: all of them beside you, or, when they are too many, a page with buttons to the one before and the next.</summary>
        private sealed class Pager
        {
            private readonly BasisHandHeldCamera _camera;
            private int _page, _namedPage, _namedPages, _lastFrame = int.MinValue;
            private string _more;

            public Pager(BasisHandHeldCamera camera) => _camera = camera;

            private IReadOnlyList<BasisCameraFollowRoster.Entry> Players => _camera.FollowRoster != null ? _camera.FollowRoster.Players : Array.Empty<BasisCameraFollowRoster.Entry>();
            private int PerPage => Players.Count <= PlayerButtons ? PlayerButtons : PlayerButtons - 2;
            private int Pages => Mathf.Max(1, (Players.Count + PerPage - 1) / PerPage);

            private bool TryGet(int slot, out BasisCameraFollowRoster.Entry player)
            {
                IReadOnlyList<BasisCameraFollowRoster.Entry> players = Players;
                _page = Mathf.Min(_page, Pages - 1);
                int index = _page * PerPage + slot;
                bool found = slot < PerPage && index < players.Count;
                player = found ? players[index] : default;
                return found;
            }

            private bool TurnsPage(int slot) => slot >= PlayerButtons - 2 && Pages > 1;
            private static bool GoesBack(int slot) => slot == PlayerButtons - 2;
            public bool IsShown(int slot)
            {
                if (slot == 0)
                {
                    OpenAtFollowed();
                }
                return TryGet(slot, out _) || TurnsPage(slot);
            }
            /// <summary>Only asked while the drawer is open, so a gap means that it has just been opened.</summary>
            private void OpenAtFollowed()
            {
                if (Time.frameCount - _lastFrame > 1)
                {
                    _page = 0;
                    IReadOnlyList<BasisCameraFollowRoster.Entry> players = Players;
                    for (int Index = 0; Index < players.Count; Index++)
                    {
                        if (_camera.Follows(players[Index].Id))
                        {
                            _page = Index / PerPage;
                            break;
                        }
                    }
                }
                _lastFrame = Time.frameCount;
            }

            public FocusableButtonState StateOf(int slot)
            {
                if (TryGet(slot, out BasisCameraFollowRoster.Entry player))
                {
                    return new FocusableButtonState { label = player.Name, name = player.Name, isFocused = _camera.Follows(player.Id) };
                }
                if (GoesBack(slot))
                {
                    return new FocusableButtonState { label = CameraText.Of("camera.followWho.back") };
                }
                if (_more == null || _namedPage != _page + 1 || _namedPages != Pages)
                {
                    _namedPage = _page + 1;
                    _namedPages = Pages;
                    _more = string.Format(CultureInfo.InvariantCulture, BasisLocalization.Get("camera.followWho.more"), _namedPage, _namedPages);
                }
                return new FocusableButtonState { label = _more };
            }

            public void Press(int slot, HandheldCameraScreen screen)
            {
                if (TryGet(slot, out BasisCameraFollowRoster.Entry player))
                {
                    _camera.FollowPlayer(player.Id);
                    screen.ShowMessage(player.Name);
                }
                else if (TurnsPage(slot))
                {
                    _page = (_page + (GoesBack(slot) ? Pages - 1 : 1)) % Pages;
                }
            }
        }
    }

    /// <summary>How the camera flies, there while it is flying.</summary>
    internal sealed class FlySpeedDrawer : CameraDrawerPage
    {
        /// <summary>Per cent of the usual turning. Each side fits what both the mouse and the stick can be set to.</summary>
        private const float MinTurn = 25f, MaxTurn = 250f;
        private readonly BasisHandHeldCameraUI.CameraSettings _usual = new BasisHandHeldCameraUI.CameraSettings();

        public override string Name => "FlySpeed";
        public override int Order => 100;
        private static bool InVr => !BasisDeviceManagement.IsUserInDesktop();
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.flySpeed", spriteName = "Feature/Flight" };
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.IsFlyModeEnabled;
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            content.AddSlider("camera.flySpeed", BasisHandHeldCameraInteractable.MinFlySpeed, BasisHandHeldCameraInteractable.MaxFlySpeed, 0.25f, () => camera.flySpeed, camera.SetFlySpeed, standard: () => _usual.flySpeed);
            // Climbing at the desk goes by Fly Speed.
            content.AddSlider("camera.flyClimbSpeed", BasisHandHeldCameraInteractable.MinFlyClimbSpeed, BasisHandHeldCameraInteractable.MaxFlyClimbSpeed, 0.25f, () => camera.vrFlyElevationSpeed, camera.SetFlyClimbSpeed, shown: () => InVr, standard: () => _usual.flyClimbSpeed);
            content.AddSlider("camera.flyGlide", 0f, BasisHandHeldCameraInteractable.MaxFlyGlide * 100f, 5f, () => camera.flyGlide * 100f, value => camera.SetFlyGlide(value / 100f), true, standard: () => _usual.flyGlide * 100f);
            content.AddSlider("camera.flyTurnSmoothing", 0f, BasisHandHeldCameraInteractable.MaxFlyTurnSmoothing * 100f, 5f, () => camera.flyTurnSmoothing * 100f, value => camera.SetFlyTurnSmoothing(value / 100f), true, standard: () => _usual.flyTurnSmoothing * 100f);
            content.AddSlider("camera.flyTurnSpeed", MinTurn, MaxTurn, 5f, () => TurnSpeed(camera), value => SetTurnSpeed(camera, value), true, standard: () => 100f);
            content.AddSlider("camera.flyFastSpeed", BasisHandHeldCameraInteractable.MinFlyFastMultiplier, BasisHandHeldCameraInteractable.MaxFlyFastMultiplier, 0.5f, () => camera.flyFastMultiplier, camera.SetFlyFastMultiplier, standard: () => _usual.flyFastMultiplier);
            content.AddReset(() => HasChanged(camera), () => Reset(camera));
        }
        /// <summary>The stick's speed in VR and the mouse's at the desk, whichever is in use.</summary>
        private float TurnSpeed(BasisHandHeldCamera camera) => 100f * (InVr ? camera.vrFlyTurnSpeed / _usual.flyTurnSpeed : camera.mouseSensitivity / _usual.flyMouseSensitivity);
        private void SetTurnSpeed(BasisHandHeldCamera camera, float value)
        {
            if (InVr)
            {
                camera.SetFlyTurnSpeed(_usual.flyTurnSpeed * value / 100f);
            }
            else
            {
                camera.SetFlyMouseSensitivity(_usual.flyMouseSensitivity * value / 100f);
            }
        }
        private bool HasChanged(BasisHandHeldCamera camera) => camera.flySpeed != _usual.flySpeed || (InVr && camera.vrFlyElevationSpeed != _usual.flyClimbSpeed) || camera.flyGlide != _usual.flyGlide
            || camera.flyTurnSmoothing != _usual.flyTurnSmoothing || TurnSpeed(camera) != 100f || camera.flyFastMultiplier != _usual.flyFastMultiplier;
        private void Reset(BasisHandHeldCamera camera)
        {
            camera.SetFlySpeed(_usual.flySpeed);
            if (InVr)
            {
                camera.SetFlyClimbSpeed(_usual.flyClimbSpeed);
            }
            camera.SetFlyGlide(_usual.flyGlide);
            camera.SetFlyTurnSmoothing(_usual.flyTurnSmoothing);
            SetTurnSpeed(camera, 100f);
            camera.SetFlyFastMultiplier(_usual.flyFastMultiplier);
        }
    }
}
