using NUnit.Framework;

namespace Basis.Tests.Camera
{
    public class BasisCameraFocalLengthTests
    {
        [TestCase(20f, 68.055f)]
        [TestCase(40f, 32.970f)]
        [TestCase(120f, 6.928f)]
        public void Of_IsAFullFrameLens(float fieldOfView, float focalLength)
        {
            Assert.That(BasisCameraFocalLength.Of(fieldOfView, 24f), Is.EqualTo(focalLength).Within(0.01f));
            Assert.That(BasisCameraFocalLength.ToFieldOfView(focalLength, 24f), Is.EqualTo(fieldOfView).Within(0.01f));
        }

        [Test]
        public void Of_IsWhatThePhysicalCameraSays()
        {
            UnityEngine.GameObject holder = new UnityEngine.GameObject("Focal Length Test");
            try
            {
                UnityEngine.Camera camera = holder.AddComponent<UnityEngine.Camera>();
                camera.usePhysicalProperties = true;
                camera.gateFit = UnityEngine.Camera.GateFitMode.Vertical;
                foreach (UnityEngine.Vector2 sensor in new[] { new UnityEngine.Vector2(36f, 24f), new UnityEngine.Vector2(79f, 79f), new UnityEngine.Vector2(4.8f, 3.6f) })
                {
                    camera.sensorSize = sensor;
                    camera.fieldOfView = 55f;
                    Assert.That(BasisCameraFocalLength.Of(camera.fieldOfView, sensor.y), Is.EqualTo(camera.focalLength).Within(0.01f));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [TestCase(32.97f, "33 mm")]
        [TestCase(9.96f, "10 mm")]
        [TestCase(9.94f, "9.9 mm")]
        [TestCase(1.039f, "1.0 mm")]
        public void Text_IsWholeFromTenUp(float focalLength, string text) => Assert.That(BasisCameraFocalLength.Text(BasisCameraFocalLength.Rounded(focalLength)), Is.EqualTo(text));

        [TestCase("50", 50f)]
        [TestCase("50mm", 50f)]
        [TestCase(" 50 MM ", 50f)]
        [TestCase("8,5 mm", 8.5f)]
        public void TryRead_TakesANumberWithOrWithoutItsUnit(string text, float expected)
        {
            Assert.That(BasisCameraFocalLength.TryRead(text, out float focalLength), Is.True);
            Assert.That(focalLength, Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("mm")]
        [TestCase("50 cm")]
        [TestCase("NaN")]
        public void TryRead_RefusesAnythingElse(string text) => Assert.That(BasisCameraFocalLength.TryRead(text, out _), Is.False);
    }
}
