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
            Near(new Vector3(4f, 0.5f, 2f), StackFixture.Settle(stack, state, moved).Position, 1e-3f, "world axes ignore the turn");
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
            Near(BasisCameraDamping.Yaw(180f) * stack.follow.positionOffset, StackFixture.Settle(stack, state, turned).Position, 1e-3f, "the new offset turns with the subject");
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
