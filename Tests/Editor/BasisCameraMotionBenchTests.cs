using System;
using System.Collections.Generic;
using System.Text;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>
    /// Films every movement of <see cref="BenchMovements"/> and holds the camera to what a viewer would notice. Run
    /// <see cref="TheTable"/> by hand for the numbers, worst first.
    /// </summary>
    public class BasisCameraMotionBenchTests
    {
        private static readonly BasisCameraRotationModifier[] Aims =
            { BasisCameraRotationModifier.LookAtSubject, BasisCameraRotationModifier.MatchSubject, BasisCameraRotationModifier.LookAtAnchor };

        private static BenchCamera Camera(int binding, int style, float softness = 0f)
        {
            BenchCamera camera = new BenchCamera();
            camera.Stack.follow.bindingMode = (BasisCameraBindingMode)binding;
            camera.Stack.follow.moveStyle = camera.Stack.turn.style = (BasisCameraMoveStyle)style;
            camera.Stack.lookAt.softness = softness;
            return camera;
        }

        /// <summary>Short lags, with which every fault shows more than with the default ones.</summary>
        private static BenchCamera Quick(int binding, int style)
        {
            BenchCamera camera = Camera(binding, style);
            camera.Stack.follow.damping = new Vector3(0.35f, 0.5f, 0.5f);
            return camera;
        }

        private static string Describe(in BenchResult result)
            => $"jump {result.JumpPicture * 100f:F2}% at {result.JumpAt:F2} s, {result.JumpPlace * 100f:F1} cm, {result.JumpAngle:F2} deg; " +
               $"jitter {result.Jitter * 100f:F2}%, sway {result.Sway * 100f:F1}%, wave {result.Wave * 100f:F1}%; " +
               $"size {result.SizeJitter * 100f:F2}%, {result.SizeSway * 100f:F1}%, {result.SizeWave * 100f:F1}%; " +
               $"distance x{result.Near:F2} to x{result.Far:F2}; tilt {result.Tilt:F2}";

        [Test]
        public void NothingBreaks_WithHitchesAStoppedClockAndFarFromTheOrigin([Values(0, 1, 2, 3)] int style, [Values(0f, 5000f)] float away)
        {
            Vector3 far = new Vector3(away, 0f, away);
            foreach (Func<float, BenchSubject> movement in BenchMovements.All)
            {
                for (int binding = 0; binding < 4; binding++)
                {
                    BenchCamera camera = Quick(binding, style);
                    camera.Stack.rotationModifier = Aims[binding % Aims.Length];
                    camera.Context.HasAnchorPoint = true;
                    camera.Context.AnchorPoint = far + new Vector3(3f, 1f, 3f);
                    camera.Each = (bench, time) => bench.Context.DeltaTime = bench.Times.Count % 50 == 49 ? 0f : bench.Context.DeltaTime;
                    camera.Run(time =>
                    {
                        BenchSubject subject = movement(time);
                        subject.Anchor += far;
                        subject.Look += far;
                        return subject;
                    }, 9f, 45f, true, 2f, 0.25f);
                    BenchResult result = camera.Measure(1f);
                    string what = $"{movement.Method.Name}, {(BasisCameraBindingMode)binding}: {Describe(result)}";
                    Assert.That(result.Broken, Is.False, what);
                    Assert.That(result.Tilt, Is.LessThan(BenchCamera.SeenTilt), what);
                }
            }
        }

        /// <summary>Noise of the tracking is not seen, however quick the camera is.</summary>
        [Test]
        public void SomebodyStandingStillDoesNotTremble([Values(0, 1, 2, 3)] int style, [Values(0f, 1f)] float softness)
        {
            for (int binding = 0; binding < 4; binding++)
            {
                BenchCamera camera = Camera(binding, style, softness);
                camera.Stack.follow.damping = new Vector3(0.35f, 0.5f, 0.5f);
                camera.Filter = camera.Tracked;
                camera.Run(BenchMovements.Stand, 8f, 90f);
                BenchResult result = camera.Measure(2f);
                Assert.That(result.Jitter, Is.LessThan(BenchCamera.SeenJitter), Describe(result));
                Assert.That(result.SizeJitter, Is.LessThan(BenchCamera.SeenJitter), Describe(result));
            }
        }

        /// <summary>Steady rests while they walk, so its distance is free to change. The others hold it.</summary>
        [Test]
        public void SomebodyWhoMovesStaysAsBigAsTheyWere([Values(0, 1, 3)] int style, [Values(0, 1, 2, 3)] int binding)
        {
            foreach (Func<float, BenchSubject> movement in new Func<float, BenchSubject>[]
                { BenchMovements.WalkToAndFro, BenchMovements.WalkSideways, BenchMovements.WalkAndTurnRound, BenchMovements.WalkInACircle, BenchMovements.TurnOnTheSpot, BenchMovements.StickWalk })
            {
                BenchCamera camera = Quick(binding, style);
                camera.Run(movement, 11f, 72f, true);
                BenchResult result = camera.Measure(1.5f);
                Assert.That(result.Near, Is.GreaterThan(0.94f), movement.Method.Name + ": " + Describe(result));
                Assert.That(result.Far, Is.LessThan(1.05f), movement.Method.Name + ": " + Describe(result));
            }
        }

        /// <summary>A new camera has room to rest in, 0.3 m of its 1.4. It does not cut through that room's middle when they turn round.</summary>
        [Test]
        public void ANewCameraGoesRoundSomebodyWhoTurns([Values(0, 1, 2)] int binding, [Values(30f, 144f)] float fps)
        {
            BenchCamera turning = new BenchCamera(), walking = new BenchCamera();
            turning.Stack.follow.bindingMode = walking.Stack.follow.bindingMode = (BasisCameraBindingMode)binding;
            turning.Run(BenchMovements.TurnOnTheSpot, 12f, fps);
            BenchResult result = turning.Measure(1.5f);
            Assert.That(result.Near, Is.GreaterThan(0.97f), Describe(result));
            walking.Run(BenchMovements.WalkAndTurnRound, 12f, fps);
            result = walking.Measure(1.5f);
            Assert.That(result.Near, Is.GreaterThan(0.7f), Describe(result));
        }

        /// <summary>No style takes on or drops a speed from one frame to the next, not even Steady, which sets off and rests again and again.</summary>
        [Test]
        public void TheCameraGathersSpeed([Values(0, 1, 2, 3)] int style, [Values(0, 1, 2, 3)] int binding)
        {
            foreach (Func<float, BenchSubject> movement in new Func<float, BenchSubject>[]
                { BenchMovements.WalkToAndFro, BenchMovements.WalkSideways, BenchMovements.WalkInACircle, BenchMovements.StickWalk, BenchMovements.Stairs, BenchMovements.Remote, BenchMovements.PropInAHand, BenchMovements.Lift, BenchMovements.Crouch })
            {
                BenchCamera camera = Camera(binding, style);
                camera.Run(movement, 11f, 72f);
                BenchResult result = camera.Measure(1.5f);
                Assert.That(result.JumpPlace * 72f * 72f, Is.LessThan(30f), $"{movement.Method.Name}: metres per second squared; {Describe(result)}");
            }
        }

        /// <summary>The body turns and sways with every step. The camera walks in front of them all the same, not from side to side.</summary>
        [Test]
        public void StepsDoNotSwingTheCamera([Values(1, 2)] int style, [Values(false, true)] bool towardsIt)
        {
            BenchCamera camera = Camera((int)BasisCameraBindingMode.SubjectYaw, style);
            camera.Stack.lookAt.damping = new Vector3(1.25f, 1.25f, 2.5f);
            camera.Run(time =>
            {
                float on = Mathf.Clamp01(time - 2f), step = time * 2f * Mathf.PI * 0.9f;
                BenchSubject subject = new BenchSubject(new Vector3(0.02f * on * Mathf.Sin(step), 1f, Mathf.Max(0f, time - 2f) * (towardsIt ? 1.2f : -1.2f)));
                subject.Yaw = 5f * on * Mathf.Sin(step);
                return subject;
            }, 12f, 90f);
            List<float> side = new List<float>(), yaw = new List<float>();
            for (int Index = camera.Times.FindIndex(time => time > 4f); Index < camera.Times.Count; Index++)
            {
                side.Add(camera.Places[Index].x);
                yaw.Add(BasisCameraModifierSolver.YawDegrees(camera.Aims[Index]) % 360f);
            }
            Assert.That(TurnsRound(side, 0.02f), Is.LessThanOrEqualTo(1));
            Assert.That(TurnsRound(yaw.ConvertAll(degrees => BasisCameraDamping.NormalizeAngle(degrees - 180f)), 1.5f), Is.LessThanOrEqualTo(1));
        }

        /// <summary>
        /// From the side the sway of every step is towards the camera and away, where the distance is held. The camera leaves out most of it, and
        /// still goes where they walk.
        /// </summary>
        [Test]
        public void StepsHardlyReachTheCamera([Values(1, 2, 3)] int style, [Values(0, 1, 2)] int walk)
        {
            Vector3 way = walk == 0 ? Vector3.zero : walk == 1 ? new Vector3(0f, 0f, 1.2f) : new Vector3(0.85f, 0f, 0.85f);
            Vector3 side = walk == 2 ? new Vector3(0.7071f, 0f, -0.7071f) : Vector3.right;
            BenchCamera plain = FromTheSide(style, time => way * Mathf.Max(0f, time - 2f));
            BenchCamera sways = FromTheSide(style, time => way * Mathf.Max(0f, time - 2f) + side * (0.02f * Mathf.Clamp01(time - 2f) * Mathf.Sin(time * 2f * Mathf.PI * 0.9f)));
            float low = float.MaxValue, high = float.MinValue;
            for (int Index = plain.Times.FindIndex(time => time > 8f); Index < plain.Times.Count; Index++)
            {
                float passed = Vector3.Dot(sways.Places[Index] - plain.Places[Index], side);
                low = Mathf.Min(low, passed);
                high = Mathf.Max(high, passed);
            }
            Assert.That(high - low, Is.LessThan(0.024f), "of 4 cm");

            // Once their speed is even it stands as far from them as it was put.
            int last = plain.Places.Count - 1;
            Vector3 from = plain.Places[last] - way * (plain.Times[last] - 2f);
            Assert.That(new Vector2(from.x, from.z).magnitude, Is.EqualTo(2.84f).Within(0.12f));
        }

        private static BenchCamera FromTheSide(int style, Func<float, Vector3> path)
        {
            BenchCamera camera = Camera((int)BasisCameraBindingMode.WorldSpace, style);
            camera.Stack.follow.positionOffset = new Vector3(-2.84f, -0.05f, 0.08f);
            camera.Stack.follow.damping = new Vector3(2f, 2f, 2f);
            camera.Stack.lookAt.damping = new Vector3(0.4f, 0.4f, 0.8f);
            camera.Run(time => new BenchSubject(path(time) + new Vector3(0f, 1.6f, 0f)), 14f, 90f);
            return camera;
        }

        /// <summary>Look Ahead comes when they set off and goes when they stop, no harder than the camera sets off without it, and ends as far ahead as it is set.</summary>
        [Test]
        public void TheLeadComesAndGoesSoftly([Values(1, 2, 3)] int style)
        {
            float[] hardest = new float[2];
            float[] ahead = new float[2];
            for (int Index = 0; Index < 2; Index++)
            {
                BenchCamera camera = new BenchCamera();
                camera.Stack.follow.bindingMode = BasisCameraBindingMode.WorldSpace;
                camera.Stack.follow.moveStyle = (BasisCameraMoveStyle)style;
                camera.Stack.follow.positionOffset = new Vector3(-2.84f, -0.05f, 0.08f);
                camera.Stack.follow.damping = new Vector3(2f, 2f, 2f);
                if (Index == 1)
                {
                    camera.Stack.AddEffect(BasisCameraEffectModifier.LookAhead);
                    camera.Stack.lookAhead.time = 0.25f;
                }
                camera.Run(time => new BenchSubject(new Vector3(1.2f * Mathf.Clamp(time - 2f, 0f, 8f), 1.6f, 0f)), 14f, 90f);
                for (int Frame = 2; Frame < camera.Places.Count; Frame++)
                {
                    hardest[Index] = Mathf.Max(hardest[Index], (camera.Places[Frame] - 2f * camera.Places[Frame - 1] + camera.Places[Frame - 2]).magnitude * 8100f);
                }
                ahead[Index] = camera.PlaceAt(9.5f).x;
            }
            Assert.That(hardest[1], Is.LessThan(hardest[0] * 1.3f + 2f));
            Assert.That(ahead[1] - ahead[0], Is.EqualTo(0.3f).Within(0.03f));
        }

        /// <summary>How often a value turns round, going at least this far each time.</summary>
        private static int TurnsRound(List<float> values, float least)
        {
            int count = 0, way = 0;
            float low = values[0], high = values[0];
            foreach (float value in values)
            {
                low = way > 0 ? low : Mathf.Min(low, value);
                high = way < 0 ? high : Mathf.Max(high, value);
                if (way <= 0 && value - low > least)
                {
                    count += way < 0 ? 1 : 0;
                    way = 1;
                    high = value;
                }
                else if (way >= 0 && high - value > least)
                {
                    count += way > 0 ? 1 : 0;
                    way = -1;
                    low = value;
                }
            }
            return count;
        }

        /// <summary>The camera goes round somebody who turns, and its aim with it: they stay where they are in the picture, however late the aim is.</summary>
        [Test]
        public void SomebodyWhoTurnsOnTheSpotStaysInTheMiddle([Values(1, 2, 3)] int style, [Values(0f, 0.5f)] float softness)
        {
            BenchCamera camera = Camera((int)BasisCameraBindingMode.SubjectYaw, style, softness);
            camera.Stack.turn.style = BasisCameraMoveStyle.Smooth;
            camera.Stack.lookAt.damping = new Vector3(1.25f, 1.25f, 2.5f);
            camera.Run(BenchMovements.TurnOnTheSpot, 12f, 72f);
            BenchResult result = camera.Measure(0.5f);
            Assert.That(result.Off, Is.LessThan(softness > 0f ? 0.15f : 0.05f), Describe(result));
        }

        /// <summary>However long the lag, and near by, the camera never leaps: not when they run back past it, nor when they change direction.</summary>
        [Test]
        public void TheCameraNeverLeaps([Values(0, 1, 2, 3)] int style, [Values(0, 1, 2, 3)] int binding, [Values(false, true)] bool near)
        {
            foreach (Func<float, BenchSubject> movement in BenchMovements.All)
            {
                if (movement == BenchMovements.SomebodyElse || movement == BenchMovements.Teleport || movement == BenchMovements.ChangeSize)
                {
                    continue;
                }
                BenchCamera camera = Camera(binding, style);
                camera.Stack.follow.damping = new Vector3(1.4f, 2f, 2f);
                if (near)
                {
                    camera.Stack.follow.positionOffset = new Vector3(0.21f, 0.16f, 0.38f);
                }
                camera.Run(movement, 11f, 72f);
                BenchResult result = camera.Measure(1.5f);
                Assert.That(result.JumpPlace, Is.LessThan(0.1f), movement.Method.Name + ": " + Describe(result));
            }
        }

        /// <summary>
        /// The same movement at 144 frames a second and at 72 uneven ones. Without the bindings and the style that wait for a
        /// limit to be passed: they may set off a frame apart.
        /// </summary>
        [Test]
        public void TheFrameRateDoesNotShow([Values(0, 1, 3)] int style, [Values(0, 1)] int binding)
        {
            foreach (Func<float, BenchSubject> movement in new Func<float, BenchSubject>[]
                { BenchMovements.WalkToAndFro, BenchMovements.WalkSideways, BenchMovements.WalkInACircle, BenchMovements.Crouch, BenchMovements.StickRun, BenchMovements.Lift, BenchMovements.Vehicle })
            {
                BenchCamera fast = Quick(binding, style), slow = Quick(binding, style);
                fast.Run(movement, 10f, 144f);
                slow.Run(movement, 10f, 72f, true);
                for (float time = 1f; time < 9.8f; time += 0.1f)
                {
                    Assert.That(Vector3.Distance(slow.PlaceAt(time), fast.PlaceAt(time)), Is.LessThan(0.06f), $"{movement.Method.Name} at {time:F1}");
                    Assert.That(Quaternion.Angle(slow.AimAt(time), fast.AimAt(time)), Is.LessThan(1.5f), $"{movement.Method.Name} at {time:F1}");
                }
            }
        }

        /// <summary>Everything with the default settings and the other styles, worst first.</summary>
        [Test, Explicit("prints a table to look at")]
        public void TheTable()
        {
            List<(float Score, string Line)> lines = new List<(float, string)>();
            foreach (Func<float, BenchSubject> movement in BenchMovements.All)
            {
                for (int style = 0; style < 4; style++)
                {
                    for (int binding = 0; binding < 4; binding++)
                    {
                        BenchCamera camera = Camera(binding, style);
                        camera.Filter = camera.Tracked;
                        camera.Run(movement, 12f, 72f, true);
                        BenchResult result = camera.Measure(1.5f);
                        float score = Mathf.Max(result.JumpPicture / BenchCamera.SeenJump, result.Jitter / BenchCamera.SeenJitter);
                        score = Mathf.Max(score, Mathf.Max(result.Sway / BenchCamera.SeenSway, result.Wave / BenchCamera.SeenWave));
                        score = Mathf.Max(score, Mathf.Max(result.SizeSway, result.SizeWave) / BenchCamera.SeenSize);
                        lines.Add((result.Broken ? float.MaxValue : score, $"{movement.Method.Name}, {(BasisCameraMoveStyle)style}, {(BasisCameraBindingMode)binding}: {Describe(result)}"));
                    }
                }
            }
            lines.Sort((a, b) => b.Score.CompareTo(a.Score));
            StringBuilder table = new StringBuilder("How many times over what a viewer sees\n");
            foreach ((float score, string line) in lines)
            {
                table.Append(score.ToString("F1")).Append("  ").Append(line).Append('\n');
            }
            TestContext.WriteLine(table.ToString());
        }
    }
}
