using System.Collections.Generic;
using Basis.HandheldCameraSystem;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.Tests.Camera
{
    /// <summary>The shipped prefab's screen, its capture modes and the wiring the camera reads its settings back through.</summary>
    public class BasisHandHeldCameraScreenTests
    {
        private const string PrefabPath = "Packages/com.basis.camera/Prefabs/Player Held Camera.prefab";
        private const string TestName = "Screen Test";

        private GameObject _instance;
        private BasisHandHeldCamera _camera;

        private sealed class BusyMode : CaptureMode
        {
            public bool Busy;
            public bool Allowed = true;
            public int Presses;
            public override string Name => TestName;
            public override int Order => 5;
            public override FocusableButtonState ButtonState => new FocusableButtonState { label = "T" };
            public override void PrimaryAction(BasisHandHeldCamera camera) => Presses++;
            public override bool IsBusy(BasisHandHeldCamera camera) => Busy;
            public override bool CanUsePrimary(BasisHandHeldCamera camera) => Allowed;
        }

        [SetUp]
        public void SetUp()
        {
            _instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            _camera = _instance.GetComponent<BasisHandHeldCamera>();
        }

        [TearDown]
        public void TearDown()
        {
            CaptureModes.RemoveMode(TestName);
            Object.DestroyImmediate(_instance);
        }

        [Test]
        public void Prefab_WiresEverySliderAndButtonTheCameraUses()
        {
            BasisHandHeldCameraUI ui = _camera.HandHeld;
            Assert.That(_camera.OnCameraScreen, Is.Not.Null);
            Assert.That(_camera.countdownText, Is.Not.Null);
            foreach (Slider slider in new[] { ui.FOVSlider, ui.DepthFocusDistanceSlider, ui.DepthApertureSlider, ui.ExposureSlider })
            {
                Assert.That(slider, Is.Not.Null);
                Assert.That(SliderField.RootOf(slider).GetComponent<SliderField>(), Is.Not.Null, slider.name);
            }
            foreach (Button button in new[] { ui.CloseButton, ui.OpenCameraPanelButton, ui.DepthModeAutoButton, ui.DepthModeManualButton })
            {
                Assert.That(button, Is.Not.Null);
            }
        }

        [Test]
        public void Prefab_HasNoMissingScriptsOrReferences()
        {
            foreach (Component component in _instance.GetComponentsInChildren<Component>(true))
            {
                Assert.That(component, Is.Not.Null);
                SerializedProperty property = new SerializedObject(component).GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null)
                    {
                        Assert.That(property.objectReferenceEntityIdValue, Is.EqualTo(default(EntityId)), component.name + "." + property.propertyPath);
                    }
                }
            }
        }

        [Test]
        public void Modes_AreOrderedAndReplacedByName()
        {
            CaptureModes.AddMode(new BusyMode());
            BusyMode second = new BusyMode();
            CaptureModes.AddMode(second);

            List<string> names = new List<string>();
            foreach (CaptureMode mode in CaptureModes.All)
            {
                names.Add(mode.Name);
            }
            Assert.That(names, Is.EqualTo(new[] { "Photo", TestName, "Video", "Gif" }));
            Assert.That(CaptureModes.All[1], Is.SameAs(second));
        }

        [Test]
        public void SetCaptureMode_IsRefusedWhileBusy()
        {
            BusyMode mode = new BusyMode { Busy = true };
            Assert.That(_camera.CaptureMode, Is.SameAs(CaptureModes.Photo));
            Assert.That(_camera.SetCaptureMode(mode), Is.True);
            Assert.That(_camera.SetCaptureMode(CaptureModes.Video), Is.False);
            mode.Busy = false;
            Assert.That(_camera.SetCaptureMode(CaptureModes.Video), Is.True);
        }

        [Test]
        public void PrimaryAction_GoesToTheCurrentModeWhenItAllowsIt()
        {
            BusyMode mode = new BusyMode { Allowed = false };
            _camera.SetCaptureMode(mode);
            _camera.PrimaryAction();
            Assert.That(mode.Presses, Is.Zero);
            mode.Allowed = true;
            _camera.PrimaryAction();
            Assert.That(mode.Presses, Is.EqualTo(1));
        }

        [Test]
        public void Screen_ShowsOneButtonPerModeAndFeature()
        {
            _camera.OnCameraScreen.Bind(_camera);
            int expected = CaptureModes.All.Count + CaptureModes.Photo.Features.Count;
            int found = 0;
            foreach (FocusableButton button in _camera.OnCameraScreen.transform.Find("Dock").GetComponentsInChildren<FocusableButton>(true))
            {
                found += button.name.EndsWith("(Clone)") ? 1 : 0;
            }
            Assert.That(found, Is.EqualTo(expected));
        }

        private HandheldCameraScreen BindScreen()
        {
            HandheldCameraScreen screen = _camera.OnCameraScreen;
            screen.Bind(_camera);
            Run(screen, 1f);
            return screen;
        }
        private static void Run(HandheldCameraScreen screen, float seconds)
        {
            for (float time = 0f; time < seconds; time += 1f / 60f)
            {
                screen.Tick(1f / 60f);
            }
        }

        [Test]
        public void SwitchingMode_ReusesButtonsAndShowsOnlyThatModesFeatures()
        {
            HandheldCameraScreen screen = BindScreen();
            _camera.SetCaptureMode(CaptureModes.Video);
            Run(screen, 0.5f);
            Transform features = screen.transform.Find("Dock/Features");
            int shown = 0;
            foreach (FocusableButton button in features.GetComponentsInChildren<FocusableButton>(false))
            {
                shown++;
            }
            Assert.That(shown, Is.EqualTo(CaptureModes.Video.Features.Count));
        }

        [Test]
        public void Drawer_OpensClosesAndIsSwitchedOffOnceAway()
        {
            HandheldCameraScreen screen = BindScreen();
            CameraTabGroup tabs = screen.GetComponentInChildren<CameraTabGroup>(true);
            GameObject drawer = screen.transform.Find("Left Side/Zoom Drawer").gameObject;
            Assert.That(drawer.activeSelf, Is.False);

            tabs.Select(0);
            Run(screen, 1f);
            Assert.That(drawer.activeSelf, Is.True);
            Assert.That(drawer.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));

            tabs.Select(CameraTabGroup.None);
            Assert.That(drawer.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Run(screen, 1.5f);
            Assert.That(drawer.activeSelf, Is.False);
        }

        [Test]
        public void LeftAlone_TheControlsFadeBackAndPointingBringsThemForward()
        {
            HandheldCameraScreen screen = BindScreen();
            CanvasGroup dock = screen.transform.Find("Dock").GetComponent<CanvasGroup>();
            screen.GetComponentInChildren<CameraTabGroup>(true).Select(0);
            Run(screen, 8f);
            Assert.That(dock.alpha, Is.LessThan(0.7f));
            Assert.That(screen.GetComponentInChildren<CameraTabGroup>(true).Current, Is.EqualTo(CameraTabGroup.None));

            PointerEventData pointer = new PointerEventData(null);
            pointer.hovered.Add(screen.gameObject);
            screen.OnPointerEnter(pointer);
            Run(screen, 8f);
            Assert.That(dock.alpha, Is.EqualTo(1f));

            pointer.hovered.Clear();
            Run(screen, 8f);
            Assert.That(dock.alpha, Is.LessThan(0.7f), "a pointer that never reported leaving");
        }

        [Test]
        public void Rotation_SettlesUprightInEveryOrientation()
        {
            HandheldCameraScreen screen = BindScreen();
            Transform content = screen.transform.Find("Left Side/Settings Rail/Zoom Tab/Content");
            foreach ((BasisCameraOrientation orientation, float angle) in new[] { (BasisCameraOrientation.PortraitCW, -90f), (BasisCameraOrientation.LandscapeFlipped, 180f), (BasisCameraOrientation.PortraitCCW, 90f), (BasisCameraOrientation.Landscape, 0f) })
            {
                screen.SetOrientation(orientation);
                Run(screen, 1.5f);
                Assert.That(Mathf.DeltaAngle(content.localEulerAngles.z, angle), Is.EqualTo(0f).Within(0.01f), orientation.ToString());
            }
        }

        [Test]
        public void Colours_ComeFromTheMenuPalette()
        {
            BindScreen();
            CameraScreenTheme theme = _camera.OnCameraScreen.GetComponent<CameraScreenTheme>();
            Assert.That(theme.Accent, Is.EqualTo(Basis.BasisUI.Styling.UiStyleSettings.GetActivePalette().AccentColor));
        }

        [Test]
        public void BarButton_LooksLikeAMenuBarButtonInEveryState()
        {
            HandheldCameraScreen screen = BindScreen();
            Basis.BasisUI.Styling.UiStylePalette palette = Basis.BasisUI.Styling.UiStyleSettings.GetActivePalette();
            Transform features = screen.transform.Find("Dock/Features");
            FocusableButton button = features.GetChild(2).GetComponent<FocusableButton>();
            ScreenShape back = button.GetComponent<ScreenShape>();
            Assert.That(back.color.a, Is.Zero, "at rest");

            PointerEventData pointer = new PointerEventData(null);
            pointer.hovered.Add(button.gameObject);
            button.OnPointerEnter(pointer);
            Run(screen, 1f);
            AssertColour(back.color, palette.ButtonColor, 0.502f);

            button.OnPointerDown(null);
            Run(screen, 1f);
            AssertColour(back.color, palette.ButtonColor, 1f);
            Assert.That(button.transform.localScale.x, Is.EqualTo(0.92f).Within(0.001f));

            button.OnPointerUp(null);
            button.onClick.Invoke();
            Run(screen, 1f);
            AssertColour(back.color, palette.AccentColor, 1f);
            Assert.That(back.Glow, Is.Zero);
        }
        private static void AssertColour(Color actual, Color expected, float alpha)
        {
            Assert.That(new Vector3(actual.r - expected.r, actual.g - expected.g, actual.b - expected.b).magnitude, Is.LessThan(0.005f), $"{actual} instead of {expected}");
            Assert.That(actual.a, Is.EqualTo(alpha).Within(0.005f));
        }

        [Test]
        public void Text_IsHiddenByWhateverIsInFrontOfIt()
        {
            foreach (TMPro.TMP_Text text in _camera.OnCameraScreen.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                Assert.That(text.font.material.shader.name, Does.Not.Contain("Overlay"), text.name);
            }
        }

        [TestCase(30f)]
        [TestCase(120f)]
        public void Motion_LandsOnItsTargetAtAnyFrameRate(float rate)
        {
            ScreenSpring spring = new ScreenSpring(0f);
            float eased = 0f;
            for (int Index = 0; Index < rate * 1.5f; Index++)
            {
                spring.Step(1f, 1f / rate);
                eased = ScreenMotion.Approach(eased, 1f, ScreenMotion.Medium, 1f / rate);
                Assert.That(spring.Value, Is.InRange(-0.1f, 1.4f));
            }
            Assert.That(spring.Value, Is.EqualTo(1f));
            Assert.That(eased, Is.EqualTo(1f));
        }

        [TestCase(0f, 0f)]
        [TestCase(5f, 5f)]
        [TestCase(-5f, -5f)]
        [TestCase(93f, 3f)]
        [TestCase(178f, -2f)]
        public void Level_MeasuresFromTheNearestQuarterTurn(float tilt, float expected)
        {
            foreach (float heading in new[] { 0f, 130f })
            {
                float roll = CameraLevel.RollOf(Quaternion.Euler(10f, heading, tilt));
                Assert.That(roll, Is.EqualTo(expected).Within(0.2f));
            }
        }

        [Test]
        public void Level_ShowsWithTheGridWhileTiltedAndLeavesOnceStraight()
        {
            HandheldCameraScreen screen = BindScreen();
            CameraLevel level = screen.GetComponentInChildren<CameraLevel>(true);
            _camera.viewfinderGridEnabled = true;
            _camera.captureCamera.transform.rotation = Quaternion.Euler(0f, 0f, 5f);
            Run(screen, 0.5f);
            Assert.That(level.IsVisible, Is.True);
            _camera.captureCamera.transform.rotation = Quaternion.identity;
            Run(screen, 2.5f);
            Assert.That(level.IsVisible, Is.False);
        }

        [Test]
        public void ZoomStep_GlidesToItsAngleAndLetsGoOfASliderBeingMoved()
        {
            HandheldCameraScreen screen = BindScreen();
            _camera.HandHeld.FOVSlider.onValueChanged.AddListener(value => _camera.captureCamera.fieldOfView = value);
            _camera.captureCamera.fieldOfView = 90f;
            FocusableButton step = screen.transform.Find("Left Side/Zoom Drawer/Zoom Steps").GetChild(2).GetComponent<FocusableButton>();
            step.onClick.Invoke();
            Run(screen, 0.1f);
            Assert.That(_camera.captureCamera.fieldOfView, Is.InRange(35.5f, 89.5f));
            Run(screen, 2f);
            Assert.That(_camera.captureCamera.fieldOfView, Is.EqualTo(35f).Within(0.01f));

            _camera.captureCamera.fieldOfView = 90f;
            step.onClick.Invoke();
            Run(screen, 0.1f);
            _camera.captureCamera.fieldOfView = 70f;
            Run(screen, 1f);
            Assert.That(_camera.captureCamera.fieldOfView, Is.EqualTo(70f));
        }

        [Test]
        public void SwitchingMode_LeavesTheModeButtonsWhereTheyWere()
        {
            HandheldCameraScreen screen = BindScreen();
            Transform modes = screen.transform.Find("Dock/Modes");
            float before = screen.transform.InverseTransformPoint(modes.position).x;
            _camera.SetCaptureMode(CaptureModes.Video);
            Run(screen, 1f);
            Assert.That(screen.transform.InverseTransformPoint(modes.position).x, Is.EqualTo(before).Within(0.5f));
        }

        private ShotPreview TakePhoto(HandheldCameraScreen screen, string format = "PNG")
        {
            _camera.captureFormat = format;
            System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(BasisHandHeldCamera).GetProperty("ShotsTaken").SetValue(_camera, _camera.ShotsTaken + 1);
            typeof(BasisHandHeldCamera).GetMethod("BeginLastShot", hidden).Invoke(_camera, null);
            Run(screen, 0.5f);
            return screen.GetComponentInChildren<ShotPreview>(true);
        }

        [Test]
        public void ShotPreview_OffersToSpawnOnceThenLeaves()
        {
            HandheldCameraScreen screen = BindScreen();
            _camera.printPhotoEnabled = false;
            ShotPreview preview = TakePhoto(screen);
            Assert.That(preview.IsVisible, Is.True);
            Assert.That(preview.SpawnButton.gameObject.activeSelf, Is.True);
            preview.SpawnButton.onClick.Invoke();
            Assert.That(_camera.CanSpawnLastShot, Is.False, "a second press would spawn it twice");
            Run(screen, 2f);
            Assert.That(preview.IsVisible, Is.False);
            Assert.That(preview.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        }

        [Test]
        public void ShotPreview_OffersNothingWhenPhotosSpawnThemselves()
        {
            HandheldCameraScreen screen = BindScreen();
            _camera.printPhotoEnabled = true;
            ShotPreview preview = TakePhoto(screen);
            Assert.That(preview.IsVisible, Is.True);
            Assert.That(preview.SpawnButton.gameObject.activeSelf, Is.False);
            Assert.That(preview.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        }

        [Test]
        public void ShotPreview_OffersNothingForAnExr()
        {
            ShotPreview preview = TakePhoto(BindScreen(), "EXR");
            Assert.That(preview.IsVisible, Is.True);
            Assert.That(preview.SpawnButton.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void ShotPreview_ButtonReachesOverTheWholePicture()
        {
            ShotPreview preview = _camera.OnCameraScreen.GetComponentInChildren<ShotPreview>(true);
            RectTransform picture = (RectTransform)preview.transform, button = (RectTransform)preview.SpawnButton.transform;
            Vector4 padding = preview.SpawnButton.GetComponent<ScreenShape>().raycastPadding;
            Vector2 low = (Vector2)picture.InverseTransformPoint(button.TransformPoint(button.rect.min)) + new Vector2(padding.x, padding.y);
            Vector2 high = (Vector2)picture.InverseTransformPoint(button.TransformPoint(button.rect.max)) - new Vector2(padding.z, padding.w);
            Assert.That(low.x, Is.EqualTo(picture.rect.xMin).Within(1f));
            Assert.That(low.y, Is.EqualTo(picture.rect.yMin).Within(1f));
            Assert.That(high.x, Is.EqualTo(picture.rect.xMax).Within(1f));
            Assert.That(high.y, Is.EqualTo(picture.rect.yMax).Within(1f));
        }

        private static CaptureFeature Feature(CaptureMode mode, string name)
        {
            foreach (CaptureFeature feature in mode.Features)
            {
                if (feature.Name == name)
                {
                    return feature;
                }
            }
            return null;
        }

        [Test]
        public void ClipModes_StepThroughSizeAndLength()
        {
            Assert.That(CaptureModes.Video.Features.Count, Is.EqualTo(CaptureModes.Photo.Features.Count));
            Assert.That(CaptureModes.Gif.Features.Count, Is.EqualTo(CaptureModes.Photo.Features.Count));

            CaptureFeature size = Feature(CaptureModes.Video, "Size"), length = Feature(CaptureModes.Video, "Length"), gifSize = Feature(CaptureModes.Gif, "Size"), gifLength = Feature(CaptureModes.Gif, "Length");
            _camera.SetVideoRecordingWidth(1920);
            size.Use(_camera);
            Assert.That(size.GetState(_camera).label, Is.EqualTo("1440p"));
            size.Use(_camera);
            size.Use(_camera);
            Assert.That(_camera.VideoRecordingWidth, Is.EqualTo(1280));

            _camera.VideoRecordingTimeLimit = true;
            _camera.SetVideoRecordingDuration(45f);
            length.Use(_camera);
            Assert.That(length.GetState(_camera).label, Is.EqualTo("60s"));
            length.Use(_camera);
            length.Use(_camera);
            Assert.That(_camera.VideoRecordingTimeLimit, Is.False);
            length.Use(_camera);
            Assert.That(_camera.VideoRecordingTimeLimit, Is.True);
            Assert.That(_camera.VideoRecordingDurationSeconds, Is.EqualTo(10f));

            _camera.SetGifWidth(960);
            gifSize.Use(_camera);
            Assert.That(gifSize.GetState(_camera).label, Is.EqualTo("320px"));
            _camera.SetGifDuration(5f);
            gifLength.Use(_camera);
            Assert.That(gifLength.GetState(_camera).label, Is.EqualTo("10s"));
        }

        [Test]
        public void Status_NamesANewModeThenLeaves()
        {
            HandheldCameraScreen screen = BindScreen();
            CanvasGroup status = screen.transform.Find("Status").GetComponent<CanvasGroup>();
            Assert.That(status.alpha, Is.Zero, "nothing to say");
            _camera.SetCaptureMode(CaptureModes.Video);
            Run(screen, 0.6f);
            Assert.That(status.alpha, Is.GreaterThan(0.9f));
            Run(screen, 3f);
            Assert.That(status.alpha, Is.Zero);
        }

        [Test]
        public void FocusMark_FadesUntilTheFocusMovesAgain()
        {
            HandheldCameraScreen screen = BindScreen();
            RectTransform cursor = (RectTransform)screen.transform.Find("Focus Cursor");
            CanvasGroup mark = cursor.GetComponent<CanvasGroup>();
            cursor.gameObject.SetActive(true);
            Run(screen, 0.5f);
            Assert.That(mark.alpha, Is.GreaterThan(0.9f));
            Run(screen, 4f);
            Assert.That(mark.alpha, Is.Zero);
            cursor.anchoredPosition += new Vector2(40f, 0f);
            Run(screen, 0.5f);
            Assert.That(mark.alpha, Is.GreaterThan(0.9f));
        }

        [Test]
        public void Buttons_AreEasierToHitThanTheyLook()
        {
            HandheldCameraScreen screen = BindScreen();
            foreach (FocusableButton button in screen.GetComponentsInChildren<FocusableButton>(true))
            {
                ScreenShape back = button.GetComponent<ScreenShape>();
                float height = back.rectTransform.rect.height - back.raycastPadding.y - back.raycastPadding.w;
                Assert.That(height, Is.GreaterThanOrEqualTo(108f), button.name);
            }
        }

        [Test]
        public void Screen_MakesNoGarbageAtRest()
        {
            HandheldCameraScreen screen = BindScreen();
            Run(screen, 10f);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int Index = 0; Index < 100; Index++)
            {
                screen.Tick(1f / 60f);
            }
            Assert.That(System.GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }

        [Test]
        public void Prefab_BodyFitsInsideTheDesktopFitSize()
        {
            Vector3 body = _camera.Renderer.localBounds.size;
            Vector2 fit = _instance.GetComponent<BasisHandHeldCameraInteractable>().desktopFitSize;
            Assert.That(fit.x, Is.GreaterThanOrEqualTo(body.x));
            Assert.That(fit.y, Is.GreaterThanOrEqualTo(body.y));
        }
    }
}
