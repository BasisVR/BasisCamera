using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraTurnsWithSubjectTests
    {
        private const float Step = 1f / 60f;
        private static readonly Vector3 Anchor = new Vector3(0f, 1.6f, 0f);

        private static float Heading(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        private static BasisCameraModifierStack Stack() => new BasisCameraModifierStack
        {
            positionModifier = BasisCameraPositionModifier.FollowSubject,
            rotationModifier = BasisCameraRotationModifier.LookAtSubject,
            follow = SideOffset(),
        };

        private static BasisCameraFollowSettings SideOffset()
        {
            BasisCameraFollowSettings follow = BasisCameraFollowSettings.Default;
            follow.positionOffset = new Vector3(0.5f, 0f, 1.4f);
            follow.moveStyle = BasisCameraMoveStyle.Smooth;
            follow.damping = new Vector3(0.35f, 0.5f, 0.5f);
            return follow;
        }

        private static BasisCameraPose Solve(BasisCameraModifierStack stack, BasisCameraModifierState state, float yaw, float time)
        {
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(Anchor, yaw), Step);
            context.Time = time;
            context.OperatorPosition = Anchor + new Vector3(0.5f, 0f, 1.4f);
            return BasisCameraModifierSolver.Solve(stack, state, context);
        }

        private static void TurnAndWiggle(BasisCameraModifierStack stack, out float jitter, out float bearing)
        {
            BasisCameraModifierState state = StackFixture.State();
            float previous = float.NaN;
            jitter = 0f;
            bearing = 0f;
            int samples = 0;
            for (int i = 0; i < 60 * 9; i++)
            {
                float t = i * Step;
                float yaw = t < 1f ? 0f : t < 2f ? (t - 1f) * 120f : 120f;
                bool wiggling = t >= 3f && t < 5f;
                if (wiggling)
                {
                    yaw += 8f * Mathf.Sin(2f * Mathf.PI * 2f * (t - 3f));
                }
                BasisCameraPose pose = Solve(stack, state, yaw, t);
                float aim = Heading(pose.Rotation * Vector3.forward);
                if (wiggling && !float.IsNaN(previous))
                {
                    jitter += Mathf.Abs(BasisCameraDamping.NormalizeAngle(aim - previous));
                    samples++;
                }
                previous = aim;
                bearing = Heading(pose.Position - Anchor);
            }
            jitter /= Mathf.Max(1, samples);
        }

        [Test]
        public void AfterATurnTheCameraRealignsWithTheSubjectsFrontExactly()
        {
            TurnAndWiggle(Stack(), out _, out float bearing);
            float expected = 120f + Mathf.Atan2(0.5f, 1.4f) * Mathf.Rad2Deg;
            Assert.That(Mathf.Abs(BasisCameraDamping.NormalizeAngle(bearing - expected)), Is.LessThan(0.05f), $"bearing {bearing}");
        }

        [Test]
        public void AHipWiggleBarelyMovesTheCamera()
        {
            TurnAndWiggle(Stack(), out float jitter, out _);
            Assert.That(jitter, Is.LessThan(0.2f), "mean aim change in degrees a frame while the hips wiggle 8 degrees at 2 Hz");
        }

        [Test]
        public void ATurnIsFollowedSmoothlyNotSnapped()
        {
            BasisCameraModifierStack stack = Stack();
            BasisCameraModifierState state = StackFixture.State();
            for (int i = 0; i < 60; i++)
            {
                Solve(stack, state, 0f, i * Step);
            }
            for (int i = 0; i < 12; i++)
            {
                Solve(stack, state, 90f, 1f + i * Step);
            }
            Assert.That(state.TurnYaw, Is.InRange(5f, 60f));
            for (int i = 0; i < 60 * 8; i++)
            {
                Solve(stack, state, 90f, 2f + i * Step);
            }
            Assert.That(state.TurnYaw, Is.EqualTo(90f).Within(0.01f));
        }
    }
}
