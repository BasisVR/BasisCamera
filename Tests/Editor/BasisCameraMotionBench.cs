using System;
using System.Collections.Generic;
using Basis.Cinematics;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>What one frame of a movement puts in front of the camera.</summary>
    public struct BenchSubject
    {
        public Vector3 Anchor, Look;
        public float Yaw, Scale;
        /// <summary>Counts up whenever the subject was put somewhere else, or somebody else is filmed.</summary>
        public int Teleports, Others;
        /// <summary>Who of a group it is, for a camera with a <see cref="BenchCamera.Pan"/>.</summary>
        public int Who;

        public BenchSubject(Vector3 anchor, float yaw = 0f)
        {
            Anchor = anchor;
            Look = anchor;
            Yaw = yaw;
            Scale = 1f;
            Teleports = Others = Who = 0;
        }
    }

    /// <summary>What a viewer would see go wrong. Lengths are metres at the subject, angles degrees, picture values shares of the picture's height.</summary>
    public struct BenchResult
    {
        /// <summary>The hardest change of pace from one frame to the next, as the way it adds in that frame, beyond what the subject itself did.</summary>
        public float JumpPlace, JumpAngle, JumpPicture;

        /// <summary>When the hardest jump in the picture was.</summary>
        public float JumpAt;

        /// <summary>To and fro of the subject in the picture above 5 Hz, from 1.5 to 5 Hz and from 0.2 to 1.5 Hz.</summary>
        public float Jitter, Sway, Wave;

        /// <summary>The same three of its size, as a share of it.</summary>
        public float SizeJitter, SizeSway, SizeWave;

        /// <summary>Smallest and largest distance over the one it is set to.</summary>
        public float Near, Far;

        /// <summary>The furthest the subject is from where it rests in the picture.</summary>
        public float Off;

        /// <summary>Degrees the horizon tilts at most.</summary>
        public float Tilt;

        public bool Broken;
    }

    /// <summary>
    /// A camera on the real solver that films a movement given as a function of time, so that every frame rate sees the same movement.
    /// </summary>
    public sealed class BenchCamera
    {
        /// <summary>
        /// What a viewer notices, for a picture 1080 lines high. A line and a half from frame to frame is a visible tremble. Slower
        /// movement hides more: the eye follows a sway, and takes a size that changes by less than about 3% as the same.
        /// </summary>
        public const float SeenJump = 0.006f, SeenJitter = 0.0015f, SeenSway = 0.012f, SeenWave = 0.04f, SeenSize = 0.03f, SeenTilt = 0.2f;

        public readonly BasisCameraModifierStack Stack = new BasisCameraModifierStack
        {
            positionModifier = BasisCameraPositionModifier.FollowSubject,
            rotationModifier = BasisCameraRotationModifier.LookAtSubject,
        };
        public readonly BasisCameraModifierState State = new BasisCameraModifierState();
        public BasisCameraSolveContext Context;
        public readonly List<Vector3> Places = new List<Vector3>(1024);
        public readonly List<Quaternion> Aims = new List<Quaternion>(1024);
        public readonly List<BenchSubject> Subjects = new List<BenchSubject>(1024);
        public readonly List<float> Times = new List<float>(1024);
        public readonly List<float> Lenses = new List<float>(1024);

        /// <summary>Called before each frame with the time, for a switch or a hand on the camera.</summary>
        public Action<BenchCamera, float> Each;

        /// <summary>Changes the subject before the camera reads it: noise, or a filter that is tried out.</summary>
        public Func<BenchSubject, float, BenchSubject> Filter;

        /// <summary>Goes over from one person to the next, as looking at whoever talks does.</summary>
        public BasisCameraSubjectPan Pan;

        private readonly BasisCameraSubjectMotion motion = new BasisCameraSubjectMotion();
        private int teleports, others;
        private uint seed = 7;

        public float Random()
        {
            seed = seed * 1664525u + 1013904223u;
            return (seed >> 8) / 16777216f;
        }

        /// <summary>About a millimetre either way, as head tracking has.</summary>
        public BenchSubject Tracked(BenchSubject subject, float _)
        {
            Vector3 noise = new Vector3(Random() - Random(), Random() - Random(), Random() - Random()) * 0.001f;
            subject.Anchor += noise;
            subject.Look += noise;
            subject.Yaw += (Random() - Random()) * 0.2f;
            return subject;
        }

        public void Run(Func<float, BenchSubject> movement, float seconds, float fps, bool uneven = false, float hitchEvery = 0f, float hitch = 0f)
        {
            BenchSubject first = movement(0f);
            Quaternion yaw = BasisCameraDamping.Yaw(first.Yaw + Stack.follow.direction);
            State.Seed(first.Anchor + yaw * (Stack.follow.positionOffset * first.Scale), yaw * BasisCameraDamping.Yaw(180f), 40f);
            Context.Fov = 40f;
            Context.Aspect = 16f / 9f;
            if (Context.OperatorReturnDelay == 0f)
            {
                Context.OperatorReturnDelay = 1f;
            }
            float time = 0f, nextHitch = 3f;
            while (time < seconds)
            {
                float frame = 1f / fps;
                if (uneven)
                {
                    frame *= 0.75f + Random() * 0.5f;
                }
                if (hitchEvery > 0f && time >= nextHitch)
                {
                    frame = hitch;
                    nextHitch += hitchEvery;
                }
                time += frame;
                Step(movement(time), time, frame);
            }
        }

        public BasisCameraPose Step(BenchSubject subject, float time, float frame)
        {
            if (Filter != null)
            {
                subject = Filter(subject, frame);
            }
            if (subject.Teleports != teleports)
            {
                teleports = subject.Teleports;
                motion.MarkTeleport();
            }
            bool other = subject.Others != others;
            if (other)
            {
                others = subject.Others;
                motion.Reset();
                State.ResetSubjectHistory();
                State.ResetSubjectSmoothing();
                State.ResetSubjectLag();
            }
            BasisCameraSubject filmed = new BasisCameraSubject
            {
                Valid = true,
                AnchorPos = subject.Anchor,
                LookPoint = subject.Look,
                GroundPos = subject.Anchor - Vector3.up * (1.6f * subject.Scale),
                Yaw = BasisCameraDamping.Yaw(subject.Yaw),
                Scale = subject.Scale,
                Shifted = other,
            };
            if (Pan != null && Pan.Step(ref filmed, subject.Who, State.Position, Stack, frame))
            {
                motion.Reset();
            }
            if (motion.Follow(subject.Anchor, Stack.follow.teleportDistance * subject.Scale, subject.Scale, frame))
            {
                State.Reseed();
            }
            Context.OperatorMove = Vector3.zero;
            Context.OperatorYaw = Context.OperatorPitch = 0f;
            Context.DeltaTime = frame;
            Context.Time = time;
            Context.OperatorPosition = State.Position;
            Context.OperatorRotation = State.Rotation;
            Each?.Invoke(this, time);
            filmed.Velocity = motion.Velocity;
            Context.Subject = filmed;
            BasisCameraPose pose = BasisCameraModifierSolver.Solve(Stack, State, Context);
            Places.Add(pose.Position);
            Aims.Add(pose.Rotation);
            Lenses.Add(pose.Fov);
            Subjects.Add(subject);
            Times.Add(time);
            return pose;
        }

        /// <summary>
        /// What the picture did after <paramref name="from"/>. <paramref name="film"/> is the subject to judge by, for when what the
        /// camera was given is not where they are.
        /// </summary>
        public BenchResult Measure(float from, Func<float, BenchSubject> film = null)
        {
            BenchResult result = new BenchResult { Near = float.MaxValue };
            int start = Times.FindIndex(time => time >= from);
            int count = Times.Count - start;
            float[] times = new float[count], across = new float[count], up = new float[count], size = new float[count];
            Vector3 place = default, subject = default;
            Vector2 before = default;
            float turn = 0f, tip = 0f;
            for (int Index = 0; Index < count; Index++)
            {
                int at = start + Index;
                BenchSubject filmed = film != null ? film(Times[at]) : Subjects[at];
                Vector3 sight = Quaternion.Inverse(Aims[at]) * (filmed.Look - Places[at]);
                float high = 2f * Mathf.Tan(Lenses[at] * Mathf.Deg2Rad * 0.5f) * Mathf.Max(0.02f, sight.z);
                float distance = Vector3.Distance(Places[at], filmed.Anchor);
                times[Index] = Times[at];
                across[Index] = sight.x / high;
                up[Index] = sight.y / high;
                size[Index] = Mathf.Log(filmed.Scale / high);
                result.Broken |= float.IsNaN(across[Index] + up[Index] + size[Index]) || float.IsInfinity(size[Index]);
                float set = Mathf.Max(0.05f, Stack.follow.positionOffset.magnitude * filmed.Scale);
                result.Near = Mathf.Min(result.Near, distance / set);
                result.Far = Mathf.Max(result.Far, distance / set);
                result.Off = Mathf.Max(result.Off, new Vector2(across[Index], up[Index]).magnitude);
                Vector3 side = Aims[at] * Vector3.right;
                result.Tilt = Mathf.Max(result.Tilt, Mathf.Abs(Mathf.Asin(Mathf.Clamp(side.y, -1f, 1f)) * Mathf.Rad2Deg));
                if (Index == 0)
                {
                    continue;
                }

                float frame = Times[at] - Times[at - 1];
                Vector3 pace = (Places[at] - Places[at - 1]) / frame, subjectPace = (Subjects[at].Anchor - Subjects[at - 1].Anchor) / frame;
                Vector2 now = new Vector2(across[Index] - across[Index - 1], up[Index] - up[Index - 1]) / frame;
                Quaternion turned = Quaternion.Inverse(Aims[at - 1]) * Aims[at];
                if (turned.w < 0f)
                {
                    turned = new Quaternion(-turned.x, -turned.y, -turned.z, -turned.w);
                }
                float yaw = Mathf.Atan2(turned.y, turned.w) * 2f * Mathf.Rad2Deg / frame, pitch = Mathf.Atan2(turned.x, turned.w) * 2f * Mathf.Rad2Deg / frame;
                if (Index > 1)
                {
                    float own = (subjectPace - subject).magnitude * frame;
                    result.JumpPlace = Mathf.Max(result.JumpPlace, (pace - place).magnitude * frame - own);
                    result.JumpAngle = Mathf.Max(result.JumpAngle, new Vector2(yaw - turn, pitch - tip).magnitude * frame - own / Mathf.Max(0.05f, distance) * Mathf.Rad2Deg);
                    float jump = (now - before).magnitude * frame - own / high;
                    if (jump > result.JumpPicture)
                    {
                        result.JumpPicture = jump;
                        result.JumpAt = Times[at];
                    }
                }
                place = pace;
                subject = subjectPace;
                before = now;
                turn = yaw;
                tip = pitch;
            }

            result.Jitter = Mathf.Max(Swing(times, across, 5f, 100f), Swing(times, up, 5f, 100f));
            result.Sway = Mathf.Max(Swing(times, across, 1.5f, 5f), Swing(times, up, 1.5f, 5f));
            result.Wave = Mathf.Max(Swing(times, across, 0.2f, 1.5f), Swing(times, up, 0.2f, 1.5f));
            result.SizeJitter = Swing(times, size, 5f, 100f);
            result.SizeSway = Swing(times, size, 1.5f, 5f);
            result.SizeWave = Swing(times, size, 0.2f, 1.5f);
            return result;
        }

        /// <summary>
        /// The widest to and fro of a curve between two frequencies, once the filters have settled. A single bump, as every start and
        /// stop makes, is none: it counts what goes there, back and there again.
        /// </summary>
        public static float Swing(float[] times, float[] values, float low, float high)
        {
            // Second order both ways, run over a middle value first so that the start is no step.
            float one = values[0], two = values[0], three = 0f, four = 0f, turn = 0f, last = 0f, before = 0f, earlier = 0f, most = 0f;
            bool rising = true;
            for (int Index = 1; Index < values.Length; Index++)
            {
                float frame = times[Index] - times[Index - 1];
                float slow = 1f - Mathf.Exp(-2f * Mathf.PI * low * frame), fast = 1f - Mathf.Exp(-2f * Mathf.PI * high * frame);
                one += (values[Index] - one) * slow;
                two += (one - two) * slow;
                // What two slow filters in a row leave behind of a steady movement is taken off again.
                float above = values[Index] - (2f * one - two);
                three += (above - three) * fast;
                four += (three - four) * fast;
                if (times[Index] - times[0] > 1f / low)
                {
                    if (rising ? four >= turn : four <= turn)
                    {
                        turn = four;
                    }
                    else if (Mathf.Abs(four - turn) > 1e-5f)
                    {
                        // Turned round: the smallest of the last three ways.
                        float way = Mathf.Abs(turn - last);
                        most = Mathf.Max(most, Mathf.Min(way, Mathf.Min(before, earlier)));
                        earlier = before;
                        before = way;
                        last = turn;
                        turn = four;
                        rising = !rising;
                    }
                }
                else
                {
                    turn = last = four;
                }
            }
            return most;
        }

        private int After(float time)
        {
            int at = Times.BinarySearch(time);
            return Mathf.Clamp(at < 0 ? ~at : at, 1, Times.Count - 1);
        }

        /// <summary>The camera's place at a time, between the two frames around it.</summary>
        public Vector3 PlaceAt(float time)
        {
            int after = After(time);
            return Vector3.Lerp(Places[after - 1], Places[after], Mathf.InverseLerp(Times[after - 1], Times[after], time));
        }

        public Quaternion AimAt(float time)
        {
            int after = After(time);
            return Quaternion.Slerp(Aims[after - 1], Aims[after], Mathf.InverseLerp(Times[after - 1], Times[after], time));
        }
    }

    /// <summary>The movements, each a function of time. All stand still for the first two seconds.</summary>
    public static class BenchMovements
    {
        private static readonly Vector3 Eyes = new Vector3(0f, 1.6f, 0f);

        private static float Ramp(float time, float from, float length) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - from) / length));

        /// <summary>A step with every half swing of <paramref name="speed"/>: 2 cm from side to side and up and down.</summary>
        private static Vector3 Steps(float time) => new Vector3(0.01f * Mathf.Sin(time * 2f * Mathf.PI * 0.9f), 0.01f * Mathf.Sin(time * 2f * Mathf.PI * 1.8f), 0f);

        public static BenchSubject Stand(float time) => new BenchSubject(Eyes);

        public static BenchSubject WalkToAndFro(float time)
        {
            float on = Mathf.Max(0f, time - 2f), phase = on * 2f * Mathf.PI / 3f;
            return new BenchSubject(Eyes + new Vector3(0f, 0f, 0.6f * Mathf.Sin(phase)) + (on > 0f ? Steps(on) : default));
        }

        public static BenchSubject WalkSideways(float time)
        {
            float on = Mathf.Max(0f, time - 2f), phase = on * 2f * Mathf.PI / 3f;
            return new BenchSubject(Eyes + new Vector3(0.6f * Mathf.Sin(phase), 0f, 0f) + (on > 0f ? Steps(on) : default));
        }

        public static BenchSubject WalkAndTurnRound(float time)
        {
            BenchSubject subject = WalkToAndFro(time);
            subject.Yaw = time < 2f ? 0f : 180f * Mathf.Clamp01(0.5f - Mathf.Cos((time - 2f) * 2f * Mathf.PI / 3f) * 1.4f);
            return subject;
        }

        public static BenchSubject WalkInACircle(float time)
        {
            float phase = Mathf.Max(0f, time - 2f) * 60f;
            return new BenchSubject(Eyes + BasisCameraDamping.Yaw(phase) * new Vector3(-1f, 0f, 0f), phase);
        }

        public static BenchSubject TurnOnTheSpot(float time)
        {
            float turns = 0f;
            for (int Index = 0; Index < 6; Index++)
            {
                turns += Ramp(time, 2f + Index * 1.6f, 0.5f) * (Index % 3 == 2 ? -120f : 90f);
            }
            return new BenchSubject(Eyes, turns);
        }

        public static BenchSubject Crouch(float time) => new BenchSubject(Eyes + Vector3.down * (0.5f * (Ramp(time, 2f, 0.5f) - Ramp(time, 4.5f, 0.5f) + Ramp(time, 7f, 0.5f))));

        public static BenchSubject Nod(float time)
        {
            BenchSubject subject = new BenchSubject(Eyes);
            subject.Look += time < 2f ? default : new Vector3(0f, -0.04f, 0.04f) * (1f - Mathf.Cos((time - 2f) * 2f * Mathf.PI));
            return subject;
        }

        public static BenchSubject Lean(float time) => new BenchSubject(Eyes + new Vector3(0.25f, -0.05f, 0.1f) * (time < 2f ? 0f : Mathf.Sin((time - 2f) * 2f * Mathf.PI / 2.5f)));

        private static BenchSubject Stick(float time, float speed)
        {
            // Off at once, stopped at once, and back the other way at once.
            float way = Mathf.Clamp(time - 2f, 0f, 3f) - Mathf.Clamp(time - 6f, 0f, 2f) + Mathf.Clamp(time - 8f, 0f, 2f);
            return new BenchSubject(Eyes + new Vector3(0.3f, 0f, 1f).normalized * (way * speed));
        }

        public static BenchSubject StickWalk(float time) => Stick(time, 1.5f);
        public static BenchSubject StickRun(float time) => Stick(time, 4f);

        public static BenchSubject Stairs(float time)
        {
            float way = Mathf.Clamp(time - 2f, 0f, 6f) * 1.5f, step = way / 0.28f, whole = Mathf.Floor(step);
            return new BenchSubject(Eyes + new Vector3(0f, (whole + Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((step - whole) * 2f))) * 0.17f, way));
        }

        public static BenchSubject Slope(float time)
        {
            float way = Mathf.Clamp(time - 2f, 0f, 6f) * 3f;
            return new BenchSubject(Eyes + new Vector3(0f, Mathf.Max(0f, way - 4f) * 0.5f, way));
        }

        public static BenchSubject Lift(float time) => new BenchSubject(Eyes + new Vector3(0f, 6f * Ramp(time, 2f, 5f), 4f * Ramp(time, 3f, 4f)));

        public static BenchSubject Vehicle(float time)
        {
            float on = Mathf.Max(0f, time - 2f), turn = on < 3f ? 12f * on * on : 108f + 72f * (on - 3f);
            return new BenchSubject(Eyes + BasisCameraDamping.Yaw(turn) * new Vector3(-12f, 0f, 0f), turn);
        }

        public static BenchSubject Teleport(float time)
        {
            int jumps = time < 4f ? 0 : time < 7f ? 1 : 2;
            BenchSubject subject = new BenchSubject(Eyes + new Vector3(3f, 0f, 1f) * jumps, jumps * 90f);
            subject.Teleports = jumps;
            return subject;
        }

        public static BenchSubject SnapTurn(float time) => new BenchSubject(Eyes, 45f * Mathf.Clamp(Mathf.Floor(time) - 1f, 0f, 5f));

        public static BenchSubject ChangeSize(float time)
        {
            float scale = time < 3f ? 1f : time < 6f ? 0.5f : 2f;
            return new BenchSubject(Eyes * scale) { Scale = scale };
        }

        public static BenchSubject DragThePlayspace(float time) => new BenchSubject(Eyes + new Vector3(0.7f, 0.1f, 0.7f) * (Ramp(time, 2f, 0.35f) + Ramp(time, 3f, 0.35f) - Ramp(time, 5f, 0.3f)));

        public static BenchSubject SomebodyElse(float time)
        {
            int other = time < 4f ? 0 : time < 7f ? 1 : 2;
            return new BenchSubject(Eyes + new Vector3(2f, -0.1f, 0.5f) * other, 130f * other) { Others = other };
        }

        /// <summary>The middle of three people, of whom one leaves and one joins.</summary>
        public static BenchSubject Group(float time)
        {
            Vector3 sum = Eyes + Eyes + new Vector3(1f + 0.4f * Mathf.Sin(time), 0f, 0f);
            float count = 2f;
            if (time < 4f || time > 7f)
            {
                sum += Eyes + new Vector3(0f, 0f, 1.5f);
                count++;
            }
            return new BenchSubject(sum / count);
        }

        /// <summary>Walking as it comes over the network: known ten times a second and drawn straight between.</summary>
        public static BenchSubject Remote(float time)
        {
            float whole = Mathf.Floor(time * 10f);
            BenchSubject from = WalkInACircle(whole * 0.1f), to = WalkInACircle(whole * 0.1f + 0.1f);
            from.Anchor = from.Look = Vector3.Lerp(from.Anchor, to.Anchor, time * 10f - whole);
            from.Yaw = Mathf.Lerp(from.Yaw, to.Yaw, time * 10f - whole);
            return from;
        }

        public static BenchSubject PropInAHand(float time)
        {
            float phase = Mathf.Max(0f, time - 2f) * 2f * Mathf.PI * 0.7f;
            return new BenchSubject(Eyes + new Vector3(0.35f * Mathf.Sin(phase), 0.2f * Mathf.Sin(phase * 2f), 0.1f * Mathf.Sin(phase)), 40f * Mathf.Sin(phase));
        }

        public static readonly Func<float, BenchSubject>[] All =
        {
            Stand, WalkToAndFro, WalkSideways, WalkAndTurnRound, WalkInACircle, TurnOnTheSpot, Crouch, Nod, Lean, StickWalk, StickRun, Stairs, Slope, Lift,
            Vehicle, Teleport, SnapTurn, ChangeSize, DragThePlayspace, SomebodyElse, Group, Remote, PropInAHand,
        };
    }
}
