using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraFlyReturnTests
    {
        private static BasisCameraModifierStack Following(BasisCameraBindingMode binding)
        {
            BasisCameraModifierStack stack = StackFixture.PositionOnly(BasisCameraPositionModifier.FollowSubject);
            stack.follow.bindingMode = binding;
            stack.follow.positionOffset = new Vector3(0f, 0f, 2f);
            stack.follow.lateralTracking = 0f;
            return stack;
        }

        private static BasisCameraPose Run(BasisCameraModifierStack stack, BasisCameraModifierState state, BasisCameraSolveContext context, float seconds)
        {
            BasisCameraPose pose = default;
            for (float t = 0f; t < seconds; t += context.DeltaTime)
            {
                pose = BasisCameraModifierSolver.Solve(stack, state, context);
            }
            return pose;
        }

        private static BasisCameraPose Push(BasisCameraModifierStack stack, BasisCameraModifierState state, BasisCameraSolveContext context, Vector3 move)
        {
            context.OperatorMove = move;
            return BasisCameraModifierSolver.Solve(stack, state, context);
        }

        private static void Near(Vector3 expected, Vector3 actual, float tolerance, string because = "")
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThanOrEqualTo(tolerance), $"expected {expected}, got {actual} {because}");
        }

        [Test]
        public void APushOverAFollowingCameraHoldsUntilTheControlsHaveRestedForTheDelay()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.OperatorReturnDelay = 2f;
            Vector3 home = StackFixture.Settle(stack, state, context).Position;
            Push(stack, state, context, new Vector3(1f, 0f, 0f));
            Near(home + new Vector3(1f, 0f, 0f), Run(stack, state, context, 1.8f).Position, 1e-3f, "still inside the delay");
            Near(home, Run(stack, state, context, 4f).Position, 0.02f, "eased back after the delay");
        }

        [Test]
        public void WorldAxes_LeaveTheCameraWhereItStands()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.SubjectYaw);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.Subject.Yaw = Quaternion.Euler(0f, 130f, 0f);
            Vector3 stood = StackFixture.Settle(stack, state, context).Position;

            foreach (BasisCameraBindingMode binding in new[] { BasisCameraBindingMode.WorldSpace, BasisCameraBindingMode.SubjectYaw, BasisCameraBindingMode.WorldSpace })
            {
                BasisCameraModifierSolver.SetBindingInPlace(stack, state, binding, context.Subject, stood);
                Near(stood, Run(stack, state, context, 3f).Position, 0.01f, binding.ToString());
            }
        }

        [TestCase(4f, 1f, 1)]
        [TestCase(4f, 1f, 2)]
        [TestCase(60f, 1f, 1)]
        [TestCase(60f, 1f, 2)]
        [TestCase(4f, 0.1f, 1)]
        [TestCase(4f, 0.1f, 2)]
        [TestCase(4f, 5f, 1)]
        [TestCase(4f, 5f, 2)]
        public void WorldAxes_WithAMovingSubject_NeitherJumpNorKeepTheTrail(float speed, float scale, int style)
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.SubjectYaw);
            stack.follow.damping = BasisCameraFollowSettings.Default.damping;
            stack.follow.moveStyle = (BasisCameraMoveStyle)style;
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(default, 70f, scale));
            Vector3 stood = StackFixture.Settle(stack, state, context).Position - context.Subject.AnchorPos;
            Vector3 step = new Vector3(0f, 0f, speed * scale * context.DeltaTime);
            Vector3 before = default;
            float most = 0f;
            for (int Index = 0; Index < 600; Index++)
            {
                if (Index == 300)
                {
                    // As the button does it: the subject has already gone on.
                    BasisCameraSubject now = context.Subject;
                    now.AnchorPos += step;
                    BasisCameraModifierSolver.SetBindingInPlace(stack, state, BasisCameraBindingMode.WorldSpace, now, state.PreviousPosition);
                }
                context.Subject.AnchorPos += step;
                context.Subject.LookPoint += step;
                Vector3 behind = BasisCameraModifierSolver.Solve(stack, state, context).Position - context.Subject.AnchorPos;
                if (Index >= 300)
                {
                    most = Mathf.Max(most, Vector3.Distance(behind, before));
                }
                before = behind;
            }
            Assert.That(most, Is.LessThan(0.03f * scale), "beside the subject from one frame to the next");
            Near(stood, Run(stack, state, context, 10f).Position - context.Subject.AnchorPos, 0.02f * scale, "after they stopped");
        }

        [Test]
        public void FacingThemStartsInFront_AsFarAwayAsTheCameraWas()
        {
            foreach (Vector3 offset in new[] { new Vector3(2f, 0.3f, 0f), new Vector3(0f, 0.3f, -2f), new Vector3(1.2f, 0.3f, 1.6f) })
            {
                BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
                stack.follow.positionOffset = offset;
                BasisCameraModifierState state = StackFixture.State();
                BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(default, 90f));
                Vector3 stood = StackFixture.Settle(stack, state, context).Position;
                BasisCameraModifierSolver.SetBindingInPlace(stack, state, BasisCameraBindingMode.FaceSubject, context.Subject, stood);
                Near(new Vector3(2f, 0.3f, 0f), Run(stack, state, context, 5f).Position, 0.02f, offset.ToString());
            }
        }

        [Test]
        public void AStrafeAtFullTracking_DoesNotThrowTheCameraAway()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.SubjectYaw);
            stack.follow.positionOffset = new Vector3(1f, 0f, 2f);
            stack.follow.lateralTracking = 1f;
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(default, 45f));
            StackFixture.Settle(stack, state, context);
            for (int Index = 0; Index < 300; Index++)
            {
                context.Subject.AnchorPos += context.Subject.Yaw * new Vector3(10f * context.DeltaTime, 0f, 0f);
                BasisCameraModifierSolver.Solve(stack, state, context);
            }
            BasisCameraModifierSolver.SetBindingInPlace(stack, state, BasisCameraBindingMode.WorldSpace, context.Subject, state.PreviousPosition);
            Assert.That(stack.follow.positionOffset.magnitude, Is.LessThan(5f));
        }

        [Test]
        public void WorldAxes_KeepWhereTheCameraWasFlown()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.SubjectYaw);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(default, 50f));
            context.OperatorReturnDelay = 2f;
            StackFixture.Settle(stack, state, context);
            Vector3 flown = Push(stack, state, context, new Vector3(1f, 0.5f, -6f)).Position;
            BasisCameraModifierSolver.SetBindingInPlace(stack, state, BasisCameraBindingMode.WorldSpace, context.Subject, flown);
            Near(flown, Run(stack, state, context, 6f).Position, 0.01f, "and it is not taken back after the delay");
        }

        [TestCase(false, 0f)]
        [TestCase(true, 0f)]
        [TestCase(false, 1f)]
        [TestCase(true, 1f)]
        public void WithPanningOffTheAimStaysOnTheSubject(bool turnedAwayBefore, float softness)
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            stack.lookAt.softness = softness;
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.OperatorReturnDelay = float.PositiveInfinity;
            Quaternion onSubject = StackFixture.Settle(stack, state, context).Rotation;
            context.OperatorYaw = 2f;
            context.OperatorPitch = 1f;
            if (turnedAwayBefore)
            {
                Assert.That(Quaternion.Angle(onSubject, Run(stack, state, context, 0.2f).Rotation), Is.GreaterThan(5f));
            }
            stack.lookAt.panning = BasisCameraPanning.Off;
            Assert.That(Quaternion.Angle(onSubject, Run(stack, state, context, 5f).Rotation), Is.LessThan(0.2f));
        }

        [TestCase(BasisCameraPanning.Horizontal)]
        [TestCase(BasisCameraPanning.Vertical)]
        public void PanningOneWay_KeepsTheOtherOnTheSubject(BasisCameraPanning panning)
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            stack.lookAt.panning = panning;
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.OperatorReturnDelay = float.PositiveInfinity;
            Quaternion onSubject = StackFixture.Settle(stack, state, context).Rotation;
            context.OperatorYaw = 2f;
            context.OperatorPitch = 1f;
            Vector3 before = onSubject * Vector3.forward, after = Run(stack, state, context, 0.2f).Rotation * Vector3.forward;
            float across = Vector2.Angle(new Vector2(before.x, before.z), new Vector2(after.x, after.z)), up = Mathf.Abs(Mathf.Asin(after.y) - Mathf.Asin(before.y)) * Mathf.Rad2Deg;
            bool isAcross = panning == BasisCameraPanning.Horizontal;
            Assert.That(isAcross ? across : up, Is.GreaterThan(5f));
            Assert.That(isAcross ? up : across, Is.LessThan(0.2f));
        }

        [Test]
        public void PanningSavedAsASwitch_StaysOff()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            stack.lookAt.noPanning = true;
            stack.Sanitize();
            Assert.That(stack.lookAt.panning, Is.EqualTo(BasisCameraPanning.Off));
        }

        /// <summary>Its marker is in a hand: the camera is where the hand is, still turns to the subject, and eases off from there once let go.</summary>
        [TestCase(BasisCameraPositionModifier.FollowSubject, 0f)]
        [TestCase(BasisCameraPositionModifier.FollowSubject, 1f)]
        [TestCase(BasisCameraPositionModifier.FreeFly, 0f)]
        public void AHeldCameraIsWhereTheHandIs_AndLooksAtTheSubject(BasisCameraPositionModifier position, float softness)
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            stack.positionModifier = position;
            stack.follow.damping = Vector3.one;
            stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            stack.lookAt.softness = softness;
            stack.lookAt.panning = BasisCameraPanning.Off;
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            StackFixture.Settle(stack, state, context);
            context.IsHeld = true;
            BasisCameraPose held = default;
            for (int step = 0; step < 600; step++)
            {
                context.HeldPosition = context.Subject.AnchorPos + Quaternion.Euler(0f, step < 300 ? step : 300f, 0f) * new Vector3(0f, 1f, 3f);
                held = BasisCameraModifierSolver.Solve(stack, state, context);
                Near(context.HeldPosition, held.Position, 1e-4f, "in the hand");
            }
            Assert.That(Vector3.Angle(held.Rotation * Vector3.forward, context.Subject.LookPoint - held.Position), Is.LessThan(softness > 0f ? 10f : 1f));
            context.IsHeld = false;
            Near(held.Position, BasisCameraModifierSolver.Solve(stack, state, context).Position, 0.25f, "an ease from there, no jump");
        }

        [Test]
        public void WithNoDelayThePushEasesBackAtOnce()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            Vector3 home = StackFixture.Settle(stack, state, context).Position;
            Push(stack, state, context, new Vector3(1f, 0f, 0f));
            Assert.That(Vector3.Distance(home, Run(stack, state, context, 0.5f).Position), Is.LessThan(0.6f));
        }

        [Test]
        public void WithReturningOffTheFlownSpotStays()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.OperatorReturnDelay = float.PositiveInfinity;
            StackFixture.Settle(stack, state, context);
            Vector3 flown = Push(stack, state, context, new Vector3(1f, 0.5f, 0f)).Position;
            Near(flown, Run(stack, state, context, 30f).Position, 1e-3f, "stays at the flown spot");
        }

        [Test]
        public void APushTurnsWithTheSubjectItsCameraTurnsWith()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.SubjectYaw);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.OperatorReturnDelay = float.PositiveInfinity;
            StackFixture.Settle(stack, state, context);
            Vector3 before = Push(stack, state, context, new Vector3(1f, 0f, 1f)).Position - context.Subject.AnchorPos;
            Quaternion turn = BasisCameraDamping.Yaw(90f);
            context.Subject.Yaw = turn * context.Subject.Yaw;
            Vector3 after = Run(stack, state, context, 30f).Position - context.Subject.AnchorPos;
            Near(turn * before, after, 0.02f, "keeps its angle round the subject");
        }

        [Test]
        public void LeavingFlyKeepsTheFlownSpotAsTheOffsetOnWorldAxes()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.WorldSpace);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            context.OperatorReturnDelay = 2f;
            StackFixture.Settle(stack, state, context);
            Vector3 flown = Push(stack, state, context, new Vector3(1f, 0.5f, 0f)).Position;
            Assert.That(BasisCameraModifierSolver.CommitOperatorOffset(stack, state, flown), Is.True);
            Near(new Vector3(1f, 0.5f, 2f), stack.follow.positionOffset, 1e-3f);
            Near(flown, Run(stack, state, context, 5f).Position, 1e-3f, "stays at the flown spot");
            BasisCameraSolveContext moved = StackFixture.Context(StackFixture.Subject(new Vector3(3f, 0f, 0f), 90f));
            Near(new Vector3(4f, 0.5f, 2f), StackFixture.Settle(stack, state, moved, 480).Position, 1e-3f, "world axes ignore the turn");
        }

        [Test]
        public void LeavingFlyKeepsTheFlownSpotAsTheOffsetTurningWithTheSubject()
        {
            BasisCameraModifierStack stack = Following(BasisCameraBindingMode.SubjectYaw);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(default, 90f));
            context.OperatorReturnDelay = 2f;
            StackFixture.Settle(stack, state, context);
            Vector3 flown = Push(stack, state, context, new Vector3(0f, 0f, 1f)).Position;
            Assert.That(BasisCameraModifierSolver.CommitOperatorOffset(stack, state, flown), Is.True);
            Near(flown, Run(stack, state, context, 5f).Position, 1e-3f, "stays at the flown spot");
            BasisCameraSolveContext turned = StackFixture.Context(StackFixture.Subject(default, 180f));
            Near(BasisCameraDamping.Yaw(180f) * stack.follow.positionOffset, StackFixture.Settle(stack, state, turned, 480).Position, 1e-3f, "the new offset turns with the subject");
        }

        [Test]
        public void WithoutFollowLeavingFlyChangesNothing()
        {
            BasisCameraModifierStack stack = StackFixture.PositionOnly(BasisCameraPositionModifier.FreeFly);
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context();
            StackFixture.Settle(stack, state, context);
            Vector3 flown = Push(stack, state, context, new Vector3(1f, 0f, 0f)).Position;
            Vector3 offset = stack.follow.positionOffset;
            Assert.That(BasisCameraModifierSolver.CommitOperatorOffset(stack, state, flown), Is.False);
            Assert.That(stack.follow.positionOffset, Is.EqualTo(offset));
            Near(flown, Run(stack, state, context, 3f).Position, 1e-4f);
        }
    }
}
