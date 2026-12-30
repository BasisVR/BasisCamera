using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraKeepOutTests
    {
        private const float Height = 1.6f;

        private static BasisCameraModifierStack Following(BasisCameraKeepOut zone, Vector3 offset)
        {
            BasisCameraModifierStack stack = StackFixture.PositionOnly(BasisCameraPositionModifier.FollowSubject);
            StackFixture.Offset(stack, offset);
            stack.follow.bindingMode = BasisCameraBindingMode.WorldSpace;
            stack.follow.keepOut = zone;
            stack.follow.keepOutDistance = 1f;
            return stack;
        }

        private static float Gap(BasisCameraKeepOut zone, Vector3 camera, Vector3 ground)
        {
            float up = zone == BasisCameraKeepOut.Capsule ? Mathf.Clamp(camera.y - ground.y, 0f, Height) : Height * 0.5f;
            return Vector3.Distance(camera, ground + Vector3.up * up);
        }

        [Test]
        public void AWalkThroughTheCamerasPlaceNeverComesNearer(
            [Values(BasisCameraKeepOut.Capsule, BasisCameraKeepOut.Sphere)] BasisCameraKeepOut zone, [Values(30, 90, 144)] int frameRate)
        {
            foreach (Vector3 offset in new[] { new Vector3(0f, 0f, 0.3f), new Vector3(0f, -1.5f, 0.4f), new Vector3(0.05f, 0.9f, 0.1f), Vector3.zero })
            {
                BasisCameraModifierStack stack = Following(zone, offset);
                stack.follow.damping = new Vector3(1.4f, 2f, 2f);
                BasisCameraModifierState state = new BasisCameraModifierState();
                Vector3 last = default;
                for (int frame = 0; frame < frameRate * 4; frame++)
                {
                    Vector3 ground = new Vector3(0f, 0f, 2f * Mathf.PingPong(frame / (float)frameRate, 2f));
                    Vector3 camera = BasisCameraModifierSolver.Solve(stack, state, StackFixture.Context(StackFixture.Subject(ground + Vector3.up * Height), 1f / frameRate)).Position;
                    Assert.That(Gap(zone, camera, ground), Is.GreaterThan(0.999f), offset + " frame " + frame);
                    Assert.That(camera.y, Is.GreaterThan(0f), offset + " frame " + frame);
                    if (frame > 0)
                    {
                        Assert.That(Vector3.Distance(camera, last) * frameRate, Is.LessThan(8f), offset + " frame " + frame);
                    }
                    last = camera;
                }
            }
        }

        [Test]
        public void ACameraFurtherAwayStaysWhereItWouldBe()
        {
            Vector3 place = Solve(Following(BasisCameraKeepOut.Off, new Vector3(0f, 0f, 1.4f)));
            Assert.That(Vector3.Distance(Solve(Following(BasisCameraKeepOut.Capsule, new Vector3(0f, 0f, 1.4f))), place), Is.LessThan(1e-4f));
        }

        [Test]
        public void TheDistanceGrowsWithTheSubject()
        {
            BasisCameraSubject subject = StackFixture.Subject(Vector3.up * Height, 0f, 2f);
            subject.GroundPos = Vector3.zero;
            Vector3 camera = BasisCameraModifierSolver.Solve(Following(BasisCameraKeepOut.Capsule, new Vector3(0f, 0f, 0.2f)), new BasisCameraModifierState(), StackFixture.Context(subject)).Position;
            Assert.That(new Vector2(camera.x, camera.z).magnitude, Is.EqualTo(2f).Within(1e-3f));
        }

        private static Vector3 Solve(BasisCameraModifierStack stack)
            => BasisCameraModifierSolver.Solve(stack, new BasisCameraModifierState(), StackFixture.Context(StackFixture.Subject(Vector3.up * Height))).Position;
    }
}
