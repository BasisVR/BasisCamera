using System;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    /// <summary>
    /// Upright Pictures. A letter stands in front of a lens that is rolled about its view, and has to come out standing in the file: not on its side,
    /// not on its head and not mirrored.
    /// </summary>
    public class BasisCameraUprightTests
    {
        private const int Wide = 32, High = 18, Cell = 2;
        // Not the same turned, mirrored or on its head.
        private static readonly string[] Letter = { "#####", "#....", "####.", "#....", "#....", "#...." };

        private static bool IsLetter(float right, float up)
        {
            int column = Mathf.FloorToInt(right / Cell + 2.5f), row = Mathf.FloorToInt(3f - up / Cell);
            return row >= 0 && row < Letter.Length && column >= 0 && column < Letter[0].Length && Letter[row][column] == '#';
        }

        /// <summary>What a lens with this rotation sees at a place of its picture, in pixels from the middle.</summary>
        private static bool Sees(Quaternion lens, float x, float y)
        {
            Vector3 place = lens * new Vector3(x, y, 100f);
            return IsLetter(place.x, place.y);
        }

        private static void AssertUpright(Quaternion lens, int turns, int width, int height, bool flipRows)
        {
            BasisCameraUpright.Map(Wide, High, width, height, turns, false, flipRows, out Vector4 across, out Vector4 up);
            int seen = 0;
            for (int Y = 0; Y < height; Y++)
            {
                for (int X = 0; X < width; X++)
                {
                    Vector3 place = new Vector3((X + 0.5f) / width, (Y + 0.5f) / height, 1f);
                    float u = Vector3.Dot(across, place), v = Vector3.Dot(up, place);
                    bool drawn = Sees(lens, (u - 0.5f) * Wide, (v - 0.5f) * High);
                    float fromBottom = flipRows ? height - 1 - Y : Y;
                    bool expected = IsLetter(X + 0.5f - width * 0.5f, fromBottom + 0.5f - height * 0.5f);
                    Assert.That(drawn, Is.EqualTo(expected), $"{turns} turns, {X}, {Y}");
                    seen += drawn ? 1 : 0;
                }
            }
            Assert.That(seen, Is.GreaterThan(40), "The letter is in the picture.");
        }

        [Test]
        public void ALetterStandsUprightHoweverTheLensIsTurned([Values(0, 1, 2, 3)] int turns, [Values] bool flipRows)
        {
            bool side = turns % 2 != 0;
            AssertUpright(BasisHandHeldCameraInteractable.TurnOf(turns), turns, side ? High : Wide, side ? Wide : High, flipRows);
        }

        [Test]
        public void TheWayTheLensIsHeldGivesTheSameTurnsAsTheButton([Values(0, 1, 2, 3)] int turns)
        {
            Quaternion lens = Quaternion.Euler(20f, 70f, 0f) * BasisHandHeldCameraInteractable.TurnOf(turns);
            BasisCameraOrientation held = BasisHandHeldCameraInteractable.PickOrientation(BasisCameraOrientation.Landscape, (lens * Vector3.right).y, (lens * Vector3.up).y);
            Assert.That(BasisCameraUpright.TurnsOf(held), Is.EqualTo(turns));
        }

        [Test]
        public void ADirectionTurnsWithThePicture([Values(0, 1, 2, 3)] int turns)
        {
            Quaternion lens = BasisHandHeldCameraInteractable.TurnOf(turns);
            Vector2 seen = Quaternion.Inverse(lens) * Vector3.up;
            Vector4 turn = BasisCameraUpright.DirectionTurn(turns);
            Vector2 saved = new Vector2(turn.x * seen.x + turn.y * seen.y, turn.z * seen.x + turn.w * seen.y);
            Assert.That(Vector2.Distance(saved, Vector2.up), Is.LessThan(1e-4f));
        }

        [Test]
        public void FitShowsAnUprightPictureWholeAndFillCoversTheStream()
        {
            BasisCameraUpright.Map(1920, 1080, 1920, 1080, 1, true, false, out Vector4 across, out Vector4 up);
            Assert.That(up.x * 0.5f + up.z, Is.EqualTo(0.5f).Within(1e-5f), "The middle stays the middle.");
            Assert.That(across.y, Is.EqualTo(-1f).Within(1e-5f), "Its whole height is there.");
            Assert.That(up.x, Is.EqualTo(16f / 9f * (16f / 9f)).Within(1e-4f), "Beside it are bars.");

            BasisCameraUpright.Map(1920, 1080, 1920, 1080, 1, false, false, out across, out up);
            Assert.That(up.x, Is.EqualTo(1f).Within(1e-5f), "Its whole width is there.");
            Assert.That(Mathf.Abs(across.y), Is.EqualTo(9f / 16f * (9f / 16f)).Within(1e-4f), "Its top and bottom are cut off.");
        }

        [TestCase(1, 0.5f, 0.1f, 0.3f, 0.2f)]
        [TestCase(2, 0.7f, 0.5f, 0.2f, 0.3f)]
        [TestCase(3, 0.2f, 0.7f, 0.3f, 0.2f)]
        public void ThePeopleInAPhotoAreBoxedWhereTheyStandInIt(int turns, float x, float y, float width, float height)
        {
            BasisHandHeldCameraPhotoMetadata.PhotoMetadata metadata = new BasisHandHeldCameraPhotoMetadata.PhotoMetadata { SensorWidthMm = 36f, SensorHeightMm = 24f, FieldOfView = 40f };
            metadata.People.Add(new BasisHandHeldCameraPhotoMetadata.TaggedPerson { Name = "A", HasBox = true, X = 0.1f, Y = 0.2f, W = 0.2f, H = 0.3f });
            metadata.Turn(turns, 16f / 9f);
            BasisHandHeldCameraPhotoMetadata.TaggedPerson person = metadata.People[0];
            Assert.That(person.X, Is.EqualTo(x).Within(1e-5f));
            Assert.That(person.Y, Is.EqualTo(y).Within(1e-5f));
            Assert.That(person.W, Is.EqualTo(width).Within(1e-5f));
            Assert.That(person.H, Is.EqualTo(height).Within(1e-5f));
            Assert.That(metadata.SensorWidthMm, Is.EqualTo(turns == 2 ? 36f : 24f));
        }

        [Test]
        public void OnlyTheRotateButtonCountsWhenChosen()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            Transform lens = rig.CaptureCamera.transform;
            lens.rotation = BasisHandHeldCameraInteractable.TurnOf(1);
            rig.Camera.TickUprightForTest();
            Assert.That(rig.Camera.UprightPictures, Is.EqualTo(BasisCameraUprightPictures.Tall), "The default.");
            Assert.That(rig.Camera.PictureTurns, Is.EqualTo(1));

            rig.Camera.SetUprightPictures(BasisCameraUprightPictures.OnlyWithRotate);
            Assert.That(rig.Camera.PictureTurns, Is.EqualTo(0), "Tilted by hand it stays wide.");
            rig.Camera.SetQuarterTurns(3);
            Assert.That(rig.Camera.PictureTurns, Is.EqualTo(3));

            rig.Camera.SetUprightPictures(BasisCameraUprightPictures.Wide);
            Assert.That(rig.Camera.PictureTurns, Is.EqualTo(0));
        }

        [Test]
        public void ThePictureComesOutOfTheShaderAsTheMapSays([Values(1, 2, 3)] int turns)
        {
            Texture2D source = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            RenderTexture feed = null, copy = null;
            Texture2D read = null;
            RenderTexture before = RenderTexture.active;
            try
            {
                Quaternion lens = BasisHandHeldCameraInteractable.TurnOf(turns);
                for (int Y = 0; Y < High; Y++)
                {
                    for (int X = 0; X < Wide; X++)
                    {
                        source.SetPixel(X, Y, Sees(lens, X + 0.5f - Wide * 0.5f, Y + 0.5f - High * 0.5f) ? Color.white : Color.black);
                    }
                }
                source.Apply(false);
                feed = BasisCameraRenderTargets.Create(Wide, High, RenderTextureFormat.ARGB32, 0, 1, true);
                Graphics.Blit(source, feed);
                copy = BasisCameraUpright.TurnedCopy(feed, turns);
                RenderTexture.active = copy;
                read = new Texture2D(copy.width, copy.height, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0f, 0f, copy.width, copy.height), 0, 0);
                for (int Y = 0; Y < copy.height; Y++)
                {
                    for (int X = 0; X < copy.width; X++)
                    {
                        Assert.That(read.GetPixel(X, Y).r > 0.5f, Is.EqualTo(IsLetter(X + 0.5f - copy.width * 0.5f, Y + 0.5f - copy.height * 0.5f)), $"{X}, {Y}");
                    }
                }
            }
            finally
            {
                RenderTexture.active = before;
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(read);
                UnityEngine.Object.DestroyImmediate(feed);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }
    }
}
