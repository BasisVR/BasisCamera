using System;
using System.Collections.Generic;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>The styles the camera moves and turns in: their curves, that they are the same at any frame rate, and that nothing makes them run away.</summary>
    public class BasisCameraMoveStyleTests
    {
        private const float Time = 0.6f;
        private static readonly int[] Rates = { 30, 60, 144 };
        private static readonly BasisCameraMoveStyle[] New = { BasisCameraMoveStyle.Smooth, BasisCameraMoveStyle.Steady, BasisCameraMoveStyle.Weighted };

        /// <summary>A camera that looks at a point and stands still.</summary>
        private sealed class Aim
        {
            public readonly BasisCameraModifierStack Stack = new BasisCameraModifierStack { rotationModifier = BasisCameraRotationModifier.LookAtSubject };
            public readonly BasisCameraModifierState State = new BasisCameraModifierState();
            public Vector3 At = new Vector3(0f, 0f, 5f);
            public float FrameTime = 1f / 60f;
            public bool Shifted;

            public Aim(BasisCameraMoveStyle style)
            {
                Stack.turn.style = style;
                Stack.lookAt.damping = new Vector3(Time, Time, Time * 2f);
                State.Seed(Vector3.zero, Quaternion.identity, 40f);
            }
            public Quaternion Step()
            {
                BasisCameraSubject subject = StackFixture.Subject(At);
                subject.LookPoint = At;
                subject.Shifted = Shifted;
                Shifted = false;
                return BasisCameraModifierSolver.Solve(Stack, State, StackFixture.Context(subject, FrameTime)).Rotation;
            }
            /// <summary>Somebody else, this many degrees to the right and up.</summary>
            public void Switch(float yaw, float pitch = 0f)
            {
                At = BasisCameraDamping.Yaw(yaw) * BasisCameraDamping.Pitch(-pitch) * new Vector3(0f, 0f, 5f);
                Shifted = true;
            }
            public float Yaw() => BasisCameraDamping.NormalizeAngle(Step().eulerAngles.y);
        }

        private static float[] Turn(BasisCameraMoveStyle style, int fps, float seconds, float to = 40f)
        {
            Aim aim = new Aim(style) { FrameTime = 1f / fps };
            aim.Step();
            aim.Switch(to);
            float[] yaws = new float[Mathf.RoundToInt(seconds * fps)];
            for (int Index = 0; Index < yaws.Length; Index++)
            {
                yaws[Index] = aim.Yaw();
            }
            return yaws;
        }

        private static float[] Move(BasisCameraMoveStyle style, int fps, float seconds)
        {
            BasisCameraModifierStack stack = StackFixture.PositionOnly(BasisCameraPositionModifier.FollowSubject);
            BasisCameraModifierState state = new BasisCameraModifierState();
            stack.follow.moveStyle = style;
            stack.follow.damping = new Vector3(Time, Time, Time);
            stack.follow.positionOffset = Vector3.zero;
            state.Seed(new Vector3(0f, -2f, 0f), Quaternion.identity, 40f);
            float[] way = new float[Mathf.RoundToInt(seconds * fps)];
            for (int Index = 0; Index < way.Length; Index++)
            {
                way[Index] = BasisCameraModifierSolver.Solve(stack, state, StackFixture.Context(StackFixture.Subject(), 1f / fps)).Position.y + 2f;
            }
            return way;
        }

        [Test]
        public void SmoothEasesInAndOut_AndIsThereWhenItShouldBe([Values(30, 60, 144)] int fps, [Values(false, true)] bool turns)
        {
            float whole = turns ? 40f : 2f;
            float[] way = turns ? Turn(BasisCameraMoveStyle.Smooth, fps, 2f) : Move(BasisCameraMoveStyle.Smooth, fps, 2f);
            float top = 0f, before = 0f, last = 0f;
            int fastest = 0;
            for (int Index = 0; Index < way.Length; Index++)
            {
                float step = way[Index] - last;
                Assert.That(step, Is.GreaterThan(-whole * 1e-4f), "it went back");
                Assert.That(way[Index], Is.LessThan(whole * 1.001f), "it went past");
                if (step > top)
                {
                    top = step;
                    fastest = Index;
                }
                last = way[Index];
            }
            before = (way[0] - 0f) * fps;
            Assert.That(fastest / (float)fps, Is.InRange(Time * 0.08f, Time * 0.25f), "it does not ease in");
            if (fps == 144)
            {
                Assert.That(before, Is.LessThan(top * fps * 0.35f), "it starts too fast");
            }
            Assert.That(way[Mathf.RoundToInt(Time * fps) - 1] / whole, Is.EqualTo(0.99f).Within(0.004f));
        }

        [Test]
        public void EveryStyleIsTheSameAtAnyFrameRate([Values(1, 2, 3)] int style, [Values(false, true)] bool turns)
        {
            float whole = turns ? 40f : 2f;
            float[][] runs = Array.ConvertAll(Rates, fps => turns ? Turn((BasisCameraMoveStyle)style, fps, 1.5f) : Move((BasisCameraMoveStyle)style, fps, 1.5f));
            // Every tenth of a second, which all three have a frame at or next to.
            for (float at = 0.5f; at < 1.4f; at += 0.5f)
            {
                float slow = runs[0][Mathf.RoundToInt(at * 30f) - 1];
                Assert.That(runs[1][Mathf.RoundToInt(at * 60f) - 1], Is.EqualTo(slow).Within(whole * 0.004f));
                Assert.That(runs[2][Mathf.RoundToInt(at * 144f) - 1], Is.EqualTo(slow).Within(whole * 0.004f));
            }
        }

        [Test]
        public void SimpleIsWhatItWas()
        {
            float[] yaws = Turn(BasisCameraMoveStyle.Simple, 60, 1f);
            for (int Index = 0; Index < yaws.Length; Index++)
            {
                Assert.That(yaws[Index], Is.EqualTo(40f * BasisCameraDamping.Fraction(Time, (Index + 1) / 60f)).Within(0.02f));
            }
        }

        [Test]
        public void WeightedSwingsPastByALittle_AndComesBack()
        {
            foreach (bool turns in new[] { false, true })
            {
                float whole = turns ? 40f : 2f;
                float[] way = turns ? Turn(BasisCameraMoveStyle.Weighted, 60, 3f) : Move(BasisCameraMoveStyle.Weighted, 60, 3f);
                Assert.That(Mathf.Max(way) / whole, Is.InRange(1.01f, 1.05f));
                Assert.That(way[way.Length - 1], Is.EqualTo(whole).Within(whole * 1e-3f));
            }
        }

        /// <summary>With the style the effect has nothing to add, so fitting it changes nothing.</summary>
        [Test]
        public void TheWeightEffectAndTheWeightedStyleNeverAddUp()
        {
            Aim alone = new Aim(BasisCameraMoveStyle.Weighted), both = new Aim(BasisCameraMoveStyle.Weighted), smooth = new Aim(BasisCameraMoveStyle.Smooth), smoothBoth = new Aim(BasisCameraMoveStyle.Smooth);
            both.Stack.AddEffect(BasisCameraEffectModifier.RigWeight);
            smoothBoth.Stack.AddEffect(BasisCameraEffectModifier.RigWeight);
            float apart = 0f;
            foreach (Aim aim in new[] { alone, both, smooth, smoothBoth })
            {
                aim.Step();
                aim.Switch(40f);
            }
            for (int Index = 0; Index < 90; Index++)
            {
                Assert.That(both.Yaw(), Is.EqualTo(alone.Yaw()).Within(1e-3f));
                apart = Mathf.Max(apart, Mathf.Abs(smooth.Yaw() - smoothBoth.Yaw()));
            }
            Assert.That(apart, Is.GreaterThan(0.5f), "the effect does nothing on the other styles");
        }

        [Test]
        public void SteadyIgnoresSmallMovements_ThenMovesOnceAndRests()
        {
            Aim aim = new Aim(BasisCameraMoveStyle.Steady);
            aim.Stack.turn.freeAngle = 10f;
            float yaw = 0f;
            for (int Index = 0; Index < 120; Index++)
            {
                aim.At = BasisCameraDamping.Yaw(6f * Mathf.Sin(Index * 0.2f)) * new Vector3(0f, 0f, 5f);
                yaw = aim.Yaw();
                Assert.That(yaw, Is.EqualTo(0f).Within(0.05f));
            }
            for (int Index = 0; Index < 240; Index++)
            {
                aim.At = BasisCameraDamping.Yaw(25f + (Index > 90 ? 6f * Mathf.Sin(Index * 0.2f) : 0f)) * new Vector3(0f, 0f, 5f);
                float next = aim.Yaw();
                Assert.That(next, Is.GreaterThan(yaw - 0.02f).And.LessThan(25.2f));
                yaw = next;
            }
            Assert.That(yaw, Is.EqualTo(25f).Within(0.2f));
        }

        [Test]
        public void SteadyKeepsItsPlace_UntilTheSubjectHasGoneFarEnough()
        {
            MovingSubjectRig rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            rig.Stack.follow.moveStyle = BasisCameraMoveStyle.Steady;
            rig.Stack.follow.freeDistance = 0.5f;
            Vector3 rest = rig.Rest() + rig.At;
            for (int Index = 0; Index < 40; Index++)
            {
                Assert.That(Vector3.Distance(rig.Step(new Vector3(0.01f, 0f, 0f), 1f / 60f) + rig.At, rest), Is.LessThan(1e-3f));
            }
            for (int Index = 0; Index < 30; Index++)
            {
                rig.Step(new Vector3(0.02f, 0f, 0f), 1f / 60f);
            }
            Assert.That(Vector3.Distance(rig.Rest() + rig.At, rest + new Vector3(1f, 0f, 0f)), Is.LessThan(0.06f));
        }

        /// <summary>What is set by hand is gone to, however small the change.</summary>
        [Test]
        public void SteadyGoesWhereASliderPutsIt()
        {
            MovingSubjectRig rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            rig.Stack.follow.moveStyle = BasisCameraMoveStyle.Steady;
            float before = rig.Rest().z;
            rig.Stack.follow.positionOffset += new Vector3(0f, 0f, 0.1f);
            Assert.That(rig.Rest().z - before, Is.EqualTo(0.1f).Within(1e-3f));

            Aim aim = new Aim(BasisCameraMoveStyle.Steady);
            aim.Step();
            aim.Stack.lookAt.rotationOffset = new Vector3(0f, 3f, 0f);
            float yaw = 0f;
            for (int Index = 0; Index < 120; Index++)
            {
                yaw = aim.Yaw();
            }
            Assert.That(yaw, Is.EqualTo(3f).Within(0.05f));
        }

        private static IEnumerable<TestCaseData> Runs()
        {
            foreach (BasisCameraMoveStyle style in New)
            {
                foreach (float speed in new[] { 4f, 10f, 30f, 100f, 300f })
                {
                    foreach (float scale in new[] { 0.1f, 1f, 5f })
                    {
                        foreach (int fps in new[] { 30, 144 })
                        {
                            yield return new TestCaseData(style, speed, scale, fps);
                        }
                    }
                }
            }
        }

        [TestCaseSource(nameof(Runs))]
        public void NoStyleIsLeftBehindOrJumps(BasisCameraMoveStyle style, float speed, float scale, int fps)
        {
            MovingSubjectRig rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject) { Scale = scale };
            rig.Stack.follow.moveStyle = style;
            rig.Stack.follow.freeDistance = 0.1f;
            Vector3 rest = rig.Rest();
            float distance = rest.magnitude;
            Vector3 last = rig.SpeedUp(speed * scale, fps);
            float behind = 0f, step = 0f;
            for (int frame = 1; frame < fps * 3; frame++)
            {
                // Now and then a frame of a tenth of a second.
                float deltaTime = frame % 40 == 0 ? 0.1f : 1f / fps;
                Vector3 from = rig.Step(new Vector3(0f, 0f, speed * scale * deltaTime), deltaTime);
                behind = Mathf.Max(behind, Vector3.Distance(from, rest));
                step = Mathf.Max(step, Vector3.Distance(from, last));
                last = from;
            }
            Assert.That(behind, Is.LessThan(distance * 0.75f), "left behind");
            Assert.That(step, Is.LessThan(distance * 0.05f), "jumped");
            Assert.That(Vector3.Distance(rig.Rest(), rest), Is.LessThan(0.03f * scale), "did not come to rest");
        }

        [Test]
        public void AFastPasserbyStaysInThePicture([Values(1, 2, 3)] int style, [Values(30, 144)] int fps)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style) { FrameTime = 1f / fps };
            aim.Stack.lookAt.damping = new Vector3(1.5f, 1.5f, 3f);
            aim.Stack.turn.freeAngle = 5f;
            aim.At = new Vector3(-20f, 0f, 3f);
            for (int Index = 0; Index < fps * 5; Index++)
            {
                aim.Step();
            }
            for (int Index = 0; Index < fps * 2; Index++)
            {
                aim.At = new Vector3(-20f + 20f * Index / fps, 0f, 3f);
                Quaternion rotation = aim.Step();
                Assert.That(Vector3.Angle(rotation * Vector3.forward, aim.At), Is.LessThan(40f * 0.75f), "at frame " + Index);
            }
        }

        [Test]
        public void TheHorizonStaysLevel([Values(0, 1, 2, 3)] int style, [Values(0f, 90f)] float maxSpeed)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style);
            aim.Stack.turn.maxSpeed = maxSpeed;
            aim.Step();
            float[] yaws = { 60f, -50f, 80f, 10f, 100f };
            // None of them goes over the top, where there is no horizon to keep.
            float[] pitches = { 30f, -30f, 10f, 35f, 0f };
            for (int Index = 0; Index < 400; Index++)
            {
                if (Index % 40 == 0)
                {
                    int at = Index / 40 % yaws.Length;
                    aim.Switch(yaws[at], pitches[at]);
                }
                Assert.That((aim.Step() * Vector3.right).y, Is.EqualTo(0f).Within(2e-3f), "at frame " + Index);
            }
        }

        [Test]
        public void MaxTurnSpeedIsKept_AndNothingSwingsAfterwards([Values(0, 1, 2, 3)] int style, [Values(30, 144)] int fps)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style) { FrameTime = 1f / fps };
            aim.Stack.turn.maxSpeed = 30f;
            aim.Step();
            aim.Switch(60f);
            float last = 0f, most = 0f;
            for (int Index = 0; Index < fps * 5; Index++)
            {
                float yaw = aim.Yaw();
                Assert.That(yaw - last, Is.LessThan(30.3f / fps));
                last = yaw;
                most = Mathf.Max(most, yaw);
            }
            Assert.That(last, Is.EqualTo(60f).Within(0.2f));
            Assert.That(most, Is.LessThan(style == 3 ? 63f : 60.05f));
        }

        [Test]
        public void AHitchAndAStoppedClockDoNoHarm([Values(1, 2, 3)] int style)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style);
            aim.Step();
            aim.Switch(40f);
            for (int Index = 0; Index < 6; Index++)
            {
                aim.Step();
            }
            aim.FrameTime = 0f;
            float held = aim.Yaw();
            Assert.That(aim.Yaw(), Is.EqualTo(held).Within(1e-3f));
            aim.FrameTime = 5f;
            Assert.That(aim.Yaw(), Is.EqualTo(40f).Within(0.05f));
        }

        [Test]
        public void ATeleportIsACut([Values(0, 1, 2, 3)] int style)
        {
            MovingSubjectRig rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            rig.Stack.follow.moveStyle = rig.Stack.turn.style = (BasisCameraMoveStyle)style;
            rig.Stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            Vector3 rest = rig.Rest();
            rig.Step(new Vector3(0f, 0f, 0.5f), 1f / 60f);
            Vector3 from = rig.Step(new Vector3(60f, 0f, 25f), 1f / 60f);
            Assert.That(Vector3.Distance(from, rest), Is.LessThan(0.05f));
            Assert.That(Vector3.Angle(rig.State.Rotation * Vector3.forward, -from), Is.LessThan(1f));
        }

        [Test]
        public void ThroughTheCamera_TurnsRoundWithoutCarryingTheOldSpeed([Values(1, 2, 3)] int style)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style), simple = new Aim(BasisCameraMoveStyle.Simple);
            float last = 0f, lastSimple = 0f, fastest = 0f, fastestSimple = 0f;
            for (int Index = 0; Index < 300; Index++)
            {
                aim.At = simple.At = new Vector3(0.01f, 0f, 3f - Mathf.Min(Index, 120) * 0.0502f);
                float angle = Vector3.Angle(aim.Step() * Vector3.forward, Vector3.forward), other = Vector3.Angle(simple.Step() * Vector3.forward, Vector3.forward);
                fastest = Mathf.Max(fastest, Mathf.Abs(angle - last));
                fastestSimple = Mathf.Max(fastestSimple, Mathf.Abs(other - lastSimple));
                last = angle;
                lastSimple = other;
            }
            Assert.That(fastest, Is.LessThan(fastestSimple), "it whips round");
            Assert.That(last, Is.GreaterThan(170f));
        }

        [Test]
        public void ASoftAimTurnsInTheStyleToo_AndKeepsToItsLimits([Values(1, 2, 3)] int style)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style);
            aim.Stack.lookAt.softness = 1f;
            aim.Stack.compose.composer.horizontalDamping = aim.Stack.compose.composer.verticalDamping = Time;
            for (int Index = 0; Index < 200; Index++)
            {
                aim.Step();
            }
            float rest = aim.Yaw();
            aim.Stack.turn.freeAngle = 2f;
            aim.Switch(8f);
            float first = aim.Yaw() - rest, second = aim.Yaw() - rest - first;
            Assert.That(first, Is.LessThan(second), "it does not ease in");
            for (int Index = 0; Index < 300; Index++)
            {
                aim.Step();
            }
            BasisCameraComposer.GetEffectiveLimits(aim.Stack.compose.composer.screenX, aim.Stack.compose.composer.deadZoneWidth * 0.5f,
                aim.Stack.compose.composer.screenX + aim.Stack.compose.composer.biasX, aim.Stack.compose.composer.softZoneWidth * 0.5f, out float low, out float high);
            Assert.That(BasisCameraComposer.TryGetScreenPoint(Vector3.zero, aim.Step(), aim.At, 40f, 16f / 9f, out Vector2 screen), Is.True);
            Assert.That(screen.x, Is.InRange(low - 1e-3f, high + 1e-3f));
        }

        /// <summary>The camera goes round with its place, so an orbit leaves nothing to catch up with.</summary>
        [Test]
        public void AnOrbitIsNotLagged([Values(0, 1, 2, 3)] int style)
        {
            MovingSubjectRig rig = new MovingSubjectRig(BasisCameraPositionModifier.FollowSubject);
            rig.Stack.follow.moveStyle = rig.Stack.turn.style = (BasisCameraMoveStyle)style;
            rig.Stack.rotationModifier = BasisCameraRotationModifier.LookAtSubject;
            float distance = rig.Rest().magnitude;
            rig.Stack.follow.orbitSpeed = 45f;
            for (int Index = 0; Index < 240; Index++)
            {
                Vector3 from = rig.Step(Vector3.zero, 1f / 60f);
                Assert.That(from.magnitude, Is.EqualTo(distance).Within(0.01f));
                Assert.That(Vector3.Angle(rig.State.Rotation * Vector3.forward, -from), Is.LessThan(1f));
            }
        }

        [Test]
        public void TheOperatorsOffsetIsAddedAsItWas([Values(0, 1, 2, 3)] int style)
        {
            Aim aim = new Aim((BasisCameraMoveStyle)style);
            aim.Step();
            BasisCameraSubject subject = StackFixture.Subject(aim.At);
            subject.LookPoint = aim.At;
            BasisCameraSolveContext context = StackFixture.Context(subject);
            context.OperatorYaw = 12f;
            context.OperatorReturnDelay = float.PositiveInfinity;
            Quaternion rotation = BasisCameraModifierSolver.Solve(aim.Stack, aim.State, context).Rotation;
            Assert.That(BasisCameraDamping.NormalizeAngle(rotation.eulerAngles.y), Is.EqualTo(12f).Within(0.01f));
        }

        [Test]
        public void ANewCameraIsSteady_AndAValueNobodyKnowsIsSimple()
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack();
            Assert.That((stack.follow.moveStyle, stack.turn.style, stack.turn.maxSpeed), Is.EqualTo((BasisCameraMoveStyle.Steady, BasisCameraMoveStyle.Smooth, 0f)));
            stack.follow.moveStyle = stack.turn.style = (BasisCameraMoveStyle)9;
            stack.turn.maxSpeed = float.NaN;
            stack.Sanitize();
            Assert.That((stack.follow.moveStyle, stack.turn.style, stack.turn.maxSpeed), Is.EqualTo((BasisCameraMoveStyle.Simple, BasisCameraMoveStyle.Simple, 0f)));
        }
    }
}
