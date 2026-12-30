using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>The sliders a drawer shows together.</summary>
    public enum BasisCameraSliderPage
    {
        Main,
        Easing,
        Offset,
        Turning,
        Lag,
        Picture,
        FreeArea,
        Limits,
        Room,
        Style,
        Weight,
        Lead,
        SteadySubject,
    }

    /// <summary>One slider of the Position or the Rotation drawer: a value of the stack that the Movement tab shows too, with its range, and when it does something.</summary>
    public sealed class BasisCameraFollowSlider
    {
        public readonly string LabelKey;
        public readonly BasisCameraSliderPage Page;
        public readonly float Min, Max, Step;
        /// <summary>What one of the stack's is on the slider: 100 where it shows per cent.</summary>
        public readonly float Scale;
        internal readonly Func<BasisCameraModifierStack, float> Get;
        internal readonly Action<BasisCameraModifierStack, float> Set;
        private readonly Func<BasisCameraModifierStack, bool> _isFor, _when;

        internal BasisCameraFollowSlider(string labelKey, BasisCameraSliderPage page, float min, float max, float step, Func<BasisCameraModifierStack, bool> isFor,
            Func<BasisCameraModifierStack, float> get, Action<BasisCameraModifierStack, float> set, Func<BasisCameraModifierStack, bool> when = null, float scale = 1f)
        {
            LabelKey = labelKey;
            Page = page;
            Min = min;
            Max = max;
            Step = step;
            Scale = scale;
            Get = get;
            Set = set;
            _isFor = isFor;
            _when = when;
        }

        /// <summary>The time of <see cref="BasisCameraModeSmoothing"/> for the camera's place, which also needs to know how the camera is held.</summary>
        internal bool IsSmoothing => Get == null;
        /// <summary>It belongs to what is chosen, so a reset puts it back.</summary>
        public bool IsFor(BasisCameraModifierStack stack) => _isFor(stack);
        /// <summary>And it does something now.</summary>
        public bool IsShown(BasisCameraModifierStack stack) => _isFor(stack) && (_when == null || _when(stack));
    }

    /// <summary>One list, or a switch, of the Position or the Rotation drawer, under the same rules.</summary>
    public sealed class BasisCameraFollowChoice
    {
        public readonly string LabelKey;
        /// <summary>The names to choose from, in the order of their values. Null for a switch.</summary>
        public readonly IReadOnlyList<string> OptionKeys;
        public readonly Func<BasisCameraModifierStack, int> Get;
        public readonly Action<BasisCameraModifierStack, int> Set;
        /// <summary>The one page of sliders the drawer shows it with, or none it hides it on. A page can swap one choice for another this way.</summary>
        internal BasisCameraSliderPage? OnlyWith, NotWith;
        private readonly Func<BasisCameraModifierStack, bool> _isFor;

        internal BasisCameraFollowChoice(string labelKey, IReadOnlyList<string> optionKeys, Func<BasisCameraModifierStack, bool> isFor, Func<BasisCameraModifierStack, int> get, Action<BasisCameraModifierStack, int> set)
        {
            LabelKey = labelKey;
            OptionKeys = optionKeys;
            Get = get;
            Set = set;
            _isFor = isFor;
        }

        public bool IsSwitch => OptionKeys == null;
        public bool IsFor(BasisCameraModifierStack stack) => _isFor(stack);
    }

    /// <summary>What the Position and the Rotation drawer can change: everything the Movement tab offers for what is chosen there.</summary>
    [NoAutoStaticsCleanup]
    public static class BasisCameraFollowSliders
    {
        public const string SmoothingKey = "camera.smoothing", BindingKey = "camera.bindingMode";
        internal const string OrbitSpeedKey = "camera.orbitSpeed";
        // Short names for what a page already says the rest of.
        private const string SideKey = "camera.follow.side", HeightKey = "camera.follow.height", DistanceKey = "camera.distanceZ";
        private const float Percent = 100f, LongestLag = 4f, LagStep = 0.05f;

        /// <summary>A whole table of them for one drawer.</summary>
        public sealed class Table
        {
            public readonly IReadOnlyList<BasisCameraFollowSlider> Sliders;
            public readonly IReadOnlyList<BasisCameraFollowChoice> Choices;
            internal Table(IReadOnlyList<BasisCameraFollowSlider> sliders, IReadOnlyList<BasisCameraFollowChoice> choices)
            {
                Sliders = sliders;
                Choices = choices;
            }
        }

        private static readonly string[] BindingModes = { "camera.bindingMode.subjectYaw", "camera.bindingMode.worldSpace", "camera.bindingMode.simpleFollow", "camera.bindingMode.faceSubject" };
        private static readonly string[] Facings = { "camera.subjectFacing.body", "camera.subjectFacing.head" };
        internal static readonly string[] Pannings = { "camera.allowPanning.both", "camera.allowPanning.horizontal", "camera.allowPanning.vertical", "ui.option.off" };
        internal static readonly string[] GroupLooks = { "camera.groupLookAt.wholeGroup", "camera.groupLookAt.activeTalker" };
        /// <summary>The styles as they are offered, the usual one first.</summary>
        internal static readonly BasisCameraMoveStyle[] Styles = { BasisCameraMoveStyle.Smooth, BasisCameraMoveStyle.Steady, BasisCameraMoveStyle.Weighted, BasisCameraMoveStyle.Simple };
        internal static readonly string[] StyleKeys = { "camera.moveStyle.smooth", "camera.moveStyle.steady", "camera.moveStyle.weighted", "camera.moveStyle.simple" };
        internal static readonly string[] KeepOuts = { "ui.option.off", "camera.keepOut.capsule", "camera.keepOut.sphere" };
        internal static int IndexOf(BasisCameraMoveStyle style) => Mathf.Max(0, Array.IndexOf(Styles, style));
        private static readonly string[] DollyModes = { "camera.dollyMode.manual", "camera.dollyMode.followSubject", "camera.dollyMode.play" };
        private static readonly string[] DollySyncs = { "camera.dollySync.local", "camera.dollySync.networked", "camera.dollySync.locked" };
        private static readonly string[] Eases =
        {
            "camera.dollyEase.linear", "camera.dollyEase.sine", "camera.dollyEase.quad", "camera.dollyEase.cubic", "camera.dollyEase.quart", "camera.dollyEase.quint",
            "camera.dollyEase.expo", "camera.dollyEase.circ", "camera.dollyEase.back", "camera.dollyEase.elastic", "camera.dollyEase.bounce",
        };

        private static bool Follows(BasisCameraModifierStack s) => s.positionModifier == BasisCameraPositionModifier.FollowSubject;
        private static bool Rides(BasisCameraModifierStack s) => s.positionModifier == BasisCameraPositionModifier.AttachedToAnchor;
        private static bool OnTrack(BasisCameraModifierStack s) => s.positionModifier == BasisCameraPositionModifier.DollyTrack;
        private static bool Places(BasisCameraModifierStack s) => Follows(s);
        private static bool Faces(BasisCameraModifierStack s) => Follows(s) && s.follow.bindingMode == BasisCameraBindingMode.FaceSubject;
        private static bool Plays(BasisCameraModifierStack s) => s.dolly.mode == BasisCameraDollyMode.Play;
        private static bool Looks(BasisCameraModifierStack s) => s.rotationModifier == BasisCameraRotationModifier.LookAtSubject;
        private static bool Aims(BasisCameraModifierStack s) => BasisCameraModeSmoothing.HasAim(s.rotationModifier);
        private static bool Soft(BasisCameraModifierStack s) => s.AimsSoftly;
        private static bool ReadsSubject(BasisCameraModifierStack s) => Moves(s) || Turns(s);
        private static bool Turns(BasisCameraModifierStack s) => Looks(s) || s.rotationModifier == BasisCameraRotationModifier.MatchSubject;
        private static bool TurnsToGroup(BasisCameraModifierStack s) => Turns(s) && s.subject.modifier == BasisCameraSubjectModifier.TargetGroup;
        private static bool OnlyMovesToGroup(BasisCameraModifierStack s) => Moves(s) && !Turns(s) && s.subject.modifier == BasisCameraSubjectModifier.TargetGroup;
        private static bool SubjectOnlyAims(BasisCameraModifierStack s) => ReadsSubject(s) && !Moves(s);
        private static bool Weighs(BasisCameraModifierStack s) => s.HasEffect(BasisCameraEffectModifier.RigWeight) && !s.TurnsWithWeight;

        /// <summary>An effect of the Movement tab, as a switch.</summary>
        private static BasisCameraFollowChoice Effect(BasisCameraEffectModifier effect, Func<BasisCameraModifierStack, bool> isFor, BasisCameraSliderPage? notWith = null)
            => new BasisCameraFollowChoice(BasisCameraModifiers.NameKey(effect), null, isFor, s => s.HasEffect(effect) ? 1 : 0, (s, v) =>
            {
                if (v != 0)
                {
                    s.AddEffect(effect);
                }
                else
                {
                    s.RemoveEffect(effect);
                }
            }) { NotWith = notWith };

        // What settles or leads the subject does so for the place and the aim at once, so it is offered once.
        private static BasisCameraFollowSlider[] SubjectSliders(Func<BasisCameraModifierStack, bool> isFor) => new[]
        {
            new BasisCameraFollowSlider("camera.lookAhead", BasisCameraSliderPage.Lead, 0f, 1.5f, 0.05f, isFor, s => s.lookAhead.time, (s, v) => s.lookAhead.time = v, s => s.HasEffect(BasisCameraEffectModifier.LookAhead)),
            new BasisCameraFollowSlider("camera.lookAheadLimit", BasisCameraSliderPage.Lead, 0f, 6f, 0.1f, isFor, s => s.lookAhead.limit, (s, v) => s.lookAhead.limit = v, s => s.HasEffect(BasisCameraEffectModifier.LookAhead)),
            new BasisCameraFollowSlider("camera.steadySmoothing", BasisCameraSliderPage.SteadySubject, 0f, 1.5f, 0.05f, isFor, s => s.steady.smoothing, (s, v) => s.steady.smoothing = v, s => s.HasEffect(BasisCameraEffectModifier.SteadySubject)),
            new BasisCameraFollowSlider("camera.steadyDeadZone", BasisCameraSliderPage.SteadySubject, 0f, 1f, 0.02f, isFor, s => s.steady.verticalDeadZone, (s, v) => s.steady.verticalDeadZone = v, s => s.HasEffect(BasisCameraEffectModifier.SteadySubject)),
        };
        private static BasisCameraFollowSlider[] With(BasisCameraFollowSlider[] sliders, BasisCameraFollowSlider[] more)
        {
            int count = sliders.Length;
            Array.Resize(ref sliders, count + more.Length);
            more.CopyTo(sliders, count);
            return sliders;
        }

        // Who is looked at counts for the place and the aim at once too, and is looked for with the aim.
        private static BasisCameraFollowChoice GroupLook(Func<BasisCameraModifierStack, bool> isFor)
            => new BasisCameraFollowChoice("camera.groupLookAt", GroupLooks, isFor, s => (int)s.subject.groupLook, (s, v) => s.subject.groupLook = (BasisCameraGroupLook)v);
        private static BasisCameraFollowSlider TalkerHold(BasisCameraSliderPage page, Func<BasisCameraModifierStack, bool> isFor)
            => new BasisCameraFollowSlider("camera.talkerHold", page, BasisCameraModifierStack.MinTalkerHold, BasisCameraModifierStack.MaxTalkerHold, 0.5f, isFor,
                s => s.subject.talkerHold, (s, v) => s.subject.talkerHold = v, s => s.subject.groupLook == BasisCameraGroupLook.ActiveTalker);

        private static bool HasBody(BasisCameraModifierStack s) => s.subject.modifier == BasisCameraSubjectModifier.FollowPlayer || s.subject.modifier == BasisCameraSubjectModifier.TargetGroup;

        // Smoothing moves several values at once, so it comes before the sliders that hold those one by one: a reset goes down the list.
        public static readonly Table Position = new Table(With(new[]
        {
            new BasisCameraFollowSlider(DistanceKey, BasisCameraSliderPage.Main, -8f, 8f, 0.1f, s => Follows(s) || Rides(s), s => Offset(s).z, (s, v) => Offset(s).z = v),
            new BasisCameraFollowSlider(HeightKey, BasisCameraSliderPage.Main, -3f, 3f, 0.1f, s => Follows(s) || Rides(s), s => Offset(s).y, (s, v) => Offset(s).y = v),
            new BasisCameraFollowSlider(SideKey, BasisCameraSliderPage.Main, -5f, 5f, 0.1f, s => Follows(s) || Rides(s), s => Offset(s).x, (s, v) => Offset(s).x = v),
            new BasisCameraFollowSlider("camera.dollyPosition", BasisCameraSliderPage.Main, 0f, 32f, 0.1f, OnTrack, s => s.dolly.position, (s, v) => s.dolly.position = v, s => s.dolly.mode == BasisCameraDollyMode.Manual),
            new BasisCameraFollowSlider("camera.dollySpeed", BasisCameraSliderPage.Main, -100f, 100f, 0.5f, OnTrack, s => s.dolly.speed, (s, v) => s.dolly.speed = v, Plays),
            new BasisCameraFollowSlider("camera.dollyEaseInPortion", BasisCameraSliderPage.Easing, 0f, BasisCameraDollySpeed.MaximumEasePortion, 0.05f, OnTrack, s => s.dolly.easeInPortion, (s, v) => s.dolly.easeInPortion = v, Plays, Percent),
            new BasisCameraFollowSlider("camera.dollyEaseOutPortion", BasisCameraSliderPage.Easing, 0f, BasisCameraDollySpeed.MaximumEasePortion, 0.05f, OnTrack, s => s.dolly.easeOutPortion, (s, v) => s.dolly.easeOutPortion = v, Plays, Percent),
            new BasisCameraFollowSlider(SmoothingKey, BasisCameraSliderPage.Main, 0f, BasisCameraModeSmoothing.Longest, 0.05f, s => Places(s) || OnTrack(s), null, null),

            new BasisCameraFollowSlider(SideKey, BasisCameraSliderPage.Offset, -5f, 5f, 0.1f, OnTrack, s => s.dolly.offset.x, (s, v) => s.dolly.offset.x = v),
            new BasisCameraFollowSlider(HeightKey, BasisCameraSliderPage.Offset, -5f, 5f, 0.1f, OnTrack, s => s.dolly.offset.y, (s, v) => s.dolly.offset.y = v),
            new BasisCameraFollowSlider(DistanceKey, BasisCameraSliderPage.Offset, -5f, 5f, 0.1f, OnTrack, s => s.dolly.offset.z, (s, v) => s.dolly.offset.z = v),

            new BasisCameraFollowSlider("camera.orbitHeading", BasisCameraSliderPage.Offset, -180f, 180f, 5f, Places, s => s.Direction, (s, v) => s.Direction = v, s => s.HasDirection),
            new BasisCameraFollowSlider(OrbitSpeedKey, BasisCameraSliderPage.Offset, -BasisCameraModifierStack.MaxOrbitSpeed, BasisCameraModifierStack.MaxOrbitSpeed, 1f, Places, s => s.follow.orbitSpeed, (s, v) => s.follow.orbitSpeed = v),
            new BasisCameraFollowSlider("camera.faceSmoothing", BasisCameraSliderPage.Turning, BasisCameraModifierStack.MinFaceSmoothing, BasisCameraModifierStack.MaxFaceSmoothing, 0.05f, Faces, s => s.follow.faceSmoothing, (s, v) => s.follow.faceSmoothing = v),
            new BasisCameraFollowSlider("camera.faceDeadZone", BasisCameraSliderPage.Turning, BasisCameraModifierStack.MinFaceDeadZone, BasisCameraModifierStack.MaxFaceDeadZone, 1f, Faces, s => s.follow.faceDeadZone, (s, v) => s.follow.faceDeadZone = v),
            new BasisCameraFollowSlider("camera.faceDelay", BasisCameraSliderPage.Turning, BasisCameraModifierStack.MinFaceDelay, BasisCameraModifierStack.MaxFaceDelay, 0.05f, Faces, s => s.follow.faceDelay, (s, v) => s.follow.faceDelay = v),

            new BasisCameraFollowSlider(SideKey, BasisCameraSliderPage.Lag, 0f, LongestLag, LagStep, Places, s => Damping(s).x, (s, v) => Damping(s).x = v),
            new BasisCameraFollowSlider(HeightKey, BasisCameraSliderPage.Lag, 0f, LongestLag, LagStep, Places, s => Damping(s).y, (s, v) => Damping(s).y = v),
            new BasisCameraFollowSlider(DistanceKey, BasisCameraSliderPage.Lag, 0f, LongestLag, LagStep, Places, s => Damping(s).z, (s, v) => Damping(s).z = v),
            new BasisCameraFollowSlider("camera.followDistanceChange", BasisCameraSliderPage.Lag, 0f, 1f, 0.05f, Places, s => s.follow.distanceChange, (s, v) => s.follow.distanceChange = v, scale: Percent),

            new BasisCameraFollowSlider("camera.lateralTrackingX", BasisCameraSliderPage.Limits, 0f, 1f, 0.05f, Follows, s => s.follow.lateralTracking, (s, v) => s.follow.lateralTracking = v),
            new BasisCameraFollowSlider("camera.teleportDistance", BasisCameraSliderPage.Limits, 1f, 40f, 0.5f, Places, s => s.follow.teleportDistance, (s, v) => s.follow.teleportDistance = v),
            new BasisCameraFollowSlider("camera.keepOutDistance", BasisCameraSliderPage.Limits, BasisCameraModifierStack.MinKeepOutDistance, BasisCameraModifierStack.MaxKeepOutDistance, 0.1f, Follows,
                s => s.follow.keepOutDistance, (s, v) => s.follow.keepOutDistance = v, s => s.follow.keepOut != BasisCameraKeepOut.Off),
            TalkerHold(BasisCameraSliderPage.Limits, OnlyMovesToGroup),

            new BasisCameraFollowSlider("camera.freeDistance", BasisCameraSliderPage.Style, 0f, BasisCameraModifierStack.MaxFreeDistance, 0.05f, Follows, s => s.follow.freeDistance, (s, v) => s.follow.freeDistance = v, s => s.follow.moveStyle == BasisCameraMoveStyle.Steady),
            new BasisCameraFollowSlider("camera.rigWeightBounce", BasisCameraSliderPage.Style, 0f, 1f, 0.05f, Follows, s => s.follow.bounce, (s, v) => s.follow.bounce = v, s => s.follow.moveStyle == BasisCameraMoveStyle.Weighted, Percent),
        }, SubjectSliders(Moves)), new[]
        {
            new BasisCameraFollowChoice(BindingKey, BindingModes, Places, s => (int)s.follow.bindingMode, (s, v) => BasisCameraFollowModes.SetBinding(s, (BasisCameraBindingMode)v)),
            new BasisCameraFollowChoice("camera.subjectFacing", Facings, s => HasBody(s) && s.PositionTurnsWithSubject, s => (int)s.subject.facing, (s, v) => s.subject.facing = (BasisCameraFacing)v),
            new BasisCameraFollowChoice("camera.followPoint", FollowPointKeys(), s => HasBody(s) && Moves(s), FollowPoint, SetFollowPoint),
            GroupLook(OnlyMovesToGroup),
            new BasisCameraFollowChoice("camera.moveStyle", StyleKeys, Follows, s => IndexOf(s.follow.moveStyle), (s, v) => s.follow.moveStyle = Styles[v]),
            Effect(BasisCameraEffectModifier.SteadySubject, Moves),
            // One row more and the sliders no longer fit under the buttons, so these two share a place.
            Effect(BasisCameraEffectModifier.LookAhead, Moves, BasisCameraSliderPage.Limits),
            new BasisCameraFollowChoice("camera.keepOut", KeepOuts, Follows, s => (int)s.follow.keepOut, (s, v) => s.follow.keepOut = (BasisCameraKeepOut)v) { OnlyWith = BasisCameraSliderPage.Limits },
            new BasisCameraFollowChoice("camera.dollyMode", DollyModes, OnTrack, s => (int)s.dolly.mode, SetDollyMode),
            new BasisCameraFollowChoice("camera.dollyEaseIn", Eases, s => OnTrack(s) && Plays(s), s => (int)s.dolly.easeIn, (s, v) => s.dolly.easeIn = (BasisCameraEase)v),
            new BasisCameraFollowChoice("camera.dollyEaseOut", Eases, s => OnTrack(s) && Plays(s), s => (int)s.dolly.easeOut, (s, v) => s.dolly.easeOut = (BasisCameraEase)v),
            new BasisCameraFollowChoice("camera.dollySync", DollySyncs, OnTrack, s => (int)s.dolly.syncMode, (s, v) => s.dolly.syncMode = (BasisCameraDollySync)v),
        });

        public static readonly Table Rotation = new Table(With(new[]
        {
            new BasisCameraFollowSlider("camera.softness", BasisCameraSliderPage.Main, 0f, 1f, 0.05f, Looks, s => s.lookAt.softness, (s, v) => s.lookAt.softness = v, scale: Percent),
            new BasisCameraFollowSlider(SmoothingKey, BasisCameraSliderPage.Main, 0f, BasisCameraModeSmoothing.Longest, 0.05f, Aims, BasisCameraModeSmoothing.GetAim, BasisCameraModeSmoothing.SetAim),
            new BasisCameraFollowSlider("camera.lookAtHeightY", BasisCameraSliderPage.Main, -3f, 3f, 0.05f, Looks, s => s.subject.aimHeightOffset, (s, v) => s.subject.aimHeightOffset = v),
            TalkerHold(BasisCameraSliderPage.Main, TurnsToGroup),
            new BasisCameraFollowSlider("camera.pitchOffsetX", BasisCameraSliderPage.Offset, -90f, 90f, 1f, Aims, s => AimOffset(s).x, (s, v) => AimOffset(s).x = v),
            new BasisCameraFollowSlider("camera.yawOffsetY", BasisCameraSliderPage.Offset, -180f, 180f, 1f, Aims, s => AimOffset(s).y, (s, v) => AimOffset(s).y = v),
            new BasisCameraFollowSlider(SideKey, BasisCameraSliderPage.Picture, 0f, 1f, 0.05f, Looks, s => s.compose.composer.screenX, (s, v) => s.compose.composer.screenX = v, Soft),
            new BasisCameraFollowSlider(HeightKey, BasisCameraSliderPage.Picture, 0f, 1f, 0.05f, Looks, s => s.compose.composer.screenY, (s, v) => s.compose.composer.screenY = v, Soft),
            new BasisCameraFollowSlider("camera.deadZoneWidth", BasisCameraSliderPage.FreeArea, 0f, 1f, 0.05f, Looks, s => s.compose.composer.deadZoneWidth, (s, v) => s.compose.composer.deadZoneWidth = v, Soft),
            new BasisCameraFollowSlider("camera.deadZoneHeight", BasisCameraSliderPage.FreeArea, 0f, 1f, 0.05f, Looks, s => s.compose.composer.deadZoneHeight, (s, v) => s.compose.composer.deadZoneHeight = v, Soft),
            new BasisCameraFollowSlider("camera.softZoneWidth", BasisCameraSliderPage.Limits, 0f, 2f, 0.05f, Looks, s => s.compose.composer.softZoneWidth, (s, v) => s.compose.composer.softZoneWidth = v, Soft),
            new BasisCameraFollowSlider("camera.softZoneHeight", BasisCameraSliderPage.Limits, 0f, 2f, 0.05f, Looks, s => s.compose.composer.softZoneHeight, (s, v) => s.compose.composer.softZoneHeight = v, Soft),
            new BasisCameraFollowSlider(SideKey, BasisCameraSliderPage.Room, -0.5f, 0.5f, 0.05f, Looks, s => s.compose.composer.biasX, (s, v) => s.compose.composer.biasX = v, Soft),
            new BasisCameraFollowSlider(HeightKey, BasisCameraSliderPage.Room, -0.5f, 0.5f, 0.05f, Looks, s => s.compose.composer.biasY, (s, v) => s.compose.composer.biasY = v, Soft),
            new BasisCameraFollowSlider(SideKey, BasisCameraSliderPage.Lag, 0f, LongestLag, LagStep, Looks, s => s.compose.composer.horizontalDamping, (s, v) => s.compose.composer.horizontalDamping = v, Soft),
            new BasisCameraFollowSlider(HeightKey, BasisCameraSliderPage.Lag, 0f, LongestLag, LagStep, Looks, s => s.compose.composer.verticalDamping, (s, v) => s.compose.composer.verticalDamping = v, Soft),
            // At full softness the framing regions' own lag is all there is.
            new BasisCameraFollowSlider("camera.dampRotation", BasisCameraSliderPage.Lag, 0f, LongestLag, LagStep, Aims, s => AimDamping(s).x, (s, v) => AimDamping(s) = new Vector3(v, v, v * 2f), s => !Looks(s) || s.lookAt.softness < 1f),
            new BasisCameraFollowSlider("camera.freeAngle", BasisCameraSliderPage.Style, 0f, BasisCameraModifierStack.MaxFreeAngle, 1f, Aims, s => s.turn.freeAngle, (s, v) => s.turn.freeAngle = v, s => s.turn.style == BasisCameraMoveStyle.Steady),
            new BasisCameraFollowSlider("camera.maxTurnSpeed", BasisCameraSliderPage.Style, 0f, BasisCameraModifierStack.MaxTurnSpeed, 5f, Aims, s => s.turn.maxSpeed, (s, v) => s.turn.maxSpeed = v),
            new BasisCameraFollowSlider("camera.rigWeightResponse", BasisCameraSliderPage.Weight, 0.5f, 12f, 0.5f, Aims, s => s.rigWeight.responsiveness, (s, v) => s.rigWeight.responsiveness = v, Weighs),
            // The Weighted style and the effect swing past by the same number, and only one of them is ever at work.
            new BasisCameraFollowSlider("camera.rigWeightBounce", BasisCameraSliderPage.Weight, 0f, 1f, 0.05f, Aims, s => s.rigWeight.bounce, (s, v) => s.rigWeight.bounce = v, s => s.TurnsWithWeight || Weighs(s), Percent),
        }, SubjectSliders(SubjectOnlyAims)), new[]
        {
            GroupLook(TurnsToGroup),
            new BasisCameraFollowChoice("camera.turnStyle", StyleKeys, Aims, s => IndexOf(s.turn.style), (s, v) => s.turn.style = Styles[v]),
            Effect(BasisCameraEffectModifier.RigWeight, s => Aims(s) && !s.TurnsWithWeight),
            Effect(BasisCameraEffectModifier.SteadySubject, SubjectOnlyAims),
            Effect(BasisCameraEffectModifier.LookAhead, SubjectOnlyAims),
            new BasisCameraFollowChoice("camera.allowPanning", Pannings, s => s.LooksAtSomething, s => (int)s.lookAt.panning, (s, v) => s.lookAt.panning = (BasisCameraPanning)v),
            new BasisCameraFollowChoice("camera.aimPoint", AimPointKeys(), s => HasBody(s) && Looks(s), AimPoint, SetAimPoint),
            new BasisCameraFollowChoice("camera.subjectFacing", Facings, s => HasBody(s) && !s.PositionTurnsWithSubject && s.rotationModifier == BasisCameraRotationModifier.MatchSubject, s => (int)s.subject.facing, (s, v) => s.subject.facing = (BasisCameraFacing)v),
        });

        /// <summary>Where the subject is decides where the camera is.</summary>
        private static bool Moves(BasisCameraModifierStack s) => BasisCameraModifiers.NeedsSubject(s.positionModifier) || (OnTrack(s) && s.dolly.mode == BasisCameraDollyMode.FollowSubject);
        private static string[] FollowPointKeys() => Array.ConvertAll(BasisCameraModifiers.FollowPoints, BasisCameraModifiers.NameKey);
        private static int FollowPoint(BasisCameraModifierStack stack) => Mathf.Max(0, Array.IndexOf(BasisCameraModifiers.FollowPoints, stack.subject.followPoint));
        private static void SetFollowPoint(BasisCameraModifierStack stack, int at) => stack.subject.followPoint = BasisCameraModifiers.FollowPoints[at];
        private static string[] AimPointKeys() => Array.ConvertAll(BasisCameraModifiers.AimPoints, BasisCameraModifiers.NameKey);
        private static int AimPoint(BasisCameraModifierStack stack) => Mathf.Max(0, Array.IndexOf(BasisCameraModifiers.AimPoints, stack.subject.aimPoint));
        private static void SetAimPoint(BasisCameraModifierStack stack, int at) => stack.subject.aimPoint = BasisCameraModifiers.AimPoints[at];

        private static ref Vector3 Offset(BasisCameraModifierStack stack)
        {
            if (Rides(stack))
            {
                return ref stack.placement.anchorOffset;
            }
            return ref stack.follow.positionOffset;
        }

        private static ref Vector3 Damping(BasisCameraModifierStack stack) => ref stack.follow.damping;

        private static ref Vector3 AimOffset(BasisCameraModifierStack stack)
        {
            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.MatchSubject:
                    return ref stack.matchSubject.rotationOffset;
                case BasisCameraRotationModifier.AimAlongTrack:
                    return ref stack.trackAim.rotationOffset;
                default:
                    return ref stack.lookAt.rotationOffset;
            }
        }

        private static ref Vector3 AimDamping(BasisCameraModifierStack stack)
        {
            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.MatchSubject:
                    return ref stack.matchSubject.damping;
                case BasisCameraRotationModifier.AimAlongTrack:
                    return ref stack.trackAim.damping;
                default:
                    return ref stack.lookAt.damping;
            }
        }

        private static void SetDollyMode(BasisCameraModifierStack stack, int mode)
        {
            stack.dolly.mode = (BasisCameraDollyMode)mode;
            stack.dolly.playing &= stack.dolly.mode == BasisCameraDollyMode.Play;
        }

        /// <summary>An anchor holds the camera wherever it was put, which is no value of its own to go back to.</summary>
        public static bool CanReset(Table table, BasisCameraModifierStack stack) => table != Position || !Rides(stack);

        public static float Get(BasisCameraFollowSlider slider, BasisCameraModifierStack stack, BasisHandHeldCameraInteractable hand, bool inVr)
        {
            return slider.IsSmoothing ? BasisCameraModeSmoothing.Get(stack, hand, inVr) : slider.Get(stack) * slider.Scale;
        }

        public static void Set(BasisCameraFollowSlider slider, BasisCameraModifierStack stack, BasisHandHeldCameraInteractable hand, bool inVr, float value)
        {
            if (slider.IsSmoothing)
            {
                BasisCameraModeSmoothing.Set(stack, hand, inVr, value);
            }
            else
            {
                slider.Set(stack, value / slider.Scale);
            }
        }

        /// <summary>Whether something of a drawer is off what <paramref name="fresh"/>, a new camera with the same choices, has.</summary>
        public static bool HasChanged(Table table, BasisCameraModifierStack stack, BasisCameraModifierStack fresh, BasisHandHeldCameraInteractable hand, bool inVr)
        {
            if (!CanReset(table, stack))
            {
                return false;
            }
            for (int Index = 0; Index < table.Choices.Count; Index++)
            {
                BasisCameraFollowChoice choice = table.Choices[Index];
                if (choice.IsFor(stack) && choice.Get(stack) != choice.Get(fresh))
                {
                    return true;
                }
            }
            for (int Index = 0; Index < table.Sliders.Count; Index++)
            {
                BasisCameraFollowSlider slider = table.Sliders[Index];
                if (slider.IsFor(stack) && Mathf.Abs(Get(slider, stack, hand, inVr) - Get(slider, fresh, hand, inVr)) > 0.001f * slider.Scale)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Puts back everything a drawer changes, but not what is chosen there.</summary>
        public static void Reset(Table table, BasisCameraModifierStack stack, BasisCameraModifierStack fresh, BasisHandHeldCameraInteractable hand, bool inVr)
        {
            if (!CanReset(table, stack))
            {
                return;
            }
            for (int Index = 0; Index < table.Choices.Count; Index++)
            {
                BasisCameraFollowChoice choice = table.Choices[Index];
                if (choice.IsFor(stack))
                {
                    choice.Set(stack, choice.Get(fresh));
                }
            }
            for (int Index = 0; Index < table.Sliders.Count; Index++)
            {
                BasisCameraFollowSlider slider = table.Sliders[Index];
                if (slider.IsFor(stack))
                {
                    Set(slider, stack, hand, inVr, Get(slider, fresh, hand, inVr));
                }
            }
            if (table == Rotation)
            {
                // One number for all of it does not hold how an aim's own lag differs from axis to axis.
                BasisCameraModeSmoothing.ResetAim(stack);
            }
        }
    }
}
