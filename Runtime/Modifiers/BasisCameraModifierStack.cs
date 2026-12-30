using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// How the camera is driven: one modifier in the position slot, one in the rotation slot, and
    /// any number of effects on top. Every modifier carries its own settings block, so a setting is
    /// only ever reachable while the modifier that reads it is fitted — no control in the panel can
    /// be live and inert at the same time.
    /// </summary>
    [Serializable]
    public class BasisCameraModifierStack
    {
        public const int MaxEffects = 8;

        /// <summary>
        /// False on a stack Unity deserialized from a component that had never stored one. Unity
        /// fills a serialized class field by type default rather than by constructor, so without
        /// this the defaults below would arrive as zeroes — a follow offset of (0,0,0) and a
        /// teleport distance of 0, which parks the camera inside the subject and snaps every frame.
        /// </summary>
        [SerializeField] private bool configured;

        public BasisCameraSubjectSettings subject;

        public BasisCameraPositionModifier positionModifier;
        public BasisCameraRotationModifier rotationModifier;

        /// <summary>Fitted effects as <see cref="BasisCameraEffectModifier"/> values, in the order they were added.</summary>
        public List<int> effects = new List<int>();

        public BasisCameraFollowSettings follow;
        public BasisCameraOrbitBefore orbit;
        public BasisCameraDollySettings dolly;
        public BasisCameraFramingBefore framing;

        public BasisCameraTurnSettings turn;
        public BasisCameraLookAtSettings lookAt;
        public BasisCameraComposeSettings compose;
        public BasisCameraMatchSubjectSettings matchSubject;
        public BasisCameraTrackAimSettings trackAim;
        public BasisCameraPlacementSettings placement;

        public BasisCameraLookAheadSettings lookAhead;
        public BasisCameraOcclusionSettings occlusion;
        public BasisCameraNoiseSettings shake;
        public BasisCameraLensSettings lens;
        public BasisCameraSteadySettings steady;
        public BasisCameraCollisionSettings collision;
        public BasisCameraDollyZoomSettings dollyZoom;
        public BasisCameraRigWeightSettings rigWeight;

        public BasisCameraModifierStack() => ResetToDefaults();

        public void ResetToDefaults()
        {
            configured = true;
            effects ??= new List<int>();
            effects.Clear();

            subject = BasisCameraSubjectSettings.Default;

            positionModifier = BasisCameraPositionModifier.FreeFly;
            rotationModifier = BasisCameraRotationModifier.Hold;

            follow = BasisCameraFollowSettings.Default;
            orbit = BasisCameraOrbitBefore.Default;
            dolly = BasisCameraDollySettings.Default;
            framing = default;

            turn = BasisCameraTurnSettings.Default;
            lookAt = BasisCameraLookAtSettings.Default;
            compose = BasisCameraComposeSettings.Default;
            matchSubject = BasisCameraMatchSubjectSettings.Default;
            trackAim = BasisCameraTrackAimSettings.Default;
            placement = default;

            lookAhead = BasisCameraLookAheadSettings.Default;
            occlusion = BasisCameraOcclusionSettings.Default;
            shake = BasisCameraNoiseSettings.ForProfile(BasisCameraNoiseProfile.Handheld);
            lens = BasisCameraLensSettings.Default;
            steady = BasisCameraSteadySettings.Default;
            collision = BasisCameraCollisionSettings.Default;
            dollyZoom = BasisCameraDollyZoomSettings.Default;
            rigWeight = BasisCameraRigWeightSettings.Default;
        }

        public bool DrivesPosition => BasisCameraModifiers.DrivesPosition(positionModifier);

        public bool DrivesRotation => BasisCameraModifiers.DrivesRotation(rotationModifier);

        /// <summary>Whether anything at all is fitted, so the camera knows to run the solve.</summary>
        public bool DrivesAnything => DrivesPosition || DrivesRotation || EffectCount > 0;

        /// <summary>Whether the fitted stack needs somebody to film.</summary>
        public bool NeedsSubject =>
            BasisCameraModifiers.NeedsSubject(positionModifier) ||
            BasisCameraModifiers.NeedsSubject(rotationModifier);

        public bool DrivesLens => HasEffect(BasisCameraEffectModifier.LensOverride) ||
            HasEffect(BasisCameraEffectModifier.DollyZoom);

        public int EffectCount => effects?.Count ?? 0;

        public bool HasEffect(BasisCameraEffectModifier effect)
        {
            if (effects == null)
            {
                return false;
            }
            for (int Index = 0; Index < effects.Count; Index++)
            {
                if (effects[Index] == (int)effect)
                {
                    return true;
                }
            }
            return false;
        }

        public bool TryGetEffectAt(int index, out BasisCameraEffectModifier effect)
        {
            if (effects != null && index >= 0 && index < effects.Count &&
                Enum.IsDefined(typeof(BasisCameraEffectModifier), effects[index]))
            {
                effect = (BasisCameraEffectModifier)effects[index];
                return true;
            }
            effect = default;
            return false;
        }

        public bool AddEffect(BasisCameraEffectModifier effect)
        {
            effects ??= new List<int>();
            if (HasEffect(effect) || effects.Count >= MaxEffects ||
                !Enum.IsDefined(typeof(BasisCameraEffectModifier), (int)effect))
            {
                return false;
            }
            effects.Add((int)effect);
            return true;
        }

        public bool RemoveEffect(BasisCameraEffectModifier effect)
        {
            if (effects == null)
            {
                return false;
            }
            for (int Index = 0; Index < effects.Count; Index++)
            {
                if (effects[Index] == (int)effect)
                {
                    effects.RemoveAt(Index);
                    return true;
                }
            }
            return false;
        }

        public void ClearEffects() => effects?.Clear();

        /// <summary>
        /// Drops values a file cannot be trusted to hold: an unknown enum, a duplicated or unknown
        /// effect, or a damp time a hand-edited file has made negative.
        /// </summary>
        public const float MinFaceSmoothing = 0f, MaxFaceSmoothing = 5f, MinFaceDeadZone = 0f, MaxFaceDeadZone = 90f, MinFaceDelay = 0f, MaxFaceDelay = 5f, MaxOrbitSpeed = 90f;
        public const float MinTalkerHold = 1f, MaxTalkerHold = 10f;
        public const float MinKeepOutDistance = 0.2f, MaxKeepOutDistance = 5f;
        public const float MaxFreeDistance = 2f, MaxFreeAngle = 45f, MaxTurnSpeed = 360f;

        public void Sanitize()
        {
            if (!configured)
            {
                ResetToDefaults();
                return;
            }

            if (!Enum.IsDefined(typeof(BasisCameraSubjectModifier), subject.modifier))
            {
                subject.modifier = BasisCameraSubjectModifier.FollowPlayer;
            }
            if (subject.aimPoint == BasisCameraAimPoint.Normal || !Enum.IsDefined(typeof(BasisCameraAimPoint), subject.aimPoint))
            {
                subject.aimPoint = BasisCameraAimPoint.Head;
            }
            if (!Enum.IsDefined(typeof(BasisCameraFollowPoint), subject.followPoint))
            {
                subject.followPoint = BasisCameraFollowPoint.Body;
            }
            if (!Enum.IsDefined(typeof(BasisCameraFacing), subject.facing))
            {
                subject.facing = BasisCameraFacing.Body;
            }
            if (!Enum.IsDefined(typeof(BasisCameraGroupLook), subject.groupLook))
            {
                subject.groupLook = BasisCameraGroupLook.WholeGroup;
            }
            // Files from before it have a 0.
            subject.talkerHold = subject.talkerHold > 0f ? Mathf.Clamp(subject.talkerHold, MinTalkerHold, MaxTalkerHold) : BasisCameraSubjectSettings.Default.talkerHold;

            if ((int)positionModifier == FrameSubjectBefore)
            {
                positionModifier = BasisCameraPositionModifier.FollowSubject;
                if (framing.directionOffset.sqrMagnitude > 0.01f)
                {
                    follow.positionOffset = framing.directionOffset;
                }
                follow.direction = framing.direction;
                follow.bindingMode = framing.bindingMode;
            }
            framing = default;
            if ((int)positionModifier == OrbitBefore)
            {
                positionModifier = BasisCameraPositionModifier.FollowSubject;
                if (orbit.Offset.sqrMagnitude > 0.01f)
                {
                    follow.positionOffset = orbit.Offset;
                }
                follow.direction = BasisCameraDamping.NormalizeAngle(orbit.heading);
                follow.bindingMode = orbit.followSubjectHeading ? BasisCameraBindingMode.SubjectYaw : BasisCameraBindingMode.WorldSpace;
            }
            orbit = BasisCameraOrbitBefore.Default;
            if (!Enum.IsDefined(typeof(BasisCameraPositionModifier), positionModifier))
            {
                positionModifier = BasisCameraPositionModifier.FreeFly;
            }
            if ((int)rotationModifier == SoftLookAtBeforeSoftness)
            {
                rotationModifier = BasisCameraRotationModifier.LookAtSubject;
                lookAt.softness = 1f;
                lookAt.rotationOffset = compose.rotationOffset;
            }
            if (!Enum.IsDefined(typeof(BasisCameraRotationModifier), rotationModifier))
            {
                rotationModifier = BasisCameraRotationModifier.Hold;
            }

            effects ??= new List<int>();
            for (int Index = effects.Count - 1; Index >= 0; Index--)
            {
                bool valid = Enum.IsDefined(typeof(BasisCameraEffectModifier), effects[Index]);
                if (valid)
                {
                    for (int Earlier = 0; Earlier < Index; Earlier++)
                    {
                        if (effects[Earlier] == effects[Index])
                        {
                            valid = false;
                            break;
                        }
                    }
                }
                if (!valid)
                {
                    effects.RemoveAt(Index);
                }
            }
            while (effects.Count > MaxEffects)
            {
                effects.RemoveAt(effects.Count - 1);
            }

            if (subject.modifier == BasisCameraSubjectModifier.FixedPoint && rotationModifier == BasisCameraRotationModifier.MatchSubject)
            {
                rotationModifier = BasisCameraRotationModifier.Hold;
            }

            follow.damping = ClampDamping(follow.damping);
            if (!Enum.IsDefined(typeof(BasisCameraBindingMode), follow.bindingMode))
            {
                follow.bindingMode = BasisCameraBindingMode.SubjectYaw;
            }
            follow.direction = ClampDirection(follow.direction);
            follow.orbitSpeed = float.IsNaN(follow.orbitSpeed) ? 0f : Mathf.Clamp(follow.orbitSpeed, -MaxOrbitSpeed, MaxOrbitSpeed);
            follow.lateralTracking = Mathf.Clamp01(follow.lateralTracking);
            follow.teleportDistance = Mathf.Max(0.1f, follow.teleportDistance);
            follow.faceSmoothing = Mathf.Clamp(follow.faceSmoothing, MinFaceSmoothing, MaxFaceSmoothing);
            follow.faceDeadZone = Mathf.Clamp(follow.faceDeadZone, MinFaceDeadZone, MaxFaceDeadZone);
            follow.faceDelay = Mathf.Clamp(follow.faceDelay, MinFaceDelay, MaxFaceDelay);
            follow.distanceChange = Mathf.Clamp01(follow.distanceChange);
            follow.moveStyle = Known(follow.moveStyle);
            follow.freeDistance = Within(follow.freeDistance, MaxFreeDistance);
            follow.bounce = Within(follow.bounce, 1f);
            if (!Enum.IsDefined(typeof(BasisCameraKeepOut), follow.keepOut))
            {
                follow.keepOut = BasisCameraKeepOut.Off;
            }
            // Files from before it have a 0.
            follow.keepOutDistance = follow.keepOutDistance > 0f ? Mathf.Clamp(follow.keepOutDistance, MinKeepOutDistance, MaxKeepOutDistance) : BasisCameraFollowSettings.Default.keepOutDistance;
            turn.style = Known(turn.style);
            turn.freeAngle = Within(turn.freeAngle, MaxFreeAngle);
            turn.maxSpeed = Within(turn.maxSpeed, MaxTurnSpeed);

            dolly.damping = Mathf.Max(0f, dolly.damping);
            if (!Enum.IsDefined(typeof(BasisCameraDollyMode), dolly.mode))
            {
                dolly.mode = BasisCameraDollyMode.Manual;
            }
            if (!Enum.IsDefined(typeof(BasisCameraDollySync), dolly.syncMode))
            {
                dolly.syncMode = BasisCameraDollySync.LocalOnly;
            }
            if (!BasisCameraEasing.IsDefined(dolly.easeIn))
            {
                dolly.easeIn = BasisCameraEase.Linear;
            }
            if (!BasisCameraEasing.IsDefined(dolly.easeOut))
            {
                dolly.easeOut = BasisCameraEase.Linear;
            }
            dolly.easeInPortion = Mathf.Clamp(dolly.easeInPortion, 0f, BasisCameraDollySpeed.MaximumEasePortion);
            dolly.easeOutPortion = Mathf.Clamp(dolly.easeOutPortion, 0f, BasisCameraDollySpeed.MaximumEasePortion);

            if (!Enum.IsDefined(typeof(BasisCameraNoiseProfile), shake.profile))
            {
                shake.profile = BasisCameraNoiseProfile.Handheld;
            }
            if (lookAt.noPanning || !Enum.IsDefined(typeof(BasisCameraPanning), lookAt.panning))
            {
                lookAt.panning = lookAt.noPanning ? BasisCameraPanning.Off : BasisCameraPanning.Both;
                lookAt.noPanning = false;
            }
            lookAt.damping = ClampDamping(lookAt.damping);
            lookAt.softness = Mathf.Clamp01(lookAt.softness);
            matchSubject.damping = ClampDamping(matchSubject.damping);
            trackAim.damping = ClampDamping(trackAim.damping);

            lookAhead.time = Mathf.Max(0f, lookAhead.time);
            lookAhead.limit = Mathf.Max(0f, lookAhead.limit);

            occlusion.padding = Mathf.Max(0f, occlusion.padding);
            occlusion.minDistance = Mathf.Max(0.05f, occlusion.minDistance);
            occlusion.returnDamping = Mathf.Max(0f, occlusion.returnDamping);
            occlusion.probeRadius = Mathf.Clamp(occlusion.probeRadius, 0.01f, 1f);

            lens.fov = Mathf.Clamp(lens.fov, 5f, 120f);
            lens.damping = Mathf.Max(0f, lens.damping);

            steady.smoothing = Mathf.Max(0f, steady.smoothing);
            steady.verticalDeadZone = Mathf.Max(0f, steady.verticalDeadZone);

            collision.radius = Mathf.Clamp(collision.radius, 0.01f, 1f);
            collision.padding = Mathf.Max(0f, collision.padding);

            dollyZoom.minFov = Mathf.Clamp(dollyZoom.minFov, 5f, 120f);
            dollyZoom.maxFov = Mathf.Clamp(dollyZoom.maxFov, dollyZoom.minFov, 120f);

            rigWeight.responsiveness = Mathf.Clamp(rigWeight.responsiveness, 0.2f, 20f);
            rigWeight.bounce = Mathf.Clamp01(rigWeight.bounce);
        }

        private static BasisCameraMoveStyle Known(BasisCameraMoveStyle style) => Enum.IsDefined(typeof(BasisCameraMoveStyle), style) ? style : BasisCameraMoveStyle.Simple;
        private static float Within(float value, float most) => float.IsNaN(value) ? 0f : Mathf.Clamp(value, 0f, most);

        /// <summary>The camera moved and turned like this before there was a choice.</summary>
        public void UseSimpleStyles()
        {
            follow.moveStyle = BasisCameraMoveStyle.Simple;
            follow.freeDistance = BasisCameraFollowSettings.Default.freeDistance;
            follow.bounce = BasisCameraFollowSettings.Default.bounce;
            turn = BasisCameraTurnSettings.Default;
            turn.style = BasisCameraMoveStyle.Simple;
        }

        /// <summary>The aim itself swings past the mark, so the Camera Weight effect has nothing to add.</summary>
        public bool TurnsWithWeight => turn.style == BasisCameraMoveStyle.Weighted && BasisCameraModeSmoothing.HasAim(rotationModifier);

        private static Vector3 ClampDamping(Vector3 damping)
            => new Vector3(Mathf.Max(0f, damping.x), Mathf.Max(0f, damping.y), Mathf.Max(0f, damping.z));

        public BasisCameraModifierStack Clone()
        {
            BasisCameraModifierStack copy = (BasisCameraModifierStack)MemberwiseClone();
            copy.effects = effects == null ? new List<int>() : new List<int>(effects);
            return copy;
        }

        public void CopyFrom(BasisCameraModifierStack source)
        {
            if (source == null)
            {
                return;
            }

            configured = true;
            subject = source.subject;
            positionModifier = source.positionModifier;
            rotationModifier = source.rotationModifier;

            effects ??= new List<int>();
            effects.Clear();
            if (source.effects != null)
            {
                effects.AddRange(source.effects);
            }

            follow = source.follow;
            orbit = source.orbit;
            dolly = source.dolly;
            framing = source.framing;

            turn = source.turn;
            lookAt = source.lookAt;
            compose = source.compose;
            matchSubject = source.matchSubject;
            trackAim = source.trackAim;
            placement = source.placement;

            lookAhead = source.lookAhead;
            occlusion = source.occlusion;
            shake = source.shake;
            lens = source.lens;
            steady = source.steady;
            collision = source.collision;
            dollyZoom = source.dollyZoom;
            rigWeight = source.rigWeight;

            Sanitize();
        }

        /// <summary>
        /// Field-by-field equality, for the saved-mode drift check. Hand-written rather than
        /// reflective because it runs on the panel tick and a reflective walk would box every float.
        /// </summary>
        public static bool Matches(BasisCameraModifierStack a, BasisCameraModifierStack b)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }
            if (a == null || b == null)
            {
                return false;
            }

            if (a.positionModifier != b.positionModifier || a.rotationModifier != b.rotationModifier)
            {
                return false;
            }

            if (!MatchesSubject(a.subject, b.subject))
            {
                return false;
            }

            int countA = a.EffectCount;
            if (countA != b.EffectCount)
            {
                return false;
            }
            for (int Index = 0; Index < countA; Index++)
            {
                if (a.effects[Index] != b.effects[Index])
                {
                    return false;
                }
            }

            return MatchesFollow(a.follow, b.follow)
                && MatchesTurn(a.turn, b.turn)
                && MatchesDolly(a.dolly, b.dolly)
                && MatchesLookAt(a.lookAt, b.lookAt)
                && MatchesCompose(a.compose, b.compose)
                && MatchesMatchSubject(a.matchSubject, b.matchSubject)
                && MatchesTrackAim(a.trackAim, b.trackAim)
                && MatchesPlacement(a, b)
                && MatchesLookAhead(a.lookAhead, b.lookAhead)
                && MatchesOcclusion(a.occlusion, b.occlusion)
                && MatchesShake(a.shake, b.shake)
                && MatchesLens(a.lens, b.lens)
                && MatchesSteady(a.steady, b.steady)
                && MatchesCollision(a.collision, b.collision)
                && MatchesDollyZoom(a.dollyZoom, b.dollyZoom)
                && MatchesRigWeight(a.rigWeight, b.rigWeight);
        }

        private const float Epsilon = 0.0001f;

        private static bool Near(float a, float b) => Mathf.Abs(a - b) <= Epsilon;

        private static float ClampDirection(float degrees) => float.IsNaN(degrees) || float.IsInfinity(degrees) ? 0f : Mathf.Clamp(degrees, -180f, 180f);

        /// <summary>The angle the fitted position modifier stands at around its subject, in degrees.</summary>
        public float Direction
        {
            get => follow.direction;
            set => follow.direction = value;
        }

        /// <summary>Whether the fitted position modifier stands at an angle that can be picked: Keep Current Side has none of its own.</summary>
        public bool HasDirection
        {
            get
            {
                switch (positionModifier)
                {
                    case BasisCameraPositionModifier.FollowSubject: return follow.bindingMode != BasisCameraBindingMode.SimpleFollow;
                    default: return false;
                }
            }
        }

        /// <summary>Whether the fitted position modifier turns with the subject's forward.</summary>
        public bool PositionTurnsWithSubject
        {
            get
            {
                switch (positionModifier)
                {
                    case BasisCameraPositionModifier.FollowSubject: return follow.bindingMode == BasisCameraBindingMode.SubjectYaw || follow.bindingMode == BasisCameraBindingMode.FaceSubject;
                    default: return false;
                }
            }
        }

        private static bool Near(Vector3 a, Vector3 b) => Near(a.x, b.x) && Near(a.y, b.y) && Near(a.z, b.z);

        private static bool MatchesSubject(in BasisCameraSubjectSettings a, in BasisCameraSubjectSettings b)
            => a.modifier == b.modifier && a.aimPoint == b.aimPoint && a.facing == b.facing && a.followPoint == b.followPoint &&
               a.groupIncludesLocal == b.groupIncludesLocal && a.groupLook == b.groupLook && Near(a.talkerHold, b.talkerHold) &&
               Near(a.aimHeightOffset, b.aimHeightOffset) &&
               Near(a.fixedPoint, b.fixedPoint);

        private static bool MatchesFollow(in BasisCameraFollowSettings a, in BasisCameraFollowSettings b)
            => Near(a.positionOffset, b.positionOffset) && a.bindingMode == b.bindingMode &&
               Near(a.damping, b.damping) && Near(a.lateralTracking, b.lateralTracking) &&
               Near(a.teleportDistance, b.teleportDistance) && Near(a.faceSmoothing, b.faceSmoothing) &&
               Near(a.faceDeadZone, b.faceDeadZone) && Near(a.faceDelay, b.faceDelay) &&
               Near(a.distanceChange, b.distanceChange) &&
               a.moveStyle == b.moveStyle && Near(a.freeDistance, b.freeDistance) && Near(a.bounce, b.bounce) &&
               a.keepOut == b.keepOut && Near(a.keepOutDistance, b.keepOutDistance) &&
               Near(a.direction, b.direction) && Near(a.orbitSpeed, b.orbitSpeed);

        private static bool MatchesTurn(in BasisCameraTurnSettings a, in BasisCameraTurnSettings b)
            => a.style == b.style && Near(a.freeAngle, b.freeAngle) && Near(a.maxSpeed, b.maxSpeed);

        private static bool MatchesDolly(in BasisCameraDollySettings a, in BasisCameraDollySettings b)
            => Near(a.position, b.position) && a.mode == b.mode && a.playing == b.playing &&
               a.syncMode == b.syncMode &&
               Near(a.damping, b.damping) &&
               Near(a.speed, b.speed) && Near(a.offset, b.offset) &&
               a.easeIn == b.easeIn && a.easeOut == b.easeOut &&
               Near(a.easeInPortion, b.easeInPortion) && Near(a.easeOutPortion, b.easeOutPortion);

        private static bool MatchesLookAt(in BasisCameraLookAtSettings a, in BasisCameraLookAtSettings b)
            => Near(a.rotationOffset, b.rotationOffset) && Near(a.damping, b.damping) && Near(a.softness, b.softness) && a.panning == b.panning;

        private static bool MatchesCompose(in BasisCameraComposeSettings a, in BasisCameraComposeSettings b)
            => Near(a.composer.screenX, b.composer.screenX) && Near(a.composer.screenY, b.composer.screenY) &&
               Near(a.composer.deadZoneWidth, b.composer.deadZoneWidth) && Near(a.composer.deadZoneHeight, b.composer.deadZoneHeight) &&
               Near(a.composer.softZoneWidth, b.composer.softZoneWidth) && Near(a.composer.softZoneHeight, b.composer.softZoneHeight) &&
               Near(a.composer.biasX, b.composer.biasX) && Near(a.composer.biasY, b.composer.biasY) &&
               Near(a.composer.horizontalDamping, b.composer.horizontalDamping) &&
               Near(a.composer.verticalDamping, b.composer.verticalDamping);

        private static bool MatchesMatchSubject(in BasisCameraMatchSubjectSettings a, in BasisCameraMatchSubjectSettings b)
            => Near(a.rotationOffset, b.rotationOffset) && Near(a.damping, b.damping);

        /// <summary>What the rotation slot held for the soft look at in files saved before it became a setting of Look At Subject.</summary>
        private const int SoftLookAtBeforeSoftness = 2;

        /// <summary>What the position slot held for Hold Subject Size, before it was taken out. It is Follow Subject from the same side now.</summary>
        private const int FrameSubjectBefore = 4;

        /// <summary>The same for Orbit: Follow Subject, standing where it stood.</summary>
        private const int OrbitBefore = 2;

        /// <summary>Whether the aim lets its subject drift: Look At Subject with any softness.</summary>
        /// <summary>Some of the aim, or all of it, cannot be turned away by hand.</summary>
        public bool HoldsAim => lookAt.panning != BasisCameraPanning.Both && LooksAtSomething;
        public bool PansAcross => !HoldsAim || lookAt.panning == BasisCameraPanning.Horizontal;
        public bool PansUpAndDown => !HoldsAim || lookAt.panning == BasisCameraPanning.Vertical;
        public bool LooksAtSomething => rotationModifier == BasisCameraRotationModifier.LookAtSubject || rotationModifier == BasisCameraRotationModifier.LookAtAnchor;

        public bool AimsSoftly => rotationModifier == BasisCameraRotationModifier.LookAtSubject && lookAt.softness > 0f;

        /// <summary>
        /// The framing regions as the softness leaves them: closing on the centre of the frame, with Look At Subject's own lag,
        /// as it goes to nothing. The guides draw these, so what is drawn is what the solve holds to.
        /// </summary>
        public BasisComposerSettings SoftenedComposer()
        {
            float softness = lookAt.softness;
            BasisComposerSettings soft = compose.composer;
            soft.screenX = Mathf.Lerp(0.5f, soft.screenX, softness);
            soft.screenY = Mathf.Lerp(0.5f, soft.screenY, softness);
            soft.deadZoneWidth *= softness;
            soft.deadZoneHeight *= softness;
            soft.softZoneWidth = Mathf.Lerp(2f, soft.softZoneWidth, softness);
            soft.softZoneHeight = Mathf.Lerp(2f, soft.softZoneHeight, softness);
            soft.biasX *= softness;
            soft.biasY *= softness;
            soft.horizontalDamping = Mathf.Lerp(lookAt.damping.y, soft.horizontalDamping, softness);
            soft.verticalDamping = Mathf.Lerp(lookAt.damping.x, soft.verticalDamping, softness);
            return soft;
        }

        /// <summary>Only what the fitted slots read: the rest is wherever the camera last happened to stand.</summary>
        private static bool MatchesPlacement(BasisCameraModifierStack a, BasisCameraModifierStack b)
        {
            if (a.positionModifier == BasisCameraPositionModifier.AttachedToAnchor && !Near(a.placement.anchorOffset, b.placement.anchorOffset))
            {
                return false;
            }
            if (a.positionModifier == BasisCameraPositionModifier.Custom && !Near(a.placement.position, b.placement.position))
            {
                return false;
            }
            return a.rotationModifier != BasisCameraRotationModifier.Custom || Near(a.placement.rotation, b.placement.rotation);
        }

        private static bool MatchesTrackAim(in BasisCameraTrackAimSettings a, in BasisCameraTrackAimSettings b)
            => Near(a.rotationOffset, b.rotationOffset) && Near(a.damping, b.damping);

        private static bool MatchesLookAhead(in BasisCameraLookAheadSettings a, in BasisCameraLookAheadSettings b)
            => Near(a.time, b.time) && Near(a.limit, b.limit);

        private static bool MatchesOcclusion(in BasisCameraOcclusionSettings a, in BasisCameraOcclusionSettings b)
            => Near(a.padding, b.padding) && Near(a.minDistance, b.minDistance) &&
               Near(a.returnDamping, b.returnDamping) && Near(a.probeRadius, b.probeRadius);

        private static bool MatchesShake(in BasisCameraNoiseSettings a, in BasisCameraNoiseSettings b)
            => a.profile == b.profile && Near(a.amplitudeGain, b.amplitudeGain) && Near(a.frequencyGain, b.frequencyGain) &&
               Near(a.positionAmplitude, b.positionAmplitude) && Near(a.positionFrequency, b.positionFrequency) &&
               Near(a.rotationAmplitude, b.rotationAmplitude) && Near(a.rotationFrequency, b.rotationFrequency);

        private static bool MatchesLens(in BasisCameraLensSettings a, in BasisCameraLensSettings b)
            => Near(a.fov, b.fov) && Near(a.damping, b.damping);

        private static bool MatchesSteady(in BasisCameraSteadySettings a, in BasisCameraSteadySettings b)
            => Near(a.smoothing, b.smoothing) && Near(a.verticalDeadZone, b.verticalDeadZone);

        private static bool MatchesCollision(in BasisCameraCollisionSettings a, in BasisCameraCollisionSettings b)
            => Near(a.radius, b.radius) && Near(a.padding, b.padding);

        private static bool MatchesDollyZoom(in BasisCameraDollyZoomSettings a, in BasisCameraDollyZoomSettings b)
            => Near(a.minFov, b.minFov) && Near(a.maxFov, b.maxFov);

        private static bool MatchesRigWeight(in BasisCameraRigWeightSettings a, in BasisCameraRigWeightSettings b)
            => Near(a.responsiveness, b.responsiveness) && Near(a.bounce, b.bounce);
    }
}
