using System;
using System.Collections.Generic;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// A button on the left of the camera's screen and the drawer it opens, beside zoom and focus. One
    /// instance is shared by every camera, so keep state on a <see cref="CameraExtension"/>. Register with
    /// <see cref="CameraDrawers.Add"/>.
    /// </summary>
    public abstract class CameraDrawerPage
    {
        public abstract string Name { get; }
        public virtual int Order => 0;
        /// <summary>What the button shows. Called every frame, so hand back strings that are already made.</summary>
        public abstract FocusableButtonState GetState(BasisHandHeldCamera camera);
        /// <summary>Fills the drawer. Called once for each camera.</summary>
        public abstract void Build(CameraDrawerContent content);
        public virtual bool IsAvailable(BasisHandHeldCamera camera) => true;
    }

    /// <summary>The drawers besides zoom, focus and exposure, the camera's own Presets, Colour, Effects and Layers among them. Cameras already open pick up changes on their next frame.</summary>
    [NoAutoStaticsCleanup]
    public static class CameraDrawers
    {
        private static readonly CameraRegistry<CameraDrawerPage> registry = new CameraRegistry<CameraDrawerPage>(item => item.Name, item => item.Order);

        static CameraDrawers()
        {
            registry.Add(new PresetsDrawer());
            registry.Add(new ColourDrawer());
            registry.Add(new EffectsDrawer());
            registry.Add(new LayersDrawer());
        }

        internal static int Version => registry.Version;
        internal static IReadOnlyList<CameraDrawerPage> All => registry.All;

        public static void Add(CameraDrawerPage page) => registry.Add(page);
        public static bool Remove(string name) => registry.Remove(name);
    }

    /// <summary>
    /// The inside of one added drawer. What is added here takes the menu's colours and turns with the camera,
    /// and is only updated while the drawer is open.
    /// </summary>
    public sealed class CameraDrawerContent
    {
        private const int ButtonsPerColumn = 4, WideButtonsPerColumn = 6;
        private const float ColumnGap = 16f;
        private static readonly Vector2 WideButton = new Vector2(236f, 84f);

        private struct Slot
        {
            public SliderField slider;
            public Func<float> value;
            public FocusableButton button;
            public Func<FocusableButtonState> state;
            public Func<bool> canUse;
        }
        private readonly List<Slot> _slots = new List<Slot>();
        private readonly SliderField _sliderPrefab;
        private readonly FocusableButton _buttonPrefab;
        private RectTransform _column;
        private int _inColumn;
        private bool _wideColumn;

        public BasisHandHeldCamera Camera { get; }
        public HandheldCameraScreen Screen { get; }
        /// <summary>Lays its children out from left to right.</summary>
        public RectTransform Root { get; }

        internal CameraDrawerContent(BasisHandHeldCamera camera, HandheldCameraScreen screen, RectTransform root, SliderField sliderPrefab, FocusableButton buttonPrefab)
        {
            Camera = camera;
            Screen = screen;
            Root = root;
            _sliderPrefab = sliderPrefab;
            _buttonPrefab = buttonPrefab;
        }

        /// <param name="label">A localization key, or the text itself.</param>
        /// <param name="step">How far the buttons above and below the slider move it.</param>
        public SliderField AddSlider(string label, float min, float max, float step, Func<float> get, Action<float> set, bool wholeNumbers = false)
        {
            _column = null;
            SliderField field = UnityEngine.Object.Instantiate(_sliderPrefab, Root);
            field.Configure(CameraText.Of(label), min, max, step, wholeNumbers);
            field.Bind(Screen.Sprites);
            field.AddTo(Screen.Theme);
            field.slider.SetValueWithoutNotify(get());
            field.slider.onValueChanged.AddListener(value => set(value));
            _slots.Add(new Slot { slider = field, value = get });
            return field;
        }
        /// <summary>Buttons added one after another stack up in a column.</summary>
        public FocusableButton AddButton(Func<FocusableButtonState> state, Action pressed, Func<bool> canUse = null)
        {
            return AddButton(state, pressed, canUse, false);
        }
        /// <summary>A button with room for a few words, for choices that have names. Give it a label and no picture.</summary>
        public FocusableButton AddWideButton(Func<FocusableButtonState> state, Action pressed, Func<bool> canUse = null)
        {
            FocusableButton button = AddButton(state, pressed, canUse, true);
            button.Widen(WideButton);
            return button;
        }
        private FocusableButton AddButton(Func<FocusableButtonState> state, Action pressed, Func<bool> canUse, bool wide)
        {
            if (_column == null || _inColumn == (wide ? WideButtonsPerColumn : ButtonsPerColumn) || (_inColumn > 0 && wide != _wideColumn))
            {
                AddColumn();
            }
            _wideColumn = wide;
            _inColumn++;
            FocusableButton button = UnityEngine.Object.Instantiate(_buttonPrefab, _column);
            button.onClick.AddListener(() => pressed());
            _slots.Add(new Slot { button = button, state = state, canUse = canUse });
            return button;
        }
        /// <summary>A button that puts the drawer's settings back, and can only be pressed while one of them has moved.</summary>
        public FocusableButton AddReset(Func<bool> changed, Action reset) => AddButton(() => new FocusableButtonState { labelKey = "ui.reset", spriteName = "Action/Reset" }, reset, changed);
        /// <summary>Starts a new column for the buttons that follow.</summary>
        public RectTransform AddColumn()
        {
            GameObject column = new GameObject("Column", typeof(RectTransform), typeof(VerticalLayoutGroup)) { layer = Root.gameObject.layer };
            _column = (RectTransform)column.transform;
            _column.SetParent(Root, false);
            VerticalLayoutGroup group = column.GetComponent<VerticalLayoutGroup>();
            group.spacing = ColumnGap;
            group.childAlignment = TextAnchor.MiddleCenter;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = false;
            _inColumn = 0;
            return _column;
        }
        /// <summary>Anything else. Give it a LayoutElement so that the drawer knows its size.</summary>
        public GameObject AddCustom(GameObject prefab)
        {
            _column = null;
            return UnityEngine.Object.Instantiate(prefab, Root);
        }

        internal void Tick(float deltaTime)
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                Slot slot = _slots[Index];
                if (slot.slider != null)
                {
                    float value = slot.value();
                    slot.slider.slider.SetValueWithoutNotify(value);
                    slot.slider.Show(value);
                    slot.slider.Tick(Screen.Theme, deltaTime);
                }
                else if (slot.button != null)
                {
                    slot.button.ApplyState(slot.state(), Screen.Sprites);
                    slot.button.SetInteractable(slot.canUse == null || slot.canUse());
                    slot.button.Tick(Screen.Theme, deltaTime);
                }
            }
        }
        internal void SetContentRotation(Quaternion rotation)
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                if (_slots[Index].slider != null)
                {
                    _slots[Index].slider.SetContentRotation(rotation);
                }
                else if (_slots[Index].button != null)
                {
                    _slots[Index].button.SetContentRotation(rotation);
                }
            }
        }
        internal void Refresh(bool resetPointer)
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                Slot slot = _slots[Index];
                if (slot.slider != null)
                {
                    slot.slider.Repaint();
                    if (resetPointer)
                    {
                        slot.slider.ResetPointer();
                    }
                }
                else if (slot.button != null)
                {
                    slot.button.Repaint();
                    if (resetPointer)
                    {
                        slot.button.ResetPointer();
                    }
                }
            }
        }
        internal FocusableButton FindHovered()
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                FocusableButton button = _slots[Index].button;
                if (button != null && button.IsHovered && !string.IsNullOrEmpty(button.TooltipText))
                {
                    return button;
                }
            }
            return null;
        }
    }
}
