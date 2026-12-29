using System.Collections.Generic;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>A subject on the move, solved the way the camera does it: the motion first, then the stack.</summary>
    public sealed class MovingSubjectRig
    {
        public readonly BasisCameraModifierStack Stack = new BasisCameraModifierStack { rotationModifier = BasisCameraRotationModifier.Hold };
        public readonly BasisCameraModifierState State = new BasisCameraModifierState();
        public readonly BasisCameraSubjectMotion Motion = new BasisCameraSubjectMotion();
        public IReadOnlyList<Vector3> Track;
        public Vector3 At;
        public float Scale = 1f;
        public bool Shifted;
        private float time;

        public MovingSubjectRig(BasisCameraPositionModifier position)
        {
            Stack.positionModifier = position;
            Stack.follow.moveStyle = BasisCameraMoveStyle.Smooth;
            Stack.follow.damping = new Vector3(0.35f, 0.5f, 0.5f);
            Stack.dolly.mode = BasisCameraDollyMode.FollowSubject;
            State.Seed(new Vector3(0f, 0f, 1.4f), Quaternion.identity, 40f);
        }

        /// <summary>The camera as the subject sees it.</summary>
        public Vector3 Step(Vector3 move, float deltaTime)
        {
            At += move;
            time += deltaTime;
            if (Motion.Follow(At, Stack.follow.teleportDistance * Scale, Scale, deltaTime))
            {
                State.Reseed();
            }
            BasisCameraSubject subject = StackFixture.Subject(At, 0f, Scale);
            subject.LookPoint = At;
            subject.Velocity = Motion.Velocity;
            subject.Shifted = Shifted;
            BasisCameraSolveContext context = StackFixture.Context(subject, deltaTime);
            context.Time = time;
            context.DollyPoints = Track;
            context.OperatorPosition = State.Position;
            context.OperatorRotation = State.Rotation;
            return BasisCameraModifierSolver.Solve(Stack, State, context).Position - At;
        }

        public Vector3 Rest()
        {
            Vector3 from = default;
            for (int frame = 0; frame < 300; frame++)
            {
                from = Step(Vector3.zero, 1f / 60f);
            }
            return from;
        }

        /// <summary>A second to get up to speed, the way covered exactly whatever the frame rate.</summary>
        public Vector3 SpeedUp(float speed, int fps)
        {
            Vector3 from = default;
            for (int frame = 0; frame < fps; frame++)
            {
                float a = frame / (float)fps, b = (frame + 1f) / fps;
                from = Step(new Vector3(0f, 0f, speed * (b * b - a * a) * 0.5f), 1f / fps);
            }
            return from;
        }

        public void StraightTrack(float speed)
        {
            var track = new Vector3[40];
            for (int point = 0; point < track.Length; point++)
            {
                track[point] = new Vector3(3f * Scale, 0f, -20f + (speed * 8f + 40f) * point / (track.Length - 1));
            }
            Track = track;
        }
    }

    public class CameraFastSubjectTests
    {
        private static void Near(Vector3 expected, Vector3 actual, float tolerance)
            => Assert.That(Vector3.Distance(expected, actual), Is.LessThanOrEqualTo(tolerance), $"expected {expected}, got {actual}");

        private static IEnumerable<TestCaseData> Runs()
        {
            foreach (BasisCameraPositionModifier mode in new[] { BasisCameraPositionModifier.FollowSubject, BasisCameraPositionModifier.DollyTrack })
            {
                foreach (float speed in new[] { 10f, 30f, 100f, 300f })
                {
                    // The nearest point of so long a track is not known to the centimetre a tiny avatar would need.
                    foreach (float scale in mode == BasisCameraPositionModifier.DollyTrack ? new[] { 1f, 5f } : new[] { 0.1f, 1f, 5f })
                    {
                        foreach (int fps in new[] { 30, 144 })
                        {
                            yield return new TestCaseData(mode, speed, scale, fps);
                        }
                    }
                }
            }
        }

        [TestCaseSource(nameof(Runs))]
        public void AFastSubjectIsNeitherLeftBehindNorJumpedTo(BasisCameraPositionModifier mode, float speed, float scale, int fps)
        {
            var rig = new MovingSubjectRig(mode) { Scale = scale };
            rig.StraightTrack(speed);
            var rest = rig.Rest();
            float distance = rest.magnitude;
            var last = rig.SpeedUp(speed, fps);
            float behind = 0f, step = 0f;
            for (int frame = 1; frame < fps * 3; frame++)
            {
                // Now and then a frame of a tenth of a second.
                float deltaTime = frame % 40 == 0 ? 0.1f : 1f / fps;
                var from = rig.Step(new Vector3(0f, 0f, speed * deltaTime), deltaTime);
                behind = Mathf.Max(behind, Vector3.Distance(from, rest));
                step = Mathf.Max(step, Vector3.Distance(from, last));
                last = from;
            }
            Assert.That(behind < distance * 0.75f, $"{behind} m behind at a distance of {distance}");
            Assert.That(step < distance * 0.05f, $"a step of {step} m at a distance of {distance}");
        }

        [TestCase(1.5f)]
        [TestCase(2.5f)]
        [TestCase(4f)]
        public void WalkingAndRunningTrailAsAnyDampedCameraDoes(float speed)
        {
            var rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            rig.Stack.follow.lateralTracking = 0f;
            rig.Stack.follow.distanceChange = 1f;
            rig.Stack.follow.moveStyle = BasisCameraMoveStyle.Simple;
            var plain = rig.Rest();
            float eased = plain.z;
            for (int frame = 0; frame < 240; frame++)
            {
                float move = speed / 60f;
                float from = rig.Step(new Vector3(0f, 0f, move), 1f / 60f).z;
                eased = plain.z + (eased - move - plain.z) * (1f - BasisCameraDamping.Fraction(rig.Stack.follow.damping.z, 1f / 60f));
                // Half a frame's way: a subject moves all through a frame, not at its start.
                Assert.That(Mathf.Abs(from - eased) < move * 0.55f + 1e-3f, $"frame {frame}: {from} against {eased}");
            }
        }

        /// <summary>Off at once, turned round at once and stopped at once: the nearest, the furthest and the hardest change of pace of the distance.</summary>
        private static (float Near, float Far, float Jerk) Walk(BasisCameraPositionModifier mode, BasisCameraBindingMode binding, float speed, float share)
        {
            const int Fps = 72;
            var rig = new MovingSubjectRig(mode);
            rig.Stack.follow.lateralTracking = 0f;
            rig.Stack.follow.distanceChange = share;
            rig.Stack.follow.bindingMode = binding;
            float last = rig.Rest().magnitude;
            float near = last, far = last, pace = 0f, jerk = 0f;
            for (int frame = 0; frame < Fps * 6; frame++)
            {
                float velocity = frame < Fps * 2 ? speed : frame < Fps * 4 ? -speed : 0f;
                float now = rig.Step(new Vector3(0f, 0f, velocity / Fps), 1f / Fps).magnitude;
                near = Mathf.Min(near, now);
                far = Mathf.Max(far, now);
                float step = (now - last) * Fps;
                jerk = Mathf.Max(jerk, Mathf.Abs(step - pace) * Fps);
                pace = step;
                last = now;
            }
            return (near, far, jerk);
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject, BasisCameraBindingMode.WorldSpace, 1.4f)]
        [TestCase(BasisCameraPositionModifier.FollowSubject, BasisCameraBindingMode.SubjectYaw, 4f)]
        [TestCase(BasisCameraPositionModifier.FollowSubject, BasisCameraBindingMode.FaceSubject, 4f)]
        [TestCase(BasisCameraPositionModifier.FollowSubject, BasisCameraBindingMode.SimpleFollow, 2f)]
        public void DistanceWhileMovingIsTheShareOfTheTrailThatStays(BasisCameraPositionModifier mode, BasisCameraBindingMode binding, float speed)
        {
            var free = Walk(mode, binding, speed, 1f);
            var some = Walk(mode, binding, speed, 0.25f);
            var held = Walk(mode, binding, speed, 0f);
            Assert.That(free.Far - free.Near, Is.GreaterThan(0.2f));
            Assert.That((some.Far - some.Near) / (free.Far - free.Near), Is.InRange(0.2f, 0.36f));
            // Until a walk is known as one it may be a step aside.
            Assert.That(held.Far - held.Near, Is.LessThan(0.09f));
            // They are at full speed in one frame here. The camera is not, so the distance changes as hard as that, and no harder.
            Assert.That(some.Jerk, Is.LessThan(free.Jerk * 1.05f));
            Assert.That(held.Jerk, Is.LessThan(free.Jerk * 1.05f));
        }

        /// <summary>Somebody who really walks to and fro next to the camera, along or across it, turning round at each end or not.</summary>
        [Test]
        public void WalkingToAndFroNearby_TheCameraDoesNotGoInAndOut([Values(0, 1, 2, 3)] int binding, [Values(0, 1, 3)] int style, [Values(false, true)] bool across, [Values(false, true)] bool turns)
        {
            const float Period = 3f, Way = 0.6f;
            const int Fps = 72;
            BasisCameraModifierStack stack = new BasisCameraModifierStack { positionModifier = BasisCameraPositionModifier.FollowSubject, rotationModifier = BasisCameraRotationModifier.LookAtSubject };
            stack.follow.bindingMode = (BasisCameraBindingMode)binding;
            stack.follow.moveStyle = (BasisCameraMoveStyle)style;
            stack.follow.positionOffset = new Vector3(0.21f, 0.16f, 0.38f);
            stack.follow.damping = new Vector3(0.35f, 0.5f, 0.5f);
            BasisCameraModifierState state = new BasisCameraModifierState();
            state.Seed(stack.follow.positionOffset, Quaternion.identity, 40f);
            float near = float.MaxValue, far = 0f;
            for (int frame = 0; frame < Fps * Period * 4f; frame++)
            {
                float phase = frame / (Fps * Period) * 2f * Mathf.PI;
                float at = Way * Mathf.Sin(phase);
                float yaw = turns ? 180f * Mathf.Clamp01(0.5f - Mathf.Cos(phase) * 1.4f) : 0f;
                BasisCameraSubject subject = StackFixture.Subject(across ? new Vector3(at, 0f, 0f) : new Vector3(0f, 0f, at), yaw);
                float distance = Vector3.Distance(BasisCameraModifierSolver.Solve(stack, state, StackFixture.Context(subject, 1f / Fps)).Position, subject.AnchorPos);
                if (frame > Fps * Period)
                {
                    near = Mathf.Min(near, distance);
                    far = Mathf.Max(far, distance);
                }
            }
            Assert.That(far - near, Is.LessThan(0.03f));
        }

        /// <summary>Whether Face Subject has caught up is asked once a frame, and must not be missed when they turn back quickly.</summary>
        [Test]
        public void FacingSomebodyWhoTurnsBackAndForth_IsMuchTheSameAtAnyFrameRate([Values(0, 1, 3)] int style, [Values(0, 1)] int movement)
        {
            BenchCamera[] runs = new BenchCamera[3];
            for (int Index = 0; Index < runs.Length; Index++)
            {
                runs[Index] = new BenchCamera();
                runs[Index].Stack.follow.bindingMode = BasisCameraBindingMode.FaceSubject;
                runs[Index].Stack.follow.moveStyle = (BasisCameraMoveStyle)style;
                runs[Index].Run(movement == 0 ? BenchMovements.WalkAndTurnRound : (System.Func<float, BenchSubject>)BenchMovements.PropInAHand, 11f, Index == 0 ? 144f : 72f, Index == 2);
            }
            for (float time = 1f; time < 10.8f; time += 0.1f)
            {
                Assert.That(Vector3.Distance(runs[1].PlaceAt(time), runs[0].PlaceAt(time)), Is.LessThan(0.25f), "at " + time);
                Assert.That(Vector3.Distance(runs[2].PlaceAt(time), runs[0].PlaceAt(time)), Is.LessThan(0.25f), "uneven, at " + time);
            }
        }

        /// <summary>From one side of somebody to the other the way leads round them, not through their head.</summary>
        [Test]
        public void SomebodyElseOrLettingGo_GoesRoundThem([Values(0, 1, 2, 3)] int style, [Values(false, true)] bool letGo)
        {
            BenchCamera camera = new BenchCamera();
            camera.Stack.follow.moveStyle = (BasisCameraMoveStyle)style;
            if (letGo)
            {
                camera.Each = (bench, time) =>
                {
                    bench.Context.IsHeld = time > 3f && time < 4f;
                    bench.Context.HeldPosition = new Vector3(0.1f, 1.7f, -1.4f);
                    bench.Context.HeldRotation = Quaternion.identity;
                };
            }
            camera.Run(letGo ? BenchMovements.Stand : (System.Func<float, BenchSubject>)BenchMovements.SomebodyElse, 11f, 72f);
            for (int Index = 0; Index < camera.Times.Count; Index++)
            {
                Assert.That(Vector3.Distance(camera.Places[Index], camera.Subjects[Index].Anchor), Is.GreaterThan(1.2f), "at " + camera.Times[Index]);
            }
            Assert.That(Vector3.Distance(camera.Places[camera.Places.Count - 1], camera.Subjects[camera.Subjects.Count - 1].Anchor), Is.EqualTo(1.4f).Within(0.02f));
        }

        [Test]
        public void SwitchingAnEffectOnTheSubjectWhileTheyRun_IsEased([Values(0, 1, 2, 3)] int style, [Values(false, true)] bool leads, [Values(false, true)] bool on)
        {
            BasisCameraEffectModifier effect = leads ? BasisCameraEffectModifier.LookAhead : BasisCameraEffectModifier.SteadySubject;
            BenchCamera camera = new BenchCamera();
            camera.Stack.follow.moveStyle = camera.Stack.turn.style = (BasisCameraMoveStyle)style;
            if (!on)
            {
                camera.Stack.AddEffect(effect);
            }
            bool done = false;
            camera.Each = (bench, time) =>
            {
                if (!done && time > 4f)
                {
                    done = true;
                    if (on)
                    {
                        bench.Stack.AddEffect(effect);
                    }
                    else
                    {
                        bench.Stack.RemoveEffect(effect);
                    }
                }
            };
            camera.Run(BenchMovements.StickRun, 4.8f, 72f);
            for (int Index = camera.Times.FindIndex(time => time > 3.8f); Index < camera.Times.Count; Index++)
            {
                Vector3 pace = camera.Places[Index] - camera.Places[Index - 1], before = camera.Places[Index - 1] - camera.Places[Index - 2];
                Assert.That(Vector3.Distance(pace, before), Is.LessThan(style == 0 ? 0.16f : 0.05f), "at " + camera.Times[Index]);
            }
        }

        [Test]
        public void ComingBackFromFlyingOrTheHand_StartsGently([Values(1, 2, 3)] int style, [Values(false, true)] bool held)
        {
            BenchCamera camera = new BenchCamera();
            camera.Stack.follow.moveStyle = camera.Stack.turn.style = (BasisCameraMoveStyle)style;
            Vector3 hand = default;
            camera.Each = (bench, time) =>
            {
                bool on = time > 3f && time < 4f;
                bench.Context.IsHeld = held && on;
                bench.Context.HeldPosition = hand = on ? hand + new Vector3(0.005f, 0.002f, 0f) : bench.State.Position;
                bench.Context.HeldRotation = BasisCameraDamping.Yaw(180f + 30f * Mathf.Clamp01(time - 3f));
                if (on && !held)
                {
                    bench.Context.OperatorMove = new Vector3(0.01f, 0.004f, 0f);
                    bench.Context.OperatorYaw = 0.5f;
                    bench.Context.OperatorPitch = 0.2f;
                }
            };
            camera.Run(BenchMovements.Stand, 9f, 72f);
            for (int Index = camera.Times.FindIndex(time => time > 4.1f); Index < camera.Times.Count; Index++)
            {
                Vector3 pace = camera.Places[Index] - camera.Places[Index - 1], before = camera.Places[Index - 1] - camera.Places[Index - 2];
                Assert.That(Vector3.Distance(pace, before), Is.LessThan(0.03f), "at " + camera.Times[Index]);
                float turn = Quaternion.Angle(camera.Aims[Index], camera.Aims[Index - 1]), turnBefore = Quaternion.Angle(camera.Aims[Index - 1], camera.Aims[Index - 2]);
                Assert.That(Mathf.Abs(turn - turnBefore), Is.LessThan(1.5f), "at " + camera.Times[Index]);
            }
            Assert.That(Vector3.Distance(camera.Places[camera.Places.Count - 1], camera.Subjects[0].Anchor), Is.EqualTo(1.4f).Within(0.01f));
        }

        [TestCase(0f)]
        [TestCase(1f)]
        [TestCase(0.4f)]
        public void PullingTheSideInComesNearerByItsShareOnly(float share)
        {
            Vector3 offset = new Vector3(0.6f, 0.2f, 0.8f), closed = BasisCameraModifierSolver.CloseSide(offset, 0.5f, share);
            float all = 1f - Mathf.Sqrt(0.3f * 0.3f + 0.8f * 0.8f);
            Assert.That(1f - new Vector2(closed.x, closed.z).magnitude, Is.EqualTo(all * share).Within(1e-4f));
            Assert.That(closed.x / closed.z, Is.EqualTo(0.375f).Within(1e-4f));
            Assert.That(closed.y, Is.EqualTo(0.2f));
        }

        [TestCase(4f)]
        [TestCase(12f)]
        [TestCase(200f)]
        public void TheTrailIsTheSameAtAnyFrameRate(float speed)
        {
            Vector3 At(int fps)
            {
                MovingSubjectRig rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
                rig.Rest();
                rig.SpeedUp(speed, fps);
                Vector3 from = default;
                for (int frame = 0; frame < fps; frame++)
                {
                    from = rig.Step(new Vector3(0f, 0f, speed / fps), 1f / fps);
                }
                return from;
            }
            Vector3 slow = At(30);
            Near(slow, At(60), 0.01f);
            Near(slow, At(144), 0.01f);
        }

        [TestCase(BasisCameraPositionModifier.FollowSubject)]
        [TestCase(BasisCameraPositionModifier.DollyTrack)]
        public void AnAnnouncedTeleportCutsHoweverShort(BasisCameraPositionModifier mode)
        {
            var rig = new MovingSubjectRig(mode);
            rig.StraightTrack(30f);
            var rest = rig.Rest();
            rig.Motion.MarkTeleport();
            Near(rest, rig.Step(new Vector3(0f, 0f, 6f), 1f / 60f), 0.02f);
            Assert.That(rig.Motion.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void BeingPlacedAnewEveryFrameIsNoTeleport()
        {
            var motion = new BasisCameraSubjectMotion();
            for (int frame = 0; frame < 60; frame++)
            {
                motion.MarkTeleport();
                Assert.That(motion.Follow(new Vector3(frame * 0.05f, 0f, 0f), 10f, 1f, 1f / 60f), Is.False);
            }
            Assert.That(motion.Velocity.x, Is.EqualTo(3f).Within(0.1f));
        }

        [Test]
        public void AJumpNobodyAnnouncedCutsWhenTheSpeedDoesNotExplainIt()
        {
            var rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            var rest = rig.Rest();
            Near(rest, rig.Step(new Vector3(0f, 0f, 50f), 1f / 60f), 1e-3f);
            rig.Rest();
            rig.SpeedUp(100f, 60);
            for (int frame = 0; frame < 60; frame++)
            {
                rig.Step(new Vector3(0f, 0f, 100f / 60f), 1f / 60f);
            }
            Near(rest, rig.Step(new Vector3(0f, 0f, 1000f), 1f / 60f), 1e-3f);
        }

        [Test]
        public void ALongFrameAtSpeedIsNoJump()
        {
            var motion = new BasisCameraSubjectMotion();
            float at = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                Assert.That(motion.Follow(new Vector3(at += 5f, 0f, 0f), 10f, 1f, 1f / 60f), Is.False);
            }
            Assert.That(motion.Follow(new Vector3(at += 30f, 0f, 0f), 10f, 1f, 0.1f), Is.False);
            Assert.That(motion.Follow(new Vector3(at + 100f, 0f, 0f), 10f, 1f, 1f / 60f));
        }

        [Test]
        public void ACameraPastTheSnapDistanceStillGoesStraightThere()
        {
            var rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            var rest = rig.Rest();
            rig.State.Seed(rig.At + rest + new Vector3(0f, 0f, 9f), Quaternion.identity, 40f);
            Assert.That(rig.Step(Vector3.zero, 1f / 60f).z > rest.z + 5f);
            rig.State.Seed(rig.At + rest + new Vector3(0f, 0f, 11f), Quaternion.identity, 40f);
            Near(rest, rig.Step(Vector3.zero, 1f / 60f), 1e-3f);
        }

        [Test]
        public void AnotherThingFilmedIsEasedToNotKeptUpWith()
        {
            var rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            var rest = rig.Rest();
            rig.Shifted = true;
            var from = rig.Step(new Vector3(0f, 0f, 6f), 1f / 60f);
            Assert.That(Vector3.Distance(from, rest) > 4f, $"{from}");
        }

        [TestCase(30f, 30)]
        [TestCase(100f, 60)]
        [TestCase(300f, 144)]
        public void AStandingCameraKeepsWhoeverPassesInThePicture(float speed, int fps)
        {
            var rig = new MovingSubjectRig(BasisCameraPositionModifier.FreeFly) { At = new Vector3(8f, 0f, -speed) };
            rig.Stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            rig.State.Seed(Vector3.zero, Quaternion.identity, 40f);
            rig.Rest();
            for (int frame = 0; frame < fps * 2; frame++)
            {
                float deltaTime = frame % 40 == 0 ? 0.1f : 1f / fps;
                var sight = -rig.Step(new Vector3(0f, 0f, speed * deltaTime), deltaTime);
                float off = Quaternion.Angle(rig.State.Rotation, BasisCameraDamping.Yaw(Mathf.Atan2(sight.x, sight.z) * 180f / Mathf.PI));
                Assert.That(off < 21f, $"frame {frame}: {off} degrees off");
            }
        }
    }
}
