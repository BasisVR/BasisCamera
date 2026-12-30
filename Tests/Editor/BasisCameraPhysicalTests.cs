using System.Linq;
using Basis.HandheldCameraSystem;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Cell = Basis.HandheldCameraSystem.CameraDrawerLayout.Cell;
using Kind = Basis.HandheldCameraSystem.CameraDrawerLayout.Kind;

namespace Basis.Tests.Camera
{
    /// <summary>The Physical Camera switch. The Godot client is tested with the same numbers.</summary>
    public class BasisCameraPhysicalTests
    {
        private BasisCameraSettingsRig _rig;

        [SetUp]
        public void SetUp()
        {
            _rig = new BasisCameraSettingsRig();
            _rig.CaptureCamera.usePhysicalProperties = true;
            _rig.CaptureCamera.gateFit = UnityEngine.Camera.GateFitMode.Vertical;
            _rig.CaptureCamera.sensorSize = new Vector2(36f, 24f);
            _rig.CaptureCamera.aspect = 16f / 9f;
        }
        [TearDown]
        public void TearDown() => _rig.Dispose();

        private void Distort(float distortion, float scale = 1f)
        {
            _rig.LensDistortion.active = true;
            _rig.LensDistortion.intensity.Override(distortion);
            _rig.LensDistortion.scale.Override(scale);
        }
        private float Millimetres() => BasisCameraFocalLength.Of(_rig.Camera.SeenFieldOfView, _rig.Camera.FilmHeight);
        private void SetMillimetres(float focalLength) => _rig.UI.ChangeFOV(BasisCameraFocalLength.ToFieldOfView(focalLength, _rig.Camera.FilmHeight));

        /// <summary>How far from the middle the pipeline reads for a point this far from it: DistortUV of its UberPost.</summary>
        private static float ReadAt(float distortion, float scale, float radius)
        {
            float amount = 1.6f * Mathf.Max(Mathf.Abs(distortion * 100f), 1f), theta = Mathf.Deg2Rad * Mathf.Min(160f, amount), sigma = 2f * Mathf.Tan(theta * 0.5f), far = radius / scale;
            return distortion > 0f ? Mathf.Tan(far * theta) / sigma : Mathf.Atan(far * sigma) / theta;
        }

        // ---------- the film ----------

