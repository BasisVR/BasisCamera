using System;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Basis.Tests.Camera
{
    /// <summary>The camera's own film grain: strong enough to see, as big as the picture is high, and never left in the settings.</summary>
    public class BasisCameraGrainTests
    {
        [Test]
        public void TheNoiseHasItsSpreadAndRepeats()
        {
            foreach (float sigma in new[] { 1.1f, 1.3f, 2.4f, 3.2f })
            {
                byte[] noise = BasisCameraGrainNoise.Make(sigma, 7u);
                double sum = 0, squares = 0, seam = 0, inside = 0;
                const int Size = BasisCameraGrainNoise.Size;
                foreach (byte value in noise)
                {
                    double moved = value / 255.0 * 2.0 - 1.0;
                    sum += moved;
                    squares += moved * moved;
                }
                for (int Row = 0; Row < Size; Row++)
                {
                    seam += Math.Abs(noise[Row * Size] - noise[Row * Size + Size - 1]);
                    inside += Math.Abs(noise[Row * Size + 100] - noise[Row * Size + 101]);
                }
                Assert.That(sum / noise.Length, Is.EqualTo(0.0).Within(0.005));
                Assert.That(Math.Sqrt(squares / noise.Length), Is.EqualTo(BasisCameraGrainNoise.Spread).Within(0.005));
                Assert.That(seam, Is.LessThan(inside * 1.4), "The edges have to fit together.");
            }
        }

        [Test]
        public void TheGrainGrowsWithThePictureAndWithItsSize()
        {
            for (int Step = 0; Step < 4; Step++)
            {
                Assert.That(BasisCameraGrain.TileSize(Step, 2160), Is.EqualTo(BasisCameraGrain.TileSize(Step, 1080) * 2).Within(1));
            }
            Assert.That(new[] { 0, 1, 2, 5, 6, 7, 8, 9 }, Is.All.Matches<int>(type => BasisCameraGrain.Step(type) == ExpectedStep(type)));
        }

        private static int ExpectedStep(int type)
        {
            int[] ladder = Basis.BasisUI.HandHeldCamera.BasisHandHeldCameraPanelProvider.GrainTypeValuesForTest;
            int best = 0;
            for (int Index = 1; Index < ladder.Length; Index++)
            {
                if (Mathf.Abs(ladder[Index] - type) < Mathf.Abs(ladder[best] - type))
                {
                    best = Index;
                }
            }
            return best;
        }

        [Test]
        public void TheSettingsKeepTheirTypeAfterARender()
        {
            FilmGrain volume = ScriptableObject.CreateInstance<FilmGrain>();
            BasisCameraGrain grain = new BasisCameraGrain();
            try
            {
                volume.active = true;
                volume.type.value = FilmGrainLookup.Large01;
                volume.intensity.value = 0f;
                grain.Begin(volume, 1080);
                Assert.That(volume.type.value, Is.EqualTo(FilmGrainLookup.Large01), "Off is left alone.");

                volume.intensity.value = 0.5f;
                grain.Begin(volume, 1080);
                Assert.That(volume.type.value, Is.EqualTo(FilmGrainLookup.Custom));
                Assert.That(volume.texture.value, Is.Not.Null);
                grain.End();
                Assert.That(volume.type.value, Is.EqualTo(FilmGrainLookup.Large01));
                Assert.That(volume.texture.value, Is.Null);
                Assert.That(volume.intensity.value, Is.EqualTo(0.5f));
            }
            finally
            {
                grain.Release();
                UnityEngine.Object.DestroyImmediate(volume);
            }
        }

        [Test]
        public void AnOldFileKeepsItsPicture()
        {
            BasisHandHeldCameraUI.CameraSettings old = new BasisHandHeldCameraUI.CameraSettings { filmGrain = 1f, filmGrainType = (int)FilmGrainLookup.Thin1 };
            BasisHandHeldCameraUI.MigrateSettingsForTest(old);
            Assert.That(old.filmGrain, Is.EqualTo(0.19f).Within(0.01f));
            BasisHandHeldCameraUI.MigrateSettingsForTest(old);
            Assert.That(old.filmGrain, Is.EqualTo(0.19f).Within(0.01f), "Only once.");
        }

        [Test]
        public void AnOldFileWithAPresetGetsItsNewGrain()
        {
            using (BasisCameraSettingsRig rig = new BasisCameraSettingsRig())
            {
                rig.Camera.ApplyCameraMode(BasisCameraMode.Disposable);
                BasisHandHeldCameraUI.CameraSettings old = rig.UI.CreateCurrentCameraSettingsForTest();
                old.filmGrain = 0.55f;
                old.filmGrainScale = 0;
                BasisHandHeldCameraUI.MigrateSettingsForTest(old);
                Assert.That(old.filmGrain, Is.EqualTo(rig.FilmGrain.intensity.value).Within(0.001f));
            }
        }
    }
}
