using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Basis.BasisUI.HandHeldCamera;
using Basis.Cinematics;
using Basis.HandheldCameraSystem;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using CameraSettings = BasisHandHeldCameraUI.CameraSettings;

namespace Basis.Tests.Camera
{
    /// <summary>The player's own presets: what one holds, what loading leaves alone, and the folder they are kept in.</summary>
    public class BasisCameraOwnPresetTests
    {
        /// <summary>What loading leaves as it is on the camera. Everything else has to come back.</summary>
        private static readonly HashSet<string> KeptAsIs = new HashSet<string>
        {
            "exposuresRemaining",
            "modifiers.subject.fixedPoint",
            "modifiers.placement.position",
            "modifiers.dolly.playing",
            "modifiers.dolly.position",
            "modifiers.dolly.syncMode",
        };

        /// <summary>Fields the settings below leave at their default, and why that is no gap.</summary>
        private static readonly HashSet<string> AtDefault = new HashSet<string>
        {
            "settingsVersion", // stamped
            "cameraMode", // follows from the others
            "cameraBody", "exposuresRemaining", "flashEnabled", // a film body has the last word over others; tested on its own
            "extensions", // tested on its own
            "directToScreenDisplay", // needs a second display
            "showExposureOnCamera", "showFlyOnMainMenu", // off in the test below
        };

        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "BasisCameraOwnPresetTests-" + Path.GetRandomFileName());
            Directory.CreateDirectory(_directory);
            BasisCameraOwnPresets.DirectoryOverrideForTest = _directory;
            BasisCameraOwnPresets.ResetCacheForTest();
        }

        [TearDown]
        public void TearDown()
        {
            BasisCameraOwnPresets.DirectoryOverrideForTest = null;
            BasisCameraOwnPresets.ResetCacheForTest();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private string Folder => Path.Combine(_directory, BasisCameraOwnPresets.FolderName);

        private static CameraSettings EverythingMoved()
        {
            CameraSettings settings = BasisCameraSettingsRig.DistinctiveSettings();
            settings.filmGrainType = 3;
            settings.filmGrainResponse = 0.35f;
            settings.bloomTint = new Color(0.9f, 0.7f, 0.5f, 1f);
            settings.vignetteColour = new Color(0.1f, 0.05f, 0.2f, 1f);
            settings.vignetteRounded = true;
            settings.splitToningShadows = new Color(0.3f, 0.4f, 0.6f, 1f);
            settings.splitToningHighlights = new Color(0.7f, 0.6f, 0.4f, 1f);
            settings.splitToningBalance = 20f;
            settings.filmLift = 0.1f;
            settings.puckSharing = 1;
            settings.flyReturnDelay = 4f;
            return settings;
        }

        private static void Compare(object before, object after, string path, List<string> differing)
        {
            if (before == null || after == null || before is string || before.GetType().IsPrimitive || before.GetType().IsEnum)
            {
                bool same = before is float number && after is float other ? Mathf.Abs(number - other) < 1e-3f : Equals(before, after);
                if (!same) differing.Add(path);
                return;
            }
            if (before is Vector3 vector)
            {
                if (Vector3.Distance(vector, (Vector3)after) > 1e-3f) differing.Add(path);
                return;
            }
            if (before is IList list)
            {
                IList now = (IList)after;
                if (list.Count != now.Count)
                {
                    differing.Add(path);
                    return;
                }
                for (int Index = 0; Index < list.Count; Index++) Compare(list[Index], now[Index], $"{path}[{Index}]", differing);
                return;
            }
            foreach (FieldInfo field in before.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                Compare(field.GetValue(before), field.GetValue(after), path.Length == 0 ? field.Name : path + "." + field.Name, differing);
            }
        }

        [Test]
        public void TheSettingsUsedHereMoveEveryField()
        {
            CameraSettings moved = EverythingMoved(), shipped = new CameraSettings();
            List<string> still = new List<string>();
            foreach (FieldInfo field in typeof(CameraSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                List<string> differing = new List<string>();
                Compare(field.GetValue(moved), field.GetValue(shipped), field.Name, differing);
                if (differing.Count == 0 && !AtDefault.Contains(field.Name)) still.Add(field.Name);
            }
            Assert.That(still, Is.Empty, "Give these a value of their own in EverythingMoved, or a preset could lose them unnoticed.");
        }

        [Test]
        public void APresetBringsBackEverythingButTheNamedFields()
        {
            using BasisCameraSettingsRig from = new BasisCameraSettingsRig(), to = new BasisCameraSettingsRig();
            CameraSettings settings = EverythingMoved();
            settings.showExposureOnCamera = false;
            settings.showFlyOnMainMenu = false;
            from.UI.ApplySettingsForTest(settings);
            to.UI.ApplySettingsForTest(new CameraSettings());

            Assert.That(BasisCameraOwnPresets.Store("Everything", from.UI.SettingsAsText(), out string error), Is.True, error);
            BasisCameraOwnPresets.ResetCacheForTest();
            CameraSettings saved = from.UI.CreateCurrentCameraSettingsForTest();
            CameraSettings before = to.UI.CreateCurrentCameraSettingsForTest();

            Assert.That(to.UI.ApplySettingsText(BasisCameraOwnPresets.Find("Everything").settings), Is.True);
            CameraSettings loaded = to.UI.CreateCurrentCameraSettingsForTest();

            List<string> lost = new List<string>(), changed = new List<string>();
            Compare(saved, loaded, string.Empty, lost);
            lost.RemoveAll(KeptAsIs.Contains);
            Assert.That(lost, Is.Empty, "A preset does not bring these back.");

            Compare(before, loaded, string.Empty, changed);
            changed.RemoveAll(path => !KeptAsIs.Contains(path));
            Assert.That(changed, Is.Empty, "These belong to the moment or to a place in the world.");
        }

        [Test]
        public void LayersNameplatesAndTheTurnComeBack_AndAnOlderPresetLeavesThem()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            int people = LayerMask.NameToLayer("RemotePlayerAvatar"), menus = LayerMask.NameToLayer("OverlayUI"), marker = BasisCameraCaptureLayers.Marker;
            void Set(bool other, int turns)
            {
                rig.Camera.SetCaptureLayerEnabled(people, !other);
                rig.Camera.SetCaptureLayerEnabled(menus, other);
                rig.Camera.ShowNamePlates = other;
                rig.Camera.SetQuarterTurns(turns);
            }
            void Expect(bool other, int turns) => Assert.That(
                (rig.Camera.IsCaptureLayerEnabled(people), rig.Camera.IsCaptureLayerEnabled(menus), rig.Camera.ShowNamePlates, rig.Camera.QuarterTurns), Is.EqualTo((!other, other, other, turns)));

            Set(true, 3);
            rig.Camera.SetCaptureLayerEnabled(marker, true);
            Assert.That(BasisCameraOwnPresets.Store("View", rig.UI.SettingsAsText(), out string error, rig.UI.CurrentView()), Is.True, error);
            Assert.That(BasisCameraOwnPresets.Store("Older", rig.UI.SettingsAsText(), out error), Is.True, error);
            BasisCameraOwnPresets.ResetCacheForTest();

            Set(false, 1);
            rig.Camera.SetCaptureLayerEnabled(marker, false);
            Assert.That(rig.UI.ApplyPreset(BasisCameraOwnPresets.Find("Older")), Is.True);
            Expect(false, 1);
            Assert.That(rig.UI.ApplyPreset(BasisCameraOwnPresets.Find("View")), Is.True);
            Expect(true, 3);
            Assert.That(rig.Camera.IsCaptureLayerEnabled(marker), Is.False, "its own markers and screen");

            string file = rig.UI.FileTextForTest();
            Set(false, 1);
            rig.UI.ApplyFileTextForTest(file);
            Expect(true, 3);

            BasisCameraOwnPreset edited = BasisCameraOwnPresets.Find("View");
            edited.view.shownLayers = new List<string> { LayerMask.LayerToName(marker), "No Such Layer", null };
            edited.view.hiddenLayers = null;
            edited.view.quarterTurns = -5;
            Assert.That(rig.UI.ApplyPreset(edited), Is.True);
            Assert.That(rig.Camera.IsCaptureLayerEnabled(marker), Is.False);
            Expect(true, 3);
        }

        private static void SetChoices(BasisCameraSettingsRig rig, bool moved)
        {
            rig.Camera.SetCaptureMode(moved ? CaptureModes.Gif : CaptureModes.Photo);
            rig.UI.CloseHidesCamera = moved;
            rig.Camera.SetCaptureLayerEnabled(BasisCameraCaptureLayers.Marker, moved);
            rig.Camera.DebugGizmos.SetLayerEnabled(BasisCameraGizmoLayers.Frustum, moved);
            rig.Camera.DebugGizmos.SetLayerEnabled(BasisCameraGizmoLayers.Readouts, moved);
            rig.Camera.DebugGizmos.SetLayerEnabled(BasisCameraGizmoLayers.Follow, !moved);
            rig.Camera.CaptureDollyPreset(null);
            rig.Camera.DollyTrack.Looped = moved;
            rig.Camera.DollyTrack.SetVisible(!moved);
            rig.Camera.DollyTrack.ColorBySpeed = !moved;
            rig.Camera.DollyTrack.SetGridSnap(moved, moved ? 1.5f : 0.5f);
        }

        private static void ExpectChoices(BasisCameraSettingsRig rig, bool moved, bool ownScreen)
        {
            BasisCameraDollyTrack track = rig.Camera.DollyTrack;
            Assert.That(rig.Camera.CaptureMode, Is.SameAs(moved ? (CaptureMode)CaptureModes.Gif : CaptureModes.Photo));
            Assert.That(rig.UI.CloseHidesCamera, Is.EqualTo(moved));
            Assert.That(rig.Camera.IsCaptureLayerEnabled(BasisCameraCaptureLayers.Marker), Is.EqualTo(ownScreen));
            Assert.That(rig.Camera.DebugGizmos.Layers, Is.EqualTo(moved ? BasisCameraGizmoLayers.Frustum | BasisCameraGizmoLayers.Readouts : BasisCameraGizmoLayers.Follow));
            Assert.That((track.Looped, track.Visible, track.ColorBySpeed, track.GridSnap, track.GridSize), Is.EqualTo((moved, !moved, !moved, moved, moved ? 1.5f : 0.5f)));
        }

        [Test]
        public void TheOtherChoicesComeBack_AndAnOlderFileLeavesThem()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            SetChoices(rig, true);
            string file = rig.UI.FileTextForTest();
            BasisCameraOwnPresetView view = rig.UI.CurrentView();
            Assert.That(BasisCameraOwnPresets.Store("Choices", rig.UI.SettingsAsText(), out string error, view), Is.True, error);
            BasisCameraOwnPresets.ResetCacheForTest();

            SetChoices(rig, false);
            rig.UI.ApplyFileTextForTest(file);
            ExpectChoices(rig, true, true);

            SetChoices(rig, false);
            Assert.That(rig.UI.ApplyPreset(BasisCameraOwnPresets.Find("Choices")), Is.True);
            ExpectChoices(rig, true, false);

            SetChoices(rig, true);
            rig.UI.ApplyFileTextForTest("{\"view\":{\"saved\":true,\"quarterTurns\":1}}");
            Assert.That(rig.Camera.QuarterTurns, Is.EqualTo(1));
            ExpectChoices(rig, true, true);
        }

        [Test]
        public void TheLastSaveStillHasTheTrack_AndUnusableChoicesDoNoHarm()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            SetChoices(rig, true);
            string file = rig.UI.LastFileTextForTest();

            using BasisCameraSettingsRig next = new BasisCameraSettingsRig();
            next.UI.ApplyFileTextForTest(file);
            ExpectChoices(next, true, true);

            BasisCameraOwnPreset damaged = new BasisCameraOwnPreset { settings = rig.UI.SettingsAsText(), view = next.UI.CurrentView() };
            damaged.view.captureMode = "No Such Mode";
            damaged.view.guides = -1;
            damaged.view.trackGridSize = float.NaN;
            Assert.That(next.UI.ApplyPreset(damaged), Is.True);
            Assert.That(next.Camera.CaptureMode, Is.SameAs(CaptureModes.Gif));
            Assert.That(next.Camera.DebugGizmos.IsLayerEnabled(BasisCameraGizmoLayers.PinState), Is.True);
            Assert.That(next.Camera.DollyTrack.GridSize, Is.EqualTo(BasisCameraDollyTrack.DefaultGridSize));
        }

        [Test]
        public void FilmIsNeitherRefilledNorUsedUpByLoading()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            CameraSettings film = new CameraSettings { cameraBody = (int)BasisCameraBodyKind.Disposable, exposuresRemaining = 5 };
            rig.UI.ApplySettingsForTest(film);
            string saved = rig.UI.SettingsAsText();

            film.exposuresRemaining = 2;
            rig.UI.ApplySettingsForTest(film);
            rig.UI.ApplySettingsText(saved);
            Assert.That(rig.Camera.ExposuresRemaining, Is.EqualTo(2));

            rig.UI.ApplySettingsForTest(new CameraSettings());
            rig.UI.ApplySettingsText(saved);
            Assert.That(rig.Camera.ExposuresRemaining, Is.EqualTo(rig.Camera.BodyTraits.Exposures));
        }

        [Test]
        public void AFixedPointFromElsewhereBecomesOneInFrontOfTheCamera()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            CameraSettings settings = new CameraSettings();
            settings.modifiers.subject.modifier = BasisCameraSubjectModifier.FixedPoint;
            settings.modifiers.subject.fixedPoint = new Vector3(400f, 30f, -900f);

            Assert.That(rig.UI.ApplySettingsText(JsonUtility.ToJson(settings)), Is.True);
            Vector3 point = rig.UI.CreateCurrentCameraSettingsForTest().modifiers.subject.fixedPoint;
            Assert.That(Vector3.Distance(point, rig.CaptureCamera.transform.position), Is.LessThan(3f));
        }

        [Test]
        public void AnOldPresetGoesThroughTheStepsOfTheSettingsFile()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            Assert.That(rig.UI.ApplySettingsText("{\"settingsVersion\":16,\"flyReturns\":true,\"contrast\":12.0}"), Is.True);
            CameraSettings loaded = rig.UI.CreateCurrentCameraSettingsForTest();
            Assert.That(loaded.flyReturns, Is.False);
            Assert.That(loaded.contrast, Is.EqualTo(12f).Within(1e-3f));
            Assert.That(loaded.settingsVersion, Is.EqualTo(CameraSettings.CurrentVersion));
        }

        [Test]
        public void TextThatCannotBeReadChangesNothing()
        {
            using BasisCameraSettingsRig rig = new BasisCameraSettingsRig();
            rig.UI.ApplySettingsForTest(BasisCameraSettingsRig.DistinctiveSettings());
            string before = rig.UI.SettingsAsText();

            LogAssert.ignoreFailingMessages = true;
            Assert.That(rig.UI.ApplySettingsText("{\"contrast\": 1"), Is.False);
            Assert.That(rig.UI.SettingsAsText(), Is.EqualTo(before));
        }

        [TestCase(null, null)]
        [TestCase("  \t ", null)]
        [TestCase("\u200B\u202E", null)]
        [TestCase("\u200D", null)]
        [TestCase("  Night \n shots  ", "Night shots")]
        [TestCase("a/b:c*?.json", "a/b:c*?.json")]
        [TestCase("<b>x</b>", "<b>x</b>")]
        [TestCase("ab\u202Ecd", "abcd")]
        public void NamesAreCleaned(string raw, string expected) => Assert.That(BasisCameraOwnPreset.CleanName(raw), Is.EqualTo(expected));

        [Test]
        public void ALongNameIsCutBetweenCharacters()
        {
            string cut = BasisCameraOwnPreset.CleanName(new string('a', BasisCameraOwnPreset.MaxNameLength - 1) + "\U0001F600tail");
            Assert.That(cut, Is.EqualTo(new string('a', BasisCameraOwnPreset.MaxNameLength - 1)));
        }

        [Test]
        public void ANameIsOnlyTextInTheDialogue()
        {
            string shown = BasisHandHeldCameraPanelProvider.InDialogue("</noparse><size=900>");
            Assert.That(shown.IndexOf("</noparse>", StringComparison.OrdinalIgnoreCase), Is.EqualTo(shown.Length - "</noparse>".Length));
        }

        [Test]
        public void TheNameNeverReachesTheFileSystem()
        {
            Assert.That(BasisCameraOwnPresets.Store("../../up", "{}", out string error), Is.True, error);
            string[] files = Directory.GetFiles(_directory, "*", SearchOption.AllDirectories);
            Assert.That(files.Length, Is.EqualTo(1));
            Assert.That(Path.GetDirectoryName(files[0]), Is.EqualTo(Folder));
            Assert.That(Guid.TryParseExact(Path.GetFileNameWithoutExtension(files[0]), "N", out _), Is.True);
        }

        [Test]
        public void SavingUnderAKnownNameReplacesIt()
        {
            BasisCameraOwnPresets.Store("Stage", "{\"contrast\":1}", out _);
            BasisCameraOwnPresets.Store("stage", "{\"contrast\":2}", out _);
            BasisCameraOwnPresets.ResetCacheForTest();
            Assert.That(BasisCameraOwnPresets.Presets.Count, Is.EqualTo(1));
            Assert.That(BasisCameraOwnPresets.Find("STAGE").settings, Is.EqualTo("{\"contrast\":2}"));
        }

        [Test]
        public void ADamagedFileIsKeptAsideAndTakesNoOtherWithIt()
        {
            BasisCameraOwnPresets.Store("Good", "{}", out _);
            File.WriteAllText(Path.Combine(Folder, "cut.json"), "{\"name\":\"Cut\",\"sett");
            File.WriteAllText(Path.Combine(Folder, "empty.json"), string.Empty);
            BasisCameraOwnPresets.ResetCacheForTest();

            LogAssert.ignoreFailingMessages = true;
            Assert.That(BasisCameraOwnPresets.Presets.Count, Is.EqualTo(1));
            Assert.That(BasisCameraOwnPresets.Presets[0].name, Is.EqualTo("Good"));
            Assert.That(Directory.GetFiles(Folder, "*.damaged").Length, Is.EqualTo(2));
        }

        [Test]
        public void TheListIsFullAtItsLimitAndStillReplaces()
        {
            for (int Index = 0; Index < BasisCameraOwnPresets.MaxPresets; Index++)
            {
                Assert.That(BasisCameraOwnPresets.Store("Preset " + Index, "{}", out string error), Is.True, error);
            }
            Assert.That(BasisCameraOwnPresets.Store("One more", "{}", out string full), Is.False);
            Assert.That(full, Is.EqualTo("camera.userMode.error.full"));
            Assert.That(BasisCameraOwnPresets.Store("Preset 3", "{}", out _), Is.True);
        }

        [Test]
        public void RemovingTakesTheFileToo()
        {
            BasisCameraOwnPresets.Store("Gone", "{}", out _);
            Assert.That(BasisCameraOwnPresets.Remove(BasisCameraOwnPresets.Find("Gone"), out string error), Is.True, error);
            Assert.That(Directory.GetFiles(Folder), Is.Empty);
            Assert.That(BasisCameraOwnPresets.Presets, Is.Empty);
        }
    }
}
