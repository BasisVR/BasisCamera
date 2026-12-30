using Basis.BasisUI.HandHeldCamera;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>
    /// The fly switch on the main menu's hotbar. It is opt-in per camera and gated on a camera
    /// being there at all, so a bar carrying a switch that drives nothing fails here.
    /// </summary>
    public class BasisHandHeldCameraFlyMenuTests
    {
        private readonly System.Collections.Generic.List<GameObject> _spawned = new System.Collections.Generic.List<GameObject>();

        private BasisHandHeldCamera NewCamera(string name)
        {
            GameObject go = new GameObject(name);
            _spawned.Add(go);
            return go.AddComponent<BasisHandHeldCamera>();
        }

        [SetUp]
        public void SetUp() => DrainRegistry();

        [TearDown]
        public void TearDown()
        {
            DrainRegistry();
            for (int Index = 0; Index < _spawned.Count; Index++)
            {
                if (_spawned[Index] != null) Object.DestroyImmediate(_spawned[Index]);
            }
            _spawned.Clear();
        }

        // Process-wide static state, drained from a snapshot for the same reason the registry
        // tests do it: Remove early-returns for a destroyed camera, so a count-driven loop spins.
        private static void DrainRegistry()
        {
            var snapshot = new System.Collections.Generic.List<BasisHandHeldCamera>(
                BasisHandHeldCameraRegistry.Cameras);

            for (int Index = 0; Index < snapshot.Count; Index++)
            {
                BasisHandHeldCameraRegistry.Remove(snapshot[Index]);
            }
        }

        [Test]
        public void AGripThatHeldTheCamera_DoesNotSpeedTheFlightUntilItIsLetGo()
        {
            var grip = new BasisCameraFlyGrip();
            Assert.That(grip.Speeds(true, false, false), Is.True);
            Assert.That(grip.Speeds(true, true, false), Is.False);
            Assert.That(grip.Speeds(true, false, false), Is.False);
            Assert.That(grip.Speeds(false, false, false), Is.False);
            Assert.That(grip.Speeds(true, false, true), Is.False);
            Assert.That(grip.Speeds(true, false, false), Is.False, "the press began on a menu");

            grip = new BasisCameraFlyGrip();
            grip.Hold();
            grip.Restart();
            Assert.That(grip.Speeds(true, false, false), Is.False, "it held the camera before the flight");
            Assert.That(grip.Speeds(false, false, false), Is.False);
            Assert.That(grip.Speeds(true, false, false), Is.True);
        }

        [TestCase(1f, 0f, 1f, false, TestName = "APanTiltsNothing")]
        [TestCase(1f, 0.05f, 1f, false, TestName = "APanThatSlipsALittleTiltsNothing")]
        [TestCase(0f, 0.5f, 1f, true, TestName = "UpTilts")]
        [TestCase(1f, -0.5f, 1f, true, TestName = "BothAxesTilt")]
        [TestCase(0f, 1f, 0.6f, false, TestName = "UpClimbsWithTheTriggerNotFarEnough")]
        public void OnlyATiltKeepsTheShutterFromFiring(float x, float y, float trigger, bool tilts)
            => Assert.That(BasisCameraFlyShutter.Tilts(new Vector2(x, y), 0.1f, trigger, 0.9f), Is.EqualTo(tilts));

        [TestCase(false, true, false, false, true, true, false, TestName = "InTheHand_TheShotIsTakenOnThePress")]
        [TestCase(true, true, false, false, true, false, true, TestName = "InFlight_TheShotIsTakenOnLettingGo")]
        [TestCase(true, true, true, false, true, false, false, TestName = "InFlight_ATiltTakesNoShot")]
        [TestCase(true, false, true, false, true, false, true, TestName = "InFlight_TheLeftTriggerDoesNotTilt")]
        [TestCase(true, true, false, true, true, false, false, TestName = "InFlight_LandingDropsTheShot")]
        [TestCase(true, true, false, false, false, false, false, TestName = "InFlight_AMenuOrADropTakesNoShot")]
        public void TheShutterInFlight(bool flying, bool tilts, bool steered, bool landed, bool letGo, bool atOnce, bool after)
        {
            var shutter = new BasisCameraFlyShutter();
            Assert.That(shutter.Press(flying, tilts), Is.EqualTo(atOnce));
            if (steered)
            {
                shutter.Tilt();
            }
            if (landed)
            {
                shutter.Cancel();
            }
            Assert.That(shutter.Release(letGo), Is.EqualTo(after));
            Assert.That(shutter.Release(true), Is.False);
        }

        [Test]
        public void TheSwitch_StaysOffTheHotbarUntilACameraAsksForIt()
        {
            BasisHandHeldCameraFlyProvider provider = new BasisHandHeldCameraFlyProvider();
            BasisHandHeldCamera camera = NewCamera("FlyMenuOptIn");
            BasisHandHeldCameraRegistry.Add(camera);

            Assert.That(provider.Hidden, Is.True, "a spawned camera alone must not put the switch on the bar");

            camera.SetShowFlyOnMainMenu(true);

            Assert.That(provider.Hidden, Is.False);
        }

        [Test]
        public void TheSwitch_IsOnByDefaultAndStaysOffOnceTurnedOff()
        {
            Assert.That(new BasisHandHeldCameraUI.CameraSettings().showFlyOnMainMenu, Is.True);

            BasisHandHeldCameraUI.CameraSettings older = JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"settingsVersion\":13,\"showFlyOnMainMenu\":false}");
            BasisHandHeldCameraUI.MigrateSettingsForTest(older);
            Assert.That(older.showFlyOnMainMenu, Is.True);

            older.showFlyOnMainMenu = false;
            BasisHandHeldCameraUI.MigrateSettingsForTest(older);
            Assert.That(older.showFlyOnMainMenu, Is.False);
        }

        [Test]
        public void TheSwitch_LeavesTheHotbarWithTheLastCamera()
        {
            BasisHandHeldCameraFlyProvider provider = new BasisHandHeldCameraFlyProvider();
            BasisHandHeldCamera camera = NewCamera("FlyMenuDespawn");
            camera.SetShowFlyOnMainMenu(true);
            BasisHandHeldCameraRegistry.Add(camera);

            Assert.That(provider.Hidden, Is.False);

            BasisHandHeldCameraRegistry.Remove(camera);

            Assert.That(provider.Hidden, Is.True, "the switch would otherwise drive a camera that is gone");
        }

        [Test]
        public void SetShowFlyOnMainMenu_OnlyRaisesOnAnActualChange()
        {
            // The handler rebuilds every hotbar button, so a settings load that re-asserts the
            // value it already holds must not tear the bar down and put it back.
            int raised = 0;
            System.Action handler = () => raised++;
            BasisHandHeldCameraInteractable.OnFlyMenuVisibilityChanged += handler;

            try
            {
                BasisHandHeldCamera camera = NewCamera("FlyMenuEvent");

                camera.SetShowFlyOnMainMenu(true);
                camera.SetShowFlyOnMainMenu(true);

                Assert.That(raised, Is.EqualTo(1));
                Assert.That(camera.showFlyOnMainMenu, Is.True);

                camera.SetShowFlyOnMainMenu(false);

                Assert.That(raised, Is.EqualTo(2));
            }
            finally
            {
                BasisHandHeldCameraInteractable.OnFlyMenuVisibilityChanged -= handler;
            }
        }
    }
}
