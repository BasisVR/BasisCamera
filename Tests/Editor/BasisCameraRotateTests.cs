using Basis.HandheldCameraSystem;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>
    /// The Rotate button turns the camera a quarter at a time. The turn is only on the lens and the body: the pose the
    /// modifiers, the levelling and the damping work with never has it, or they would take it out or count it twice.
    /// </summary>
    public class BasisCameraRotateTests
    {
        private BasisCameraSettingsRig _rig;
        private BasisHandHeldCamera Camera => _rig.Camera;
        private Transform Lens => _rig.CaptureCamera.transform;

        [SetUp]
        public void SetUp() => _rig = new BasisCameraSettingsRig();

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private static void AssertSame(Quaternion actual, Quaternion expected, string why = "")
            => Assert.That(Quaternion.Angle(actual, expected), Is.LessThan(0.1f), why);

        [Test]
        public void EachPressTurnsAQuarterToTheRightAndFourAreTheStart()
        {
            Quaternion start = Quaternion.Euler(20f, 130f, 10f);
            Camera.transform.rotation = start;
            for (int Press = 1; Press <= 4; Press++)
            {
                Camera.RotateQuarterTurn();
                Assert.That(Camera.QuarterTurns, Is.EqualTo(Press % 4));
                AssertSame(Camera.transform.rotation, start * Quaternion.Euler(0f, 0f, -90f * Press));
            }
            AssertSame(Camera.transform.rotation, start);
        }

        [TestCase(-1, 3)]
        [TestCase(5, 1)]
        [TestCase(8, 0)]
        public void AnyNumberOfTurnsIsOneOfTheFour(int asked, int expected)
        {
            Camera.SetQuarterTurns(asked);
            Assert.That(Camera.QuarterTurns, Is.EqualTo(expected));
        }

        [Test]
        public void TheLensTurnsAboutItsViewAndTheSolvedPoseDoesNot([Values] BasisCameraPositionModifier modifier, [Values(1, 2, 3)] int turns)
        {
            Quaternion level = Quaternion.Euler(15f, 60f, 0f);
            Camera.PlaceWorldPinned(new Vector3(1f, 2f, 3f), level);
            Camera.SetQuarterTurns(turns);
            AssertSame(Lens.rotation, level * Quaternion.Euler(0f, 0f, -90f * turns));

            // A changed modifier starts from where the lens is.
            Camera.SetPositionModifier(modifier);
            AssertSame(Camera.SolvedRotationForTest, level, "The turn was read back as part of the pose.");

            Camera.SetQuarterTurns(0);
            AssertSame(Lens.rotation, level);
        }

        [Test]
        public void APlacedCameraKeepsItsTurn()
        {
            Camera.SetQuarterTurns(1);
            Quaternion level = Quaternion.Euler(0f, 90f, 0f);
            Camera.PlaceWorldPinned(Vector3.one, level);
            AssertSame(Lens.rotation, level * Quaternion.Euler(0f, 0f, -90f));
            AssertSame(Camera.SolvedRotationForTest, level);
        }

        [Test]
        public void ASelfieTurnsTheOtherWayRoundItsOwnView()
        {
            Camera.SetSelfieRotationEnabled(true);
            Quaternion level = Quaternion.Euler(0f, 40f, 0f);
            Camera.PlaceWorldPinned(Vector3.zero, level);
            Camera.SetQuarterTurns(1);
            AssertSame(Lens.rotation, level * Quaternion.Euler(0f, 0f, 90f));
        }

        [Test]
        public void TheOtherSideOfThePictureHasItsOwnFieldOfView()
        {
            const float Wide = 16f / 9f;
            float across = BasisCameraFraming.FovAcross(40f, Wide);
            Assert.That(across, Is.EqualTo(UnityEngine.Camera.VerticalToHorizontalFieldOfView(40f, Wide)).Within(0.01f));
            Assert.That(BasisCameraFraming.FovAcross(across, 1f / Wide), Is.EqualTo(40f).Within(0.01f));
        }

        [Test]
        public void ALensHeldAtItsOwnAngleKeepsItOnItsSide()
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack { positionModifier = BasisCameraPositionModifier.FreeFly };
            stack.AddEffect(BasisCameraEffectModifier.LensOverride);
            stack.lens.fov = 30f;
            stack.lens.damping = 0f;
            const float Aspect = 9f / 16f;
            BasisCameraPose pose = BasisCameraModifierSolver.Solve(stack, new BasisCameraModifierState(), new BasisCameraSolveContext { Fov = 60f, Aspect = Aspect, OnItsSide = true, DeltaTime = 0.1f, OperatorRotation = Quaternion.identity });
            Assert.That(BasisCameraFraming.FovAcross(pose.Fov, Aspect), Is.EqualTo(30f).Within(0.05f));
        }

        [Test]
        public void TheButtonStepsAndEveryModeHasIt()
        {
            CaptureFeature rotate = CaptureModes.Rotate;
            Assert.That(rotate.GetState(Camera).isFocused, Is.False);
            rotate.Use(Camera);
            Assert.That(Camera.QuarterTurns, Is.EqualTo(1));
            Assert.That(rotate.GetState(Camera).isFocused, Is.True);
            foreach (CaptureMode mode in CaptureModes.All)
            {
                if (mode == CaptureModes.Photo || mode == CaptureModes.Video || mode == CaptureModes.Gif)
                {
                    Assert.That(mode.Features, Has.Member(rotate), mode.Name);
                }
            }
        }

        [Test]
        public void TheCameraResetPutsItBack()
        {
            Camera.SetQuarterTurns(3);
            _rig.UI.ResetSettings();
            Assert.That(Camera.QuarterTurns, Is.Zero);
        }
    }
}
