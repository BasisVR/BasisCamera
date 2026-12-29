using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraFaceSubjectTests
    {
        private const float Step = 1f / 60f;
        private static readonly Vector3 Anchor = new Vector3(0f, 1.6f, 0f);

        private static float Heading(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        private static BasisCameraModifierStack Stack()
        {
            var stack = new BasisCameraModifierStack
            {
                positionModifier = BasisCameraPositionModifier.FollowSubject,
                rotationModifier = BasisCameraRotationModifier.LookAtSubject,
            };
            stack.follow.bindingMode = BasisCameraBindingMode.FaceSubject;
            stack.follow.positionOffset = new Vector3(0f, 0f, 1.4f);
            return stack;
        }

        private static BasisCameraPose Solve(BasisCameraModifierStack stack, BasisCameraModifierState state, float yaw, float time)
        {
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(Anchor, yaw), Step);
            context.Time = time;
            context.OperatorPosition = Anchor + new Vector3(0f, 0f, 1.4f);
            return BasisCameraModifierSolver.Solve(stack, state, context);
        }

        [Test]
        public void TheDefaultsAreQualityFirst()
        {
            BasisCameraFollowSettings follow = BasisCameraFollowSettings.Default;
            Assert.That(follow.faceSmoothing, Is.EqualTo(1.5f));
            Assert.That(follow.faceDeadZone, Is.EqualTo(15f));
            Assert.That(follow.faceDelay, Is.EqualTo(0.4f));
        }

        [Test]
        public void AWiggleInsideTheDeadZoneLeavesTheCameraStill()
        {
            BasisCameraModifierStack stack = Stack();
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraPose pose = default;
            for (int i = 0; i < 60; i++)
            {
                pose = Solve(stack, state, 0f, i * Step);
            }
            Vector3 still = pose.Position;
            float moved = 0f;
            for (int i = 0; i < 120; i++)
            {
                float t = 1f + i * Step;
                pose = Solve(stack, state, 8f * Mathf.Sin(2f * Mathf.PI * 2f * (t - 1f)), t);
                moved = Mathf.Max(moved, Vector3.Distance(still, pose.Position));
            }
            Assert.That(moved, Is.LessThan(1e-4f));
        }

        [Test]
        public void ATurnPastTheDeadZoneWaitsForTheDelayThenFacesTheSubjectSquarely()
        {
            BasisCameraModifierStack stack = Stack();
            BasisCameraModifierState state = StackFixture.State();
            for (int i = 0; i < 60; i++)
            {
                Solve(stack, state, 0f, i * Step);
            }
            for (int i = 0; i < 18; i++)
            {
                Solve(stack, state, 90f, 1f + i * Step);
            }
            Assert.That(state.FaceYaw, Is.EqualTo(0f));
            BasisCameraPose pose = default;
            for (int i = 0; i < 60 * 6; i++)
            {
                pose = Solve(stack, state, 90f, 1.3f + i * Step);
            }
            Assert.That(state.FaceYaw, Is.EqualTo(90f));
            // Steady rests once it is within a few millimetres.
            Assert.That(Mathf.Abs(Heading(pose.Position - Anchor) - 90f), Is.LessThan(0.2f));
        }

        [Test]
        public void TheSmoothingSettingSetsHowFastItTurns()
        {
            float After(float smoothing)
            {
                BasisCameraModifierStack stack = Stack();
                stack.follow.faceSmoothing = smoothing;
                stack.follow.faceDelay = 0f;
                BasisCameraModifierState state = StackFixture.State();
                for (int i = 0; i < 60; i++)
                {
                    Solve(stack, state, 0f, i * Step);
                }
                for (int i = 0; i < 30; i++)
                {
                    Solve(stack, state, 90f, 1f + i * Step);
                }
                return state.FaceYaw;
            }
            Assert.That(After(0.5f), Is.GreaterThan(After(3f) + 20f));
        }

        [Test]
        public void AnOlderSettingsFileGetsTheFaceSubjectDefaults()
        {
            var settings = JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"settingsVersion\":13}");
            settings.modifiers.follow.faceDeadZone = 0f;
            settings.modifiers.follow.faceDelay = 0f;
            BasisHandHeldCameraUI.MigrateSettingsForTest(settings);
            Assert.That(settings.modifiers.follow.faceDeadZone, Is.EqualTo(15f));
            Assert.That(settings.modifiers.follow.faceDelay, Is.EqualTo(0.4f));
        }

        [Test]
        public void AnOlderFilesUntouchedSideOffsetGoesToZeroAndAChosenOneStays()
        {
            Vector3 Load(int version, float x)
            {
                var settings = JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"settingsVersion\":" + version + "}");
                settings.modifiers.follow.positionOffset = new Vector3(x, 0f, 2.139f);
                BasisHandHeldCameraUI.MigrateSettingsForTest(settings);
                return settings.modifiers.follow.positionOffset;
            }
            Assert.That(Load(14, 0.5f), Is.EqualTo(new Vector3(0f, 0f, 2.139f)));
            Assert.That(Load(14, 0.8f).x, Is.EqualTo(0.8f));
            Assert.That(Load(15, 0.5f).x, Is.EqualTo(0.5f));
        }
    }
}
