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
            stack.framing.directionOffset = new Vector3(0f, 0f, 1.4f);
            stack.follow.bindingMode = mode;
            stack.framing.bindingMode = mode;
            stack.orbit.followSubjectHeading = mode == BasisCameraBindingMode.SubjectYaw;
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
        [TestCase(BasisCameraPositionModifier.FrameSubject)]
        [TestCase(BasisCameraPositionModifier.Orbit)]
        public void TheAngleStandsTheCameraRoundTheSubjectFromTheirFront(BasisCameraPositionModifier modifier)
        {
            BasisCameraModifierStack stack = Stack(modifier, BasisCameraBindingMode.SubjectYaw);
            stack.Direction = 90f;
            Assert.That(Heading(Settle(stack, StackFixture.State(), 0f)), Is.EqualTo(90f).Within(0.1f));
            Assert.That(Heading(Settle(stack, StackFixture.State(), 40f)), Is.EqualTo(130f).Within(0.1f));
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject)]
        [TestCase(BasisCameraPositionModifier.FrameSubject)]
        [TestCase(BasisCameraPositionModifier.Orbit)]
        public void AFixedAngleIgnoresTheSubjectTurning(BasisCameraPositionModifier modifier)
        {
            BasisCameraModifierStack stack = Stack(modifier, BasisCameraBindingMode.WorldSpace);
            stack.Direction = -60f;
            Assert.That(Heading(Settle(stack, StackFixture.State(), 120f)), Is.EqualTo(-60f).Within(0.1f));
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject)]
        [TestCase(BasisCameraPositionModifier.FrameSubject)]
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

        [Test]
        public void AGlancingHeadIsFollowedGently()
        {
            BasisCameraModifierStack stack = Stack(BasisCameraPositionModifier.Orbit, BasisCameraBindingMode.SubjectYaw);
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
            stack.framing.direction = 900f;
            stack.subject.facing = (BasisCameraFacing)9;
            stack.Sanitize();
            Assert.That(stack.follow.direction, Is.EqualTo(0f));
            Assert.That(stack.framing.direction, Is.EqualTo(180f));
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