        [TestCase(35f, 32.3f)]
        [TestCase(50f, 22.9f)]
        [TestCase(85f, 13.6f)]
        [TestCase(135f, 8.58f)]
        public void ALensIsAsWideAsOnARealCamera(float focalLength, float fieldOfView)
        {
            _rig.Camera.SetPhysicalCamera(true);
            SetMillimetres(focalLength);
            Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(fieldOfView).Within(0.06f));
            Assert.That(Millimetres(), Is.EqualTo(focalLength).Within(0.05f));
        }
        [Test]
        public void APictureNoWiderThanTheFilmUsesItsWholeHeight()
        {
            Vector2 film = new Vector2(36f, 24f);
            Assert.That(BasisCameraFilm.UsedHeight(film, 1.5f), Is.EqualTo(24f).Within(0.001f));
            Assert.That(BasisCameraFilm.UsedHeight(film, 1f), Is.EqualTo(24f).Within(0.001f));
            Assert.That(BasisCameraFilm.UsedHeight(film, 16f / 9f), Is.EqualTo(20.25f).Within(0.001f));
        }
        [Test]
        public void AnotherFormatKeepsTheFocalLength()
        {
            _rig.Camera.SetPhysicalCamera(true);
            SetMillimetres(50f);
            for (int Index = 0; Index < BasisCameraFilm.Formats.Length; Index++)
            {
                _rig.Camera.SetFilmFormat(Index);
                Assert.That(BasisCameraFilm.IndexOf(_rig.Camera.OwnFilm), Is.EqualTo(Index));
                Assert.That(Millimetres(), Is.EqualTo(50f).Within(0.05f));
            }
            _rig.Camera.SetFilmFormat(0);
            Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(22.9f).Within(0.05f));
            _rig.Camera.SetFilmFormat(BasisCameraFilm.Formats.Length);
            Assert.That(_rig.Camera.OwnFilm, Is.EqualTo(new Vector2(36f, 24f)));
            Assert.That(BasisCameraFilm.IndexOf(new Vector2(30f, 20f)), Is.EqualTo(-1));
        }

        // ---------- the blur ----------

        [Test]
        public void TheBlurFollowsTheLensAndTheFilm()
        {
            _rig.DepthOfField.focalLength.Override(125f);
            Assert.That(_rig.Camera.BlurFocalLength, Is.EqualTo(125f));
            _rig.Camera.SetPhysicalCamera(true);
            SetMillimetres(50f);
            Assert.That(_rig.Camera.BlurFocalLength, Is.EqualTo(50f).Within(0.05f));
            Assert.That(_rig.DepthOfField.focalLength.value, Is.EqualTo(125f), "The player's own is kept.");
            Assert.That(BasisCameraFilm.CircleScale(20.25f), Is.EqualTo(24f / 20.25f).Within(0.0001f));
            float usual = BasisCameraBlurPass.CircleFarAway(2f, 50f, 2.8f);
            Assert.That(BasisCameraBlurPass.CircleFarAway(2f, 50f, 2.8f, 24f / 20.25f), Is.EqualTo(usual * 24f / 20.25f).Within(0.001f));
        }

        // ---------- distortion ----------

        [TestCase(0.2f)]
        [TestCase(1f)]
        [TestCase(-0.3f)]
        [TestCase(-1f)]
        public void TheMiddleOfAnEdgeStaysSoTheFocalLengthDoes(float distortion)
        {
            Assert.That(ReadAt(distortion, 1f, 0.5f), Is.EqualTo(0.5f).Within(0.0005f));
            _rig.Camera.SetPhysicalCamera(true);
            Distort(distortion);
            _rig.UI.ChangeFOV(40f);
            Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(40f).Within(0.002f));
            Assert.That(_rig.Camera.LensWarp.Seen, Is.EqualTo(1f).Within(0.0001f));
        }
        [Test]
        public void ThirtyPercentBarrelDrawsSevenPercentMore() => Assert.That(BasisCameraLensWarp.For(0.3f, 1f).Extra, Is.EqualTo(1.068f).Within(0.001f));

        [TestCase(0.1f, 1f)]
        [TestCase(0.3f, 1f)]
        [TestCase(0.45f, 1f)]
        [TestCase(0.3f, 0.95f)]
        [TestCase(-0.3f, 0.9f)]
        public void TheLargerPictureGivesTheSameFrameAndFillsTheCorners(float distortion, float scale)
        {
            BasisCameraLensWarp warp = BasisCameraLensWarp.For(distortion, scale);
            Assert.That(warp.Extra, Is.InRange(1.0001f, BasisCameraLensWarp.MostExtra));
            for (float radius = 0.05f; radius < 0.7072f; radius += 0.05f)
            {
                Assert.That(ReadAt(warp.Distortion, warp.Scale, radius) * warp.Extra, Is.EqualTo(ReadAt(distortion, scale, radius)).Within(0.0005f));
            }
            float corner = Mathf.Sqrt(0.5f);
            Assert.That(ReadAt(warp.Distortion, warp.Scale, corner), Is.InRange(0f, corner + 0.0005f));
        }
        [TestCase(0.6f)]
        [TestCase(1f)]
        public void NoMoreThanAQuarterIsDrawnOnTop(float distortion)
        {
            BasisCameraLensWarp warp = BasisCameraLensWarp.For(distortion, 1f);
            Assert.That(warp.Extra, Is.InRange(1f, BasisCameraLensWarp.MostExtra));
            Assert.That(ReadAt(warp.Distortion, warp.Scale, 0.5f), Is.EqualTo(0.5f / warp.Extra).Within(0.0005f));
        }
        [Test]
        public void TheDistortionScaleIsACropAndTheReadoutSaysSo()
        {
            _rig.Camera.SetPhysicalCamera(true);
            _rig.CaptureCamera.fieldOfView = 40f;
            float plain = Millimetres(), seen = ReadAt(0.3f, 1.2f, 0.5f) / 0.5f;
            Distort(0.3f, 1.2f);
            Assert.That(seen, Is.EqualTo(0.8174f).Within(0.001f));
            Assert.That(Millimetres(), Is.EqualTo(plain / seen).Within(0.02f));
            SetMillimetres(50f);
            Assert.That(Millimetres(), Is.EqualTo(50f).Within(0.05f), "What is typed is what is seen.");
        }
        [Test]
        public void PaniniDrawsNothingMore()
        {
            _rig.Camera.SetPhysicalCamera(true);
            Distort(0.3f);
            _rig.PaniniProjection.active = true;
            _rig.PaniniProjection.distance.Override(0.5f);
            Assert.That(_rig.Camera.LensWarp.Extra, Is.EqualTo(1f));
        }
        [Test]
        public void OnlyTheRenderIsWider()
        {
            _rig.Camera.SetPhysicalCamera(true);
            _rig.UI.ChangeFOV(40f);
            Distort(0.3f);
            _rig.Vignette.intensity.Override(0.4f);
            float before = _rig.CaptureCamera.fieldOfView;
            for (int Index = 0; Index < 100; Index++)
            {
                _rig.Camera.BeginLensForTest();
                Assert.That(Mathf.Tan(_rig.CaptureCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(before * 0.5f * Mathf.Deg2Rad), Is.EqualTo(1.068f).Within(0.001f));
                Assert.That(_rig.Vignette.intensity.value, Is.EqualTo(0.4272f).Within(0.0005f));
                _rig.Camera.EndLensForTest();
            }
            Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(before).Within(0.0001f), "It does not creep.");
            Assert.That((_rig.LensDistortion.intensity.value, _rig.LensDistortion.scale.value, _rig.Vignette.intensity.value), Is.EqualTo((0.3f, 1f, 0.4f)));
        }

        // ---------- focus breathing ----------

        [Test]
        public void ANearFocusNarrowsThePictureAsASimpleLensDoes()
        {
            Assert.That(BasisCameraFilm.Breath(50f, 0.5f, 1f), Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(BasisCameraFilm.Breath(50f, 0.5f, 0.5f), Is.EqualTo(0.95f).Within(0.0001f));
            Assert.That(BasisCameraFilm.Breath(145f, 0.1f, 1f), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(BasisCameraFilm.Breath(50f, 0.5f, 0f), Is.EqualTo(1f));
        }
        [TestCase(40f, 0.3f, 1f)]
        [TestCase(22.9f, 1.4f, 0.6f)]
        [TestCase(8f, 0.1f, 1f)]
        [TestCase(8f, 0.5f, 0.3f)]
        public void TheLensForAPictureShowsThatPictureOnceItHasBreathed(float picture, float distance, float amount)
        {
            const float Film = 20.25f;
            float lens = BasisCameraFilm.BeforeBreath(picture, Film, distance, amount);
            Assert.That(BasisCameraFilm.Widen(lens, BasisCameraFilm.Breath(BasisCameraFocalLength.Of(lens, Film), distance, amount)), Is.EqualTo(picture).Within(0.002f));
        }
        [Test]
        public void OnlyTheRenderBreathesAndTheLensKeepsItsFocalLength()
        {
            _rig.Camera.SetPhysicalCamera(true);
            SetMillimetres(50f);
            _rig.DepthOfField.active = true;
            _rig.DepthOfField.mode.Override(DepthOfFieldMode.Bokeh);
            _rig.DepthOfField.focusDistance.Override(0.5f);
            float lens = _rig.CaptureCamera.fieldOfView;
            Assert.That((_rig.Camera.Breath, _rig.Camera.PictureFieldOfView), Is.EqualTo((1f, lens)));
            _rig.Camera.FocusBreathing = 1f;
            Assert.That(_rig.Camera.Breath, Is.EqualTo(0.9f).Within(0.001f));
            float picture = _rig.Camera.PictureFieldOfView;
            for (int Index = 0; Index < 100; Index++)
            {
                _rig.Camera.BeginLensForTest();
                Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(picture).Within(0.001f));
                _rig.Camera.EndLensForTest();
            }
            Assert.That(_rig.CaptureCamera.fieldOfView, Is.EqualTo(lens).Within(0.0001f), "It does not creep.");
            Assert.That(Millimetres(), Is.EqualTo(50f).Within(0.05f));
            _rig.DepthOfField.active = false;
            Assert.That(_rig.Camera.Breath, Is.EqualTo(1f), "Without a blur there is no focus to breathe with.");
        }
        [Test]
        public void HalfAFrameOfBlurIsAHundredAndEightyDegreeShutter()
        {
            Assert.That(BasisCameraFilm.ShutterAngle(50f), Is.EqualTo(180f));
        }

        // ---------- the photo ----------

        [Test]
        public void APhotoSaysOnlyWhatIsTrue()
        {
            var photo = new BasisHandHeldCameraPhotoMetadata.PhotoMetadata { HasCamera = true, FocalLengthMm = 1f, FNumber = 1.4f, ExposureSeconds = 0.001f, Iso = 100, FieldOfView = 1f };
            _rig.Camera.DescribeLensForTest(photo);
            Assert.That((photo.FocalLengthMm, photo.FNumber, photo.ExposureSeconds, photo.Iso, photo.FieldOfView), Is.EqualTo((1f, 1.4f, 0.001f, 100, 1f)), "Off changes nothing.");
            _rig.Camera.SetPhysicalCamera(true);
            SetMillimetres(50f);
            _rig.DepthOfField.active = true;
            _rig.DepthOfField.mode.Override(DepthOfFieldMode.Bokeh);
            _rig.DepthOfField.aperture.Override(2.8f);
            _rig.Camera.DescribeLensForTest(photo);
            Assert.That(photo.FocalLengthMm, Is.EqualTo(50f).Within(0.05f));
            Assert.That((photo.FNumber, photo.ExposureSeconds, photo.Iso), Is.EqualTo((2.8f, 0f, 0)));
        }

        // ---------- off ----------

        [Test]
        public void OffIsWhatItWas()
        {
            _rig.CaptureCamera.sensorSize = new Vector2(30f, 20f);
            Distort(0.4f, 1.5f);
            _rig.DepthOfField.focalLength.Override(125f);
            _rig.UI.ChangeFOV(33f);
            float lens = _rig.CaptureCamera.fieldOfView;
            Assert.That(_rig.Camera.PhysicalCamera, Is.False);
            Assert.That((_rig.Camera.FilmHeight, _rig.Camera.SeenFieldOfView, _rig.Camera.BlurFocalLength), Is.EqualTo((20f, lens, 125f)));
            _rig.Camera.BeginLensForTest();
            Assert.That((_rig.CaptureCamera.fieldOfView, _rig.LensDistortion.intensity.value, _rig.LensDistortion.scale.value), Is.EqualTo((lens, 0.4f, 1.5f)));
            _rig.Camera.EndLensForTest();
        }
        [Test]
        public void ASaveWithoutTheSwitchLoadsAsOff()
        {
            Assert.That(JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"fov\":21,\"sensorSizeX\":30,\"sensorSizeY\":20}").physicalCamera, Is.False);
            Assert.That(new BasisHandHeldCameraUI.CameraSettings().physicalCamera, Is.False);
            Assert.That(JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"fov\":21}").focusBreathing, Is.Zero);
        }

        // ---------- long lenses and the drawer ----------

        [TestCase(40f, 1f)]
        [TestCase(20f, 1f)]
        [TestCase(10f, 0.496f)]
        [TestCase(8f, 0.397f)]
        public void TurningSlowsDownWithALongLens(float fieldOfView, float scale) => Assert.That(BasisCameraFilm.TurnScale(fieldOfView), Is.EqualTo(scale).Within(0.001f));

        [Test]
        public void TheFilmStandsBesideTheZoomAndMovesNothing()
        {
            Cell[] Drawer(bool on) => new[] { new Cell { Kind = Kind.Slider, Group = 0, Shown = true, Double = true } }
                .Concat(Enumerable.Range(0, 4).Select(_ => new Cell { Kind = Kind.Small, Group = 1, Shown = true, Width = 92f, Height = 92f }))
                .Append(new Cell { Kind = Kind.Wide, Group = 2, Shown = true })
                .Concat(Enumerable.Range(0, 7).Select(_ => new Cell { Kind = Kind.Wide, Group = 2, Shown = on, Beside = true })).ToArray();
            Cell[] off = Drawer(false), with = Drawer(true);
            var (width, height) = CameraDrawerLayout.Arrange(off, off.Length);
            var (wider, higher) = CameraDrawerLayout.Arrange(with, with.Length);
            for (int Index = 0; Index < 6; Index++)
            {
                Assert.That((with[Index].X, with[Index].Y, with[Index].Width, with[Index].Height), Is.EqualTo((off[Index].X, off[Index].Y, off[Index].Width, off[Index].Height)));
            }
            Assert.That(wider, Is.GreaterThan(width));
            Assert.That(higher, Is.GreaterThanOrEqualTo(height));
            for (int Index = 6; Index < with.Length; Index++)
            {
                Assert.That(with[Index].Shown, Is.True);
                Assert.That(with[Index].X - with[Index].Width * 0.5f, Is.GreaterThan(width));
                Assert.That(with[Index].X + with[Index].Width * 0.5f, Is.LessThanOrEqualTo(wider + 0.01f));
            }
        }
    }
}
