using Basis.Cinematics;
using Basis.Scripts.Common;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraDirectionTests
    {
        private const float Step = 1f / 60f;
        private static readonly Vector3 Anchor = new Vector3(0f, 1.6f, 0f);

        private static float Heading(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        private static BasisCameraModifierStack Stack(BasisCameraPositionModifier modifier, BasisCameraBindingMode mode)
        {
            BasisCameraModifierStack stack = StackFixture.PositionOnly(modifier);
            stack.follow.positionOffset = new Vector3(0f, 0f, 1.4f);
            stack.follow.bindingMode = mode;
            return stack;
        }

        private static Vector3 Settle(BasisCameraModifierStack stack, BasisCameraModifierState state, float yaw, int frames = 1)
        {
            BasisCameraPose pose = default;
            for (int Index = 0; Index < frames; Index++)
            {
                pose = BasisCameraModifierSolver.Solve(stack, state, StackFixture.Context(StackFixture.Subject(Anchor, yaw), Step));
            }
            return pose.Position - Anchor;
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject)]
        public void TheAngleStandsTheCameraRoundTheSubjectFromTheirFront(BasisCameraPositionModifier modifier)
        {
            BasisCameraModifierStack stack = Stack(modifier, BasisCameraBindingMode.SubjectYaw);
            stack.Direction = 90f;
            Assert.That(Heading(Settle(stack, StackFixture.State(), 0f)), Is.EqualTo(90f).Within(0.1f));
            Assert.That(Heading(Settle(stack, StackFixture.State(), 40f)), Is.EqualTo(130f).Within(0.1f));
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject)]
        public void AFixedAngleIgnoresTheSubjectTurning(BasisCameraPositionModifier modifier)
        {
            BasisCameraModifierStack stack = Stack(modifier, BasisCameraBindingMode.WorldSpace);
            stack.Direction = -60f;
            Assert.That(Heading(Settle(stack, StackFixture.State(), 120f)), Is.EqualTo(-60f).Within(0.1f));
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject)]
        public void ANewAngleSwingsRoundTheSubjectInsteadOfThroughThem(BasisCameraPositionModifier modifier)
        {
            BasisCameraModifierStack stack = Stack(modifier, BasisCameraBindingMode.WorldSpace);
            BasisCameraModifierState state = StackFixture.State();
            float radius = Settle(stack, state, 0f, 30).magnitude;
            stack.Direction = 170f;
            for (int Index = 0; Index < 240; Index++)
            {
                Assert.That(Settle(stack, state, 0f).magnitude, Is.EqualTo(radius).Within(radius * 0.02f));
            }
            Assert.That(Heading(Settle(stack, state, 0f)), Is.EqualTo(170f).Within(1f));
        }

        private static readonly BasisCameraBindingMode[] Bindings = { BasisCameraBindingMode.SubjectYaw, BasisCameraBindingMode.WorldSpace, BasisCameraBindingMode.SimpleFollow, BasisCameraBindingMode.FaceSubject };

        private static Vector3 Orbiting(BasisCameraModifierStack stack, BasisCameraModifierState state, float seconds, int fps, Vector3 velocity, ref Vector3 at, out BasisCameraPose pose)
        {
            pose = default;
            for (int Index = 0; Index < Mathf.RoundToInt(seconds * fps); Index++)
            {
                at += velocity / fps;
                pose = BasisCameraModifierSolver.Solve(stack, state, StackFixture.Context(StackFixture.Subject(at, 20f), 1f / fps));
            }
            return pose.Position - at;
        }

        [Test]
        public void OrbitSpeedTakesTheCameraRound_AtTheSameDistanceAndHeight([ValueSource(nameof(Bindings))] BasisCameraBindingMode binding, [Values(-90f, 30f)] float speed, [Values(30, 144)] int fps)
        {
            BasisCameraModifierStack stack = Stack(BasisCameraPositionModifier.FollowSubject, binding);
            stack.follow.positionOffset = new Vector3(0f, 0.4f, 1.8f);
            stack.follow.damping = BasisCameraFollowSettings.Default.damping;
            stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            BasisCameraModifierState state = StackFixture.State();
            Vector3 at = Anchor;
            float from = Heading(Orbiting(stack, state, 12f, fps, Vector3.zero, ref at, out _)), direction = stack.follow.direction;
            stack.follow.orbitSpeed = speed;
            for (int second = 1; second <= 9; second++)
            {
                Vector3 place = Orbiting(stack, state, 1f, fps, Vector3.zero, ref at, out BasisCameraPose pose);
                Assert.That(Mathf.DeltaAngle(from + speed * second, Heading(place)), Is.EqualTo(0f).Within(0.5f), "after " + second);
                Assert.That(new Vector2(place.x, place.z).magnitude, Is.EqualTo(1.8f).Within(0.01f));
                Assert.That(place.y, Is.EqualTo(0.4f).Within(0.01f));
                Assert.That(Vector3.Angle(pose.Rotation * Vector3.forward, StackFixture.Subject(at, 20f).LookPoint - pose.Position), Is.LessThan(0.5f), "looks at them");
            }
            Assert.That(stack.follow.direction, Is.EqualTo(direction), "the stack is what is saved");

            Vector3 stood = Orbiting(stack, state, 0.5f, fps, Vector3.zero, ref at, out _);
            BasisCameraModifierSolver.StopOrbit(stack, state);
            Assert.That(Vector3.Distance(stood, Orbiting(stack, state, 5f, fps, Vector3.zero, ref at, out _)), Is.LessThan(0.01f), "0 stays there");
            if (binding != BasisCameraBindingMode.SimpleFollow)
            {
                BasisCameraModifierState again = StackFixture.State();
                Assert.That(Vector3.Distance(stood, Orbiting(stack, again, 12f, fps, Vector3.zero, ref at, out _)), Is.LessThan(0.01f), "and there after loading");
            }
        }

        [Test]
        public void AnOrbitRoundAWalkerHasNoSteps([ValueSource(nameof(Bindings))] BasisCameraBindingMode binding)
        {
            BasisCameraModifierStack stack = Stack(BasisCameraPositionModifier.FollowSubject, binding);
            stack.follow.damping = BasisCameraFollowSettings.Default.damping;
            stack.follow.lateralTracking = 0f;
            stack.follow.orbitSpeed = 45f;
            BasisCameraModifierState state = StackFixture.State();
            Vector3 at = Anchor, walk = new Vector3(1f, 0f, 1f);
            Orbiting(stack, state, 5f, 60, walk, ref at, out _);
            Vector3 before = Orbiting(stack, state, 1f / 60f, 60, walk, ref at, out _), last = default;
            for (int frame = 0; frame < 480; frame++)
            {
                Vector3 now = Orbiting(stack, state, 1f / 60f, 60, walk, ref at, out _), step = now - before;
                Assert.That(step.magnitude, Is.LessThan(0.05f), "frame " + frame);
                Assert.That(frame == 0 ? 0f : (step - last).magnitude, Is.LessThan(0.002f), "frame " + frame);
                Assert.That(now.magnitude, Is.EqualTo(1.4f).Within(0.35f));
                last = step;
                before = now;
            }
        }

        [Test]
        public void AnOrbitWaitsWhileTheCameraIsMovedByHand()
        {
            BasisCameraModifierStack stack = Stack(BasisCameraPositionModifier.FollowSubject, BasisCameraBindingMode.WorldSpace);
            stack.follow.orbitSpeed = 45f;
            BasisCameraModifierState state = StackFixture.State();
            BasisCameraSolveContext context = StackFixture.Context(StackFixture.Subject(Anchor));
            BasisCameraModifierSolver.Solve(stack, state, context);
            float turned = state.Turned;
            context.OperatorMove = new Vector3(0f, 0.001f, 0f);
            for (int Index = 0; Index < 60; Index++)
            {
                BasisCameraModifierSolver.Solve(stack, state, context);
            }
            Assert.That(state.Turned, Is.EqualTo(turned));
            context.OperatorMove = Vector3.zero;
            BasisCameraModifierSolver.Solve(stack, state, context);
            Assert.That(state.Turned, Is.GreaterThan(turned));
        }

        [Test]
        public void AGlancingHeadIsFollowedGently()
        {
            BasisCameraModifierStack stack = Stack(BasisCameraPositionModifier.FollowSubject, BasisCameraBindingMode.SubjectYaw);
            stack.subject.facing = BasisCameraFacing.Head;
            BasisCameraModifierState state = StackFixture.State();
            float start = Heading(Settle(stack, state, 0f, 10));
            Assert.That(Mathf.Abs(Heading(Settle(stack, state, 60f)) - start), Is.LessThan(6f));
            Assert.That(Heading(Settle(stack, state, 60f, 1200)) - start, Is.EqualTo(60f).Within(1f));
        }

        [Test]
        public void BadValuesAreRepaired()
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack();
            stack.follow.direction = float.NaN;
            stack.subject.facing = (BasisCameraFacing)9;
            stack.Sanitize();
            Assert.That(stack.follow.direction, Is.EqualTo(0f));
            Assert.That(stack.subject.facing, Is.EqualTo(BasisCameraFacing.Body));
        }

        [Test]
        public void AMarkerHidesCloseUpAndReturnsOnlyOnceMovedAway()
        {
            Assert.That(BasisCameraDetachedMarkers.InTheWay(0.15f, false, 1f), Is.False);
            Assert.That(BasisCameraDetachedMarkers.InTheWay(0.1f, false, 1f), Is.True);
            Assert.That(BasisCameraDetachedMarkers.InTheWay(0.15f, true, 1f), Is.True);
            Assert.That(BasisCameraDetachedMarkers.InTheWay(0.25f, true, 1f), Is.False);
            Bounds box = new Bounds(Vector3.zero, Vector3.one);
            Assert.That(BasisCameraDetachedMarkers.DistanceToBox(new Vector3(0f, 0f, 2f), Matrix4x4.identity, box), Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(BasisCameraDetachedMarkers.DistanceToBox(Vector3.zero, Matrix4x4.identity, box), Is.EqualTo(0f).Within(1e-4f));
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(180f)]
        public void TheBodyFacesItsToesHoweverTheRigWasAuthored(float authored)
        {
            Quaternion basis = Quaternion.Euler(0f, authored, 0f);
            Quaternion rest = basis * Quaternion.Euler(-90f, 0f, 25f);
            BasisTransformMapping mapping = new BasisTransformMapping();
            mapping.TposeFromRoot[HumanBodyBones.Hips] = new BasisCalibratedCoords(Vector3.zero, rest);
            mapping.AvatarForwards = basis * Vector3.forward;
            mapping.AvatarUpwards = Vector3.up;
            Quaternion root = Quaternion.Euler(0f, 37f, 0f);
            Vector3 facing = BasisHandHeldCameraInteractable.BoneFacing(root * rest, mapping, HumanBodyBones.Hips) * Vector3.forward;
            Assert.That(Vector3.Angle(facing, root * basis * Vector3.forward), Is.LessThan(0.1f));
        }

        [TestCase(0f, 0f, 0f, false, true, TestName = "OnTopOf_OnTheBody")]
        [TestCase(0f, 0f, -0.3f, false, true, TestName = "OnTopOf_BetweenTheViewAndTheBody")]
        [TestCase(0f, 0f, 2f, false, true, TestName = "OnTopOf_RightBehindTheBody")]
        [TestCase(0.5f, 0f, 0f, false, false, TestName = "OnTopOf_BesideTheBody")]
        [TestCase(0.17f, 0f, 0f, false, false, TestName = "OnTopOf_JustClear")]
        [TestCase(0.17f, 0f, 0f, true, true, TestName = "OnTopOf_JustClearWhileHidden")]
        public void AMarkerOnTheCameraHides(float x, float y, float z, bool hidden, bool expected)
        {
            Matrix4x4 body = Matrix4x4.Scale(Vector3.one * 0.01f);
            Bounds bounds = new Bounds(Vector3.zero, new Vector3(20f, 14f, 4f));
            Assert.That(BasisCameraDetachedMarkers.OnTopOf(new Vector3(0f, 0f, -0.6f), new Vector3(x, y, z), 0.05f, body, bounds, hidden, 1f), Is.EqualTo(expected));
        }
    }
}
