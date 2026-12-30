using System.Collections.Generic;
using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// Runs a <see cref="BasisCameraModifierStack"/> for one frame. Pure and static: given a stack,
    /// its state and a context it returns a pose, reaching into nothing else, which is what lets the
    /// whole of the camera's motion be asserted on without standing up a scene.
    /// </summary>
    public static class BasisCameraModifierSolver
    {
        /// <summary>Lateral speed above which the follow offset pulls in fully, in metres/second at default scale.</summary>
        public const float LateralTrackingReferenceSpeed = 1.5f;

        /// <summary>Low-pass rate for the measured lateral speed, so a single-frame spike cannot slam the offset.</summary>
        public const float LateralTrackingSpeedSmoothing = 8f;

        public const float TurnDamping = 1.2f, TurnSettledDegrees = 0.01f, DirectionDamping = 0.35f;

        public const float FaceCaughtUpDegrees = 1f;

        public static BasisCameraPose Solve(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context)
        {
            if (stack == null || state == null)
            {
                return new BasisCameraPose
                {
                    Position = context.OperatorPosition,
                    Rotation = context.OperatorRotation,
                    Fov = context.Fov,
                };
            }

            float deltaTime = Mathf.Max(0f, context.DeltaTime);
            BasisCameraSubject subject = context.Subject;
            float scale = subject.Valid && subject.Scale > 1e-4f ? subject.Scale : 1f;

            bool cut = state.Cut;
            if (!state.Initialized)
            {
                state.Seed(context.OperatorPosition, context.OperatorRotation, context.Fov);
            }

            Vector3 anchor = subject.AnchorPos;
            Vector3 lookPoint = subject.LookPoint;

            // Settle first and lead second: leading a jittery anchor and smoothing the result would
            // put the filter's lag on the lead as well, which is the one part of the shot that is
            // supposed to be ahead of the subject.
            // Switching either of the two moves the point that is filmed: they fade in and out.
            bool filming = state.HasSubjectAnchor && !cut;
            Fade(ref state.SteadyShare, ref state.SteadyShareVelocity, subject.Valid && stack.HasEffect(BasisCameraEffectModifier.SteadySubject), filming, deltaTime);
            Fade(ref state.LeadShare, ref state.LeadShareVelocity, subject.Valid && stack.HasEffect(BasisCameraEffectModifier.LookAhead), filming, deltaTime);
            if (subject.Valid && state.SteadyShare > 0f)
            {
                SteadySubject(stack, state, ref anchor, ref lookPoint, scale, deltaTime);
            }
            else
            {
                state.ResetSubjectSmoothing();
            }

            if (subject.Valid && state.LeadShare > 0f)
            {
                Vector3 lead = BasisCameraComposer.ApplyLookAhead(anchor, subject.Velocity, stack.lookAhead.time, stack.lookAhead.limit) - anchor;
                bool eases = filming && !subject.Shifted && (stack.follow.moveStyle != BasisCameraMoveStyle.Simple || stack.turn.style != BasisCameraMoveStyle.Simple);
                if (eases)
                {
                    // Steps change the speed as well, and somebody who sets off has theirs at once.
                    lead -= BasisCameraGlide.Ease(lead - state.Lead, ref state.LeadVelocity, Vector3.zero, new Vector3(LeadTime, LeadTime, LeadTime), 1f, deltaTime);
                }
                else
                {
                    state.LeadVelocity = Vector3.zero;
                }
                state.Lead = lead;
                lead *= state.LeadShare;
                anchor += lead;
                lookPoint += lead;
            }
            else
            {
                state.Lead = state.LeadVelocity = Vector3.zero;
            }

            if (subject.Panning)
            {
                state.PlaceMoving = state.AimMoving = true;
            }
            Vector3 moved = subject.Valid && state.HasSubjectAnchor && !subject.Shifted ? anchor - state.SubjectAnchor : Vector3.zero;
            state.SubjectAnchor = anchor;
            state.HasSubjectAnchor = subject.Valid;

            // A cut is an ease that has had all the time it needs.
            float easeTime = cut ? float.PositiveInfinity : deltaTime;

            float fov = context.Fov;

            bool operating = context.OperatorMove != Vector3.zero || context.OperatorYaw != 0f || context.OperatorPitch != 0f;
            state.OperatorIdle = operating ? 0f : state.OperatorIdle + deltaTime;

            bool holdsOperatorPosition = HoldsOperatorPosition(stack.positionModifier);
            Vector3 basePosition;
            if (context.IsHeld)
            {
                basePosition = context.HeldPosition;
                state.StandAt(basePosition);
            }
            else
            {
                SolvePosition(stack, state, context, subject, anchor, moved, scale, deltaTime, easeTime);
                basePosition = ApplyOperatorPosition(state, context, holdsOperatorPosition, stack.follow.moveStyle != BasisCameraMoveStyle.Simple, deltaTime);

                if (stack.HasEffect(BasisCameraEffectModifier.AvoidOcclusion) && subject.Valid)
                {
                    state.Position = SolveOcclusion(stack, state, context, lookPoint, deltaTime);
                }
                else
                {
                    state.HasOcclusionDistance = false;
                }

                if (stack.follow.keepOut != BasisCameraKeepOut.Off && stack.positionModifier == BasisCameraPositionModifier.FollowSubject && subject.Valid)
                {
                    state.Position = StayOut(stack, state, subject, scale, cut ? float.PositiveInfinity : deltaTime);
                }
                else
                {
                    state.IsKeptOut = false;
                }

                // After occlusion, which moves the camera along the sight line and so has a path of its
                // own that wants sweeping.
                if (stack.HasEffect(BasisCameraEffectModifier.AvoidCollision))
                {
                    Vector3 beforeSweep = state.Position;
                    state.Position = SolveCollision(stack, state, context);
                    if (!holdsOperatorPosition)
                    {
                        state.OperatorOffset += state.Position - beforeSweep;
                    }
                }
            }

            SolveRotation(stack, state, context, subject, lookPoint, anchor, fov, scale, easeTime);
            Quaternion rotation = ApplyOperatorRotation(stack, state, context, deltaTime);

            if (stack.HasEffect(BasisCameraEffectModifier.LensOverride))
            {
                fov = context.OnItsSide ? BasisCameraFraming.FovAcross(stack.lens.fov, 1f / context.Aspect) : stack.lens.fov;
            }

            // A vertigo move is the lens exactly cancelling the camera's own travel, so it publishes
            // the angle it worked out rather than easing toward it — damping here would let the
            // subject breathe by however far the lens was behind.
            bool dollyZoom = stack.HasEffect(BasisCameraEffectModifier.DollyZoom) && subject.Valid;
            if (dollyZoom)
            {
                state.Fov = SolveDollyZoom(stack, state, lookPoint, fov);
            }
            else
            {
                state.HasDollyZoomReference = false;
                state.Fov = stack.DrivesLens
                    ? BasisCameraDamping.Approach(state.Fov, fov, stack.HasEffect(BasisCameraEffectModifier.LensOverride) ? stack.lens.damping : LostSubjectLensDamping, deltaTime)
                    : fov;
            }

            state.PreviousPosition = state.Position;
            state.HasPreviousPosition = true;

            Vector3 position = state.Position;
            if (!holdsOperatorPosition)
            {
                state.Position = basePosition;
            }

            if (stack.HasEffect(BasisCameraEffectModifier.RigWeight) && !stack.TurnsWithWeight)
            {
                rotation = ApplyRigWeight(stack, state, rotation, deltaTime);
            }
            else
            {
                state.HasRigWeight = false;
            }

            if (stack.HasEffect(BasisCameraEffectModifier.Shake))
            {
                Vector3 noisePosition = BasisCameraNoise.SamplePosition(context.Time, stack.shake);
                Vector3 noiseRotation = BasisCameraNoise.SampleRotation(context.Time, stack.shake);

                if (noisePosition != Vector3.zero)
                {
                    position += rotation * (noisePosition * scale);
                }
                if (noiseRotation != Vector3.zero)
                {
                    rotation *= Quaternion.Euler(noiseRotation);
                }
            }

            return new BasisCameraPose { Position = position, Rotation = rotation, Fov = state.Fov };
        }

        /// <summary>Seconds Dolly Zoom takes to let go of the lens once there is nobody to hold the size of.</summary>
        private const float LostSubjectLensDamping = 0.5f;

        public const float OperatorReleaseDamping = 0.5f;
        public const float OperatorLevelDamping = 0.35f;
        public const float OperatorMaxPitch = 89f;

        public static bool CommitOperatorOffset(BasisCameraModifierStack stack, BasisCameraModifierState state, Vector3 cameraPosition)
        {
            if (stack.positionModifier != BasisCameraPositionModifier.FollowSubject || !state.HasFollowFrame || state.OperatorOffset == Vector3.zero)
            {
                return false;
            }
            Vector3 local = Quaternion.Inverse(state.FollowFrame) * (cameraPosition - state.FollowAnchor) / Mathf.Max(1e-4f, state.FollowScale);
            stack.follow.positionOffset = OpenSide(local, state.FollowCloseIn, stack.follow.distanceChange);
            state.ResetPlaceGlide();
            state.OperatorOffset = Vector3.zero;
            state.Position = cameraPosition;
            return true;
        }

        /// <summary>
        /// Turns the offset with something else from here on and leaves the camera where it stands: the offset becomes the way from
        /// the subject to it. What it trails by while they move is left out, or it would stay once they stop. Facing the subject
        /// starts in front of them instead, as far away as the camera is now, and keeping the bearing needs nothing.
        /// </summary>
        /// <param name="cameraPosition">Where the last solve left the camera, without its shake.</param>
        public static void SetBindingInPlace(BasisCameraModifierStack stack, BasisCameraModifierState state, BasisCameraBindingMode binding,
            in BasisCameraSubject subject, Vector3 cameraPosition)
        {
            BasisCameraBindingMode before = stack.follow.bindingMode;
            Vector3 offset = stack.follow.positionOffset;
            BasisCameraFollowModes.SetBinding(stack, binding);
            state.HasSteadyPlace = false;
            state.HasTurnFrame = false;
            if (!subject.Valid || stack.positionModifier != BasisCameraPositionModifier.FollowSubject || binding == BasisCameraBindingMode.SimpleFollow)
            {
                return;
            }

            if (binding == BasisCameraBindingMode.FaceSubject)
            {
                if (before == BasisCameraBindingMode.FaceSubject || (before == BasisCameraBindingMode.SubjectYaw && offset.z > 0f))
                {
                    return;
                }
                offset = new Vector3(0f, offset.y, new Vector2(offset.x, offset.z).magnitude);
                state.HasFaceYaw = false;
                state.Turned = 0f;
            }
            else
            {
                // Of the same frame as the camera's place: a fast subject is somewhere else by now.
                Vector3 anchor = state.HasSubjectAnchor ? state.SubjectAnchor - state.StepsHeld : subject.AnchorPos;
                float scale = subject.Scale > 1e-4f ? subject.Scale : 1f;
                Quaternion frame = binding == BasisCameraBindingMode.WorldSpace ? Quaternion.identity : subject.Yaw;
                Vector3 local = Quaternion.Inverse(frame) * (cameraPosition + state.Trail - anchor) / scale;
                if (local.sqrMagnitude <= 1e-6f)
                {
                    return;
                }
                if (state.HasFollowFrame)
                {
                    local = OpenSide(local, state.FollowCloseIn, stack.follow.distanceChange);
                }
                offset = local;
                state.FollowFrame = frame;
                state.TurnYaw = state.TurnTarget = YawDegrees(frame);
                state.TurnVelocity = 0f;
                state.HasTurnYaw = binding == BasisCameraBindingMode.SubjectYaw;
                state.Direction = 0f;
                state.Turned = 0f;
                state.HasDirection = true;
                state.OperatorOffset = Vector3.zero;
                state.Position = cameraPosition;
                stack.Direction = 0f;
            }

            stack.follow.positionOffset = offset;
        }

        /// <summary>The least of the side offset a strafe is taken to leave when a place is read back: at full tracking it leaves none.</summary>
        private const float LeastSideLeft = 0.5f;

        /// <summary>
        /// The offset with its side pulled in. That comes nearer to the subject as well, of which only the share that is allowed
        /// stays; the rest is made up for, so the camera goes round towards the front instead.
        /// </summary>
        public static Vector3 CloseSide(Vector3 offset, float closeIn, float distanceChange)
        {
            Vector3 closed = new Vector3(offset.x * (1f - closeIn), offset.y, offset.z);
            float left = new Vector2(closed.x, closed.z).magnitude;
            if (closeIn <= 0f || left < 1e-4f)
            {
                return closed;
            }
            float reach = Mathf.Lerp(new Vector2(offset.x, offset.z).magnitude / left, 1f, distanceChange);
            return new Vector3(closed.x * reach, closed.y, closed.z * reach);
        }

        private static Vector3 OpenSide(Vector3 closed, float closeIn, float distanceChange)
        {
            Vector3 offset = new Vector3(closed.x / Mathf.Max(LeastSideLeft, 1f - closeIn), closed.y, closed.z);
            float left = new Vector2(closed.x, closed.z).magnitude;
            if (left < 1e-4f)
            {
                return offset;
            }
            float reach = Mathf.Lerp(new Vector2(offset.x, offset.z).magnitude / left, 1f, distanceChange);
            return new Vector3(offset.x / reach, offset.y, offset.z / reach);
        }

        public static bool HoldsOperatorPosition(BasisCameraPositionModifier modifier)
            => modifier == BasisCameraPositionModifier.FreeFly ||
               modifier == BasisCameraPositionModifier.AttachedToAnchor || modifier == BasisCameraPositionModifier.Custom;

        public static bool HoldsOperatorRotation(BasisCameraRotationModifier modifier)
            => modifier == BasisCameraRotationModifier.Hold || modifier == BasisCameraRotationModifier.Custom;

        /// <summary>
        /// Stands the camera where the fitted slots' numbers say, in the frame it sits in: the anchor's while it rides one, else the world's.
        /// </summary>
        public static void Place(BasisCameraModifierStack stack, BasisCameraModifierState state, Vector3 framePosition, Quaternion frameRotation, bool position, bool rotation)
        {
            if (position && stack.positionModifier == BasisCameraPositionModifier.AttachedToAnchor)
            {
                state.Position = framePosition + frameRotation * stack.placement.anchorOffset;
                state.PreviousPosition = state.Position;
            }
            else if (position && stack.positionModifier == BasisCameraPositionModifier.Custom)
            {
                state.Position = stack.placement.position;
                state.PreviousPosition = state.Position;
            }
            if (rotation && stack.rotationModifier == BasisCameraRotationModifier.Custom)
            {
                state.Rotation = frameRotation * Quaternion.Euler(stack.placement.rotation);
            }
        }

        /// <summary>Reads the numbers back from where the solve left the camera, so flying or carrying it moves them too.</summary>
        public static void ReadPlacement(BasisCameraModifierStack stack, BasisCameraModifierState state, Vector3 framePosition, Quaternion frameRotation)
        {
            if (stack.positionModifier == BasisCameraPositionModifier.AttachedToAnchor)
            {
                KeepUnlessMoved(ref stack.placement.anchorOffset, Quaternion.Inverse(frameRotation) * (state.Position - framePosition));
            }
            else if (stack.positionModifier == BasisCameraPositionModifier.Custom)
            {
                KeepUnlessMoved(ref stack.placement.position, state.Position);
            }
            if (stack.rotationModifier != BasisCameraRotationModifier.Custom)
            {
                return;
            }
            Quaternion local = Quaternion.Inverse(frameRotation) * state.Rotation;
            if (Quaternion.Angle(local, Quaternion.Euler(stack.placement.rotation)) > PlacementAngleTolerance)
            {
                Vector3 euler = local.eulerAngles;
                stack.placement.rotation = new Vector3(Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));
            }
        }

        private const float PlacementTolerance = 0.001f;
        private const float PlacementAngleTolerance = 0.1f;

        private static void KeepUnlessMoved(ref Vector3 kept, Vector3 now)
        {
            if ((kept - now).sqrMagnitude > PlacementTolerance * PlacementTolerance)
            {
                kept = now;
            }
        }

        private static Vector3 ApplyOperatorPosition(BasisCameraModifierState state, in BasisCameraSolveContext context, bool holdsOperatorPosition, bool easesIn, float deltaTime)
        {
            Vector3 basePosition = state.Position;
            Vector3 move = context.OperatorMove;
            if (holdsOperatorPosition)
            {
                state.Position += move;
                state.OperatorOffset = Vector3.zero;
                return state.Position;
            }
            if (move != Vector3.zero)
            {
                state.OperatorOffset += move;
                state.OperatorOffsetVelocity = Vector3.zero;
            }
            else if (state.OperatorIdle >= context.OperatorReturnDelay)
            {
                if (easesIn)
                {
                    state.OperatorOffset = -BasisCameraGlide.Ease(-state.OperatorOffset, ref state.OperatorOffsetVelocity, Vector3.zero,
                        new Vector3(OperatorReleaseDamping, OperatorReleaseDamping, OperatorReleaseDamping), 1f, deltaTime);
                    if (state.OperatorOffset.sqrMagnitude < 1e-8f)
                    {
                        state.OperatorOffset = state.OperatorOffsetVelocity = Vector3.zero;
                    }
                }
                else
                {
                    state.OperatorOffset = BasisCameraDamping.Approach(state.OperatorOffset, Vector3.zero, OperatorReleaseDamping, deltaTime);
                }
            }
            state.Position = basePosition + state.OperatorOffset;
            return basePosition;
        }

        private static Quaternion ApplyOperatorRotation(BasisCameraModifierStack stack, BasisCameraModifierState state, in BasisCameraSolveContext context, float deltaTime)
        {
            float yaw = context.OperatorYaw, pitch = context.OperatorPitch;
            bool steering = yaw != 0f || pitch != 0f;
            if (HoldsOperatorRotation(stack.rotationModifier))
            {
                state.OperatorYawOffset = 0f;
                state.OperatorPitchOffset = 0f;
                if (steering)
                {
                    state.Rotation = Steer(state.Rotation, yaw, pitch, 1f - BasisCameraDamping.Fraction(OperatorLevelDamping, deltaTime));
                }
                return state.Rotation;
            }
            float basePitch = PitchDegrees(state.Rotation);
            if (context.IsHeld)
            {
                // The hand turns it as far as it may: the offsets are what is between the aim and the hand.
                yaw = HeadingDegrees(context.HeldRotation) - HeadingDegrees(state.Rotation) - state.OperatorYawOffset;
                pitch = PitchDegrees(context.HeldRotation) - basePitch - state.OperatorPitchOffset;
                steering = true;
            }
            bool easesIn = stack.turn.style != BasisCameraMoveStyle.Simple;
            bool returns = !steering && state.OperatorIdle >= context.OperatorReturnDelay;
            if (steering && stack.PansAcross)
            {
                state.OperatorYawOffset = BasisCameraDamping.NormalizeAngle(state.OperatorYawOffset + yaw);
                state.OperatorYawVelocity = 0f;
            }
            else if (returns || !stack.PansAcross)
            {
                state.OperatorYawOffset = Release(state.OperatorYawOffset, ref state.OperatorYawVelocity, easesIn, deltaTime);
            }
            if (steering && stack.PansUpAndDown)
            {
                state.OperatorPitchOffset += pitch;
                state.OperatorPitchVelocity = 0f;
            }
            else if (returns || !stack.PansUpAndDown)
            {
                state.OperatorPitchOffset = Release(state.OperatorPitchOffset, ref state.OperatorPitchVelocity, easesIn, deltaTime);
            }
            state.OperatorPitchOffset = Mathf.Clamp(state.OperatorPitchOffset, -OperatorMaxPitch - basePitch, OperatorMaxPitch - basePitch);
            if (state.OperatorYawOffset == 0f && state.OperatorPitchOffset == 0f)
            {
                return state.Rotation;
            }
            return BasisCameraDamping.Yaw(state.OperatorYawOffset) * state.Rotation * BasisCameraDamping.Pitch(state.OperatorPitchOffset);
        }

        /// <summary>One frame of taking back what the operator turned.</summary>
        private static float Release(float offset, ref float velocity, bool easesIn, float deltaTime)
        {
            if (!easesIn)
            {
                velocity = 0f;
                return BasisCameraDamping.Approach(offset, 0f, OperatorReleaseDamping, deltaTime);
            }
            offset = -BasisCameraGlide.Ease(-offset, ref velocity, 0f, BasisCameraGlide.Rate(OperatorReleaseDamping), 1f, deltaTime);
            if (Mathf.Abs(offset) >= 1e-3f)
            {
                return offset;
            }
            velocity = 0f;
            return 0f;
        }

        private static float HeadingDegrees(Quaternion rotation)
        {
            Vector3 forward = rotation * Vector3.forward;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        public static float PitchDegrees(Quaternion rotation)
        {
            Vector3 forward = rotation * Vector3.forward;
            return Mathf.Asin(Mathf.Clamp(-forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        public static Quaternion Steer(Quaternion rotation, float yawDelta, float pitchDelta, float rollRetained)
        {
            float heading = BasisCameraAnchorMath.YawDegrees(rotation);
            float pitch = PitchDegrees(rotation);
            Quaternion twist = BasisCameraDamping.Conjugate(BasisCameraDamping.Yaw(heading) * BasisCameraDamping.Pitch(pitch)) * rotation;
            float roll = BasisCameraDamping.NormalizeAngle(2f * Mathf.Atan2(twist.z, twist.w) * Mathf.Rad2Deg) * rollRetained;
            pitch = Mathf.Clamp(pitch + pitchDelta, -OperatorMaxPitch, OperatorMaxPitch);
            return BasisCameraDamping.Yaw(heading + yawDelta) * BasisCameraDamping.Pitch(pitch) * BasisCameraDamping.Roll(roll);
        }

        /// <summary>Seconds the lead takes to be where their speed puts it.</summary>
        private const float LeadTime = 1.6f;

        /// <summary>Seconds Look Ahead and Steady Subject take to come and go when they are switched.</summary>
        private const float FadeTime = 0.6f;

        private static void Fade(ref float share, ref float velocity, bool on, bool filming, float deltaTime)
        {
            float to = on ? 1f : 0f;
            if (filming && share != to)
            {
                float left = BasisCameraGlide.Ease(to - share, ref velocity, 0f, BasisCameraGlide.Rate(FadeTime), 1f, deltaTime);
                if (Mathf.Abs(left) > 1e-3f)
                {
                    share = Mathf.Clamp01(to - left);
                    return;
                }
            }
            share = to;
            velocity = 0f;
        }

        /// <summary>
        /// Corrects the subject toward a settled version of themselves and moves the aim point by the
        /// same amount, so where the camera stands and where it points stay the same distance apart.
        /// Filtering the two separately lets them disagree, which reads as the shot drifting off the
        /// subject as they move.
        /// </summary>
        private static void SteadySubject(BasisCameraModifierStack stack, BasisCameraModifierState state,
            ref Vector3 anchor, ref Vector3 lookPoint, float scale, float deltaTime)
        {
            Vector3 raw = anchor;

            if (!state.HasSteadyAnchor)
            {
                state.SteadyAnchor = raw;
                state.SteadySource = raw;
                state.HasSteadyAnchor = true;
                return;
            }

            Vector3 held = state.SteadyAnchor;
            float smoothing = Mathf.Max(0f, stack.steady.smoothing);

            Vector3 lag = state.SteadySource - held;
            BasisCameraLag.Step(ref lag, lag, raw - state.SteadySource, new Vector3(smoothing, smoothing, smoothing), float.PositiveInfinity, deltaTime);
            state.SteadySource = raw;
            held.x = raw.x - lag.x;
            held.z = raw.z - lag.z;

            // The dead zone follows only the part of the movement that leaves it, so a subject who
            // jumps and lands back where they started never moves the shot at all.
            float deadZone = Mathf.Max(0f, stack.steady.verticalDeadZone) * scale;
            float verticalError = raw.y - held.y;
            if (Mathf.Abs(verticalError) > deadZone)
            {
                float target = raw.y - Mathf.Sign(verticalError) * deadZone;
                held.y = BasisCameraDamping.Approach(held.y, target, smoothing, deltaTime);
            }

            state.SteadyAnchor = held;

            Vector3 correction = -BasisCameraLag.Shorten(raw - held,
                BasisCameraLag.Limit(0f, scale, smoothing, float.PositiveInfinity) + deadZone / 0.8f);
            correction *= state.SteadyShare;
            anchor += correction;
            lookPoint += correction;
        }

        /// <summary>Metres at default scale from the feet of a person to their eyes.</summary>
        private const float KeepOutHeight = 1.6f;
        /// <summary>Metres at default scale above the feet the zone does not push the camera below.</summary>
        private const float KeepOutFloor = 0.1f;
        /// <summary>Degrees per second the camera goes round the zone when its place has crossed to the other side.</summary>
        private const float KeepOutTurnSpeed = 240f;

        /// <summary>
        /// Where the camera stands with the zone round the subject left free: on its edge while its place is inside. A place that
        /// goes through the middle has its way out on the other side at once, so the camera goes round there instead of jumping.
        /// </summary>
        private static Vector3 StayOut(BasisCameraModifierStack stack, BasisCameraModifierState state, in BasisCameraSubject subject, float scale, float deltaTime)
        {
            Vector3 place = state.Position;
            float radius = stack.follow.keepOutDistance * scale;

            Vector3 center = subject.AnchorPos;
            if (stack.subject.modifier != BasisCameraSubjectModifier.FixedPoint)
            {
                float height = KeepOutHeight * scale;
                center = subject.GroundPos;
                center.y += stack.follow.keepOut == BasisCameraKeepOut.Capsule ? Mathf.Clamp(place.y - center.y, 0f, height) : height * 0.5f;
            }

            Vector3 away = place - center;
            float distance = away.magnitude;
            if (distance >= radius && !state.IsKeptOut)
            {
                return place;
            }

            float flat = new Vector2(away.x, away.z).magnitude;
            Vector3 side = subject.Yaw * Vector3.forward;
            float yaw = flat > 1e-3f ? Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg
                : state.IsKeptOut ? state.KeepOutYaw : Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg;
            float pitch = distance > 1e-3f ? Mathf.Atan2(away.y, flat) * Mathf.Rad2Deg : 0f;

            bool arrived = true;
            if (state.IsKeptOut)
            {
                float most = KeepOutTurnSpeed * deltaTime;
                float yawLeft = Mathf.DeltaAngle(state.KeepOutYaw, yaw), pitchLeft = pitch - state.KeepOutPitch;
                arrived = Mathf.Abs(yawLeft) <= most && Mathf.Abs(pitchLeft) <= most;
                yaw = state.KeepOutYaw + Mathf.Clamp(yawLeft, -most, most);
                pitch = state.KeepOutPitch + Mathf.Clamp(pitchLeft, -most, most);
            }
            state.KeepOutYaw = BasisCameraDamping.NormalizeAngle(yaw);
            state.KeepOutPitch = pitch;
            state.IsKeptOut = distance < radius || !arrived;
            if (!state.IsKeptOut)
            {
                return place;
            }

            float reach = Mathf.Max(distance, radius);
            float up = Mathf.Sin(pitch * Mathf.Deg2Rad) * reach;
            // Not into the ground: as low as the place itself at most, and further out for it.
            up = Mathf.Max(up, Mathf.Min(place.y, subject.GroundPos.y + KeepOutFloor * scale) - center.y);
            float outward = Mathf.Sqrt(Mathf.Max(0f, reach * reach - up * up));
            return center + new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad) * outward, up, Mathf.Cos(yaw * Mathf.Deg2Rad) * outward);
        }

        /// <summary>
        /// Stops the camera short of anything solid on the path it took this frame. Nothing is eased:
        /// arriving late at a wall is still arriving at it, and the modifier that produced the
        /// movement is the one that owns how smoothly it happens.
        /// </summary>
        private static Vector3 SolveCollision(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context)
        {
            if (context.SweepProbe == null || !state.HasPreviousPosition)
            {
                return state.Position;
            }

            Vector3 from = state.PreviousPosition;
            Vector3 delta = state.Position - from;
            float distance = delta.magnitude;
            if (distance <= 1e-4f)
            {
                return state.Position;
            }

            Vector3 direction = delta / distance;
            float radius = Mathf.Max(0.01f, stack.collision.radius);
            if (!context.SweepProbe(from, direction, distance, radius, out float freeDistance))
            {
                return state.Position;
            }

            // A sweep that begins already overlapping reports nothing free. Honouring that would pin
            // the camera wherever it was standing when the geometry arrived around it, with no
            // movement able to earn its way back out.
            if (freeDistance <= 1e-4f)
            {
                return state.Position;
            }

            float allowed = Mathf.Clamp(freeDistance - stack.collision.padding, 0f, distance);
            return from + direction * allowed;
        }

        /// <summary>
        /// Holds the subject at the size the shot had when the effect was fitted, letting the field
        /// of view make up whatever the camera's own travel changed.
        /// </summary>
        private static float SolveDollyZoom(BasisCameraModifierStack stack, BasisCameraModifierState state,
            Vector3 lookPoint, float fov)
        {
            float distance = Vector3.Distance(state.Position, lookPoint);
            if (distance <= 1e-3f)
            {
                return state.Fov;
            }

            if (!state.HasDollyZoomReference)
            {
                state.DollyZoomReference = distance * Mathf.Tan(Mathf.Clamp(fov, 1f, 179f) * 0.5f * Mathf.Deg2Rad);
                state.HasDollyZoomReference = true;
            }

            if (state.DollyZoomReference <= 1e-5f)
            {
                return fov;
            }

            float held = 2f * Mathf.Atan(state.DollyZoomReference / distance) * Mathf.Rad2Deg;
            return Mathf.Clamp(held, stack.dollyZoom.minFov, Mathf.Max(stack.dollyZoom.minFov, stack.dollyZoom.maxFov));
        }

        /// <summary>
        /// Springs the finished aim toward where the stack pointed it, under-damped so a fast move
        /// carries past the mark.
        /// </summary>
        private static Quaternion ApplyRigWeight(BasisCameraModifierStack stack, BasisCameraModifierState state,
            Quaternion target, float deltaTime)
        {
            if (!state.HasRigWeight)
            {
                state.RigWeightRotation = target;
                state.RigWeightVelocity = Vector3.zero;
                state.HasRigWeight = true;
                return target;
            }

            if (deltaTime <= 1e-5f)
            {
                return state.RigWeightRotation;
            }

            Quaternion error = target * BasisCameraDamping.Conjugate(state.RigWeightRotation);
            error.ToAngleAxis(out float angle, out Vector3 axis);
            angle = BasisCameraDamping.NormalizeAngle(angle);

            if (float.IsNaN(angle) || axis.sqrMagnitude < 1e-8f || Mathf.Abs(angle) < 1e-4f)
            {
                state.RigWeightVelocity = Vector3.zero;
                state.RigWeightRotation = target;
                return target;
            }

            // Past a certain distance this is no longer a move being followed, it is a cut. Springing
            // across it would swing the camera through everything in between.
            if (Mathf.Abs(angle) > RigWeightSnapAngle)
            {
                state.RigWeightVelocity = Vector3.zero;
                state.RigWeightRotation = target;
                return target;
            }

            Vector3 displacement = axis.normalized * angle;

            float omega = 2f * Mathf.PI * Mathf.Max(0.2f, stack.rigWeight.responsiveness);
            float damping = BasisCameraGlide.Damping(stack.rigWeight.bounce);

            Vector3 velocity = state.RigWeightVelocity;
            Vector3 remaining = new Vector3(
                BasisCameraGlide.Ease(displacement.x, ref velocity.x, 0f, omega, damping, deltaTime),
                BasisCameraGlide.Ease(displacement.y, ref velocity.y, 0f, omega, damping, deltaTime),
                BasisCameraGlide.Ease(displacement.z, ref velocity.z, 0f, omega, damping, deltaTime));
            state.RigWeightVelocity = velocity;

            Vector3 applied = displacement - remaining;
            if (applied.sqrMagnitude > 1e-10f)
            {
                state.RigWeightRotation = Quaternion.AngleAxis(applied.magnitude, applied.normalized) * state.RigWeightRotation;
            }
            return state.RigWeightRotation;
        }

        /// <summary>Beyond this the aim has cut rather than moved, and the spring is snapped instead.</summary>
        public const float RigWeightSnapAngle = 90f;

        /// <summary>Metres at default scale: whoever passes the camera nearer than this has gone through it.</summary>
        private const float WalkedThrough = 0.25f;

        private static void SolvePosition(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, in BasisCameraSubject subject, Vector3 anchor, Vector3 moved, float scale,
            float deltaTime, float easeTime)
        {
            bool followed = state.HasFollowFrame;
            state.HasFollowFrame = false;
            if (stack.positionModifier != BasisCameraPositionModifier.FollowSubject)
            {
                state.DistanceHeld = Vector3.zero;
                state.Turned = 0f;
            }
            if (HoldsOperatorPosition(stack.positionModifier))
            {
                state.ResetSubjectHistory();
                return;
            }

            bool needsSubject = BasisCameraModifiers.NeedsSubject(stack.positionModifier);
            if (needsSubject && !subject.Valid)
            {
                state.ResetPlaceGlide();
                state.ResetSubjectHistory();
                return;
            }

            switch (stack.positionModifier)
            {
                case BasisCameraPositionModifier.FollowSubject:
                {
                    if (stack.follow.moveStyle != BasisCameraMoveStyle.Simple)
                    {
                        Vector3 steps = HoldSteps(state, moved, stack.follow.positionOffset.magnitude * scale, scale, easeTime);
                        moved += state.StepsHeld - steps;
                        state.StepsHeld = steps;
                        anchor -= steps;
                    }
                    else
                    {
                        state.ResetSteps();
                    }

                    OrbitOn(stack, state, context, anchor - moved, deltaTime);

                    float closeIn = MeasureLateralCloseIn(stack, state, subject, anchor, deltaTime);
                    Vector3 offset = CloseSide(stack.follow.positionOffset, closeIn, stack.follow.distanceChange);

                    Quaternion frame = stack.follow.bindingMode switch
                    {
                        BasisCameraBindingMode.SubjectYaw => SmoothTurn(state, subject.Yaw, TurnDamping, stack.follow.moveStyle != BasisCameraMoveStyle.Simple, deltaTime),
                        BasisCameraBindingMode.FaceSubject => FaceTurn(state, stack.follow, subject.Yaw, deltaTime),
                        _ => ResolveBindingFrame(stack.follow.bindingMode, subject, state.Position, anchor, offset),
                    };
                    frame = SwingAround(state, frame, stack.follow.bindingMode, stack.follow.direction, deltaTime);
                    if (stack.follow.bindingMode == BasisCameraBindingMode.SimpleFollow)
                    {
                        state.HasTurnFrame = false;
                    }
                    else
                    {
                        state.HasTurnFrame &= !subject.Shifted;
                        frame = TurnAround(stack, state, frame, offset * scale, anchor - moved, scale, easeTime);
                    }
                    Vector3 target = anchor + frame * (offset * scale);
                    if (followed)
                    {
                        state.OperatorOffset = frame * BasisCameraDamping.Conjugate(state.FollowFrame) * state.OperatorOffset;
                    }
                    state.FollowAnchor = anchor;
                    state.FollowFrame = frame;
                    state.FollowScale = scale;
                    state.FollowCloseIn = closeIn;
                    state.HasFollowFrame = true;

                    Follow(state, stack.follow, target, anchor, moved, frame, scale, easeTime);
                    break;
                }

                case BasisCameraPositionModifier.DollyTrack:
                {
                    IReadOnlyList<Vector3> points = context.DollyPoints;
                    if (points == null || points.Count == 0)
                    {
                        state.ResetSubjectHistory();
                        return;
                    }

                    float maxPosition = BasisCameraSpline.MaxPosition(points.Count, context.DollyLooped);
                    float target;

                    switch (stack.dolly.mode)
                    {
                        case BasisCameraDollyMode.FollowSubject:
                            target = subject.Valid
                                ? BasisCameraSpline.FindClosestPosition(points, anchor, context.DollyLooped)
                                : state.DollyPosition;
                            break;

                        case BasisCameraDollyMode.Play:
                        {
                            if (!stack.dolly.playing)
                            {
                                target = state.DollyPosition;
                                break;
                            }

                            float length = BasisCameraSpline.ApproximateLength(points, context.DollyLooped);
                            float perMetre = length > 1e-4f ? maxPosition / length : 0f;
                            float normalized = maxPosition > 1e-4f ? state.DollyPosition / maxPosition : 0f;
                            float envelope = BasisCameraDollySpeed.Weight(stack.dolly, normalized, context.DollyLooped);
                            target = state.DollyPosition + stack.dolly.speed * envelope * perMetre * deltaTime;

                            // An open track has two ends and the move is over when it reaches one.
                            // A looped one never is, so it is left to wrap.
                            if (!context.DollyLooped && (target >= maxPosition || target <= 0f))
                            {
                                target = Mathf.Clamp(target, 0f, maxPosition);
                                state.DollyCompleted = true;
                            }
                            break;
                        }

                        default:
                            target = stack.dolly.position;
                            break;
                    }

                    if (stack.dolly.mode == BasisCameraDollyMode.FollowSubject && subject.Valid)
                    {
                        FollowAlongTrack(stack, state, points, context.DollyLooped, target, anchor, moved, scale, easeTime);
                    }
                    else
                    {
                        state.HasTrackTarget = false;
                        state.TrackLag = Vector3.zero;
                        state.DollyPosition = DampDollyPosition(state.DollyPosition, target, points.Count,
                            context.DollyLooped, stack.dolly.damping, deltaTime);
                    }

                    Vector3 onTrack = BasisCameraSpline.Evaluate(points, state.DollyPosition, context.DollyLooped);
                    if (stack.dolly.offset.sqrMagnitude > 1e-8f)
                    {
                        Vector3 tangent = BasisCameraSpline.EvaluateTangent(points, state.DollyPosition, context.DollyLooped);
                        onTrack += Quaternion.LookRotation(tangent, Vector3.up) * (stack.dolly.offset * scale);
                    }

                    state.Position = onTrack;
                    state.ResetSubjectHistory();
                    break;
                }
            }
        }

        /// <summary>Metres that a body goes to and fro while it steps or shifts its weight, no more of it than a share of the distance, how fast what is held of that is let go of, and how quickly a walk is known as one.</summary>
        private const float StepReach = 0.04f, StepShare = 0.025f, StepRelease = 0.6f, StepOverflow = 4f, WalkSmoothing = 4f, WayTurning = 1f, WalkSlow = 0.08f, WalkSure = 0.3f;

        /// <summary>
        /// What a body does while it steps, held back from the place of the camera. Holding the distance would pass it on in full. The way they
        /// are walking goes through as it is; what is across it, and all of it while they stand, is let go of slowly, and ever faster past the reach of a step.
        /// </summary>
        private static Vector3 HoldSteps(BasisCameraModifierState state, Vector3 moved, float distance, float scale, float deltaTime)
        {
            if (deltaTime <= 1e-5f)
            {
                return state.StepsHeld;
            }
            if (float.IsInfinity(deltaTime))
            {
                state.WalkVelocity = state.WalkWay = Vector3.zero;
                return Vector3.zero;
            }
            state.WalkVelocity += (moved / deltaTime - state.WalkVelocity) * (1f - Mathf.Exp(-WalkSmoothing * deltaTime));
            // To and fro is one way, or every turning round would count as stepping aside.
            Vector3 along = Vector3.Dot(state.WalkVelocity, state.WalkWay) < 0f ? -state.WalkVelocity : state.WalkVelocity;
            state.WalkWay += (along - state.WalkWay) * (1f - Mathf.Exp(-WayTurning * deltaTime));
            float speed = state.WalkWay.magnitude;
            Vector3 across = moved;
            if (speed > WalkSlow * scale)
            {
                Vector3 way = state.WalkWay / speed;
                across -= way * (Vector3.Dot(moved, way) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WalkSlow * scale, WalkSure * scale, speed)));
            }
            Vector3 held = (state.StepsHeld + across) * Mathf.Exp(-StepRelease * deltaTime);
            float past = held.magnitude / Mathf.Max(1e-3f, Mathf.Min(StepReach * scale, StepShare * distance));
            return held / Mathf.Sqrt(1f + 2f * StepOverflow * past * past * deltaTime);
        }

        /// <summary>
        /// How far the side offset is pulled in by the subject strafing, in 0..1. Standing still
        /// leaves the authored offset untouched, so the damping eases the camera back out when they
        /// stop. Also carries the strafe history forward, so it runs once per frame.
        /// </summary>
        private static float MeasureLateralCloseIn(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSubject subject, Vector3 anchor, float deltaTime)
        {
            float closeIn = 0f;

            if (stack.follow.lateralTracking > 0f && state.HasLastAnchor && deltaTime > 1e-5f)
            {
                Vector3 sideAxis = subject.Yaw * Vector3.right;
                float lateralSpeed = Vector3.Dot(anchor - state.LastAnchor - subject.Panned, sideAxis) / deltaTime;

                state.SmoothedLateralSpeed = Mathf.Lerp(state.SmoothedLateralSpeed, lateralSpeed,
                    1f - Mathf.Exp(-LateralTrackingSpeedSmoothing * deltaTime));

                float scale = subject.Scale > 1e-4f ? subject.Scale : 1f;
                float referenceSpeed = LateralTrackingReferenceSpeed * scale;
                closeIn = stack.follow.lateralTracking * Mathf.Clamp01(Mathf.Abs(state.SmoothedLateralSpeed) / referenceSpeed);
            }
            else
            {
                state.SmoothedLateralSpeed = 0f;
            }

            state.LastAnchor = anchor;
            state.HasLastAnchor = true;
            return closeIn;
        }

        public static float YawDegrees(Quaternion yaw) => BasisCameraDamping.NormalizeAngle(2f * Mathf.Atan2(yaw.y, yaw.w) * Mathf.Rad2Deg);

        /// <summary>
        /// Takes the camera round the subject by <see cref="BasisCameraFollowSettings.orbitSpeed"/>. All that is remembered about its place goes
        /// round with it, so nothing eases after the turn and the distance and the height stay as they are. It waits while somebody moves the camera.
        /// </summary>
        /// <param name="centre">Where the subject was when the camera was put where it is.</param>
        private static void OrbitOn(BasisCameraModifierStack stack, BasisCameraModifierState state, in BasisCameraSolveContext context, Vector3 centre, float deltaTime)
        {
            float speed = stack.follow.orbitSpeed;
            if (speed == 0f)
            {
                // Taken from it by something else than its slider, which keeps the angle: back to the one that is set.
                state.Direction = BasisCameraDamping.NormalizeAngle(state.Direction + state.Turned);
                state.Turned = 0f;
                return;
            }
            if (context.OperatorMove != Vector3.zero)
            {
                return;
            }
            float step = speed * deltaTime;
            Quaternion turn = BasisCameraDamping.Yaw(step);
            state.Position = centre + turn * (state.Position - centre);
            state.CameraLag = turn * state.CameraLag;
            state.DistanceHeld = turn * state.DistanceHeld;
            state.Trail = turn * state.Trail;
            state.TurnFrameYaw += step;
            state.CameraLagVelocity = turn * state.CameraLagVelocity;
            state.PlaceVelocity = turn * state.PlaceVelocity;
            state.SteadyPlace = centre + turn * (state.SteadyPlace - centre);
            // Keep Current Side reads its side from where the camera is.
            state.Turned = stack.follow.bindingMode == BasisCameraBindingMode.SimpleFollow ? 0f : BasisCameraDamping.NormalizeAngle(state.Turned + step);
            TurnAimWith(stack, state, turn);
        }

        /// <summary>The camera went round the subject by itself: its aim goes round with it, and only what the subject does is lagged after.</summary>
        private static void TurnAimWith(BasisCameraModifierStack stack, BasisCameraModifierState state, Quaternion turn)
        {
            if (stack.rotationModifier == BasisCameraRotationModifier.LookAtSubject)
            {
                state.Rotation = turn * state.Rotation;
                state.AimSight = turn * state.AimSight;
                state.SteadyAim = turn * state.SteadyAim;
                state.AimDirection = turn * state.AimDirection;
            }
        }

        /// <summary>The camera stays at the angle Orbit Speed has taken it to, which is the angle that is set from now on.</summary>
        public static void StopOrbit(BasisCameraModifierStack stack, BasisCameraModifierState state)
        {
            stack.follow.direction = BasisCameraDamping.NormalizeAngle(stack.follow.direction + state.Turned);
            state.Direction = BasisCameraDamping.NormalizeAngle(state.Direction + state.Turned);
            state.Turned = 0f;
            stack.follow.orbitSpeed = 0f;
        }

        /// <summary>
        /// Swings a binding frame round to the picked angle. The angle itself is eased, so a big change of it carries the camera
        /// around the subject rather than straight through them.
        /// </summary>
        private static Quaternion SwingAround(BasisCameraModifierState state, Quaternion frame, BasisCameraBindingMode mode, float direction, float deltaTime)
        {
            if (!state.HasDirection)
            {
                state.Direction = direction;
                state.HasDirection = true;
            }
            state.Direction = BasisCameraOrbital.DampHeading(state.Direction, direction, DirectionDamping, deltaTime);
            return mode == BasisCameraBindingMode.SimpleFollow || (state.Direction == 0f && state.Turned == 0f) ? frame : frame * BasisCameraDamping.Yaw(state.Direction + state.Turned);
        }

        /// <summary>Degrees the body turns either way while it walks, and how much of what is left of such a turn is followed per second.</summary>
        private const float StepSway = 10f, StepSwayRate = 1.1f;

        private static Quaternion SmoothTurn(BasisCameraModifierState state, Quaternion subjectYaw, float dampTime, bool easesIn, float deltaTime)
        {
            float target = YawDegrees(subjectYaw);
            if (!state.HasTurnYaw)
            {
                state.TurnYaw = state.TurnTarget = target;
                state.TurnVelocity = 0f;
                state.HasTurnYaw = true;
            }
            if (easesIn)
            {
                // Hips and shoulders turn to and fro with every step, which is no reason to go round them.
                float gap = BasisCameraDamping.NormalizeAngle(target - state.TurnTarget);
                target = BasisCameraDamping.NormalizeAngle(target - Mathf.Clamp(gap, -StepSway, StepSway) * Mathf.Exp(-StepSwayRate * deltaTime));
                state.TurnYaw = TurnTo(state.TurnYaw, state.TurnTarget, target, ref state.TurnVelocity, dampTime, deltaTime);
                state.TurnTarget = target;
                return BasisCameraDamping.Yaw(state.TurnYaw);
            }
            state.TurnTarget = target;
            state.TurnVelocity = 0f;
            float residual = BasisCameraDamping.NormalizeAngle(target - state.TurnYaw);
            state.TurnYaw = Mathf.Abs(residual) <= TurnSettledDegrees ? target : BasisCameraDamping.NormalizeAngle(state.TurnYaw + BasisCameraDamping.Damp(residual, dampTime, deltaTime));
            return BasisCameraDamping.Yaw(state.TurnYaw);
        }

        /// <summary>A heading on its way after one that moved from <paramref name="before"/> to <paramref name="target"/> in this frame.</summary>
        private static float TurnTo(float yaw, float before, float target, ref float velocity, float dampTime, float deltaTime)
        {
            float left = BasisCameraGlide.Ease(BasisCameraDamping.NormalizeAngle(before - yaw), ref velocity, BasisCameraDamping.NormalizeAngle(target - before),
                BasisCameraGlide.Rate(dampTime), 1f, deltaTime);
            if (Mathf.Abs(left) <= TurnSettledDegrees && Mathf.Abs(velocity) <= TurnSettledDegrees)
            {
                velocity = 0f;
                return target;
            }
            return BasisCameraDamping.NormalizeAngle(target - left);
        }

        private static Quaternion FaceTurn(BasisCameraModifierState state, in BasisCameraFollowSettings follow, Quaternion subjectYaw, float deltaTime)
        {
            float subject = YawDegrees(subjectYaw);
            if (!state.HasFaceYaw)
            {
                state.FaceYaw = subject;
                state.FaceTarget = subject;
                state.FaceOutside = 0f;
                state.FaceVelocity = 0f;
                state.FaceFollowing = false;
                state.HasFaceYaw = true;
            }
            float before = state.FaceTarget;
            if (state.FaceFollowing)
            {
                state.FaceTarget = subject;
                // They may have turned back past the camera between two frames.
                float gap = BasisCameraDamping.NormalizeAngle(subject - state.FaceYaw), gapBefore = BasisCameraDamping.NormalizeAngle(before - state.FaceYaw);
                bool passed = gap * gapBefore < 0f && Mathf.Abs(gap - gapBefore) < 180f;
                if (passed || Mathf.Abs(gap) <= FaceCaughtUpDegrees)
                {
                    state.FaceFollowing = false;
                    state.FaceOutside = 0f;
                }
            }
            else if (Mathf.Abs(BasisCameraDamping.NormalizeAngle(subject - state.FaceTarget)) > follow.faceDeadZone)
            {
                state.FaceOutside += deltaTime;
                if (state.FaceOutside >= follow.faceDelay)
                {
                    state.FaceFollowing = true;
                    state.FaceTarget = subject;
                    before = subject;
                }
            }
            else
            {
                state.FaceOutside = 0f;
            }
            if (follow.moveStyle != BasisCameraMoveStyle.Simple)
            {
                state.FaceYaw = TurnTo(state.FaceYaw, before, state.FaceTarget, ref state.FaceVelocity, follow.faceSmoothing, deltaTime);
                return BasisCameraDamping.Yaw(state.FaceYaw);
            }
            state.FaceVelocity = 0f;
            float residual = BasisCameraDamping.NormalizeAngle(state.FaceTarget - state.FaceYaw);
            state.FaceYaw = Mathf.Abs(residual) <= TurnSettledDegrees ? state.FaceTarget : BasisCameraDamping.NormalizeAngle(state.FaceYaw + BasisCameraDamping.Damp(residual, follow.faceSmoothing, deltaTime));
            return BasisCameraDamping.Yaw(state.FaceYaw);
        }

        /// <summary>
        /// Takes the camera round the subject after the frame has turned, as late as it moves sideways. Easing its place instead
        /// would cut the corner, which passes nearer to the subject.
        /// </summary>
        /// <param name="centre">Where the subject was when the camera was put where it is.</param>
        private static Quaternion TurnAround(BasisCameraModifierStack stack, BasisCameraModifierState state, Quaternion frame, Vector3 offset, Vector3 centre, float scale, float deltaTime)
        {
            ref BasisCameraFollowSettings follow = ref stack.follow;
            float yaw = YawDegrees(frame);
            float turned = state.HasTurnFrame ? BasisCameraDamping.NormalizeAngle(yaw - state.TurnFrameYaw) : 0f;
            state.TurnFrameYaw = yaw;
            if (follow.moveStyle == BasisCameraMoveStyle.Steady && state.HasSteadyPlace && !state.PlaceMoving)
            {
                // It rests until its place has gone too far, whichever way that went, and then sets off round them.
                if (state.HasTurnFrame)
                {
                    // The last of the way round is eased as any other way, at the speed it was going.
                    Vector3 way = state.Position - centre;
                    state.PlaceVelocity += new Vector3(way.z, 0f, -way.x) * (state.TurnBehindVelocity * Mathf.Deg2Rad);
                    state.SteadyPlace = centre + BasisCameraDamping.Yaw(state.TurnFrameYaw) * offset;
                    if (stack.rotationModifier == BasisCameraRotationModifier.LookAtSubject && stack.turn.style != BasisCameraMoveStyle.Simple)
                    {
                        Vector3 up = BasisCameraDamping.Conjugate(state.Rotation) * Vector3.up;
                        state.AimVelocity += new Vector3(up.x, up.y, 0f) * state.TurnBehindVelocity;
                    }
                }
                state.HasTurnFrame = false;
                state.TurnBehind = state.TurnBehindVelocity = 0f;
                return frame;
            }
            if (!state.HasTurnFrame)
            {
                // Somebody else, or let go of: round them from the side it is on, or it would fly through them to get to the other.
                state.HasTurnFrame = true;
                Vector3 place = frame * offset, stands = state.Position + state.Trail - centre;
                bool cuts = Vector3.Distance(place, stands) > follow.teleportDistance * scale;
                state.TurnBehind = cuts ? 0f : BasisCameraDamping.NormalizeAngle(LevelYaw(place) - LevelYaw(stands));
                state.TurnBehindVelocity = 0f;
            }

            float before = state.TurnBehind;
            if (follow.moveStyle == BasisCameraMoveStyle.Simple)
            {
                state.TurnBehind = BasisCameraLag.Behind(before, turned, follow.damping.x, deltaTime);
                state.TurnBehindVelocity = 0f;
            }
            else
            {
                state.TurnBehind = BasisCameraGlide.Ease(before, ref state.TurnBehindVelocity, turned, BasisCameraGlide.Rate(follow.damping.x),
                    follow.moveStyle == BasisCameraMoveStyle.Weighted ? BasisCameraGlide.Damping(follow.bounce) : 1f, deltaTime);
            }

            Quaternion turn = BasisCameraDamping.Yaw(turned + before - state.TurnBehind);
            state.Position = centre + turn * (state.Position - centre);
            state.CameraLag = turn * state.CameraLag;
            state.DistanceHeld = turn * state.DistanceHeld;
            state.CameraLagVelocity = turn * state.CameraLagVelocity;
            state.PlaceVelocity = turn * state.PlaceVelocity;
            if (stack.turn.style != BasisCameraMoveStyle.Simple)
            {
                TurnAimWith(stack, state, turn);
            }
            return frame * BasisCameraDamping.Yaw(-state.TurnBehind);
        }

        /// <summary>Degrees a level direction points round the up axis, 0 for one that is straight up or down.</summary>
        private static float LevelYaw(Vector3 way) => way.x * way.x + way.z * way.z < 1e-6f ? 0f : Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;

        /// <summary>What is left of a movement that does not go round the subject: towards or away from them, and up or down.</summary>
        private static Vector3 AlongAndUp(Vector3 way, Vector3 offset)
        {
            offset.y = 0f;
            float length = offset.sqrMagnitude;
            return length < 1e-8f ? way : offset * (Vector3.Dot(way, offset) / length) + Vector3.up * way.y;
        }

        /// <summary>Eases onto the target, or snaps when the camera stands too far from where it should be. A fast subject does not count as far.</summary>
        private static void Follow(BasisCameraModifierState state, in BasisCameraFollowSettings follow, Vector3 target, Vector3 anchor, Vector3 moved,
            Quaternion frame, float scale, float deltaTime)
        {
            float snapDistance = follow.teleportDistance * scale;
            Vector3 stands = state.Position - state.DistanceHeld;
            if ((target - moved - stands).magnitude > snapDistance)
            {
                state.Position = target;
                state.CameraLag = state.DistanceHeld = state.Trail = Vector3.zero;
                state.ResetPlaceGlide();
                return;
            }
            if (follow.bindingMode == BasisCameraBindingMode.SimpleFollow)
            {
                // The offset has already turned to where the camera is, so going round the subject leaves nothing behind.
                Vector3 offset = target - anchor;
                moved = AlongAndUp(moved, offset);
                state.CameraLag = AlongAndUp(state.CameraLag, offset);
                state.CameraLagVelocity = AlongAndUp(state.CameraLagVelocity, offset);
            }

            float free = Mathf.Min(follow.freeDistance * scale, snapDistance * 0.5f);
            if (follow.moveStyle != BasisCameraMoveStyle.Steady)
            {
                state.HasSteadyPlace = false;
            }
            else
            {
                bool keeps = KeepsPlace(state, follow, target, free);
                // Neither takes on the subject's speed nor drops it from one frame to the next.
                moved = TakeOn(state, moved, !keeps, Vector3.Distance(target, anchor), deltaTime);
                if (keeps)
                {
                    state.SteadyPlace += moved;
                    target = state.SteadyPlace;
                }
            }

            Vector3 damping = follow.damping;
            Quaternion toFrame = BasisCameraDamping.Conjugate(frame);
            float slowest = Mathf.Max(damping.x, Mathf.Max(damping.y, damping.z));
            float limit = BasisCameraLag.Limit(Vector3.Distance(target, anchor), scale, slowest, snapDistance);
            // Held along the way from them to the camera as it is now: where that turned since, the rest is eased, not jumped.
            state.DistanceHeld = BasisCameraLag.HoldDistance(BasisCameraLag.Shorten(state.CameraLag, limit), target - anchor, follow.distanceChange);
            Vector3 behind = target - moved - (state.Position - state.DistanceHeld);
            Vector3 lag = toFrame * state.CameraLag, left;
            if (follow.moveStyle == BasisCameraMoveStyle.Simple)
            {
                left = BasisCameraLag.Step(ref lag, toFrame * behind, toFrame * moved, damping, limit, deltaTime);
                state.CameraLagVelocity = state.PlaceVelocity = Vector3.zero;
            }
            else
            {
                Vector3 lagVelocity = toFrame * state.CameraLagVelocity, velocity = toFrame * state.PlaceVelocity;
                left = BasisCameraGlide.Step(ref lag, ref lagVelocity, ref velocity, toFrame * behind, toFrame * moved, damping, limit,
                    follow.moveStyle == BasisCameraMoveStyle.Weighted ? BasisCameraGlide.Damping(follow.bounce) : 1f, deltaTime);
                state.CameraLagVelocity = frame * lagVelocity;
                state.PlaceVelocity = frame * velocity;
                float arrived = Mathf.Max(ArrivedMetres * scale, free * ArrivedShare);
                state.PlaceMoving &= left.magnitude + Mathf.Abs(state.TurnBehind) * Mathf.Deg2Rad * Vector3.Distance(target, anchor) > arrived;
            }
            state.CameraLag = frame * lag;
            Vector3 trail = BasisCameraLag.Shorten(state.CameraLag, limit);
            state.DistanceHeld = BasisCameraLag.HoldDistance(trail, target - anchor, follow.distanceChange);
            state.Trail = trail - state.DistanceHeld;
            state.Position = target - frame * left + state.DistanceHeld;
        }

        /// <summary>Seconds Steady takes to go with the subject after it has set off, and to stop after it has arrived.</summary>
        private const float TakeOnTime = 0.4f, TakeOnShare = 0.6f;

        /// <summary>The part of a frame's movement the camera goes along with. The rest of it is eased as any other distance.</summary>
        private static Vector3 TakeOn(BasisCameraModifierState state, Vector3 moved, bool goes, float distance, float deltaTime)
        {
            float to = goes ? 1f : 0f;
            // Somebody fast would be out of reach by then.
            float time = Mathf.Min(TakeOnTime, TakeOnShare * distance * deltaTime / Mathf.Max(1e-6f, moved.magnitude));
            state.PlaceShare = to - BasisCameraGlide.Ease(to - state.PlaceShare, ref state.PlaceShareVelocity, 0f, BasisCameraGlide.Rate(time), 1f, deltaTime);
            return moved * state.PlaceShare;
        }

        /// <summary>Steady has arrived this near its target, or within this share of the free area. The rest of the way it eases to a stop.</summary>
        private const float ArrivedMetres = 0.005f, ArrivedDegrees = 0.1f, ArrivedShare = 0.1f;

        /// <summary>Whether Steady leaves the camera where it is. While it does not, the place it keeps goes with the target.</summary>
        private static bool KeepsPlace(BasisCameraModifierState state, in BasisCameraFollowSettings follow, Vector3 target, float free)
        {
            // A place set by hand is gone to however near it is.
            bool set = state.SteadyPlaceOffset != follow.positionOffset || state.SteadyPlaceDirection != follow.direction;
            if (state.HasSteadyPlace && !state.PlaceMoving && !set && Vector3.Distance(target, state.SteadyPlace) <= free)
            {
                return true;
            }
            state.SteadyPlace = target;
            state.SteadyPlaceOffset = follow.positionOffset;
            state.SteadyPlaceDirection = follow.direction;
            state.HasSteadyPlace = true;
            state.PlaceMoving = true;
            return false;
        }

        /// <summary>
        /// The playhead after the subject along the track. No more of the way the nearest point went counts as the subject's speed
        /// than the subject itself moved: past the inside of a bend it leaps, and that is eased.
        /// </summary>
        private static void FollowAlongTrack(BasisCameraModifierStack stack, BasisCameraModifierState state, IReadOnlyList<Vector3> points,
            bool looped, float target, Vector3 anchor, Vector3 moved, float scale, float deltaTime)
        {
            float max = BasisCameraSpline.MaxPosition(points.Count, looped);
            float length = BasisCameraSpline.ApproximateLength(points, looped);
            if (max <= 0f || length <= 1e-4f)
            {
                state.DollyPosition = DampDollyPosition(state.DollyPosition, target, points.Count, looped, stack.dolly.damping, deltaTime);
                return;
            }

            float metres = length / max;
            float most = moved.magnitude;
            float travelled = state.HasTrackTarget
                ? Mathf.Clamp(TrackDelta(state.TrackTarget, target, max, looped) * metres, -most, most)
                : 0f;
            state.TrackTarget = target;
            state.HasTrackTarget = true;

            float distance = Vector3.Distance(BasisCameraSpline.Evaluate(points, target, looped), anchor);
            float damping = stack.dolly.damping;
            float limit = BasisCameraLag.Limit(distance, scale, damping, float.PositiveInfinity);
            float behind = TrackDelta(state.DollyPosition, target, max, looped) * metres - travelled;
            float left = BasisCameraLag.Step(ref state.TrackLag, new Vector3(behind, 0f, 0f), new Vector3(travelled, 0f, 0f),
                new Vector3(damping, damping, damping), limit, deltaTime).x;
            state.DollyPosition = BasisCameraSpline.NormalizePosition(target - left / metres, points.Count, looped);
        }

        /// <summary>The way from one path position to another, the short way round a loop.</summary>
        private static float TrackDelta(float from, float to, float max, bool looped)
        {
            float delta = to - from;
            return looped ? delta - Mathf.Round(delta / max) * max : delta;
        }

        public static Quaternion ResolveBindingFrame(BasisCameraBindingMode mode, in BasisCameraSubject subject,
            Vector3 cameraPosition, Vector3 anchor, Vector3 offset)
        {
            switch (mode)
            {
                case BasisCameraBindingMode.WorldSpace:
                    return Quaternion.identity;

                case BasisCameraBindingMode.SimpleFollow:
                {
                    Vector3 flat = cameraPosition - anchor;
                    flat.y = 0f;
                    if (flat.sqrMagnitude <= 1e-6f)
                    {
                        return subject.Yaw;
                    }

                    Quaternion heading = Quaternion.LookRotation(flat.normalized, Vector3.up);

                    Vector3 bearing = offset;
                    bearing.y = 0f;
                    if (bearing.sqrMagnitude <= 1e-6f)
                    {
                        return heading;
                    }

                    return heading * BasisCameraDamping.Yaw(-Mathf.Atan2(bearing.x, bearing.z) * Mathf.Rad2Deg);
                }

                case BasisCameraBindingMode.SubjectYaw:
                default:
                    return subject.Yaw;
            }
        }

        /// <summary>Damps a path position the short way round a looped track, so 0.1 to max-0.1 does not run the whole loop.</summary>
        public static float DampDollyPosition(float current, float target, int count, bool looped, float dampTime, float deltaTime)
        {
            float max = BasisCameraSpline.MaxPosition(count, looped);
            if (max <= 0f)
            {
                return 0f;
            }

            return BasisCameraSpline.NormalizePosition(
                current + BasisCameraDamping.Damp(TrackDelta(current, target, max, looped), dampTime, deltaTime), count, looped);
        }

        private static Vector3 SolveOcclusion(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, Vector3 lookPoint, float deltaTime)
        {
            if (context.OcclusionProbe == null)
            {
                state.HasOcclusionDistance = false;
                return state.Position;
            }

            Vector3 offset = state.Position - lookPoint;
            float desiredDistance = offset.magnitude;
            if (desiredDistance <= 1e-4f)
            {
                state.HasOcclusionDistance = false;
                return state.Position;
            }

            float allowed = desiredDistance;
            if (context.OcclusionProbe(lookPoint, state.Position, out float freeDistance))
            {
                allowed = Mathf.Clamp(freeDistance - stack.occlusion.padding, stack.occlusion.minDistance, desiredDistance);
            }

            if (!state.HasOcclusionDistance)
            {
                state.OcclusionDistance = allowed;
                state.HasOcclusionDistance = true;
            }
            else if (allowed < state.OcclusionDistance)
            {
                state.OcclusionDistance = allowed;
            }
            else
            {
                state.OcclusionDistance = BasisCameraDamping.Approach(state.OcclusionDistance, allowed,
                    stack.occlusion.returnDamping, deltaTime);
            }

            return lookPoint + offset / desiredDistance * state.OcclusionDistance;
        }

        private static void SolveLookAt(BasisCameraModifierStack stack, BasisCameraModifierState state, Vector3 point, float deltaTime)
        {
            Vector3 toTarget = point - state.Position;
            if (toTarget.sqrMagnitude < 1e-8f)
            {
                return;
            }
            Quaternion target = OffsetAim(Quaternion.LookRotation(toTarget.normalized, Vector3.up), stack.lookAt.rotationOffset);
            state.Rotation = TurnTo(stack, state, state.Rotation, target, stack.lookAt.damping, stack.lookAt.rotationOffset, deltaTime);
        }

        /// <summary>
        /// The styles' own Look At Subject. What the subject's movement turned the sight by is caught up with within a limit, as <see cref="KeepInSight"/> has it.
        /// </summary>
        private static void GlideLookAt(BasisCameraModifierStack stack, BasisCameraModifierState state, Vector3 point,
            Vector3 aboveAnchor, bool shifted, float fov, float scale, float deltaTime)
        {
            SightTurn(state, point, aboveAnchor, shifted, scale, out Vector3 turned, out _);
            Vector3 sight = point - state.Position;
            if (sight.sqrMagnitude < 1e-8f)
            {
                return;
            }
            Quaternion target = OffsetAim(Quaternion.LookRotation(sight.normalized, Vector3.up), stack.lookAt.rotationOffset);
            state.Rotation = Glide(stack, state, state.Rotation, target, stack.lookAt.damping, stack.lookAt.rotationOffset, turned, fov * BasisCameraLag.LimitShare, deltaTime);
        }

        /// <summary>Turns an aim that is not at a moving subject toward its target, in the style that is set.</summary>
        private static Quaternion TurnTo(BasisCameraModifierStack stack, BasisCameraModifierState state, Quaternion current, Quaternion target,
            Vector3 time, Vector3 offset, float deltaTime)
        {
            return stack.turn.style == BasisCameraMoveStyle.Simple
                ? ApproachAim(current, target, time, deltaTime)
                : Glide(stack, state, current, target, time, offset, Vector3.zero, float.PositiveInfinity, deltaTime);
        }

        /// <summary>One frame of turning with a spring on each axis of the camera, and one on its bank so that the horizon stays level on the way.</summary>
        /// <param name="turned">The part of the way the subject's movement made in this frame: up and down, and across.</param>
        private static Quaternion Glide(BasisCameraModifierStack stack, BasisCameraModifierState state, Quaternion current, Quaternion target,
            Vector3 time, Vector3 offset, Vector3 turned, float limit, float deltaTime)
        {
            Vector3 direction = target * Vector3.forward;
            if (state.HasAimDirection && Vector3.Angle(direction, state.AimDirection) > RigWeightSnapAngle)
            {
                // Somebody else, or the other side of them: the speed was toward something that is no longer there.
                state.AimVelocity = state.AimLagVelocity = Vector3.zero;
            }
            state.AimDirection = direction;
            state.HasAimDirection = true;

            if (stack.turn.style != BasisCameraMoveStyle.Steady)
            {
                state.HasSteadyAim = false;
            }
            else
            {
                bool moving = state.AimMoving || !state.HasSteadyAim;
                if (KeepsAim(stack, state, target, direction, offset))
                {
                    target = state.SteadyAim;
                }
                turned = moving ? turned : Vector3.zero;
            }

            Vector3 behind = BasisCameraDamping.NormalizeEuler((BasisCameraDamping.Conjugate(current) * target).eulerAngles);
            bool level = !AimsVertically(current) && !AimsVertically(target);
            float bank = 0f;
            if (level)
            {
                bank = BankOf(current);
                behind.z = BasisCameraDamping.NormalizeAngle(BankOf(target) - bank);
            }
            Vector3 left = BasisCameraGlide.Step(ref state.AimLag, ref state.AimLagVelocity, ref state.AimVelocity, behind - turned, turned, time, limit,
                stack.turn.style == BasisCameraMoveStyle.Weighted ? BasisCameraGlide.Damping(stack.rigWeight.bounce) : 1f, deltaTime);
            state.AimMoving &= new Vector2(left.x, left.y).magnitude > Mathf.Max(ArrivedDegrees, stack.turn.freeAngle * ArrivedShare);
            return TurnBy(current, behind - left, level, bank);
        }

        private static Quaternion TurnBy(Quaternion current, Vector3 degrees, bool level, float bank)
        {
            Quaternion next = current * Quaternion.Euler(degrees);
            return level && !AimsVertically(next) ? BasisHandHeldCameraInteractable.LevelHorizon(next) * BasisCameraDamping.Roll(bank + degrees.z) : next;
        }

        private static bool KeepsAim(BasisCameraModifierStack stack, BasisCameraModifierState state, Quaternion target, Vector3 direction, Vector3 offset)
        {
            BasisComposerSettings composer = stack.compose.composer;
            Vector4 framing = stack.AimsSoftly
                ? new Vector4(composer.screenX, composer.screenY, stack.lookAt.softness, stack.subject.aimHeightOffset)
                : new Vector4(0f, 0f, 0f, stack.subject.aimHeightOffset);
            bool set = state.SteadyAimOffset != offset || state.SteadyAimFraming != framing;
            if (state.HasSteadyAim && !state.AimMoving && !set && Vector3.Angle(direction, state.SteadyAim * Vector3.forward) <= stack.turn.freeAngle)
            {
                return true;
            }
            state.SteadyAim = target;
            state.SteadyAimOffset = offset;
            state.SteadyAimFraming = framing;
            state.HasSteadyAim = true;
            state.AimMoving = true;
            return false;
        }

        /// <summary>Keeps a frame's turn within Max Turn Speed. The springs are told, or they would go on as if they had got further.</summary>
        private static void LimitTurn(BasisCameraModifierState state, Quaternion before, float maxSpeed, float deltaTime)
        {
            float most = maxSpeed * deltaTime;
            Vector3 way = BasisCameraDamping.NormalizeEuler((BasisCameraDamping.Conjugate(before) * state.Rotation).eulerAngles);
            float length = new Vector2(way.x, way.y).magnitude;
            if (length <= most)
            {
                return;
            }
            bool level = !AimsVertically(before) && !AimsVertically(state.Rotation);
            float bank = 0f;
            if (level)
            {
                bank = BankOf(before);
                way.z = BasisCameraDamping.NormalizeAngle(BankOf(state.Rotation) - bank);
            }
            state.Rotation = TurnBy(before, way * (most / length), level, bank);

            Vector3 velocity = state.AimVelocity + state.AimLagVelocity;
            float speed = new Vector2(velocity.x, velocity.y).magnitude;
            if (speed > maxSpeed)
            {
                state.AimVelocity *= maxSpeed / speed;
                state.AimLagVelocity *= maxSpeed / speed;
            }
        }

        /// <summary>
        /// Turns the eased aim on by what a subject passing fast would leave it behind, so they stay in the picture. Reckoned in
        /// degrees of picture (a turn counts for less the steeper the camera looks). Somebody who walks through the camera is turned
        /// to by the ease alone.
        /// </summary>
        private static void KeepInSight(BasisCameraModifierStack stack, BasisCameraModifierState state, Vector3 point,
            Vector3 aboveAnchor, bool shifted, float fov, float scale, float deltaTime)
        {
            if (!SightTurn(state, point, aboveAnchor, shifted, scale, out Vector3 turned, out float level))
            {
                return;
            }

            Vector3 damping = new Vector3(stack.lookAt.damping.x, stack.lookAt.damping.y, 0f);
            float limit = fov * BasisCameraLag.LimitShare;
            Vector3 shown = BasisCameraLag.Shorten(state.AimLag, limit);
            Vector3 push = BasisCameraDamping.Damp(turned + shown, damping, deltaTime);
            push = turned + shown - push - BasisCameraLag.Step(ref state.AimLag, shown, turned, damping, limit, deltaTime);
            state.Rotation = BasisCameraDamping.Yaw(push.y / level) * state.Rotation * BasisCameraDamping.Pitch(push.x);
        }

        /// <summary>How far the sight line turned since the last frame, in degrees of picture. False where there is nothing to compare with.</summary>
        private static bool SightTurn(BasisCameraModifierState state, Vector3 point, Vector3 aboveAnchor, bool shifted, float scale,
            out Vector3 turned, out float level)
        {
            Vector3 sight = point - state.Position;
            Vector3 before = state.AimSight + aboveAnchor;
            bool known = state.HasAimSight && !shifted;
            state.AimSight = sight - aboveAnchor;
            state.HasAimSight = true;
            turned = Vector3.zero;
            level = 1f;
            if (!known || sight.sqrMagnitude < 1e-8f || before.sqrMagnitude < 1e-8f)
            {
                return false;
            }

            level = Mathf.Max(0.1f, Mathf.Sqrt(sight.x * sight.x + sight.z * sight.z) / sight.magnitude);
            Vector3 way = sight - before;
            Vector3 nearest = before + way * Mathf.Clamp01(-Vector3.Dot(before, way) / Mathf.Max(1e-8f, way.sqrMagnitude));
            if (Vector3.Dot(sight, before) > 0f || nearest.magnitude > WalkedThrough * scale)
            {
                turned.x = SightPitch(sight) - SightPitch(before);
                turned.y = BasisCameraDamping.NormalizeAngle(
                    (Mathf.Atan2(sight.x, sight.z) - Mathf.Atan2(before.x, before.z)) * Mathf.Rad2Deg) * level;
            }
            return true;
        }

        private static float SightPitch(Vector3 sight) => -Mathf.Asin(Mathf.Clamp(sight.y / sight.magnitude, -1f, 1f)) * Mathf.Rad2Deg;

        private static void SolveRotation(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, in BasisCameraSubject subject, Vector3 lookPoint, Vector3 anchor, float fov, float scale,
            float deltaTime)
        {
            Quaternion before = state.Rotation;
            if (stack.turn.style == BasisCameraMoveStyle.Simple)
            {
                state.ResetAimGlide();
            }
            SolveAim(stack, state, context, subject, lookPoint, anchor, fov, scale, deltaTime);
            if (stack.turn.maxSpeed > 0f && BasisCameraModeSmoothing.HasAim(stack.rotationModifier))
            {
                LimitTurn(state, before, stack.turn.maxSpeed, deltaTime);
            }
        }

        private static void SolveAim(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, in BasisCameraSubject subject, Vector3 lookPoint, Vector3 anchor, float fov, float scale,
            float deltaTime)
        {
            if (HoldsOperatorRotation(stack.rotationModifier))
            {
                return;
            }

            // Ahead of the subject check: a track is authored in the world, so aiming down one is
            // the single rotation modifier that films nobody and has to work with the subject slot
            // empty — the same terms the Dolly Track position modifier already rides on.
            if (stack.rotationModifier == BasisCameraRotationModifier.AimAlongTrack)
            {
                SolveTrackAim(stack, state, context, deltaTime);
                return;
            }

            if (stack.rotationModifier == BasisCameraRotationModifier.LookAtAnchor)
            {
                if (context.HasAnchorPoint)
                {
                    SolveLookAt(stack, state, context.AnchorPoint, deltaTime);
                }
                return;
            }

            if (!subject.Valid)
            {
                state.ResetAimGlide();
                return;
            }

            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.MatchSubject:
                {
                    Quaternion target = subject.Yaw * EulerOrIdentity(stack.matchSubject.rotationOffset);
                    state.Rotation = TurnTo(stack, state, state.Rotation, target, stack.matchSubject.damping, stack.matchSubject.rotationOffset, deltaTime);
                    return;
                }

                case BasisCameraRotationModifier.LookAtSubject:
                default:
                {
                    if (!stack.AimsSoftly)
                    {
                        if (stack.turn.style != BasisCameraMoveStyle.Simple)
                        {
                            GlideLookAt(stack, state, lookPoint, lookPoint - anchor, subject.Shifted, fov, scale, deltaTime);
                            return;
                        }
                        SolveLookAt(stack, state, lookPoint, deltaTime);
                        KeepInSight(stack, state, lookPoint, lookPoint - anchor, subject.Shifted, fov, scale, deltaTime);
                        return;
                    }

                    Vector3 offset = stack.lookAt.rotationOffset;
                    bool hasOffset = offset != Vector3.zero;
                    // The pan turns about the world's up, so a tilted shot keeps its horizon.
                    Quaternion pan = BasisCameraDamping.Yaw(offset.y);
                    Quaternion extra = Quaternion.Euler(offset.x, 0f, offset.z);

                    Quaternion current = hasOffset
                        ? BasisCameraDamping.Conjugate(pan) * state.Rotation * BasisCameraDamping.Conjugate(extra)
                        : state.Rotation;
                    BasisComposerSettings composer = stack.SoftenedComposer();
                    Quaternion composed;
                    if (stack.turn.style == BasisCameraMoveStyle.Simple)
                    {
                        composed = BasisCameraComposer.Solve(state.Position, current, lookPoint, fov, context.Aspect, composer, Vector3.up, deltaTime);
                    }
                    else
                    {
                        Vector3 time = new Vector3(composer.verticalDamping, composer.horizontalDamping, 0f);
                        // Without its own lag the composer says where the aim should end up, and without time to pass only where it may not be.
                        composer.verticalDamping = composer.horizontalDamping = 0f;
                        Quaternion target = BasisCameraComposer.Solve(state.Position, current, lookPoint, fov, context.Aspect, composer, Vector3.up, float.PositiveInfinity);
                        composed = Glide(stack, state, current, target, time, offset, Vector3.zero, float.PositiveInfinity, deltaTime);
                        composed = BasisCameraComposer.Solve(state.Position, composed, lookPoint, fov, context.Aspect, composer, Vector3.up, 0f);
                    }

                    state.Rotation = hasOffset ? pan * composed * extra : composed;
                    return;
                }
            }
        }

        /// <summary>
        /// Points the camera down the track it is riding, in the direction of travel.
        ///
        /// <para>Where on the track is read from the playhead when the Dolly Track modifier is
        /// fitted — it was solved this frame, so the aim is taken at exactly the point the camera
        /// was placed at, offsets and all. With anything else in the position slot there is no
        /// playhead to read, so the nearest point on the path stands in: that is what lets a
        /// hand-flown camera be locked to a laid-out line's heading without riding it.</para>
        ///
        /// <para>A track of fewer than two points has no direction, and the aim holds rather than
        /// snapping to world forward, which is what the tangent's own fallback would hand back.</para>
        /// </summary>
        private static void SolveTrackAim(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, float deltaTime)
        {
            IReadOnlyList<Vector3> points = context.DollyPoints;
            if (points == null || points.Count < 2)
            {
                return;
            }

            float position = stack.positionModifier == BasisCameraPositionModifier.DollyTrack
                ? state.DollyPosition
                : BasisCameraSpline.FindClosestPosition(points, state.Position, context.DollyLooped);

            Vector3 tangent = BasisCameraSpline.EvaluateTangent(points, position, context.DollyLooped);

            // A track climbing straight up leaves LookRotation with a forward and an up on the same
            // line, which it answers by cutting to identity. Deriving the reference from the axis
            // the camera is already banked on instead carries it through vertical the way a tilt
            // does, rather than snapping the shot round at the steepest part of the move.
            if (Mathf.Abs(tangent.y) > 0.999f)
            {
                Vector3 up = Vector3.Cross(tangent, state.Rotation * Vector3.right);
                Quaternion climb = Quaternion.LookRotation(tangent, up) * EulerOrIdentity(stack.trackAim.rotationOffset);
                state.Rotation = stack.turn.style == BasisCameraMoveStyle.Simple
                    ? BasisCameraDamping.ApproachRotation(state.Rotation, climb, stack.trackAim.damping, deltaTime)
                    : TurnTo(stack, state, state.Rotation, climb, stack.trackAim.damping, stack.trackAim.rotationOffset, deltaTime);
                return;
            }

            Quaternion target = OffsetAim(Quaternion.LookRotation(tangent, Vector3.up), stack.trackAim.rotationOffset);
            state.Rotation = TurnTo(stack, state, state.Rotation, target, stack.trackAim.damping, stack.trackAim.rotationOffset, deltaTime);
        }

        /// <summary>
        /// A level aim turned by its offset: the shot points where the offset puts it and only the
        /// offset's own roll banks it. A pan about the tilted camera's up tips the horizon by itself.
        /// </summary>
        private static Quaternion OffsetAim(Quaternion aim, Vector3 offset)
        {
            if (offset == Vector3.zero)
            {
                return aim;
            }
            return BasisHandHeldCameraInteractable.LevelHorizon(aim * Quaternion.Euler(offset.x, offset.y, 0f)) *
                BasisCameraDamping.Roll(offset.z);
        }

        /// <summary>
        /// The per-axis damp with the bank on the roll time alone: turned in the camera's frame, a
        /// pitched camera's pan and tilt bank it on their way. Straight up or down there is no
        /// horizon to keep, and the damp stands as it is.
        /// </summary>
        private static Quaternion ApproachAim(Quaternion current, Quaternion target, Vector3 dampTime, float deltaTime)
        {
            Quaternion next = BasisCameraDamping.ApproachRotation(current, target, dampTime, deltaTime);
            if (AimsVertically(current) || AimsVertically(target) || AimsVertically(next))
            {
                return next;
            }
            float bank = BankOf(current);
            bank += BasisCameraDamping.Damp(BasisCameraDamping.NormalizeAngle(BankOf(target) - bank), dampTime.z, deltaTime);
            return BasisHandHeldCameraInteractable.LevelHorizon(next) * BasisCameraDamping.Roll(bank);
        }

        private static bool AimsVertically(Quaternion rotation) => Mathf.Abs((rotation * Vector3.forward).y) > 0.999f;

        private static float BankOf(Quaternion rotation)
        {
            Quaternion bank = BasisCameraDamping.Conjugate(BasisHandHeldCameraInteractable.LevelHorizon(rotation)) * rotation;
            return BasisCameraDamping.NormalizeAngle(2f * Mathf.Atan2(bank.z, bank.w) * Mathf.Rad2Deg);
        }

        private static Quaternion EulerOrIdentity(Vector3 euler)
            => euler == Vector3.zero ? Quaternion.identity : Quaternion.Euler(euler);
    }
}
