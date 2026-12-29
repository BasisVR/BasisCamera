using System.Reflection;
using Basis.HandheldCameraSystem;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraGripTests
    {
        private sealed class Controller : BasisInput
        {
            public override void LateDoPollData() { }
            public override void ShowTrackedVisual() { }
            public override void PlayHaptic(float duration, float amplitude, float frequency) { }
            public override void PlaySoundEffect(string sound, float volume) { }
        }

        private sealed class Shutter : CaptureMode
        {
            public int Presses;
            public override string Name => "Grip test";
            public override int Order => 0;
            public override FocusableButtonState ButtonState => default;
            public override void PrimaryAction(BasisHandHeldCamera camera) => Presses++;
        }

        private BasisHandHeldCamera camera;
        private BasisLocalBoneDriver bones;
        private BasisDeviceManagement devices, previous;
        private Controller left, right;
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [SetUp]
        public void SetUp()
        {
            previous = BasisDeviceManagement.Instance;
            devices = new GameObject("Grip test").AddComponent<BasisDeviceManagement>();
            devices.CurrentMode = "OpenXR";
            BasisDeviceManagement.Instance = devices;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.basis.camera/Prefabs/Player Held Camera.prefab");
            camera = Object.Instantiate(prefab).GetComponent<BasisHandHeldCamera>();
            camera.ShowHighlightOnHover = false;
            // Initialize the real pickup and lens without subscribing to the live player loop.
            typeof(BasisHandHeldCameraInteractable).GetMethod("InitializeCameraPickup", Private).Invoke(camera, null);
            camera.OnPickupUse.AddListener(camera.OnPickupUseCapture);
            camera.Inputs.leftHand = MakeHand(BasisBoneTrackedRole.LeftHand, out left);
            camera.Inputs.rightHand = MakeHand(BasisBoneTrackedRole.RightHand, out right);
            bones = new BasisLocalBoneDriver
            {
                ControlsLength = 2,
                Controls = new[] { left.Control, right.Control },
                trackedRoles = new[] { BasisBoneTrackedRole.LeftHand, BasisBoneTrackedRole.RightHand }
            };
            bones.Simulate(0.01f, Matrix4x4.identity);
            SetHands(Vector3.zero, Quaternion.identity, 0.3f);
        }

        private BasisInputWrapper MakeHand(BasisBoneTrackedRole role, out Controller source)
        {
            source = devices.gameObject.AddComponent<Controller>();
            source.UniqueDeviceIdentifier = role.ToString();
            source.hasRoleAssigned = source.HasControl = true;
            source.Control = new BasisLocalBoneControl { Role = role, HasTracked = BasisHasTracked.HasTracker };
            typeof(BasisInput).GetField("trackedRole", Private).SetValue(source, role);
            // The framework normally binds these slots to the local player at login.
            object slot = new BasisInputWrapper { Source = source, Role = role, BoneControl = source.Control };
            typeof(BasisInputWrapper).GetField("State", Private).SetValue(slot, BasisInteractInputState.Ignored);
            return (BasisInputWrapper)slot;
        }

        [TearDown]
        public void TearDown()
        {
            if (camera != null)
            {
                camera.Drop();
                Object.DestroyImmediate(camera.gameObject);
            }
            bones?.Dispose();
            BasisDeviceManagement.Instance = previous;
            Object.DestroyImmediate(devices.gameObject);
        }

        private void SetHands(Vector3 centre, Quaternion rotation, float width)
        {
            Vector3 half = rotation * Vector3.right * (width * 0.5f);
            left.Control.SetOutgoingWorld(centre - half, rotation);
            right.Control.SetOutgoingWorld(centre + half, rotation);
        }

        private void Grab(Controller hand)
        {
            Assert.IsTrue(camera.CanDirectGrab(hand));
            Assert.IsTrue(camera.CanHover(hand));
            camera.OnHoverStart(hand);
            Assert.IsTrue(camera.CanInteract(hand));
            camera.OnHoverEnd(hand, true);
            camera.OnInteractStart(hand);
            Assert.IsTrue(camera.IsInteractingWith(hand));
        }

        private void Render() => typeof(BasisHandHeldCameraInteractable).GetMethod("UpdateCamera", Private).Invoke(camera, null);

        private static void CheckPose(Transform body, Vector3 centre, Quaternion aim)
        {
            Assert.That(Vector3.Distance(body.position, centre), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(body.rotation, aim), Is.LessThan(0.1f));
        }

        [Test]
        public void BodyAndNetworkLensFollowBothGrips([Values] bool leftFirst)
        {
            camera.SetResizeWithGesture(true);
            Grab(leftFirst ? left : right);
            Grab(leftFirst ? right : left);
            Vector3 size = camera.transform.localScale;
            float fov = camera.captureCamera.fieldOfView;
            var pose = Quaternion.Euler(23f, 36f, -17f);
            var centre = new Vector3(12f, 1.4f, -6f);
            foreach (float width in new[] { 0.25f, 0.75f, 0.1f })
            {
                SetHands(centre, pose, width);
                camera.InputUpdate();
                Render();
                CheckPose(camera.transform, centre, pose);
                CheckPose(camera.transform.Find("Screen"), centre, pose);
                Assert.AreEqual(size, camera.transform.localScale);
                Assert.AreEqual(fov, camera.captureCamera.fieldOfView);
                camera.GetNetworkedMarkerPoseForTest(out var point, out var rotation);
                Assert.That(Vector3.Distance(point, centre + pose * Vector3.forward * 0.03f), Is.LessThan(0.0001f));
                Assert.That(Quaternion.Angle(rotation, pose), Is.LessThan(0.1f));
            }
        }

        [Test]
        public void ReleaseRebasesWithoutDroppingAndRejoins([Values] bool leftFirst, [Values] bool releaseLeft)
        {
            int drops = 0;
            camera.OnInteractEndEvent.AddListener(_ => drops++);
            Grab(leftFirst ? left : right);
            Grab(leftFirst ? right : left);
            var aim = Quaternion.Euler(-15f, 32f, 24f);
            SetHands(Vector3.zero, aim, 0.36f);
            camera.InputUpdate();
            Controller leaving = releaseLeft ? left : right, staying = releaseLeft ? right : left;
            camera.OnInteractEnd(leaving);
            Assert.IsTrue(camera.IsInteractingWith(staying));
            Assert.IsFalse(camera.IsInteractingWith(leaving));
            Assert.IsTrue(camera.RequiresUpdateLoop);
            camera.InputUpdate();
            CheckPose(camera.transform, Vector3.zero, aim);
            var shift = Vector3.up * 0.04f;
            SetHands(shift, aim, 0.36f);
            camera.InputUpdate();
            CheckPose(camera.transform, shift, aim);
            Grab(leaving);
            Assert.AreEqual(0, drops);
            camera.Drop();
            Assert.AreEqual(1, drops);
            Assert.IsFalse(camera.Inputs.AnyInteracting());
            Assert.IsFalse(camera.RequiresUpdateLoop);
        }

        [Test]
        public void ClosingAndCrossingKeepTheViewWhileTheCentreMoves()
        {
            Grab(left);
            Grab(right);
            var aim = Quaternion.Euler(20f, 10f, 60f);
            SetHands(Vector3.zero, aim, 0.4f);
            camera.InputUpdate();
            SetHands(Vector3.up, Quaternion.identity, 0.005f);
            camera.InputUpdate();
            CheckPose(camera.transform, Vector3.up, aim);
            SetHands(Vector3.down, aim, -0.4f);
            camera.InputUpdate();
            CheckPose(camera.transform, Vector3.down, aim);
        }

        [Test]
        public void LostHandCannotMoveTheSurvivingHold([Values] bool removeDevice)
        {
            Grab(right);
            Grab(left);
            if (removeDevice) camera.Inputs.RemoveByRole(BasisBoneTrackedRole.RightHand);
            else right.Control.SetOutgoingWorld(new Vector3(float.NaN, 0f, 0f), default);
            camera.InputUpdate();
            Assert.IsTrue(camera.IsInteractingWith(left));
            Assert.IsFalse(camera.IsInteractingWith(right));
            CheckPose(camera.transform, Vector3.zero, Quaternion.identity);
            camera.Inputs.RemoveByRole(BasisBoneTrackedRole.LeftHand);
            camera.InputUpdate();
            Assert.IsFalse(camera.RequiresUpdateLoop);
            Assert.IsFalse(camera.Inputs.AnyInteracting());
            CheckPose(camera.transform, Vector3.zero, Quaternion.identity);
        }

        [Test]
        public void BriefTrackingLossDropsNothing([Values] bool bothHands)
        {
            Grab(left);
            Grab(right);
            if (!bothHands) camera.OnInteractEnd(right);
            camera.InputUpdate();
            camera.transform.GetPositionAndRotation(out Vector3 place, out Quaternion aim);
            left.PoseLost = left.PointerPoseLost = true;
            left.Control.SetOutgoingWorld(Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
            camera.InputUpdate();
            Assert.IsTrue(camera.IsInteractingWith(left));
            Assert.AreEqual(bothHands, camera.IsInteractingWith(right));
            CheckPose(camera.transform, place, aim);
            left.PoseLost = left.PointerPoseLost = false;
            SetHands(Vector3.up, Quaternion.identity, 0.3f);
            camera.InputUpdate();
            CheckPose(camera.transform, place + Vector3.up, aim);
        }

        private Transform MakeWrist(BasisLocalBoneControl control, Quaternion bind)
        {
            var wrist = new GameObject("Wrist").transform;
            wrist.SetParent(devices.transform);
            Publish(control, bind);
            return wrist;
        }

        private static void Publish(BasisLocalBoneControl control, Quaternion bind)
        {
            BasisCalibratedCoords world = control.OutgoingWorldData;
            control.SetIKWorldData(world.position, world.rotation * bind);
        }

        [Test]
        public void TposeAndMissingPalmsKeepTheView()
        {
            BasisTransformMapping mapping = BasisLocalAvatarDriver.Mapping;
            bool posing = BasisLocalAvatarDriver.CurrentlyTposing;
            var leftBind = Quaternion.Euler(70f, -120f, 15f);
            var rightBind = Quaternion.Euler(-40f, 95f, 160f);
            try
            {
                BasisLocalAvatarDriver.CurrentlyTposing = false;
                BasisLocalAvatarDriver.Mapping = new BasisTransformMapping
                {
                    leftHand = MakeWrist(left.Control, leftBind), HasleftHand = true,
                    rightHand = MakeWrist(right.Control, rightBind), HasrightHand = true
                };
                Grab(left);
                Grab(right);
                camera.InputUpdate();
                CheckPose(camera.transform, Vector3.zero, Quaternion.identity);

                BasisTransformMapping worn = BasisLocalAvatarDriver.Mapping;
                BasisLocalAvatarDriver.Mapping = new BasisTransformMapping();
                camera.InputUpdate();
                Assert.IsTrue(camera.IsInteractingWith(left) && camera.IsInteractingWith(right));
                CheckPose(camera.transform, Vector3.zero, Quaternion.identity);
                BasisLocalAvatarDriver.Mapping = worn;

                BasisLocalAvatarDriver.CurrentlyTposing = true;
                camera.InputUpdate();
                CheckPose(camera.transform, Vector3.zero, Quaternion.identity);
                BasisLocalAvatarDriver.CurrentlyTposing = false;
                var aim = Quaternion.Euler(10f, 20f, 30f);
                SetHands(Vector3.up, aim, 0.3f);
                camera.InputUpdate();
                CheckPose(camera.transform, Vector3.up, aim);
                camera.OnInteractEnd(right);
                camera.InputUpdate();
                CheckPose(camera.transform, Vector3.up, aim);
            }
            finally
            {
                BasisLocalAvatarDriver.Mapping = mapping;
                BasisLocalAvatarDriver.CurrentlyTposing = posing;
            }
        }

        [Test]
        public void ShutterFiresOnceAcrossUiAndHandoff()
        {
            var shutter = new Shutter();
            camera.SetCaptureMode(shutter);
            camera.SetResizeWithGesture(true);
            Grab(right);
            Grab(left);
            var dominant = BasisDominantHand.IsLeftHanded ? left : right;
            var other = dominant == left ? right : left;
            dominant.BasisUIRaycast = new BasisUIRaycast { HadRaycastUITarget = true };
            dominant.CurrentInputState.Trigger = 1f;
            camera.InputUpdate();
            dominant.BasisUIRaycast.HadRaycastUITarget = false;
            camera.InputUpdate();
            Assert.AreEqual(0, shutter.Presses);
            dominant.CurrentInputState.Trigger = 0f;
            camera.InputUpdate();
            dominant.CurrentInputState.Trigger = other.CurrentInputState.Trigger = 1f;
            camera.InputUpdate();
            camera.InputUpdate();
            camera.OnInteractEnd(dominant);
            camera.InputUpdate();
            Assert.AreEqual(1, shutter.Presses);
            other.CurrentInputState.Trigger = 0f;
            camera.InputUpdate();
            other.CurrentInputState.Trigger = 1f;
            camera.InputUpdate();
            Assert.AreEqual(2, shutter.Presses);
        }

        [Test]
        public void DesktopCannotJoinAndDisablingClearsBothHands()
        {
            Grab(left);
            devices.CurrentMode = BasisConstants.Desktop;
            Assert.IsFalse(camera.CanHover(right));
            Assert.IsFalse(camera.CanDirectGrab(right));
            devices.CurrentMode = "OpenXR";
            Grab(right);
            camera.InteractableEnabled = false;
            Assert.IsFalse(camera.RequiresUpdateLoop);
            Assert.IsFalse(camera.Inputs.AnyInteracting());
        }
    }
}
