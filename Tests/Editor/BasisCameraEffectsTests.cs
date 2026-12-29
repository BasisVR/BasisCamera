using System.Collections.Generic;
using Basis.HandheldCameraSystem;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>The look, the effects and the behaviour are three choices that leave each other alone.</summary>
    public class BasisCameraEffectsTests
    {
        private const string Added = "test.effect", AddedLook = "test.look";
        private BasisCameraSettingsRig _rig;
        private BasisHandHeldCamera _camera;

        [SetUp]
        public void SetUp()
        {
            _rig = new BasisCameraSettingsRig();
            _camera = _rig.Camera;
            _rig.UI.ApplySettingsForTest(new BasisHandHeldCameraUI.CameraSettings { lookId = CameraLooks.None, filmGrainScale = 1 });
        }
        [TearDown]
        public void TearDown()
        {
            CameraLooks.Remove(AddedLook);
            CameraEffects.Remove(Added);
            _rig.Dispose();
        }

        [TestCase("disposable")]
        [TestCase("instant")]
        [TestCase("camcorder")]
        [TestCase("security")]
        public void ALook_ChangesThePictureAndNothingElse(string id)
        {
            float zoom = _rig.CaptureCamera.fieldOfView;
            (int, int) size = (_camera.captureWidth, _camera.captureHeight);
            _camera.SetLook(id);
            Assert.That(_camera.LookId, Is.EqualTo(id));
            Assert.That(_camera.IsLookChanged(), Is.False);
            Assert.That(_rig.FilmGrain.intensity.value, Is.GreaterThan(0f));
            Assert.That(_camera.Body, Is.EqualTo(BasisCameraBodyKind.Digital));
            Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(zoom).Within(0.01f));
            Assert.That((_camera.captureWidth, _camera.captureHeight), Is.EqualTo(size));
            _camera.SetLook(CameraLooks.None);
            Assert.That(_camera.IsLookChanged(), Is.False, "back to a camera nobody touched");
        }

        [TestCase(BasisCameraBodyKind.Disposable)]
        [TestCase(BasisCameraBodyKind.Security)]
        public void ABehaviour_LeavesThePictureAlone(BasisCameraBodyKind kind)
        {
            _camera.SetLook("instant");
            _camera.SetBehaviour(kind);
            Assert.That(_camera.Body, Is.EqualTo(kind));
            Assert.That((_camera.LookId, _camera.IsLookChanged()), Is.EqualTo(("instant", false)));
            _camera.SetBehaviour(BasisCameraBodyKind.Digital);
            Assert.That(_camera.Body, Is.EqualTo(BasisCameraBodyKind.Digital));
            Assert.That(_camera.LookId, Is.EqualTo("instant"));
        }

        [Test]
        public void Strength_MovesTheLookAndKeepsWhatWasSetByHand()
        {
            _camera.SetLook("camcorder");
            float full = _rig.FilmGrain.intensity.value;
            _camera.SetEffect(BasisCameraEffectSliders.Find(BasisCameraEffectSliders.Vignette), 77f);
            Assert.That(_camera.IsLookChanged(), Is.True);
            _camera.SetLookStrength(0.5f);
            Assert.That(_rig.FilmGrain.intensity.value, Is.EqualTo(full * 0.5f).Within(0.001f));
            Assert.That(_rig.Vignette.intensity.value, Is.EqualTo(0.77f).Within(0.001f));
            _camera.SetLookStrength(0f);
            Assert.That(_rig.FilmGrain.active, Is.False, "nothing of it is left, so it is not drawn");
            _camera.SetLookStrength(1f);
            Assert.That(_rig.FilmGrain.intensity.value, Is.EqualTo(full).Within(0.001f), "it comes back");
        }

        [Test]
        public void AnEffect_GoesBackToItsShareOfTheLook()
        {
            BasisCameraEffectSlider vignette = BasisCameraEffectSliders.Find(BasisCameraEffectSliders.Vignette);
            Assert.That(_camera.EffectStandard(vignette), Is.Zero);
            _camera.SetLook("disposable");
            float look = _camera.EffectValue(vignette);
            _camera.SetEffect(vignette, 90f);
            Assert.That(_camera.EffectStandard(vignette), Is.EqualTo(look).Within(0.01f));
            _camera.SetEffect(vignette, _camera.EffectStandard(vignette));
            Assert.That(_camera.IsLookChanged(), Is.False);
        }

        [Test]
        public void AFileFromBeforeLooks_KeepsItsPictureItsPrintAndItsBehaviour()
        {
            _camera.ApplyCameraMode(BasisCameraMode.Instant);
            BasisHandHeldCameraUI.CameraSettings old = _rig.UI.CreateCurrentCameraSettingsForTest();
            float grain = _rig.FilmGrain.intensity.value;
            old.lookId = BasisHandHeldCameraUI.CameraSettings.LookNotRecorded;
            old.photoStamp = old.photoBorder = -1;

            using (BasisCameraSettingsRig other = new BasisCameraSettingsRig())
            {
                other.UI.ApplySettingsForTest(old);
                Assert.That((other.Camera.LookId, other.Camera.IsLookChanged()), Is.EqualTo(("instant", false)));
                Assert.That(other.Camera.PhotoBorder, Is.EqualTo(BasisCameraPrintBorder.Instant));
                Assert.That(other.Camera.Body, Is.EqualTo(BasisCameraBodyKind.Instant));
                Assert.That(other.FilmGrain.intensity.value, Is.EqualTo(grain).Within(0.001f));
            }
        }

        [Test]
        public void AnOldFileJson_ReadsAsNotRecorded()
        {
            BasisHandHeldCameraUI.CameraSettings old = JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"settingsVersion\":17,\"cameraBody\":0}");
            Assert.That(old.lookId, Is.EqualTo(BasisHandHeldCameraUI.CameraSettings.LookNotRecorded));
            Assert.That((old.photoStamp, old.photoBorder, old.lookStrength), Is.EqualTo((-1, -1, 1f)));
        }

        [Test]
        public void AnAddedEffect_IsAppliedSavedAndPartOfALook()
        {
            float applied = -1f;
            CameraEffects.AddSlider(Added, "Glow", 0f, 10f, 1f, 2f, (camera, value) => applied = value);
            CameraEffect effect = CameraEffects.Find(Added);
            Assert.That(_camera.EffectValue(effect), Is.EqualTo(2f));
            _camera.SetEffect(effect, 40f);
            Assert.That(applied, Is.EqualTo(10f), "held to its range");
            BasisHandHeldCameraUI.CameraSettings saved = _rig.UI.CreateCurrentCameraSettingsForTest();

            applied = -1f;
            using (BasisCameraSettingsRig other = new BasisCameraSettingsRig())
            {
                other.UI.ApplySettingsForTest(saved);
                Assert.That((other.Camera.EffectValue(effect), applied), Is.EqualTo((10f, 10f)));
            }

            CameraLooks.Add(new CameraLook(AddedLook, "Dream", new Dictionary<string, float> { { Added, 6f }, { BasisCameraEffectSliders.Bloom, 3f } }));
            _camera.SetLook(AddedLook);
            Assert.That((applied, _rig.Bloom.intensity.value, _camera.IsLookChanged()), Is.EqualTo((6f, 3f, false)));
            _camera.SetLookStrength(0.5f);
            Assert.That(applied, Is.EqualTo(4f).Within(0.001f), "half way from its default");
            Assert.That(_camera.IsLookChanged(), Is.False);
        }

        [Test]
        public void Fog_IsLeftOutOnlyWhileTheCameraRendersAndComesBack()
        {
            bool before = RenderSettings.fog;
            try
            {
                RenderSettings.fog = true;
                _camera.HoldWorldFogForTest();
                Assert.That(RenderSettings.fog, Is.True, "as in the world");
                _camera.SetFogOff(true);
                _camera.HoldWorldFogForTest();
                Assert.That(RenderSettings.fog, Is.False);
                _camera.ReleaseWorldFogForTest();
                Assert.That(RenderSettings.fog, Is.True);

                RenderSettings.fog = false;
                _camera.HoldWorldFogForTest();
                _camera.ReleaseWorldFogForTest();
                Assert.That(RenderSettings.fog, Is.False, "a world without fog gets none");
            }
            finally
            {
                RenderSettings.fog = before;
            }
        }

        [Test]
        public void MotionBlur_GoesOffAndComesBackAsItWas()
        {
            _camera.SetMotionBlur(false);
            Assert.That(_camera.HasMotionBlur, Is.False);
            _camera.SetMotionBlur(true);
            Assert.That(_camera.MotionBlurAmount, Is.EqualTo(_camera.MotionBlurStandard).Within(0.01f), "On shows at once");
            _camera.SetEffect(BasisCameraEffectSliders.Find(BasisCameraEffectSliders.MotionBlur), 30f);
            _camera.SetMotionBlur(false);
            Assert.That(_camera.MotionBlurAmount, Is.Zero);
            _camera.SetMotionBlur(true);
            Assert.That(_camera.MotionBlurAmount, Is.EqualTo(30f).Within(0.01f));
        }

        [Test]
        public void ALookWhosePackageIsAway_IsKeptInTheFile()
        {
            BasisHandHeldCameraUI.CameraSettings saved = _rig.UI.CreateCurrentCameraSettingsForTest();
            saved.lookId = AddedLook;
            _rig.UI.ApplySettingsForTest(saved);
            Assert.That(_camera.HasLook, Is.False);
            Assert.That(_rig.UI.CreateCurrentCameraSettingsForTest().lookId, Is.EqualTo(AddedLook));
        }
    }
}
