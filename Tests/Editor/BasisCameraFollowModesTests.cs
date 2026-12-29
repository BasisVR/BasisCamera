using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>Follow modes are names for the modifier stack: applying one reads back as itself, whatever was fitted.</summary>
    public class BasisCameraFollowModesTests
    {
        [Test]
        public void TheHeadIsTheOneOfThisFrame_NotTheLastPictureDrawn()
        {
            Pose now = new Pose(new Vector3(0f, 1.6f, 0.011f), Quaternion.Euler(0f, 10f, 0f));
            Pose drawnLast = new Pose(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            Assert.That(BasisCameraSubjectAim.EyesNow(false, true, now, drawnLast), Is.EqualTo(now));
            Assert.That(BasisCameraSubjectAim.EyesNow(true, true, now, drawnLast), Is.EqualTo(drawnLast));
            Assert.That(BasisCameraSubjectAim.EyesNow(false, false, now, drawnLast), Is.EqualTo(drawnLast));
        }

        [Test]
        public void EveryModeReadsBackAsItself_FromEveryStack()
        {
            foreach (BasisCameraFollowMode from in BasisCameraFollowModes.Ordered)
            {
                foreach (BasisCameraFollowMode to in BasisCameraFollowModes.Ordered)
                {
                    BasisCameraModifierStack stack = new BasisCameraModifierStack();
                    BasisCameraFollowModes.Apply(stack, from);
                    Assert.That(BasisCameraFollowModes.Apply(stack, to), Is.EqualTo(from != to));
                    Assert.That(BasisCameraFollowModes.Of(stack), Is.EqualTo(to));
                    stack.Sanitize();
                    Assert.That(BasisCameraFollowModes.Of(stack), Is.EqualTo(to));
                }
            }
        }

        [Test]
        public void FacingThemIsAWayToFollow_AndStaysWhenFollowIsChosenAgain()
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack();
            BasisCameraFollowModes.Apply(stack, BasisCameraFollowMode.Follow);
            BasisCameraFollowModes.SetBinding(stack, BasisCameraBindingMode.FaceSubject);
            Assert.That(BasisCameraFollowModes.Of(stack), Is.EqualTo(BasisCameraFollowMode.Follow));
            Assert.That(BasisCameraFollowModes.Apply(stack, BasisCameraFollowMode.Follow), Is.False);
            BasisCameraFollowModes.Apply(stack, BasisCameraFollowMode.Dolly);
            BasisCameraFollowModes.Apply(stack, BasisCameraFollowMode.Follow);
            Assert.That(stack.follow.bindingMode, Is.EqualTo(BasisCameraBindingMode.FaceSubject));
        }

        [Test]
        public void EveryPlaceGoesWithEveryAim_AndNeitherChangesTheOther()
        {
            foreach (BasisCameraFollowMode mode in BasisCameraFollowModes.Ordered)
            {
                foreach (BasisCameraRotationModifier aim in BasisCameraModifiers.RotationModifiers)
                {
                    string pair = mode + " with " + aim;
                    BasisCameraModifierStack placeFirst = new BasisCameraModifierStack();
                    BasisCameraFollowModes.Apply(placeFirst, mode);
                    placeFirst.rotationModifier = aim;
                    placeFirst.Sanitize();
                    Assert.That((BasisCameraFollowModes.Of(placeFirst), placeFirst.rotationModifier), Is.EqualTo(((BasisCameraFollowMode?)mode, aim)), pair);

                    BasisCameraModifierStack aimFirst = new BasisCameraModifierStack { rotationModifier = aim };
                    BasisCameraFollowModes.Apply(aimFirst, mode);
                    Assert.That(BasisCameraModifierStack.Matches(placeFirst, aimFirst), Is.True, pair);

                    bool somebody = mode == BasisCameraFollowMode.Follow ||
                        aim == BasisCameraRotationModifier.LookAtSubject || aim == BasisCameraRotationModifier.MatchSubject;
                    Assert.That(placeFirst.NeedsSubject, Is.EqualTo(somebody), pair);
                }
            }
        }

        [Test]
        public void EveryPairSolvesToAPlaceAndAnAim()
        {
            foreach (BasisCameraFollowMode mode in BasisCameraFollowModes.Ordered)
            {
                foreach (BasisCameraRotationModifier aim in BasisCameraModifiers.RotationModifiers)
                {
                    BasisCameraModifierStack stack = new BasisCameraModifierStack { rotationModifier = aim };
                    BasisCameraFollowModes.Apply(stack, mode);
                    BasisCameraModifierState state = new BasisCameraModifierState();
                    Vector3 from = new Vector3(3f, 1f, 3f);
                    Quaternion turned = Quaternion.Euler(0f, 90f, 0f);
                    state.Seed(from, turned, 60f);
                    BasisCameraPose pose = default;
                    for (int frame = 0; frame < 600; frame++)
                    {
                        pose = BasisCameraModifierSolver.Solve(stack, state, new BasisCameraSolveContext
                        {
                            Subject = new BasisCameraSubject { Valid = true, Scale = 1f, Yaw = Quaternion.identity, AnchorPos = Vector3.up, LookPoint = Vector3.up },
                            Fov = 60f, Aspect = 1.5f, DeltaTime = 1f / 60f, Time = frame / 60f,
                            DollyPoints = new[] { Vector3.zero, new Vector3(0f, 0f, 5f) },
                            HasAnchorPoint = true, AnchorPoint = new Vector3(0f, 1f, -2f),
                            OperatorPosition = from, OperatorRotation = turned, OperatorReturnDelay = float.PositiveInfinity,
                        });
                    }
                    string pair = mode + " with " + aim;
                    bool stays = mode == BasisCameraFollowMode.Free || mode == BasisCameraFollowMode.Anchor;
                    Assert.That(Vector3.Distance(pose.Position, from) < 0.01f, Is.EqualTo(stays), pair);
                    Vector3 forward = pose.Rotation * Vector3.forward;
                    if (aim == BasisCameraRotationModifier.Hold)
                    {
                        Assert.That(Vector3.Angle(forward, Vector3.right), Is.LessThan(0.5f), pair);
                    }
                    else if (aim == BasisCameraRotationModifier.LookAtSubject)
                    {
                        Assert.That(Vector3.Angle(forward, Vector3.up - pose.Position), Is.LessThan(1f), pair);
                    }
                }
            }
        }

        [Test]
        public void WhoeverIsGoneLeavesTheCameraPut_AndAnAimThatDoesNotReadThemAlone()
        {
            foreach (BasisCameraFollowMode mode in BasisCameraFollowModes.Ordered)
            {
                foreach (BasisCameraRotationModifier aim in BasisCameraModifiers.RotationModifiers)
                {
                    BasisCameraModifierStack stack = new BasisCameraModifierStack { rotationModifier = aim };
                    BasisCameraFollowModes.Apply(stack, mode);
                    bool turned = aim == BasisCameraRotationModifier.LookAtSubject || aim == BasisCameraRotationModifier.MatchSubject;
                    bool moved = mode == BasisCameraFollowMode.Follow;
                    Assert.That(BasisCameraFollowModes.StopFollowing(stack), Is.EqualTo(moved || turned));
                    Assert.That(stack.rotationModifier, Is.EqualTo(turned ? BasisCameraRotationModifier.Hold : aim));
                    Assert.That(BasisCameraFollowModes.Of(stack), Is.EqualTo(moved ? BasisCameraFollowMode.Free : mode));
                    Assert.That(BasisCameraFollowModes.StopFollowing(stack), Is.False);
                }
            }
        }

        [Test]
        public void GrabbedSmoothing_EndsAtTheSamePlaceAtAnyFrameRate_AndOffIsTheHand()
        {
            float slow = EaseFor(30, 0.1f), fast = EaseFor(144, 0.1f);
            Assert.That(slow, Is.EqualTo(fast).Within(1e-3f));
            Assert.That(slow, Is.GreaterThan(0.1f).And.LessThan(0.2f));
            Assert.That(EaseFor(30, 0f), Is.EqualTo(0.2f));
        }

        [Test]
        public void GrabbedSmoothing_EasesATurnQuaternionAngleCannotSee()
        {
            BasisGrabbedCameraSmoothing smoothing = default;
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;
            smoothing.Ease(ref position, ref rotation, 0.1f, 0.01f);
            rotation = Quaternion.Euler(0f, 0.1f, 0f);
            smoothing.Ease(ref position, ref rotation, 0.1f, 0.01f);
            Assert.That(2f * Mathf.Rad2Deg * Mathf.Asin(Mathf.Abs(rotation.y)), Is.GreaterThan(0.002f).And.LessThan(0.03f));
        }

        [Test]
        public void GrabbedSmoothing_DoesNotSweepAcrossATeleport()
        {
            BasisGrabbedCameraSmoothing smoothing = default;
            Quaternion rotation = Quaternion.identity;
            Vector3 position = Vector3.zero;
            smoothing.Ease(ref position, ref rotation, 0.1f, 0.01f);
            Vector3 far = position = new Vector3(5f, 0f, 0f);
            smoothing.Ease(ref position, ref rotation, 0.1f, 0.01f);
            Assert.That(position, Is.EqualTo(far));
        }

        private static float EaseFor(int rate, float seconds)
        {
            BasisGrabbedCameraSmoothing smoothing = default;
            Quaternion rotation = Quaternion.identity;
            Vector3 position = Vector3.zero;
            smoothing.Ease(ref position, ref rotation, seconds, 0f);
            int frames = rate / 6;
            for (int Index = 0; Index < frames; Index++)
            {
                position = new Vector3(0.2f, 0f, 0f);
                smoothing.Ease(ref position, ref rotation, seconds, 1f / 6f / frames);
            }
            return position.x;
        }
    }
}
