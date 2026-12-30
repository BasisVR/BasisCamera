using System.Text.RegularExpressions;
using Basis.BasisUI;
using Basis.HandheldCameraSystem;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Basis.Tests.Camera
{
    /// <summary>What another package can add to the camera, using only what is public.</summary>
    public class BasisHandHeldCameraExtensionTests
    {
        private const string PrefabPath = "Packages/com.basis.camera/Prefabs/Player Held Camera.prefab";
        private const string Id = "test.extension";

        private GameObject _instance;
        private BasisHandHeldCamera _camera;
        private HandheldCameraScreen _screen;

        private sealed class Counter : CameraExtension
        {
            public int Attached, Detached, Ticks;
            public string Loaded = "untouched", Value = "first";
            public bool Fail;
            protected override void OnAttached() => Attached++;
            protected override void OnDetached() => Detached++;
            protected override void Tick(float deltaTime)
            {
                Ticks++;
                if (Fail)
                {
                    throw new System.InvalidOperationException("broken tick");
                }
            }
            protected override string SaveSettings() => Value;
            protected override void LoadSettings(string saved) => Loaded = saved;
        }
        private sealed class Page : CameraDrawerPage
        {
            public float Value = 3f;
            public int Presses;
            public bool Available = true, Fail;
            public SliderField Slider;
            public FocusableButton Button;
            public override string Name => "Test Drawer";
            public override bool IsAvailable(BasisHandHeldCamera camera) => Available;
            public override FocusableButtonState GetState(BasisHandHeldCamera camera) => Fail ? throw new System.InvalidOperationException("broken drawer") : new FocusableButtonState { label = "TD", name = "Test drawer" };
            public override void Build(CameraDrawerContent content)
            {
                Slider = content.AddSlider("Amount", 1f, 9f, 1f, () => Value, value => Value = value);
                Button = content.AddButton(() => new FocusableButtonState { label = "B" }, () => Presses++);
            }
        }
        private sealed class Mode : CaptureMode
        {
            public bool Fail;
            public override string Name => "Test Mode";
            public override int Order => 90;
            public override FocusableButtonState ButtonState => Fail ? throw new System.InvalidOperationException("broken mode") : new FocusableButtonState { label = "TM", name = "Test mode" };
            public override void PrimaryAction(BasisHandHeldCamera camera) { }
        }

        [SetUp]
        public void SetUp()
        {
            _instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            _camera = _instance.GetComponent<BasisHandHeldCamera>();
            _camera.HandHeld.HHC = _camera;
            _camera.MetaData.Profile.TryGet(out _camera.MetaData.depthOfField);
            _screen = _camera.OnCameraScreen;
            _screen.Bind(_camera);
        }
        [TearDown]
        public void TearDown()
        {
            CameraExtensions.Remove(Id);
            CameraDrawers.Remove("Test Drawer");
            CaptureModes.RemoveMode("Test Mode");
            Object.DestroyImmediate(_instance);
        }
        private Counter AddCounter()
        {
            CameraExtensions.Add(Id, () => new Counter());
            _camera.TickExtensions(0.1f);
            return _camera.GetExtension<Counter>();
        }
        private CameraTabGroup Tabs => _screen.GetComponentInChildren<CameraTabGroup>(true);

        [Test]
        public void Extension_FollowsItsRegistration()
        {
            Counter counter = AddCounter();
            Assert.That(counter.Camera, Is.SameAs(_camera));
            Assert.That(counter.Screen, Is.SameAs(_screen));
            Assert.That((counter.Attached, counter.Ticks), Is.EqualTo((1, 1)));
            Assert.That(counter.Loaded, Is.Null, "nothing saved yet means defaults");

            CameraExtensions.Add(Id, () => new Counter());
            _camera.TickExtensions(0.1f);
            Assert.That(counter.Detached, Is.EqualTo(1));
            Assert.That(_camera.GetExtension<Counter>(), Is.Not.SameAs(counter).And.Not.Null);

            CameraExtensions.Remove(Id);
            _camera.TickExtensions(0.1f);
            Assert.That(_camera.GetExtension<Counter>(), Is.Null);
        }

        [Test]
        public void Extension_ThatThrowsIsTakenOffAndNotTriedAgain()
        {
            Counter counter = AddCounter();
            counter.Fail = true;
            LogAssert.Expect(LogType.Error, new Regex("broken tick"));
            _camera.TickExtensions(0.1f);
            _camera.TickExtensions(0.1f);
            Assert.That(counter.Ticks, Is.EqualTo(2));
            Assert.That(counter.Detached, Is.EqualTo(1));
            Assert.That(_camera.GetExtension<Counter>(), Is.Null);
        }

        [Test]
        public void Extension_SettingsSurviveTheFileAndAMissingPackage()
        {
            Counter counter = AddCounter();
            counter.Value = "kept";
            string file = JsonUtility.ToJson(_camera.HandHeld.CreateCurrentCameraSettingsForTest());

            CameraExtensions.Remove(Id);
            _camera.TickExtensions(0.1f);
            _camera.HandHeld.ApplySettingsForTest(JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>(file));
            BasisHandHeldCameraUI.CameraSettings without = _camera.HandHeld.CreateCurrentCameraSettingsForTest();
            Assert.That(without.extensions.Exists(entry => entry.id == Id && entry.saved == "kept"), Is.True, "lost while the package was away");

            Assert.That(AddCounter().Loaded, Is.EqualTo("kept"));
            _camera.HandHeld.ApplySettingsForTest(new BasisHandHeldCameraUI.CameraSettings());
            Assert.That(_camera.GetExtension<Counter>().Loaded, Is.Null, "a reset goes back to defaults");
        }

        [Test]
        public void Drawer_OpensDrivesItsValuesAndLeavesCleanly()
        {
            _screen.Tick(0.1f);
            int before = Tabs.Count, children = Tabs.transform.childCount;
            Page page = new Page();
            CameraDrawers.Add(page);
            _screen.Tick(0.1f);
            Assert.That(Tabs.Count, Is.EqualTo(before + 1));

            int added = OpenDrawerOf(page.Slider);
            Assert.That(Tabs.Current, Is.EqualTo(added));
            Assert.That(page.Slider.gameObject.activeInHierarchy, Is.True);
            Assert.That(page.Slider.slider.value, Is.EqualTo(3f));
            page.Slider.slider.value = 7f;
            Assert.That(page.Value, Is.EqualTo(7f));
            page.Button.onClick.Invoke();
            Assert.That(page.Presses, Is.EqualTo(1));

            page.Available = false;
            _screen.Tick(0.1f);
            Assert.That(Tabs.Current, Is.EqualTo(CameraTabGroup.None));

            CameraDrawers.Remove(page.Name);
            _screen.Tick(0.1f);
            Assert.That(Tabs.Count, Is.EqualTo(before));
            Assert.That(Tabs.transform.childCount, Is.EqualTo(children));
        }

        /// <summary>Presses the tab buttons in turn until the drawer with <paramref name="slider"/> in it is open.</summary>
        private int OpenDrawerOf(SliderField slider)
        {
            for (int Index = 0; Index < Tabs.Count; Index++)
            {
                if (!Tabs.ButtonAt(Index).gameObject.activeSelf)
                {
                    continue;
                }
                Tabs.ButtonAt(Index).onClick.Invoke();
                _screen.Tick(0.1f);
                if (slider.gameObject.activeInHierarchy)
                {
                    return Index;
                }
            }
            return CameraTabGroup.None;
        }

        [Test]
        public void FlySpeed_IsThereWhileTheCameraFliesAndSetsTheSavedSpeed()
        {
            _screen.Tick(0.1f);
            FocusableButton tab = Tabs.ButtonAt(Tabs.Count - 1);
            Assert.That(tab.gameObject.activeSelf, Is.False, "on the ground");
            _camera.SetFlyModeEnabled(true);
            try
            {
                _screen.Tick(0.1f);
                Assert.That(tab.gameObject.activeSelf, Is.True, "in the air");
                tab.onClick.Invoke();
                _screen.Tick(0.1f);
                Assert.That(Tabs.Current, Is.EqualTo(Tabs.Count - 1));

                SliderField speed = System.Array.Find(_screen.GetComponentsInChildren<SliderField>(), field => field.label.text == BasisLocalization.Get("camera.flySpeed"));
                Assert.That((speed.slider.minValue, speed.slider.maxValue), Is.EqualTo((BasisHandHeldCameraInteractable.MinFlySpeed, BasisHandHeldCameraInteractable.MaxFlySpeed)));
                foreach (float value in new[] { 0.25f, 0.5f, 20f })
                {
                    speed.slider.value = value;
                    Assert.That(_camera.flySpeed, Is.EqualTo(value));
                    Assert.That(_camera.HandHeld.CreateCurrentCameraSettingsForTest().flySpeed, Is.EqualTo(value), "what the settings file gets");
                }
                // The settings panel moves it too.
                _camera.SetFlySpeed(3f);
                _screen.Tick(0.1f);
                Assert.That(speed.slider.value, Is.EqualTo(3f));

                BasisHandHeldCameraUI.CameraSettings usual = new BasisHandHeldCameraUI.CameraSettings();
                foreach ((string key, float standard, float moved, System.Func<BasisHandHeldCameraUI.CameraSettings, float> saved) in new (string, float, float, System.Func<BasisHandHeldCameraUI.CameraSettings, float>)[]
                {
                    ("camera.flyGlide", 100f, 0f, settings => settings.flyGlide * 100f),
                    ("camera.flyTurnSmoothing", 100f, 250f, settings => settings.flyTurnSmoothing * 100f),
                    ("camera.flyTurnSpeed", 100f, 50f, settings => settings.flyMouseSensitivity / usual.flyMouseSensitivity * 100f),
                    ("camera.flyFastSpeed", 3f, 5f, settings => settings.flyFastMultiplier),
                })
                {
                    SliderField field = System.Array.Find(_screen.GetComponentsInChildren<SliderField>(), candidate => candidate.label.text == BasisLocalization.Get(key));
                    Assert.That(field.slider.value, Is.EqualTo(standard), key);
                    field.slider.value = moved;
                    Assert.That(saved(_camera.HandHeld.CreateCurrentCameraSettingsForTest()), Is.EqualTo(moved).Within(1e-3f), key);
                }
            }
            finally
            {
                _camera.SetFlyModeEnabled(false);
            }
            _screen.Tick(0.1f);
            Assert.That(tab.gameObject.activeSelf, Is.False, "landed");
            Assert.That(Tabs.Current, Is.EqualTo(CameraTabGroup.None));
        }

        [Test]
        public void FlyFraction_IsTheSameAtAnyFrameRateAndAllOfItAtZero()
        {
            foreach (float longer in new[] { 0.5f, 1f, 3f })
            {
                foreach (int rate in new[] { 30, 144 })
                {
                    float left = 1f;
                    for (int Index = 0; Index < rate; Index++)
                    {
                        left *= 1f - BasisHandHeldCameraInteractable.FlyFraction(2f, 1f / rate, longer);
                    }
                    Assert.That(left, Is.EqualTo(Mathf.Exp(-2f / longer)).Within(1e-3f), $"{longer} at {rate}");
                }
            }
            Assert.That(BasisHandHeldCameraInteractable.FlyFraction(2f, 1f / 90f, 0f), Is.EqualTo(1f));
        }

        [Test]
        public void Effects_DriveTheSameSettingsAsThePanel()
        {
            BasisHandHeldCameraMetaData meta = _camera.MetaData;
            meta.Profile.TryGet(out meta.colorAdjustments);
            meta.Profile.TryGet(out meta.bloom);
            meta.whiteBalance = ScriptableObject.CreateInstance<UnityEngine.Rendering.Universal.WhiteBalance>();
            meta.vignette = ScriptableObject.CreateInstance<UnityEngine.Rendering.Universal.Vignette>();
            meta.filmGrain = ScriptableObject.CreateInstance<UnityEngine.Rendering.Universal.FilmGrain>();
            float contrast = meta.colorAdjustments.contrast.value, saturation = meta.colorAdjustments.saturation.value, bloom = meta.bloom.intensity.value;
            try
            {
                _screen.Tick(0.1f);
                SliderField[] effects = Open("settings.perf.group.effects", out FocusableButton resetEffects);
                effects[2].slider.value = 2f;
                effects[1].slider.value = 35f;
                effects[0].slider.value = 60f;
                Assert.That((meta.bloom.intensity.value, meta.vignette.intensity.value, meta.filmGrain.intensity.value), Is.EqualTo((2f, 0.35f, 0.6f)));
                Assert.That(meta.vignette.active && meta.filmGrain.active, Is.True);
                _camera.HandHeld.ChangeVignette(0.8f);
                _screen.Tick(0.1f);
                Assert.That(effects[1].slider.value, Is.EqualTo(80f), "the panel moved it");
                resetEffects.onClick.Invoke();
                Assert.That(meta.vignette.active || meta.filmGrain.active, Is.False);
            }
            finally
            {
                meta.colorAdjustments.contrast.value = contrast;
                meta.colorAdjustments.saturation.value = saturation;
                meta.bloom.intensity.value = bloom;
                Object.DestroyImmediate(meta.whiteBalance);
                Object.DestroyImmediate(meta.vignette);
                Object.DestroyImmediate(meta.filmGrain);
            }
        }
        [Test]
        public void Presets_ApplyAndShowWhichOneIsOn()
        {
            _screen.Tick(0.1f);
            FocusableButton[] rail = _screen.transform.Find("Left Side/Settings Rail").GetComponentsInChildren<FocusableButton>();
            Assert.That(rail[0].TooltipText, Is.EqualTo(BasisLocalization.Get("camera.modePreset")), "it stands above the zoom");
            FocusableButton[] presets = OpenDrawer("camera.modePreset").GetComponentsInChildren<FocusableButton>();
            int builtIn = BasisCameraModes.Ordered.Length - 1;
            Assert.That(presets.Length, Is.GreaterThan(builtIn), "the presets and the button that saves one");
            for (int Index = 0; Index < builtIn; Index++)
            {
                presets[Index].onClick.Invoke();
                Assert.That(_camera.CameraMode, Is.EqualTo(BasisCameraModes.Ordered[Index]));
                Assert.That(_camera.MatchesCameraMode(BasisCameraModes.Ordered[Index]), Is.True);
            }
            presets[0].onClick.Invoke();
        }

        [Test]
        public void Exposure_MeteringTargetAndFlashSitBesideTheSlider()
        {
            _camera.HandHeld.SetExposureOnCameraVisible(true);
            _screen.Tick(0.1f);
            CameraDrawer drawer = OpenDrawer("camera.exposure");
            FocusableButton[] buttons = drawer.transform.Find("Metering").GetComponentsInChildren<FocusableButton>();
            Assert.That(drawer.GetComponentsInChildren<SliderField>().Length, Is.EqualTo(1), "the target needs the meter");
            Assert.That(buttons[1].button.interactable, Is.False);

            buttons[0].onClick.Invoke();
            _screen.Tick(0.1f);
            Assert.That(_camera.autoBrightnessEnabled, Is.True);
            Assert.That(drawer.GetComponentsInChildren<SliderField>().Length, Is.EqualTo(2));
            buttons[3].onClick.Invoke();
            Assert.That(_camera.autoBrightnessMetering, Is.EqualTo((int)BasisCameraMeteringMode.Spot));
            drawer.GetComponentsInChildren<SliderField>()[1].slider.value = 70f;
            Assert.That(_camera.autoBrightnessTarget, Is.EqualTo(0.7f).Within(0.001f));

            buttons[4].onClick.Invoke();
            Assert.That(_camera.autoBrightnessEnabled, Is.False);
            Assert.That(_camera.autoBrightnessTarget, Is.EqualTo(BasisCameraMetering.DefaultTarget).Within(0.001f));
        }

        [Test]
        public void Exposure_IsShownForFilesSavedWhenItWasOffByDefault()
        {
            Assert.That(new BasisHandHeldCameraUI.CameraSettings().showExposureOnCamera, Is.True);
            BasisHandHeldCameraUI.CameraSettings older = JsonUtility.FromJson<BasisHandHeldCameraUI.CameraSettings>("{\"settingsVersion\":15,\"showExposureOnCamera\":false}");
            BasisHandHeldCameraUI.MigrateSettingsForTest(older);
            Assert.That(older.showExposureOnCamera, Is.True);
        }

        [Test]
        public void Layers_TurnOffAndOnAgain()
        {
            _screen.Tick(0.1f);
            int expected = 0;
            for (int Layer = 0; Layer < 32; Layer++)
            {
                expected += BasisCameraCaptureLayers.IsUserTogglable(Layer) ? 1 : 0;
            }
            FocusableButton[] layers = OpenDrawer("camera.renderLayers").GetComponentsInChildren<FocusableButton>();
            Assert.That(layers.Length, Is.EqualTo(expected + 1), "every layer and the nameplates");
            int before = _camera.captureCamera.cullingMask;
            layers[1].onClick.Invoke();
            Assert.That(_camera.captureCamera.cullingMask, Is.EqualTo(before ^ 1), "Default is the first layer");
            layers[1].onClick.Invoke();
            Assert.That(_camera.captureCamera.cullingMask, Is.EqualTo(before));
            Assert.That(_camera.ShowNamePlates, Is.False);
            layers[0].onClick.Invoke();
            Assert.That(_camera.ShowNamePlates, Is.True);
            Assert.That(_camera.captureCamera.cullingMask, Is.EqualTo(before), "the nameplates need no layer");
        }

        [Test]
        public void Rail_StaysClearOfTheShotPreview()
        {
            Page page = new Page();
            CameraDrawers.Add(page);
            _camera.HandHeld.SetExposureOnCameraVisible(true);
            for (int Index = 0; Index < 4; Index++)
            {
                _screen.Tick(0.1f);
                Canvas.ForceUpdateCanvases();
            }
            Vector3[] rail = new Vector3[4], preview = new Vector3[4];
            Tabs.GetComponent<RectTransform>().GetLocalCorners(rail);
            _screen.GetComponentInChildren<ShotPreview>(true).GetComponent<RectTransform>().GetLocalCorners(preview);
            float bottom = _screen.transform.InverseTransformPoint(Tabs.transform.TransformPoint(rail[0])).y;
            float top = _screen.transform.InverseTransformPoint(_screen.GetComponentInChildren<ShotPreview>(true).transform.TransformPoint(preview[1])).y;
            Assert.That(bottom, Is.GreaterThan(top));
        }
        private CameraDrawer OpenDrawer(string nameKey)
        {
            Open(nameKey, out CameraDrawer opened);
            return opened;
        }
        private SliderField[] Open(string nameKey, out FocusableButton reset)
        {
            SliderField[] sliders = Open(nameKey, out CameraDrawer opened);
            reset = opened.transform.Find("Column").GetComponentInChildren<FocusableButton>();
            return sliders;
        }
        private SliderField[] Open(string nameKey, out CameraDrawer opened)
        {
            for (int Index = 0; Index < Tabs.Count; Index++)
            {
                if (Tabs.ButtonAt(Index).TooltipText != Basis.BasisUI.BasisLocalization.Get(nameKey))
                {
                    continue;
                }
                Tabs.ButtonAt(Index).onClick.Invoke();
                _screen.Tick(0.1f);
                foreach (CameraDrawer drawer in _screen.GetComponentsInChildren<CameraDrawer>())
                {
                    if (drawer.IsOpen)
                    {
                        opened = drawer;
                        return drawer.GetComponentsInChildren<SliderField>();
                    }
                }
            }
            throw new AssertionException("No drawer named " + nameKey);
        }

        [Test]
        public void Drawer_ThatThrowsIsRemovedAndTheScreenCarriesOn()
        {
            _screen.Tick(0.1f);
            int before = Tabs.Count;
            Page page = new Page();
            CameraDrawers.Add(page);
            _screen.Tick(0.1f);
            page.Fail = true;
            LogAssert.Expect(LogType.Error, new Regex("broken drawer"));
            _screen.Tick(0.1f);
            _screen.Tick(0.1f);
            Assert.That(Tabs.Count, Is.EqualTo(before));
        }

        [Test]
        public void Mode_ThatIsRemovedOrThrowsHandsBackToAnother()
        {
            Mode mode = new Mode();
            CaptureModes.AddMode(mode);
            Assert.That(_camera.SetCaptureMode(mode), Is.True);
            _screen.Tick(0.1f);

            mode.Fail = true;
            LogAssert.Expect(LogType.Error, new Regex("broken mode"));
            _screen.Tick(0.1f);
            _camera.RefreshCaptureMode();
            _screen.Tick(0.1f);
            Assert.That(_camera.CaptureMode, Is.SameAs(CaptureModes.Photo));
            Assert.That(CaptureModes.Find(mode.Name), Is.Null);
        }

        [Test]
        public void Overlay_SitsUnderTheControls()
        {
            RectTransform overlay = _screen.AddOverlay("Guides");
            Assert.That(overlay.GetSiblingIndex(), Is.LessThan(_screen.transform.Find("Dock").GetSiblingIndex()));
            Assert.That(overlay.GetSiblingIndex(), Is.LessThan(_screen.transform.Find("Left Side").GetSiblingIndex()));
        }
    }
}
