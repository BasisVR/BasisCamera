using System.IO;
using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;
using CameraSettings = BasisHandHeldCameraUI.CameraSettings;

namespace Basis.Tests.Camera
{
    public class BasisCameraOwnPresetShareTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "BasisCameraOwnPresetShareTests-" + Path.GetRandomFileName());
            Directory.CreateDirectory(_directory);
            BasisCameraOwnPresets.DirectoryOverrideForTest = _directory;
            BasisCameraOwnPresets.ResetCacheForTest();
        }

        [TearDown]
        public void TearDown()
        {
            BasisCameraOwnPresets.DirectoryOverrideForTest = null;
            BasisCameraOwnPresets.ResetCacheForTest();
            Directory.Delete(_directory, true);
        }

        private static string Payload(string name, float fov = 35f, string sender = "Studio PC") =>
            BasisCameraOwnPresetShare.Write(name, JsonUtility.ToJson(new CameraSettings { fov = fov, streamSenderName = sender, streamPort = 9123, puckSharing = 1 }), new BasisCameraOwnPresetView { saved = true, quarterTurns = 1 });

        [Test]
        public void TheSettingsArriveWithoutWhatBelongsToTheSharer()
        {
            string payload = Payload("Portrait");
            BasisCameraOwnPreset read = BasisCameraOwnPresetShare.Read(payload);
            CameraSettings settings = JsonUtility.FromJson<CameraSettings>(read.settings), standard = new CameraSettings();

            Assert.That(payload, Does.Not.Contain("Studio PC"));
            Assert.That(payload.Length, Is.LessThan(SerializableBasis.ContentSharePayload.MaxLength));
            Assert.That(read.name, Is.EqualTo("Portrait"));
            Assert.That(read.received, Is.True);
            Assert.That(read.view.quarterTurns, Is.EqualTo(1));
            Assert.That(settings.fov, Is.EqualTo(35f));
            Assert.That(settings.streamPort, Is.EqualTo(standard.streamPort));
            Assert.That(settings.puckSharing, Is.EqualTo(standard.puckSharing));
        }

        [Test]
        public void ASharedPresetNeverReplacesAnOwnOne()
        {
            Assert.That(BasisCameraOwnPresets.Store("Portrait", "{}", out _), Is.True);

            Assert.That(BasisCameraOwnPresets.Adopt(BasisCameraOwnPresetShare.Read(Payload("Portrait")), out string first, out _), Is.True);
            Assert.That(BasisCameraOwnPresets.Adopt(BasisCameraOwnPresetShare.Read(Payload("Portrait")), out string again, out _), Is.True);

            Assert.That(first, Is.EqualTo("Portrait 2"));
            Assert.That(again, Is.EqualTo(first));
            Assert.That(BasisCameraOwnPresets.Presets.Count, Is.EqualTo(2));
            Assert.That(BasisCameraOwnPresets.Find("Portrait").settings, Is.EqualTo("{}"));
        }

        [Test]
        public void WhatIsNoPresetIsRefused()
        {
            Assert.That(BasisCameraOwnPresetShare.Read(null), Is.Null);
            Assert.That(BasisCameraOwnPresetShare.Read("not a preset"), Is.Null);
            Assert.That(BasisCameraOwnPresetShare.Read("{\"name\":\"Empty\"}"), Is.Null);
            Assert.That(BasisCameraOwnPresetShare.Read(new string('x', SerializableBasis.ContentSharePayload.MaxLength + 1)), Is.Null);
        }

        [TestCase("{\"a\":1.5,\"b\":-2e3,\"c\":true,\"d\":\"NaN 1e99\"}", true)]
        [TestCase("{\"a\":1e30}", false)]
        [TestCase("{\"a\":NaN}", false)]
        [TestCase("{\"a\":-Infinity}", false)]
        [TestCase("{\"a\":[1,2,99999999]}", false)]
        public void NumbersNoCameraHasAreRefused(string json, bool usable)
        {
            Assert.That(BasisCameraOwnPresetShare.HoldsOnlyUsableNumbers(json), Is.EqualTo(usable));
        }
    }
}
