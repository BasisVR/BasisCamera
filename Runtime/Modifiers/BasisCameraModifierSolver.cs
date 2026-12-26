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

            if (!state.Initialized)
            {
                state.Seed(context.OperatorPosition, context.OperatorRotation, context.Fov);
            }

            Vector3 anchor = subject.AnchorPos;
            Vector3 lookPoint = subject.LookPoint;

            // Settle first and lead second: leading a jittery anchor and smoothing the result would
            // put the filter's lag on the lead as well, which is the one part of the shot that is
            // supposed to be ahead of the subject.
            if (subject.Valid && stack.HasEffect(BasisCameraEffectModifier.SteadySubject))
            {
                SteadySubject(stack, state, ref anchor, ref lookPoint, scale, deltaTime);
            }
            else
            {
                state.ResetSubjectSmoothing();
            }

            if (subject.Valid && stack.HasEffect(BasisCameraEffectModifier.LookAhead))
            {
                anchor = BasisCameraComposer.ApplyLookAhead(anchor, subject.Velocity, stack.lookAhead.time, stack.lookAhead.limit);
                lookPoint = BasisCameraComposer.ApplyLookAhead(lookPoint, subject.Velocity, stack.lookAhead.time, stack.lookAhead.limit);
            }

            float fov = context.Fov;

            bool operating = context.OperatorMove != Vector3.zero || context.OperatorYaw != 0f || context.OperatorPitch != 0f;
            state.OperatorIdle = operating ? 0f : state.OperatorIdle + deltaTime;

            SolvePosition(stack, state, context, subject, anchor, scale, deltaTime, ref fov);

            bool holdsOperatorPosition = HoldsOperatorPosition(stack.positionModifier);
            Vector3 basePosition = ApplyOperatorPosition(state, context, holdsOperatorPosition, deltaTime);

            if (stack.HasEffect(BasisCameraEffectModifier.AvoidOcclusion) && subject.Valid)
            {
                state.Position = SolveOcclusion(stack, state, context, lookPoint, deltaTime);
            }
            else
            {
                state.HasOcclusionDistance = false;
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

            SolveRotation(stack, state, context, subject, lookPoint, fov, deltaTime);
            Quaternion rotation = ApplyOperatorRotation(stack, state, context, deltaTime);

            if (stack.HasEffect(BasisCameraEffectModifier.LensOverride))
            {
                fov = stack.lens.fov;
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
                    ? BasisCameraDamping.Approach(state.Fov, fov, LensDamping(stack), deltaTime)
                    : fov;
            }

            state.PreviousPosition = state.Position;
            state.HasPreviousPosition = true;

            Vector3 position = state.Position;
            if (!holdsOperatorPosition)
            {
                state.Position = basePosition;
            }

            if (stack.HasEffect(BasisCameraEffectModifier.RigWeight))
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

        private static float LensDamping(BasisCameraModifierStack stack)
            => stack.HasEffect(BasisCameraEffectModifier.LensOverride) ? stack.lens.damping : stack.framing.damping.z;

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
            local.x /= Mathf.Max(1e-3f, 1f - state.FollowCloseIn);
            stack.follow.positionOffset = local;
            state.OperatorOffset = Vector3.zero;
            state.Position = cameraPosition;
            return true;
        }

        public static bool HoldsOperatorPosition(BasisCameraPositionModifier modifier)
            => modifier == BasisCameraPositionModifier.FreeFly || modifier == BasisCameraPositionModifier.LockedOff ||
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

        private static Vector3 ApplyOperatorPosition(BasisCameraModifierState state, in BasisCameraSolveContext context, bool holdsOperatorPosition, float deltaTime)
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
            }
            else if (state.OperatorIdle >= context.OperatorReturnDelay)
            {
                state.OperatorOffset = BasisCameraDamping.Approach(state.OperatorOffset, Vector3.zero, OperatorReleaseDamping, deltaTime);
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
            if (steering)
            {
                state.OperatorYawOffset = BasisCameraDamping.NormalizeAngle(state.OperatorYawOffset + yaw);
                state.OperatorPitchOffset += pitch;
            }
            else if (state.OperatorIdle >= context.OperatorReturnDelay)
            {
                state.OperatorYawOffset = BasisCameraDamping.Approach(state.OperatorYawOffset, 0f, OperatorReleaseDamping, deltaTime);
                state.OperatorPitchOffset = BasisCameraDamping.Approach(state.OperatorPitchOffset, 0f, OperatorReleaseDamping, deltaTime);
            }
            float basePitch = PitchDegrees(state.Rotation);
            state.OperatorPitchOffset = Mathf.Clamp(state.OperatorPitchOffset, -OperatorMaxPitch - basePitch, OperatorMaxPitch - basePitch);
            if (state.OperatorYawOffset == 0f && state.OperatorPitchOffset == 0f)
            {
                return state.Rotation;
            }
            return BasisCameraDamping.Yaw(state.OperatorYawOffset) * state.Rotation * BasisCameraDamping.Pitch(state.OperatorPitchOffset);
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
                state.HasSteadyAnchor = true;
                return;
            }

            Vector3 held = state.SteadyAnchor;
            float smoothing = Mathf.Max(0f, stack.steady.smoothing);

            held.x = BasisCameraDamping.Approach(held.x, raw.x, smoothing, deltaTime);
            held.z = BasisCameraDamping.Approach(held.z, raw.z, smoothing, deltaTime);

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

            Vector3 correction = held - raw;
            anchor += correction;
            lookPoint += correction;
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
        /// carries past the mark. Integrated in substeps: a stiff spring stepped once at a long frame
        /// gains energy instead of losing it, and the camera spirals rather than settling.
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
            float zeta = Mathf.Lerp(1f, RigWeightLoosestDamping, Mathf.Clamp01(stack.rigWeight.bounce));

            int steps = Mathf.Clamp(Mathf.CeilToInt(omega * deltaTime / RigWeightMaxStep), 1, RigWeightMaxSubsteps);
            float step = deltaTime / steps;

            Vector3 remaining = displacement;
            Vector3 velocity = state.RigWeightVelocity;
            for (int Index = 0; Index < steps; Index++)
            {
                velocity += (omega * omega * remaining - 2f * zeta * omega * velocity) * step;
                remaining -= velocity * step;
            }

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

        /// <summary>Damping ratio at full bounce. Below 1 is what allows any overshoot at all.</summary>
        private const float RigWeightLoosestDamping = 0.32f;

        private const float RigWeightMaxStep = 0.3f;
        private const int RigWeightMaxSubsteps = 8;

        private static void SolvePosition(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, in BasisCameraSubject subject, Vector3 anchor, float scale,
            float deltaTime, ref float fov)
        {
            bool followed = state.HasFollowFrame;
            state.HasFollowFrame = false;
            if (HoldsOperatorPosition(stack.positionModifier))
            {
                state.ResetSubjectHistory();
                return;
            }

            bool needsSubject = BasisCameraModifiers.NeedsSubject(stack.positionModifier);
            if (needsSubject && !subject.Valid)
            {
                state.ResetSubjectHistory();
                return;
            }

            switch (stack.positionModifier)
            {
                case BasisCameraPositionModifier.FollowSubject:
                {
                    Vector3 offset = stack.follow.positionOffset;
                    float closeIn = MeasureLateralCloseIn(stack, state, subject, anchor, deltaTime);
                    offset.x *= 1f - closeIn;

                    Quaternion frame = stack.follow.bindingMode switch
                    {
                        BasisCameraBindingMode.SubjectYaw => SmoothTurn(state, subject.Yaw, TurnDamping, deltaTime),
                        BasisCameraBindingMode.FaceSubject => FaceTurn(state, stack.follow, subject.Yaw, deltaTime),
                        _ => ResolveBindingFrame(stack.follow.bindingMode, subject, state.Position, anchor, offset),
                    };
                    frame = SwingAround(state, frame, stack.follow.bindingMode, stack.follow.direction, deltaTime);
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

                    ApproachOrSnap(state, target, frame, stack.follow.damping, stack.follow.teleportDistance * scale, deltaTime);
                    break;
                }

                case BasisCameraPositionModifier.FrameSubject:
                {
                    BasisCameraSubject faced = subject;
                    faced.Yaw = SteadyFacing(stack, state, subject, deltaTime);
                    Quaternion frame = ResolveBindingFrame(stack.framing.bindingMode, faced, state.Position, anchor,
                        stack.framing.directionOffset);
                    frame = SwingAround(state, frame, stack.framing.bindingMode, stack.framing.direction, deltaTime);
                    Vector3 direction = frame * (stack.framing.directionOffset * scale);
                    Vector3 target;

                    if (direction.sqrMagnitude < 1e-8f)
                    {
                        target = anchor;
                    }
                    else
                    {
                        float radius = Mathf.Max(0.05f, subject.Radius) * scale;
                        if (stack.framing.usesZoom)
                        {
                            float fitFov = BasisCameraFraming.FovToFit(radius, direction.magnitude, stack.framing.screenFraction);
                            if (fitFov > 0f)
                            {
                                fov = fitFov;
                            }
                            target = anchor + direction;
                        }
                        else
                        {
                            float fitDistance = BasisCameraFraming.DistanceToFit(radius, fov, context.Aspect, stack.framing.screenFraction);
                            target = fitDistance <= 0f
                                ? anchor + direction
                                : anchor + direction.normalized * Mathf.Clamp(fitDistance,
                                    stack.framing.minDistance * scale, stack.framing.maxDistance * scale);
                        }
                    }

                    state.ResetSubjectHistory();
                    ApproachOrSnap(state, target, frame, stack.framing.damping, stack.framing.teleportDistance * scale, deltaTime);
                    break;
                }

                case BasisCameraPositionModifier.Orbit:
                {
                    state.Heading = BasisCameraOrbital.DampHeading(state.Heading, stack.orbit.heading,
                        stack.orbit.headingDamping, deltaTime);
                    state.VerticalAxis = BasisCameraDamping.Approach(state.VerticalAxis, stack.orbit.verticalAxis,
                        stack.orbit.verticalDamping, deltaTime);

                    BasisCameraOrbitSettings orbit = stack.orbit;
                    orbit.heading = state.Heading;
                    orbit.verticalAxis = state.VerticalAxis;

                    state.Position = BasisCameraOrbital.SolvePosition(anchor, SteadyFacing(stack, state, subject, deltaTime), orbit, scale);
                    state.ResetSubjectHistory();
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

                    state.DollyPosition = DampDollyPosition(state.DollyPosition, target, points.Count,
                        context.DollyLooped, stack.dolly.damping, deltaTime);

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
                float lateralSpeed = Vector3.Dot(anchor - state.LastAnchor, sideAxis) / deltaTime;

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
            return mode == BasisCameraBindingMode.SimpleFollow || state.Direction == 0f ? frame : frame * BasisCameraDamping.Yaw(state.Direction);
        }

        /// <summary>The subject's forward for the modifiers that take it as it comes. A head glances about where a body does not, so its heading is eased first.</summary>
        private static Quaternion SteadyFacing(BasisCameraModifierStack stack, BasisCameraModifierState state, in BasisCameraSubject subject, float deltaTime)
        {
            if (stack.subject.facing != BasisCameraFacing.Head)
            {
                state.HasHeadYaw = false;
                return subject.Yaw;
            }
            float target = YawDegrees(subject.Yaw);
            state.HeadYaw = state.HasHeadYaw ? BasisCameraOrbital.DampHeading(state.HeadYaw, target, TurnDamping, deltaTime) : target;
            state.HasHeadYaw = true;
            return BasisCameraDamping.Yaw(state.HeadYaw);
        }

        private static Quaternion SmoothTurn(BasisCameraModifierState state, Quaternion subjectYaw, float dampTime, float deltaTime)
        {
            float target = YawDegrees(subjectYaw);
            if (!state.HasTurnYaw)
            {
                state.TurnYaw = target;
                state.HasTurnYaw = true;
            }
            float residual = BasisCameraDamping.NormalizeAngle(target - state.TurnYaw);
            state.TurnYaw = Mathf.Abs(residual) <= TurnSettledDegrees ? target : BasisCameraDamping.NormalizeAngle(state.TurnYaw + BasisCameraDamping.Damp(residual, dampTime, deltaTime));
            return BasisCameraDamping.Yaw(state.TurnYaw);
        }

        private static Quaternion FaceTurn(BasisCameraModifierState state, in BasisCameraFollowSettings follow, Quaternion subjectYaw, float deltaTime)
        {
            float subject = YawDegrees(subjectYaw);
            if (!state.HasFaceYaw)
            {
                state.FaceYaw = subject;
                state.FaceTarget = subject;
                state.FaceOutside = 0f;
                state.FaceFollowing = false;
                state.HasFaceYaw = true;
            }
            if (state.FaceFollowing)
            {
                state.FaceTarget = subject;
                if (Mathf.Abs(BasisCameraDamping.NormalizeAngle(subject - state.FaceYaw)) <= FaceCaughtUpDegrees)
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
                }
            }
            else
            {
                state.FaceOutside = 0f;
            }
            float residual = BasisCameraDamping.NormalizeAngle(state.FaceTarget - state.FaceYaw);
            state.FaceYaw = Mathf.Abs(residual) <= TurnSettledDegrees ? state.FaceTarget : BasisCameraDamping.NormalizeAngle(state.FaceYaw + BasisCameraDamping.Damp(residual, follow.faceSmoothing, deltaTime));
            return BasisCameraDamping.Yaw(state.FaceYaw);
        }

        private static void ApproachOrSnap(BasisCameraModifierState state, Vector3 target, Quaternion frame,
            Vector3 damping, float snapDistance, float deltaTime)
        {
            state.Position = Vector3.Distance(state.Position, target) > snapDistance
                ? target
                : BasisCameraDamping.ApproachInFrame(state.Position, target, frame, damping, deltaTime);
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

            float delta = target - current;
            if (looped)
            {
                delta -= Mathf.Round(delta / max) * max;
            }

            return BasisCameraSpline.NormalizePosition(current + BasisCameraDamping.Damp(delta, dampTime, deltaTime), count, looped);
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
            state.Rotation = ApproachAim(state.Rotation, target, stack.lookAt.damping, deltaTime);
        }

        private static void SolveRotation(BasisCameraModifierStack stack, BasisCameraModifierState state,
            in BasisCameraSolveContext context, in BasisCameraSubject subject, Vector3 lookPoint, float fov, float deltaTime)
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
                return;
            }

            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.MatchSubject:
                {
                    Quaternion target = subject.Yaw * EulerOrIdentity(stack.matchSubject.rotationOffset);
                    state.Rotation = ApproachAim(state.Rotation, target, stack.matchSubject.damping, deltaTime);
                    return;
                }

                case BasisCameraRotationModifier.LookAtSubject:
                default:
                {
                    if (!stack.AimsSoftly)
                    {
                        SolveLookAt(stack, state, lookPoint, deltaTime);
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
                    Quaternion composed = BasisCameraComposer.Solve(state.Position, current, lookPoint,
                        fov, context.Aspect, stack.SoftenedComposer(), Vector3.up, deltaTime);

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
                state.Rotation = BasisCameraDamping.ApproachRotation(state.Rotation, climb, stack.trackAim.damping, deltaTime);
                return;
            }

            Quaternion target = OffsetAim(Quaternion.LookRotation(tangent, Vector3.up), stack.trackAim.rotationOffset);
            state.Rotation = ApproachAim(state.Rotation, target, stack.trackAim.damping, deltaTime);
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
