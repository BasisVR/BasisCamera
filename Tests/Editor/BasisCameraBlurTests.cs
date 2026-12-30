using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Basis.Tests.Camera
{
    /// <summary>Depth of field and bloom are made at the size of a 1080 lines picture, and the settings never keep the switch.</summary>
    public class BasisCameraBlurTests
    {
        [TestCase(1280, 720, 1920, 1080)]
        [TestCase(2560, 1440, 1920, 1080)]
        [TestCase(3840, 2160, 1920, 1080)]
        [TestCase(7680, 4320, 1920, 1080)]
        [TestCase(2160, 3840, 1080, 1920)]
        public void EveryPictureIsBlurredAtTheSameSize(int width, int height, int workWidth, int workHeight)
        {
            Assert.That(BasisCameraBlur.WorkSize(width, height, Mathf.Min(width, height)), Is.EqualTo(new Vector2Int(workWidth, workHeight)));
        }

        // Radius of the circle on 24 mm high film, in a picture with 1080 lines: f * f / (N * (focus - f)) / 24 * 540.
        [TestCase(2f, 50f, 2.8f, 10.30f)]
        [TestCase(2f, 85f, 1.4f, 60.63f)]
        [TestCase(6f, 50f, 2.8f, 3.38f)]
        public void ALensBlursAsMuchAsARealOne(float focus, float focalLength, float aperture, float radius)
        {
            Assert.That(BasisCameraBlurPass.CircleFarAway(focus, focalLength, aperture), Is.EqualTo(radius).Within(0.02f));
        }

        // Distance, focus, focal length, aperture, kept sharp in front and behind: worked out apart from the code. The Godot client is tested with the same table.
        [TestCase(5f, 2f, 50f, 2.8f, 0f, 0f, 5.871f)]
        [TestCase(1.2f, 2f, 50f, 2.8f, 0f, 0f, -5.579f)]
        [TestCase(5f, 2f, 85f, 1.4f, 0f, 0f, 27.883f)]
        [TestCase(1.2f, 2f, 85f, 1.4f, 0f, 0f, -27.252f)]
        [TestCase(1.9f, 2f, 85f, 1.4f, 0f, 0f, 0.000f)]
        [TestCase(2.1f, 2f, 85f, 1.4f, 0f, 0f, 0.000f)]
        [TestCase(2.5f, 2f, 85f, 1.4f, 0f, 0f, 8.478f)]
        [TestCase(100f, 2f, 135f, 2f, 0f, 0f, 31.938f)]
        [TestCase(30f, 6f, 50f, 2.8f, 0f, 0f, 2.684f)]
        [TestCase(3f, 6f, 50f, 2.8f, 0f, 0f, -3.207f)]
        [TestCase(0.5f, 0.3f, 24f, 1.4f, 0f, 0f, 11.358f)]
        [TestCase(0.28f, 0.3f, 24f, 1.4f, 0f, 0f, 0.000f)]
        [TestCase(4f, 1f, 35f, 5.6f, 0f, 0f, 3.698f)]
        [TestCase(50f, 10f, 300f, 32f, 0f, 0f, 5.199f)]
        [TestCase(20f, 5f, 24f, 16f, 0f, 0f, 0.121f)]
        [TestCase(5f, 3f, 85f, 1.8f, 0.4f, 0.6f, 8.663f)]
        [TestCase(2f, 3f, 85f, 1.8f, 0.4f, 0.6f, -9.278f)]
        [TestCase(3.5f, 3f, 85f, 1.8f, 0.4f, 0.6f, 0.000f)]
        [TestCase(8f, 3f, 85f, 1.8f, 0.05f, 0.05f, 18.263f)]
        public void EveryDistanceBlursAsTheTableSays(float depth, float focus, float focalLength, float aperture, float front, float back, float radius)
        {
            Assert.That(BasisCameraBlurPass.Circle(depth, focus, focalLength, aperture, new Vector2(front, back)), Is.EqualTo(radius).Within(0.02f));
        }

        [TestCase(0.3f, 0.03f)]
        [TestCase(1f, 0.1f)]
        [TestCase(2f, 0.15f)]
        [TestCase(20f, 0.15f)]
        public void ABodysDepthRoundTheFocusIsSharp(float focus, float wanted)
        {
            Assert.That(BasisCameraBlurPass.LeastSharp(focus), Is.EqualTo(wanted).Within(0.0001f));
        }

        [Test]
        public void TheSettingsAreAsBeforeAfterARender()
        {
            DepthOfField depth = ScriptableObject.CreateInstance<DepthOfField>();
            Bloom bloom = ScriptableObject.CreateInstance<Bloom>();
            BasisCameraBlur blur = new BasisCameraBlur();
            try
            {
                depth.active = bloom.active = true;
                depth.mode.value = DepthOfFieldMode.Bokeh;
                bloom.intensity.value = 1f;
                Assert.That(blur.Begin(null, bloom, 1080, Vector2.zero, 50f, 1f, out _), Is.False, "Bloom alone is left to the pipeline with 1080 lines.");
                Assert.That(depth.active && bloom.active, Is.True);

                if (blur.Begin(depth, bloom, 2160, Vector2.zero, 50f, 1f, out ScriptableRenderPass pass))
                {
                    Assert.That(pass, Is.Not.Null);
                    Assert.That(depth.active || bloom.active, Is.False);
                }
                blur.End();
                Assert.That(depth.active && bloom.active, Is.True);

                depth.active = false;
                bloom.intensity.value = 0f;
                Assert.That(blur.Begin(depth, bloom, 2160, Vector2.zero, 50f, 1f, out _), Is.False, "Off costs nothing.");
                blur.End();
                Assert.That(depth.active, Is.False);
            }
            finally
            {
                blur.Release();
                Object.DestroyImmediate(depth);
                Object.DestroyImmediate(bloom);
            }
        }
    }
}
