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
                Assert.That(blur.Begin(null, bloom, 1080, Vector2.zero, out _), Is.False, "Bloom alone is left to the pipeline with 1080 lines.");
                Assert.That(depth.active && bloom.active, Is.True);

                if (blur.Begin(depth, bloom, 2160, Vector2.zero, out ScriptableRenderPass pass))
                {
                    Assert.That(pass, Is.Not.Null);
                    Assert.That(depth.active || bloom.active, Is.False);
                }
                blur.End();
                Assert.That(depth.active && bloom.active, Is.True);

                depth.active = false;
                bloom.intensity.value = 0f;
                Assert.That(blur.Begin(depth, bloom, 2160, Vector2.zero, out _), Is.False, "Off costs nothing.");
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
