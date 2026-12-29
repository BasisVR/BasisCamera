using System;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>Who of a group the camera looks at while people talk, and how it gets from one to the next.</summary>
    public sealed class BasisCameraTalkerTests
    {
        private const int Ann = 3, Ben = 7, Everyone = BasisCameraTalkerChoice.WholeGroup;

        /// <summary>Who talks at a time, played at a frame rate.</summary>
        private sealed class Talk
        {
            public readonly BasisCameraTalkerChoice Choice = new BasisCameraTalkerChoice();
            public float Time, Hold = 2.5f, Fps = 72f;
            public int Changes;
            public float Shortest = float.PositiveInfinity;
            private float last;
            public bool There = true;

            public int For(float seconds, params int[] who)
            {
                int frames = Mathf.RoundToInt(seconds * Fps);
                for (int Index = 0; Index < frames; Index++)
                {
                    Frame(1f / Fps, who);
                }
                return Choice.Shown;
            }

            public void Frame(float frame, params int[] who)
            {
                int before = Choice.Shown;
                foreach (int id in who)
                {
                    Choice.Hear(id);
                }
                Choice.Choose(frame, Hold, There);
                Time += frame;
                if (Choice.Shown != before)
                {
                    Shortest = Changes > 0 ? Mathf.Min(Shortest, Time - last) : Shortest;
                    Changes++;
                    last = Time;
                }
            }

            /// <summary>Seconds until somebody is shown, or infinity.</summary>
            public float Until(int id, float most, params int[] who)
            {
                for (float waited = 0f; waited < most; waited += 1f / Fps)
                {
                    if (Choice.Shown == id)
                    {
                        return waited;
                    }
                    Frame(1f / Fps, who);
                }
                return float.PositiveInfinity;
            }
        }

        [TestCase(20f)]
        [TestCase(72f)]
        [TestCase(144f)]
        public void GoesToSomebodyWhoTalksForAMoment(float fps)
        {
            Talk talk = new Talk { Fps = fps };
            Assert.That(talk.For(1f), Is.EqualTo(Everyone));
            Assert.That(talk.Until(Ann, 3f, Ann), Is.EqualTo(0.6f).Within(0.06f));
        }

        [Test]
        public void ACoughMovesNothing()
        {
            Talk talk = new Talk();
            for (int Index = 0; Index < 6; Index++)
            {
                talk.For(0.4f, Ann);
                talk.For(1.2f);
            }
            Assert.That(talk.Changes, Is.Zero);
        }

        [Test]
        public void AnotherOnesLaughDoesNotTakeThePicture()
        {
            Talk talk = new Talk();
            talk.For(6f, Ann);
            talk.For(1.2f, Ann, Ben);
            talk.For(5f, Ann);
            Assert.That(talk.Changes, Is.EqualTo(1));
            Assert.That(talk.Choice.Shown, Is.EqualTo(Ann));
        }

        [Test]
        public void ShortPausesDoNotLoseTheTalker()
        {
            Talk talk = new Talk();
            for (int Index = 0; Index < 8; Index++)
            {
                talk.For(1.5f, Ann);
                talk.For(1.3f);
            }
            Assert.That(talk.Changes, Is.EqualTo(1));
            Assert.That(talk.Choice.Shown, Is.EqualTo(Ann));
        }

        [TestCase(2.5f)]
        [TestCase(6f)]
        public void StaysForTheHoldTime(float hold)
        {
            Talk talk = new Talk { Hold = hold };
            talk.Until(Ann, 2f, Ann);
            float waited = talk.Until(Ben, 20f, Ben);
            Assert.That(waited, Is.EqualTo(hold).Within(0.05f));
        }

        [Test]
        public void TheNextOneComesSoonAfterTheFirstStops()
        {
            Talk talk = new Talk();
            talk.For(8f, Ann);
            Assert.That(talk.Until(Ben, 5f, Ben), Is.EqualTo(BasisCameraTalkerChoice.PauseSeconds).Within(0.05f));
        }

        [Test]
        public void StaysWithTheFirstOfTwoAtOnce()
        {
            Talk talk = new Talk();
            talk.For(4f, Ann);
            talk.For(30f, Ann, Ben);
            Assert.That(talk.Choice.Shown, Is.EqualTo(Ann));
            Assert.That(talk.Changes, Is.EqualTo(1));
        }

        [Test]
        public void ChangesToTheOneWhoGoesOnClearlyLonger()
        {
            // Ann only puts in a word now and then, never silent for as long as a pause.
            Talk talk = new Talk();
            talk.For(4f, Ann);
            for (int Index = 0; Index < 6 && talk.Choice.Shown == Ann; Index++)
            {
                talk.For(1.2f, Ben);
                talk.For(0.3f, Ann, Ben);
            }
            Assert.That(talk.Choice.Shown, Is.EqualTo(Ben));
            Assert.That(talk.Changes, Is.EqualTo(2));
        }

        [Test]
        public void GoesBackToEveryoneAfterAWhileOfSilence()
        {
            Talk talk = new Talk();
            talk.For(5f, Ann);
            Assert.That(talk.Until(Everyone, 10f), Is.EqualTo(BasisCameraTalkerChoice.ReturnSeconds).Within(0.05f));
        }

        [Test]
        public void ALongHoldAlsoHoldsInSilence()
        {
            Talk talk = new Talk { Hold = 10f };
            talk.Until(Ann, 2f, Ann);
            Assert.That(talk.Until(Everyone, 20f), Is.EqualTo(10f).Within(0.05f));
        }

        [Test]
        public void WhoeverIsGoneIsLeftWithoutWaiting()
        {
            Talk talk = new Talk();
            talk.Until(Ann, 2f, Ann);
            talk.There = false;
            Assert.That(talk.For(0.3f), Is.EqualTo(Ann), "a change of avatar takes a moment");
            Assert.That(talk.For(0.3f), Is.EqualTo(Everyone));
            talk = new Talk();
            talk.For(1f, Ann, Ben);
            int other = talk.Choice.Shown == Ann ? Ben : Ann;
            talk.There = false;
            Assert.That(talk.For(0.6f, other), Is.EqualTo(other));
        }

        [Test]
        public void AStutterIsNoSpeech()
        {
            Talk talk = new Talk();
            talk.Frame(3f, Ann);
            Assert.That(talk.Choice.Shown, Is.EqualTo(Everyone));
            talk.Frame(0f, Ann);
            talk.Frame(float.NaN, Ann);
            Assert.That(talk.Choice.Shown, Is.EqualTo(Everyone));
        }

        [Test]
        public void ALivelyTalkGivesCalmShots()
        {
            Talk talk = new Talk();
            System.Random random = new System.Random(5);
            while (talk.Time < 600f)
            {
                int who = random.Next(5);
                float seconds = 0.2f + 4f * (float)random.NextDouble();
                for (float said = 0f; said < seconds; said += 1f / 72f)
                {
                    if (random.Next(400) == 0)
                    {
                        talk.Frame(1f / 72f, who, (who + 1) % 5);
                    }
                    else
                    {
                        talk.Frame(1f / 72f, who);
                    }
                }
                talk.For(0.7f * (float)random.NextDouble());
            }
            Assert.That(talk.Shortest, Is.GreaterThanOrEqualTo(2.49f));
            Assert.That(talk.Changes, Is.GreaterThan(60));
        }

        [Test]
        public void ChoosesWithoutGarbage()
        {
            Talk talk = new Talk();
            int[] both = { Ann, Ben }, one = { Ben };
            talk.For(1f, both);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int Index = 0; Index < 5000; Index++)
            {
                talk.Frame(1f / 72f, Index / 700 % 2 == 0 ? both : one);
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }

        // ---- the way over -----------------------------------------------------------------------

        private static BenchCamera Film(BasisCameraMoveStyle style, float smoothing, float gap, bool follows, float fps, float turn = 0f, bool uneven = false)
        {
            BenchCamera camera = new BenchCamera { Pan = new BasisCameraSubjectPan() };
            camera.Stack.positionModifier = follows ? BasisCameraPositionModifier.FollowSubject : BasisCameraPositionModifier.FreeFly;
            camera.Stack.follow.positionOffset = new Vector3(0f, 0f, 2.8f);
            camera.Stack.follow.bindingMode = turn == 0f ? BasisCameraBindingMode.WorldSpace : BasisCameraBindingMode.SubjectYaw;
            camera.Stack.follow.moveStyle = camera.Stack.turn.style = style;
            camera.Stack.follow.damping = new Vector3(smoothing, smoothing, smoothing);
            BasisCameraModeSmoothing.SetAim(camera.Stack, Mathf.Min(1f, smoothing));
            camera.Run(time => At(time, gap, turn), 15f, fps, uneven);
            return camera;
        }

        private static BenchSubject At(float time, float gap, float turn)
        {
            bool second = time >= 3f && time < 9f;
            return new BenchSubject(new Vector3(second ? gap : 0f, 1.6f, 0f), second ? turn : 0f) { Who = second ? 1 : 0 };
        }

        [Test]
        public void GoesOverCalmly(
            [Values(BasisCameraMoveStyle.Steady, BasisCameraMoveStyle.Smooth, BasisCameraMoveStyle.Weighted, BasisCameraMoveStyle.Simple)] BasisCameraMoveStyle style,
            [Values(0.35f, 2f)] float smoothing, [Values(1f, 3f, 6f)] float gap, [Values(true, false)] bool follows)
        {
            const float Fps = 72f;
            BenchCamera camera = Film(style, smoothing, gap, follows, Fps);
            float past = 0f, jumped = 0f, spun = 0f, tilted = 0f;
            for (int Index = 2; Index < camera.Places.Count; Index++)
            {
                Vector3 way = camera.Places[Index] - camera.Places[Index - 1], before = camera.Places[Index - 1] - camera.Places[Index - 2];
                jumped = Mathf.Max(jumped, (way - before).magnitude);
                spun = Mathf.Max(spun, Quaternion.Angle(camera.Aims[Index - 1], camera.Aims[Index]) * Fps);
                tilted = Mathf.Max(tilted, Mathf.Abs((camera.Aims[Index] * Vector3.right).y));
                if (follows)
                {
                    past = Mathf.Max(past, Mathf.Max(camera.Places[Index].x - gap, -camera.Places[Index].x));
                }
            }
            Assert.That(jumped, Is.LessThan(0.004f), "the place goes off and stops softly");
            Assert.That(spun, Is.LessThan(105f), "degrees a second");
            Assert.That(tilted, Is.LessThan(0.002f));
            Assert.That(past, Is.LessThan(style == BasisCameraMoveStyle.Weighted ? 0.05f * gap : 0.02f));

            int there = camera.Times.FindIndex(time => time > 8.9f);
            Vector3 to = new Vector3(gap, 1.6f, 0f) - camera.Places[there];
            Assert.That(Vector3.Angle(camera.Aims[there] * Vector3.forward, to), Is.LessThan(1.5f), "it gets there");
        }

        [Test]
        public void EveryFrameRateGoesTheSameWay([Values(BasisCameraMoveStyle.Steady, BasisCameraMoveStyle.Simple)] BasisCameraMoveStyle style)
        {
            BenchCamera fine = Film(style, 2f, 3f, true, 144f), coarse = Film(style, 2f, 3f, true, 30f), uneven = Film(style, 2f, 3f, true, 72f, uneven: true);
            foreach (BenchCamera other in new[] { coarse, uneven })
            {
                for (float at = 1f; at < 14f; at += 0.25f)
                {
                    int a = fine.Times.FindIndex(time => time >= at), b = other.Times.FindIndex(time => time >= at);
                    Assert.That((fine.Places[a] - other.Places[b]).magnitude, Is.LessThan(0.15f), $"at {at}");
                }
            }
        }

        [Test]
        public void GoesRoundToFaceTheNextOneWithoutAJump([Values(BasisCameraMoveStyle.Steady, BasisCameraMoveStyle.Simple)] BasisCameraMoveStyle style, [Values(90f, 180f)] float turn)
        {
            BenchCamera camera = Film(style, 2f, 3f, true, 72f, turn);
            for (int Index = 2; Index < camera.Places.Count; Index++)
            {
                Vector3 way = camera.Places[Index] - camera.Places[Index - 1], before = camera.Places[Index - 1] - camera.Places[Index - 2];
                Assert.That((way - before).magnitude, Is.LessThan(0.01f), $"at {camera.Times[Index]}");
            }
        }

        [Test]
        public void ChangingAgainHalfwayGoesOnFromThere()
        {
            BasisCameraSubjectPan pan = new BasisCameraSubjectPan();
            BasisCameraModifierStack stack = new BasisCameraModifierStack();
            Vector3 last = Vector3.zero, speed = Vector3.zero;
            for (int Index = 0; Index < 720; Index++)
            {
                int who = Index < 72 ? 0 : Index < 130 ? 1 : 2;
                BasisCameraSubject subject = new BasisCameraSubject { Valid = true, AnchorPos = new Vector3(who * 2f, 1.6f, who == 2 ? 3f : 0f), Yaw = Quaternion.identity, Scale = 1f };
                subject.LookPoint = subject.AnchorPos;
                pan.Step(ref subject, who, new Vector3(0f, 1.6f, 4f), stack, 1f / 72f);
                Vector3 now = Index > 0 ? subject.LookPoint - last : Vector3.zero;
                Assert.That((now - speed).magnitude, Is.LessThan(0.012f), $"frame {Index}");
                speed = now;
                last = subject.LookPoint;
            }
            Assert.That((last - new Vector3(4f, 1.6f, 3f)).magnitude, Is.LessThan(0.01f));
        }

        [Test]
        public void OldFilesLookAtTheWholeGroup()
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack();
            stack.subject.talkerHold = 0f;
            stack.subject.groupLook = (BasisCameraGroupLook)9;
            stack.Sanitize();
            Assert.That(stack.subject.talkerHold, Is.EqualTo(2.5f));
            Assert.That(stack.subject.groupLook, Is.EqualTo(BasisCameraGroupLook.WholeGroup));
            stack.subject.talkerHold = 99f;
            stack.Sanitize();
            Assert.That(stack.subject.talkerHold, Is.EqualTo(BasisCameraModifierStack.MaxTalkerHold));
        }

        [Test]
        public void IsOfferedOnceAndOnlyForAGroup([Values] BasisCameraPositionModifier position, [Values] BasisCameraRotationModifier rotation, [Values] BasisCameraSubjectModifier subject)
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack { positionModifier = position, rotationModifier = rotation };
            stack.subject.modifier = subject;
            stack.subject.groupLook = BasisCameraGroupLook.ActiveTalker;
            int choices = 0, sliders = 0;
            foreach (BasisCameraFollowSliders.Table table in new[] { BasisCameraFollowSliders.Position, BasisCameraFollowSliders.Rotation })
            {
                foreach (BasisCameraFollowChoice choice in table.Choices)
                {
                    choices += choice.LabelKey == "camera.groupLookAt" && choice.IsFor(stack) ? 1 : 0;
                }
                foreach (BasisCameraFollowSlider slider in table.Sliders)
                {
                    sliders += slider.LabelKey == "camera.talkerHold" && slider.IsShown(stack) ? 1 : 0;
                }
            }
            bool reads = subject == BasisCameraSubjectModifier.TargetGroup && (rotation == BasisCameraRotationModifier.LookAtSubject || rotation == BasisCameraRotationModifier.MatchSubject || position == BasisCameraPositionModifier.FollowSubject);
            if (subject != BasisCameraSubjectModifier.TargetGroup)
            {
                Assert.That(choices + sliders, Is.Zero);
            }
            else if (reads)
            {
                Assert.That(choices, Is.EqualTo(1));
                Assert.That(sliders, Is.EqualTo(1));
            }
            Assert.That(choices, Is.LessThanOrEqualTo(1));
        }
    }
}
