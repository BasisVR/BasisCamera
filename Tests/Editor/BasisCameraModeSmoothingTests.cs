using Basis.Cinematics;
using NUnit.Framework;

namespace Basis.Tests.Camera
{
    /// <summary>The two smoothing sliders are names for values the modes already have: each reads back, keeps its own, and starts as it was.</summary>
    public class BasisCameraModeSmoothingTests
    {
        private static BasisCameraModifierStack In(BasisCameraFollowMode mode)
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack();
            BasisCameraFollowModes.Apply(stack, mode);
            return stack;
        }

        [TestCase(BasisCameraFollowMode.Follow, 0.5f)]
        [TestCase(BasisCameraFollowMode.Follow, 1.5f, BasisCameraBindingMode.FaceSubject)]
        [TestCase(BasisCameraFollowMode.Dolly, 0.5f)]
        public void EachModeReadsWhatItHad_AndKeepsWhatIsSet(BasisCameraFollowMode mode, float before, BasisCameraBindingMode binding = BasisCameraBindingMode.SubjectYaw)
        {
            BasisCameraModifierStack stack = In(mode);
            stack.follow.bindingMode = binding;
            Assert.That(BasisCameraModeSmoothing.NameKey(stack, false), Is.Not.Null);
            Assert.That(BasisCameraModeSmoothing.Get(stack, null, false), Is.EqualTo(before).Within(1e-4f));
            BasisCameraModeSmoothing.Set(stack, null, false, 0.8f);
            BasisCameraFollowModes.Apply(stack, BasisCameraFollowMode.Free);
            BasisCameraFollowModes.Apply(stack, mode);
            Assert.That(BasisCameraModeSmoothing.Get(stack, null, false), Is.EqualTo(0.8f).Within(1e-4f));
        }

        [Test]
        public void ACameraThatStandsRidesOrFliesHasNone()
        {
            Assert.That(BasisCameraModeSmoothing.NameKey(In(BasisCameraFollowMode.Anchor), false), Is.Null);
            Assert.That(BasisCameraModeSmoothing.NameKey(In(BasisCameraFollowMode.Free), true), Is.Null);
            Assert.That(BasisCameraModeSmoothing.NameKey(In(BasisCameraFollowMode.Free), false), Is.EqualTo(BasisCameraModeSmoothing.HandKey));
            BasisCameraModifierStack aiming = In(BasisCameraFollowMode.Free);
            aiming.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            Assert.That(BasisCameraModeSmoothing.NameKey(aiming, false), Is.Null, "it is not in the hand");
        }

        [Test]
        public void TheAimHasItsOwn_AndItsResetLeavesTheRest([Values(0f, 0.5f, 1f)] float softness)
        {
            foreach (BasisCameraRotationModifier aim in BasisCameraModifiers.RotationModifiers)
            {
                foreach (BasisCameraFollowMode mode in BasisCameraFollowModes.Ordered)
                {
                    BasisCameraModifierStack stack = In(mode), before = In(mode);
                    stack.rotationModifier = before.rotationModifier = aim;
                    stack.lookAt.softness = before.lookAt.softness = softness;
                    bool has = BasisCameraModeSmoothing.HasAim(aim);
                    Assert.That(BasisCameraModeSmoothing.AimNameKey(stack), has ? Is.EqualTo(BasisCameraModifiers.NameKey(aim)) : Is.Null);
                    float standard = BasisCameraModeSmoothing.GetAim(stack);
                    BasisCameraModeSmoothing.SetAim(stack, 1.2f);
                    Assert.That(BasisCameraModeSmoothing.GetAim(stack), Is.EqualTo(has ? 1.2f : 0f).Within(1e-4f), aim.ToString());
                    Assert.That((stack.follow.damping, stack.follow.faceSmoothing, stack.dolly.damping), Is.EqualTo((before.follow.damping, before.follow.faceSmoothing, before.dolly.damping)));
                    BasisCameraModeSmoothing.ResetAim(stack);
                    Assert.That(BasisCameraModeSmoothing.GetAim(stack), Is.EqualTo(standard));
                    Assert.That(BasisCameraModifierStack.Matches(stack, before), Is.True, aim + " in " + mode);
                }
            }
        }
    }
}
