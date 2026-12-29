using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>The sums and choices behind focus that stays on a person.</summary>
    public class BasisCameraFocusModesTests
    {
        [Test]
        public void NearestPerson_GivesWayOnlyToSomebodySeenNearerTwice()
        {
            BasisCameraNearestChoice choice = default;
            object first = new object(), second = new object();

            Assert.That(choice.Takes(first, false), Is.False);
            Assert.That(choice.Takes(second, false), Is.False, "Two people taking turns is not one person seen twice.");
            Assert.That(choice.Takes(null, false), Is.False);
            Assert.That(choice.Takes(second, false), Is.False, "Nobody in between starts the count again.");
            Assert.That(choice.Takes(second, false), Is.True);
        }

        [Test]
        public void NearestPerson_IsTakenAtOnceWhileNobodyIsInFocus()
        {
            BasisCameraNearestChoice choice = default;

            Assert.That(choice.IsLost(false, false), Is.True);
            Assert.That(choice.Takes(new object(), true), Is.True);
            Assert.That(choice.Takes(null, true), Is.False);
        }

        [Test]
        public void NearestPerson_StaysThroughAMomentBehindAPillar()
        {
            BasisCameraNearestChoice choice = default;

            Assert.That(choice.IsLost(true, false), Is.False);
            Assert.That(choice.IsLost(true, false), Is.False);
            Assert.That(choice.IsLost(true, true), Is.False);
            Assert.That(choice.IsLost(true, false), Is.False);
            Assert.That(choice.IsLost(true, false), Is.False);
            Assert.That(choice.IsLost(true, false), Is.True);
        }

        [Test]
        public void NearestPerson_AsksForSomebodyClearlyNearer()
        {
            Assert.That(BasisCameraNearestChoice.Limit(false, 0.3f), Is.EqualTo(0.3f - BasisCameraNearestChoice.ClearlyNearer).Within(1e-5f));
            Assert.That(BasisCameraNearestChoice.Limit(true, 0.3f), Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void LateAnswers_OnlyTheLastQuestionCounts()
        {
            BasisCameraLateAnswers answers = new BasisCameraLateAnswers();
            answers.Ask();
            answers.Ask();

            Assert.That(answers.Answer(), Is.False);
            Assert.That(answers.Answer(), Is.True);
            Assert.That(answers.Answer(), Is.False, "Nothing was asked.");
        }

        [Test]
        public void LateAnswers_ADroppedQuestionStaysDropped()
        {
            BasisCameraLateAnswers answers = new BasisCameraLateAnswers();
            answers.Ask();
            answers.Drop();
            Assert.That(answers.Answer(), Is.False);

            answers.Ask();
            answers.Drop();
            answers.Ask();
            Assert.That(answers.Answer(), Is.False, "This is the answer that was dropped.");
            Assert.That(answers.Answer(), Is.True);
        }

        [Test]
        public void Follow_StandsStillWhileThePersonOnlySways()
        {
            Assert.That(BasisCameraFocusModes.Follow(3f, 3.04f, 0.05f, 0.1f), Is.EqualTo(3f));
            Assert.That(BasisCameraFocusModes.Follow(3f, 2.96f, 0.05f, 0.1f), Is.EqualTo(3f));
        }

        [Test]
        public void Follow_ReachesThePersonWithoutPassingThem()
        {
            float near = 2f, far = 6f;
            for (int Frame = 0; Frame < 240; Frame++)
            {
                near = BasisCameraFocusModes.Follow(near, 4f, 0.02f, 1f / 60f);
                far = BasisCameraFocusModes.Follow(far, 4f, 0.02f, 1f / 60f);
                Assert.That(near, Is.LessThanOrEqualTo(4f));
                Assert.That(far, Is.GreaterThanOrEqualTo(4f));
            }
            Assert.That(near, Is.EqualTo(4f).Within(0.021f));
            Assert.That(far, Is.EqualTo(4f).Within(0.021f));
        }

        [Test]
        public void Follow_IsAboutAsFastAtEveryFrameRate()
        {
            float slow = 2f, fast = 2f;
            for (int Frame = 0; Frame < 6; Frame++)
            {
                slow = BasisCameraFocusModes.Follow(slow, 2.4f, 0.01f, 1f / 30f);
            }
            for (int Frame = 0; Frame < 24; Frame++)
            {
                fast = BasisCameraFocusModes.Follow(fast, 2.4f, 0.01f, 1f / 120f);
            }
            Assert.That(slow, Is.EqualTo(fast).Within(0.03f));
        }

        [Test]
        public void SharpZone_GrowsQuicklyShrinksSlowlyAndClosesWhenLetGo()
        {
            const float Step = 1f / 60f;
            float grown = BasisCameraFocusModes.Edge(0.2f, 0.4f, true, Step) - 0.2f, shrunk = 0.4f - BasisCameraFocusModes.Edge(0.4f, 0.2f, true, Step);
            Assert.That(grown, Is.GreaterThan(shrunk * 4f));

            float edge = 0.4f;
            for (int Frame = 0; Frame < 120; Frame++)
            {
                float next = BasisCameraFocusModes.Edge(edge, 0f, false, Step);
                Assert.That(next, Is.LessThanOrEqualTo(edge));
                edge = next;
            }
            Assert.That(edge, Is.Zero, "It has to end, or the camera measures forever.");
        }

        [TestCase(true, false, BasisCameraFocusMode.PressedPerson)]
        [TestCase(false, true, BasisCameraFocusMode.Subject)]
        [TestCase(true, true, BasisCameraFocusMode.Subject)]
        public void Saved_TheSubjectFlagOfAFileWins(bool byHand, bool onSubject, BasisCameraFocusMode expected)
        {
            BasisHandHeldCameraUI.CameraSettings settings = new BasisHandHeldCameraUI.CameraSettings { useManualFocus = byHand, autoFocusFollowSubject = onSubject };
            Assert.That(BasisCameraFocusModes.Saved(settings), Is.EqualTo(expected));
        }

        [Test]
        public void Saved_AnUnknownModeIsTheDefault()
        {
            Assert.That(BasisCameraFocusModes.Sanitize(17), Is.EqualTo(BasisCameraFocusMode.PressedPerson));
            Assert.That(BasisCameraFocusModes.Sanitize((int)BasisCameraFocusMode.Manual), Is.EqualTo(BasisCameraFocusMode.Manual));
        }
    }

    /// <summary>What lets go of whatever the focus is held on.</summary>
    public class BasisCameraFocusHeldTests
    {
        private BasisCameraSettingsRig _rig;
        private GameObject _held;

        [SetUp]
        public void SetUp()
        {
            _rig = new BasisCameraSettingsRig();
            _rig.DepthOfField.active = true;
            _rig.DepthOfField.mode.value = UnityEngine.Rendering.Universal.DepthOfFieldMode.Bokeh;
            _rig.Camera.focusRackSeconds = 0f;
            _held = new GameObject("Held In Focus");
            _held.transform.position = new Vector3(0f, 0f, 3f);
            _rig.Camera.SetFocusMode(BasisCameraFocusMode.PressedPerson);
            _rig.Camera.HoldFocusForTest(null, _held.transform, _held.transform.position);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_held);
            _rig.Dispose();
        }

        [Test]
        public void TheFocusGoesAlongWithWhatIsHeld()
        {
            _held.transform.position = new Vector3(0.4f, 0f, 4f);
            for (int Frame = 0; Frame < 180; Frame++)
            {
                _rig.Camera.TickFocusForTest(1f / 60f);
            }
            Assert.That(_rig.DepthOfField.focusDistance.value, Is.EqualTo(4f).Within(0.05f));
        }

        [Test]
        public void ItIsThereAtOnceAfterATeleport()
        {
            _rig.Camera.TickFocusForTest(1f / 60f);
            _held.transform.position = new Vector3(0f, 0f, 12f);
            _rig.Camera.TickFocusForTest(1f / 60f);
            Assert.That(_rig.DepthOfField.focusDistance.value, Is.EqualTo(12f).Within(0.01f));
        }

        [Test]
        public void TheDistanceSliderLetsGo()
        {
            _rig.UI.DepthChangeFocusDistance(5f);
            Assert.That(_rig.Camera.IsFocusHeld, Is.False);
            _rig.Camera.TickFocusForTest(1f / 60f);
            Assert.That(_rig.DepthOfField.focusDistance.value, Is.EqualTo(5f).Within(1e-3f));
        }

        [Test]
        public void AnotherModeLetsGo()
        {
            _rig.UI.SetFocusMode(BasisCameraFocusMode.Manual);
            Assert.That(_rig.Camera.IsFocusHeld, Is.False);
        }

        [Test]
        public void WhatIsGoneIsLetGoAndTheDistanceStays()
        {
            _rig.Camera.TickFocusForTest(1f / 60f);
            float before = _rig.DepthOfField.focusDistance.value;
            Object.DestroyImmediate(_held);
            _rig.Camera.TickFocusForTest(1f / 60f);
            Assert.That(_rig.Camera.IsFocusHeld, Is.False);
            Assert.That(_rig.DepthOfField.focusDistance.value, Is.EqualTo(before));
        }
    }
}
