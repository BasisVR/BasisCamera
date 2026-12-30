using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Cinematics;
using Basis.HandheldCameraSystem;
using Basis.Scripts.TransformBinders.BoneControl;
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
            names.Remove(CaptureModes.Photogrammetry.Name);
            Assert.That(names, Is.EqualTo(new[] { "Photo", TestName, "Video", "Gif" }));
            Assert.That(CaptureModes.All[1], Is.SameAs(second));
        }

        [Test]
        public void ExtraModeButtons_AreOffByDefault()
        {
            Assert.That(BasisSettingsDefaults.ShowPhotogrammetryButton.DefaultValue.GetDefault(), Is.False);
            Assert.That(BasisSettingsDefaults.ShowSceneCaptureButton.DefaultValue.GetDefault(), Is.False);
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
        public void ScreenWorksFromTheFirstFrameOn_AndAgainOnTheNextCamera()
        {
            Assert.That(Basis.BasisUI.Styling.UiStyleSettings.GetActivePalette(), Is.Not.Null, "without colours nothing repaints while the screen is bound");
            for (int taken = 0; taken < 2; taken++)
            {
                if (taken > 0)
                {
                    TearDown();
                    SetUp();
                }
                HandheldCameraScreen screen = _camera.OnCameraScreen;
                CameraScreenTheme theme = screen.GetComponent<CameraScreenTheme>();
                theme.ApplyActiveStyle();
                Assert.That(screen.IsOverControl(new Vector2(-9999f, -9999f), null), Is.False, "before it is bound");

                BindScreen();
                Assert.That(screen.Question, Is.Not.Null);
                CameraTabGroup tabs = screen.GetComponentInChildren<CameraTabGroup>(true);
                Assert.That(tabs.Count, Is.GreaterThanOrEqualTo(10), "a drawer that could not be built is left out");
                foreach (BasisCameraOrientation orientation in new[] { BasisCameraOrientation.PortraitCW, BasisCameraOrientation.LandscapeFlipped, BasisCameraOrientation.PortraitCCW, BasisCameraOrientation.Landscape })
                {
                    PointAt(screen);
                    screen.SetOrientation(orientation);
                    Run(screen, 0.5f);
                    for (int tab = 0; tab < tabs.Count; tab++)
                    {
                        tabs.Select(tab);
                        Run(screen, 0.1f);
                    }
                    Call(screen, "RefreshLabels");
                    theme.ApplyActiveStyle();
                    Run(screen, 0.1f);
                    Call(screen, "WakeUp");
                    Run(screen, 0.1f);

                    screen.gameObject.SetActive(false);
                    Call(screen, "RefreshLabels");
                    theme.ApplyActiveStyle();
                    screen.gameObject.SetActive(true);
                    Call(screen, "WakeUp");
                    Run(screen, 0.1f);
                }
            }
        }
        [Test]
        public void PositionAndRotationDrawers_EachChangeAndResetOnlyTheirOwn()
        {
            HandheldCameraScreen screen = BindScreen();
            CameraTabGroup tabs = screen.GetComponentInChildren<CameraTabGroup>(true);
            FocusableButton Shown(string key)
            {
                string title = BasisLocalization.Get(key);
                foreach (FocusableButton button in screen.GetComponentsInChildren<FocusableButton>())
                {
                    string text = button.GetComponentInChildren<TMPro.TMP_Text>(true).text;
                    if (text == title || text != null && text.StartsWith("<alpha=#A0>" + title + "\n"))
                    {
                        return button;
                    }
                }
                return null;
            }
            void Open(string drawer)
            {
                for (int tab = 0; tab < tabs.Count; tab++)
                {
                    tabs.Select(tab);
                    Run(screen, 0.5f);
                    if (Shown(drawer) != null)
                    {
                        return;
                    }
                }
                Assert.Fail(drawer + " is in no drawer");
            }
            void Choose(string list, string option)
            {
                Shown(list).onClick.Invoke();
                Run(screen, 0.1f);
                Assert.That(Shown("ui.reset"), Is.Null, "the list stands alone");
                Shown(option).onClick.Invoke();
                Run(screen, 0.1f);
            }
            void PutBack(string list)
            {
                Assert.That(screen.Question.Ask(Shown(list).GetComponent<ResetTarget>().Control), Is.True, list);
                screen.Question.ResetButton.onClick.Invoke();
                Run(screen, 0.5f);
            }
            void Expect(BasisCameraFollowMode mode, BasisCameraRotationModifier aim) => Assert.That((_camera.FollowMode, _camera.Modifiers.rotationModifier), Is.EqualTo(((BasisCameraFollowMode?)mode, aim)));

            Open("camera.position");
            Choose("camera.position", "camera.modifier.followSubject");
            Expect(BasisCameraFollowMode.Follow, BasisCameraRotationModifier.Hold);
            Choose("camera.bindingMode", "camera.bindingMode.worldSpace");
            Assert.That(_camera.Modifiers.follow.bindingMode, Is.EqualTo(BasisCameraBindingMode.WorldSpace));
            Assert.That(Shown("camera.subjectFacing"), Is.Null, "world axes do not turn with anybody");
            Choose("camera.followPoint", "camera.followPoint.head");
            Assert.That(_camera.Modifiers.subject.followPoint, Is.EqualTo(BasisCameraFollowPoint.Head));

            Open("camera.rotation");
            Choose("camera.rotation", "camera.modifier.lookAtSubject");
            Expect(BasisCameraFollowMode.Follow, BasisCameraRotationModifier.LookAtSubject);
            Choose("camera.aimPoint", "camera.aimPoint.hips");
            Assert.That(_camera.Modifiers.subject.aimPoint, Is.EqualTo(BasisCameraAimPoint.Hips));
            Choose("camera.sliders", "camera.sliders.offset");
            SliderField tilt = System.Array.Find(screen.GetComponentsInChildren<SliderField>(), field => field.label.text == BasisLocalization.Get("camera.pitchOffsetX"));
            tilt.slider.value = 12f;
            Assert.That(_camera.Modifiers.lookAt.rotationOffset.x, Is.EqualTo(12f));
            PutBack("camera.aimPoint");
            Assert.That((_camera.Modifiers.subject.aimPoint, _camera.Modifiers.lookAt.rotationOffset.x), Is.EqualTo((BasisCameraAimPoint.Head, 12f)));
            _camera.Modifiers.subject.aimPoint = BasisCameraAimPoint.Hips;
            Run(screen, 0.1f);
            System.Array.Find(screen.GetComponentsInChildren<FocusableButton>(), button => button.TooltipText == BasisLocalization.Get("ui.reset")).onClick.Invoke();
            Assert.That((_camera.Modifiers.subject.aimPoint, _camera.Modifiers.lookAt.rotationOffset.x), Is.EqualTo((BasisCameraAimPoint.Head, 0f)));
            Assert.That((_camera.Modifiers.follow.bindingMode, _camera.Modifiers.subject.followPoint), Is.EqualTo((BasisCameraBindingMode.WorldSpace, BasisCameraFollowPoint.Head)), "those are the other drawer's");
            PutBack("camera.rotation");
            Expect(BasisCameraFollowMode.Follow, BasisCameraRotationModifier.Hold);

            Assert.That(_camera.CanUse(BasisCameraRotationModifier.MatchSubject), Is.True);
            _camera.SetSubjectModifier(BasisCameraSubjectModifier.FixedPoint);
            Assert.That(_camera.CanUse(BasisCameraRotationModifier.MatchSubject), Is.False);
        }
        private static void PointAt(HandheldCameraScreen screen)
        {
            PointerEventData pointer = new PointerEventData(null);
            pointer.hovered.Add(screen.gameObject);
            screen.OnPointerEnter(pointer);
        }
        private static void Call(HandheldCameraScreen screen, string method)
        {
            typeof(HandheldCameraScreen).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(screen, null);
        }

        [Test]
        public void EverySlider_HasADefaultToGoBackTo()
        {
            HandheldCameraScreen screen = BindScreen();
            int found = 0;
            foreach (SliderField field in screen.GetComponentsInChildren<SliderField>(true))
            {
                Assert.That(field.TryGetComponent(out ResetTarget target) && target.Control != null, Is.True, field.label.text);
                found++;
            }
            Assert.That(found, Is.GreaterThanOrEqualTo(8));
        }

        [Test]
        public void ASliderGoesOnTheStickThatAskedAndComesOffAgain()
        {
            OneSliderPage page = new OneSliderPage();
            CameraDrawers.Add(page);
            try
            {
                HandheldCameraScreen screen = BindScreen();
                ControlDefault control = page.Field.GetComponent<ResetTarget>().Control;
                Assert.That(screen.Question.Ask(control, BasisBoneTrackedRole.RightHand), Is.True, "at its default too");
                Assert.That(screen.Question.ResetButton.button.interactable, Is.False);
                screen.Question.StickButton.onClick.Invoke();
                screen.Question.DirectionButton.onClick.Invoke();
                screen.Question.ConnectButton.onClick.Invoke();
                Assert.That(screen.Question.IsOpen, Is.False);
                Assert.That(BasisPanelJoystickBind.IsTaken(BasisBoneTrackedRole.RightHand, BasisStickAxis.Horizontal), Is.True);
                page.Field.Tick(screen.Theme, 0.1f);
                Assert.That(page.Field.Stick, Is.EqualTo("R"));

                Assert.That(screen.Question.Ask(control), Is.True, "a mouse takes it off");
                screen.Question.StickButton.onClick.Invoke();
                Assert.That(BasisPanelJoystickBind.HasBinding, Is.False);
                page.Field.Tick(screen.Theme, 0.1f);
                Assert.That(page.Field.Stick, Is.Empty);

                screen.Question.Ask(control, BasisBoneTrackedRole.LeftHand);
                screen.Question.StickButton.onClick.Invoke();
                screen.Question.ConnectButton.onClick.Invoke();
                Assert.That(BasisPanelJoystickBind.IsTaken(BasisBoneTrackedRole.LeftHand, BasisStickAxis.Vertical), Is.True);
                screen.DisconnectSticks();
                Assert.That(BasisPanelJoystickBind.HasBinding, Is.False, "the camera is put away");
            }
            finally
            {
                BasisPanelJoystickBind.Clear();
                CameraDrawers.Remove(page.Name);
            }
        }

        private sealed class OneSliderPage : CameraDrawerPage
        {
            public float Value = 5f;
            public SliderField Field;
            public override string Name => "One Slider Test";
            public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { label = "1" };
            public override void Build(CameraDrawerContent content) => Field = content.AddSlider("Test value", 0f, 10f, 1f, () => Value, value => Value = value, standard: () => 5f);
        }

        [Test]
        public void SliderIsPutBackOnceTheQuestionIsAnswered()
        {
            OneSliderPage page = new OneSliderPage();
            CameraDrawers.Add(page);
            try
            {
                HandheldCameraScreen screen = BindScreen();
                CameraTabGroup tabs = screen.GetComponentInChildren<CameraTabGroup>(true);
                for (int tab = 0; tab < tabs.Count && !page.Field.gameObject.activeInHierarchy; tab++)
                {
                    tabs.Select(tab);
                }
                Run(screen, 0.2f);
                ControlDefault control = page.Field.GetComponent<ResetTarget>().Control;
                Assert.That(screen.Question.Ask(control), Is.False, "it is at its default");

                page.Field.slider.value = 9f;
                Assert.That(page.Value, Is.EqualTo(9f));
                Assert.That(screen.Question.Ask(control), Is.True);
                Assert.That(screen.Question.Title, Is.EqualTo("Test value"));
                screen.Question.CancelButton.onClick.Invoke();
                Assert.That(page.Value, Is.EqualTo(9f));

                Assert.That(screen.Question.Ask(control), Is.True);
                screen.Question.ResetButton.onClick.Invoke();
                Assert.That(screen.Question.IsOpen, Is.False);
                Assert.That(page.Value, Is.EqualTo(5f));
            }
            finally
            {
                CameraDrawers.Remove(page.Name);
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
        public void OpenDrawer_IsTheOneOfTheSelectedTab()
        {
            HandheldCameraScreen screen = BindScreen();
            CameraTabGroup tabs = screen.GetComponentInChildren<CameraTabGroup>(true);
            tabs.Select(0);
            Run(screen, 1f);
            RectTransform drawer = (RectTransform)tabs.OpenDrawer.transform;
            tabs.ButtonAt(1).onClick.Invoke();
            Assert.That(tabs.Current, Is.EqualTo(1));
            tabs.Select(0);
            Assert.That(tabs.OpenDrawer.transform, Is.SameAs(drawer));
            tabs.Select(CameraTabGroup.None);
            Assert.That(tabs.OpenDrawer, Is.Null);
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
        public void Rotation_TurnsAnOpenDrawerAsAWholeAndKeepsItsCornerBesideTheTabs()
        {
            HandheldCameraScreen screen = BindScreen();
            screen.GetComponentInChildren<CameraTabGroup>(true).Select(0);
            RectTransform drawer = (RectTransform)screen.transform.Find("Left Side/Zoom Drawer");
            Run(screen, 1f);
            Vector2 before = TopLeftOnCamera(drawer);
            foreach ((BasisCameraOrientation orientation, float angle) in new[] { (BasisCameraOrientation.PortraitCW, -90f), (BasisCameraOrientation.LandscapeFlipped, 180f), (BasisCameraOrientation.PortraitCCW, 90f), (BasisCameraOrientation.Landscape, 0f) })
            {
                screen.SetOrientation(orientation);
                Run(screen, 1.5f);
                Assert.That(Mathf.DeltaAngle(drawer.localEulerAngles.z, angle), Is.EqualTo(0f).Within(0.01f), orientation.ToString());
                Assert.That(Vector2.Distance(TopLeftOnCamera(drawer), before), Is.LessThan(0.1f), orientation.ToString());
                Assert.That(drawer.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f), orientation.ToString());
            }
        }

        private static Vector2 TopLeftOnCamera(RectTransform part)
        {
            Vector3[] corners = new Vector3[4];
            part.GetLocalCorners(corners);
            Vector2 found = new Vector2(float.MaxValue, float.MinValue);
            foreach (Vector3 corner in corners)
            {
                Vector3 at = part.parent.InverseTransformPoint(part.TransformPoint(corner));
                found = new Vector2(Mathf.Min(found.x, at.x), Mathf.Max(found.y, at.y));
            }
            return found;
        }

        [Test]
        public void Orientation_HoldsPastTheDiagonalAndWhenPointedUpOrDown()
        {
            BasisCameraOrientation held = BasisCameraOrientation.Landscape;
            BasisCameraOrientation At(float degrees, float tilt = 1f) =>
                held = BasisHandHeldCameraInteractable.PickOrientation(held, Mathf.Sin(degrees * Mathf.Deg2Rad) * tilt, Mathf.Cos(degrees * Mathf.Deg2Rad) * tilt);
            Assert.That(At(50f), Is.EqualTo(BasisCameraOrientation.Landscape));
            Assert.That(At(58f), Is.EqualTo(BasisCameraOrientation.PortraitCW));
            Assert.That(At(40f), Is.EqualTo(BasisCameraOrientation.PortraitCW));
            Assert.That(At(-90f, 0.3f), Is.EqualTo(BasisCameraOrientation.PortraitCW));
            Assert.That(At(150f), Is.EqualTo(BasisCameraOrientation.LandscapeFlipped));
            Assert.That(At(-120f), Is.EqualTo(BasisCameraOrientation.PortraitCCW));
            Assert.That(At(-30f), Is.EqualTo(BasisCameraOrientation.Landscape));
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
            Assert.That(_camera.captureCamera.fieldOfView, Is.InRange(40.5f, 89.5f));
            Run(screen, 2f);
            Assert.That(_camera.captureCamera.fieldOfView, Is.EqualTo(40f).Within(0.01f));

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
        public void PhotoCountdown_StepsThroughItsLengthsAndGoesBackToFive()
        {
            CaptureFeature countdown = Feature(CaptureModes.Photo, "Countdown");
            Assert.That(countdown.GetState(_camera).label, Is.EqualTo("5s"));
            Assert.That(countdown.DefaultFor(_camera).TryDescribe(out _, out _), Is.False, "It is at its default.");
            for (int Index = 0; Index < BasisCameraTimes.Countdowns.Length; Index++)
            {
                countdown.Use(_camera);
                Assert.That(_camera.PhotoCountdownSeconds, Is.EqualTo(BasisCameraTimes.Countdowns[(Index + 2) % BasisCameraTimes.Countdowns.Length]));
            }
            countdown.Use(_camera);
            countdown.DefaultFor(_camera).Reset();
            Assert.That(_camera.PhotoCountdownSeconds, Is.EqualTo(5));
        }

        [Test]
        public void ClipModes_StepThroughSizeAndLength()
        {
            Assert.That(CaptureModes.Video.Features.Count, Is.EqualTo(CaptureModes.Gif.Features.Count));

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
