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
        /// <summary>Its tab stands above the zoom one.</summary>
        internal virtual bool OnTop => false;
    }

    /// <summary>The drawers besides zoom, focus and exposure, the camera's own Effects, Video, Layers, Position, Rotation, Who and Fly Speed among them. Cameras already open pick up changes on their next frame.</summary>
    [NoAutoStaticsCleanup]
    public static class CameraDrawers
    {
        private static readonly CameraRegistry<CameraDrawerPage> registry = new CameraRegistry<CameraDrawerPage>(item => item.Name, item => item.Order);

        static CameraDrawers()
        {
            registry.Add(new EffectsDrawer());
            registry.Add(new VideoDrawer());
            registry.Add(new LayersDrawer());
            registry.Add(new PositionDrawer());
            registry.Add(new RotationDrawer());
            registry.Add(new WhoDrawer());
            registry.Add(new FlySpeedDrawer());
            registry.Add(new PresetsDrawer());
        }

        internal static int Version => registry.Version;
        internal static IReadOnlyList<CameraDrawerPage> All => registry.All;

        public static void Add(CameraDrawerPage page) => registry.Add(page);
        public static bool Remove(string name) => registry.Remove(name);
        /// <summary>For when the looks or effects have changed. A drawer another package put in its place stays.</summary>
        internal static void RebuildEffects()
        {
            for (int Index = 0; Index < registry.All.Count; Index++)
            {
                if (registry.All[Index] is EffectsDrawer)
                {
                    registry.Add(new EffectsDrawer());
                    return;
                }
            }
        }
    }

    /// <summary>
    /// The inside of one added drawer. What is added here takes the menu's colours and turns with the camera,
    /// and is only updated while the drawer is open.
    /// </summary>
    public sealed class CameraDrawerContent
    {
        internal const int ButtonsPerColumn = 4, WideButtonsPerColumn = 6;
        /// <summary>What a list shows at once. A longer one turns over in pages.</summary>
        private const int ListButtons = 14;
        private const string MoreKey = "camera.followWho.more";
        private static readonly Vector2 WideButton = new Vector2(CameraDrawerLayout.WideWidth, CameraDrawerLayout.WideHeight);

        private struct Slot
        {
            public SliderField slider;
            public Func<float> value;
            public FocusableButton button;
            public Func<FocusableButtonState> state;
            public Func<bool> canUse;
            public Func<bool> shown;
            public Choice choice;
            /// <summary>One of the names of whichever list is open.</summary>
            public bool isOption;
        }
        /// <summary>A button with a list to choose from.</summary>
        private sealed class Choice
        {
            public string title;
            public Func<int> count, now;
            public Func<int, string> nameOf, missing;
            public Action<int> pick;
            public Action opening;
            public ControlDefault standard;
            private string _named, _label;

            public string Label()
            {
                string name = nameOf(now());
                if (_label == null || !ReferenceEquals(name, _named))
                {
                    _named = name;
                    _label = "<alpha=#A0>" + title + "\n<alpha=#FF>" + name;
                }
                return _label;
            }
        }
        private readonly List<FocusableButton> _options = new List<FocusableButton>();
        private Choice _open;
        private int _listPage, _namedPage = -1, _namedPages;
        private string _more;
        private bool _rows;
        private readonly List<Slot> _slots = new List<Slot>();
        private readonly CameraDrawerParts _parts;
        private readonly SliderField _sliderPrefab;
        private readonly FocusableButton _buttonPrefab;
        private RectTransform _column;
        private int _inColumn;
        private bool _wideColumn;

        public BasisHandHeldCamera Camera { get; }
        public HandheldCameraScreen Screen { get; }
        /// <summary>Holds the columns and sliders. Add to it with the methods here, which find a place for what they add.</summary>
        public RectTransform Root { get; }

        internal CameraDrawerContent(BasisHandHeldCamera camera, HandheldCameraScreen screen, CameraDrawerParts parts, RectTransform root, SliderField sliderPrefab, FocusableButton buttonPrefab)
        {
            Camera = camera;
            Screen = screen;
            Root = root;
            _parts = parts;
            _sliderPrefab = sliderPrefab;
            _buttonPrefab = buttonPrefab;
        }

        /// <param name="label">A localization key, or the text itself.</param>
        /// <param name="step">How far the buttons above and below the slider move it.</param>
        /// <param name="shown">For a slider that only some settings use: false takes it off the drawer.</param>
        /// <param name="standard">Its default, in the slider's own units, or null while it has none. A click of the thumbstick or the middle mouse button on the slider offers to go back to it.</param>
        public SliderField AddSlider(string label, float min, float max, float step, Func<float> get, Action<float> set, bool wholeNumbers = false, Func<bool> shown = null, Func<float?> standard = null)
        {
            _column = null;
            SliderField field = UnityEngine.Object.Instantiate(_sliderPrefab, Root);
            field.name = label;
            field.Configure(CameraText.Of(label), min, max, step, wholeNumbers);
            field.Bind(Screen.Sprites);
            field.AddTo(Screen.Theme);
            field.slider.SetValueWithoutNotify(get());
            field.slider.onValueChanged.AddListener(value => set(value));
            field.Source = get;
            field.CanMove = shown;
            field.SetDefault(label, standard ?? NoDefault);
            field.gameObject.SetActive(shown == null || shown());
            _parts.NextGroup();
            _parts.Add(field);
            _slots.Add(new Slot { slider = field, value = get, shown = shown });
            return field;
        }
        private static readonly Func<float?> NoDefault = () => null;
        /// <summary>Buttons added one after another stack up in a column.</summary>
        /// <param name="shown">For lists that change: false takes the button off the drawer.</param>
        /// <param name="standard">What a click of the thumbstick or the middle mouse button on it offers to go back to. The buttons of one choice share one.</param>
        public FocusableButton AddButton(Func<FocusableButtonState> state, Action pressed, Func<bool> canUse = null, Func<bool> shown = null, ControlDefault standard = null)
        {
            FocusableButton button = AddButton(state, pressed, canUse, shown, CameraDrawerLayout.Kind.Small);
            ResetTarget.Set(button, standard);
            return button;
        }
        /// <summary>A button with room for a few words, for choices that have names. Give it a label and no picture.</summary>
        /// <param name="shown">For lists that change: false takes the button off the drawer.</param>
        /// <param name="standard">See <see cref="AddButton(Func{FocusableButtonState}, Action, Func{bool}, Func{bool}, ControlDefault)"/>.</param>
        public FocusableButton AddWideButton(Func<FocusableButtonState> state, Action pressed, Func<bool> canUse = null, Func<bool> shown = null, ControlDefault standard = null)
        {
            FocusableButton button = AddButton(state, pressed, canUse, shown, CameraDrawerLayout.Kind.Wide);
            button.Widen(WideButton);
            ResetTarget.Set(button, standard);
            return button;
        }
        /// <summary>A choice whose options all show, under a caption. The options after it belong to it.</summary>
        /// <param name="label">A localization key, or the text itself.</param>
        internal void AddCaption(string label)
        {
            _column = null;
            TMP_Text caption = Screen.MakeText("Caption", Root);
            caption.fontSize = CaptionSize;
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            caption.text = CameraText.Of(label);
            Vector2 size = new Vector2(Mathf.Min(caption.preferredWidth + 2f, CameraDrawerLayout.TableWidth), CameraDrawerLayout.CaptionHeight);
            LayoutElement layout = caption.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = size.x;
            layout.minHeight = layout.preferredHeight = size.y;
            Screen.Theme.Add(caption);
            _parts.NextGroup();
            _parts.Add(caption.rectTransform, CameraDrawerLayout.Kind.Caption);
        }
        private const float CaptionSize = 24f;
        /// <summary>One option of the choice named by the caption before it.</summary>
        /// <param name="columns">How many stand in a full row.</param>
        internal FocusableButton AddOption(int columns, Func<FocusableButtonState> state, Action pressed, Func<bool> canUse = null, Func<bool> shown = null, ControlDefault standard = null)
        {
            if (_column == null)
            {
                AddColumn();
            }
            FocusableButton button = UnityEngine.Object.Instantiate(_buttonPrefab, _column);
            button.name = "Option " + _slots.Count;
            button.onClick.AddListener(() => pressed());
            button.Widen(new Vector2(CameraDrawerLayout.TableWidth / columns, CameraDrawerLayout.OptionHeight));
            ResetTarget.Set(button, standard);
            _parts.Add(button, CameraDrawerLayout.Kind.Option, columns: columns);
            _slots.Add(new Slot { button = button, state = state, canUse = canUse, shown = shown });
            return button;
        }
        /// <summary>From here on wide buttons fill rows, for a drawer whose buttons come and go.</summary>
        public void UseRows() => _rows = true;
        /// <summary>Puts a wide button at the start of a row, whichever of the ones before it are shown.</summary>
        internal void StartRow(FocusableButton button) => _parts.SetNewRow(button, true);
        internal void PutBeside(FocusableButton button) => _parts.SetBeside(button);
        /// <summary>A button that shows what is chosen and opens a list of everything there is. While the list is open it takes the place of the rest of the drawer.</summary>
        /// <param name="label">A localization key, or the text itself.</param>
        /// <param name="nameOf">The name of a choice. Called every frame, so hand back strings that are already made. Also asked about whatever <paramref name="now"/> gives.</param>
        /// <param name="missing">Why a choice cannot be taken now, or null where it can.</param>
        /// <param name="standard">See <see cref="AddButton(Func{FocusableButtonState}, Action, Func{bool}, Func{bool}, ControlDefault)"/>.</param>
        /// <param name="opening">Called before the list is shown, for one that has to be gathered.</param>
        public FocusableButton AddChoice(string label, Func<int> count, Func<int, string> nameOf, Func<int> now, Action<int> pick, Func<bool> shown = null, Func<int?> standard = null, Func<int, string> missing = null, Action opening = null)
        {
            Choice choice = new Choice { title = CameraText.Of(label), count = count, nameOf = nameOf, now = now, pick = pick, missing = missing, opening = opening };
            if (standard != null)
            {
                choice.standard = new ControlDefault(label, () => nameOf(now()), () => standard() is int usual ? nameOf(usual) : null, () =>
                {
                    if (standard() is int usual)
                    {
                        pick(usual);
                    }
                });
            }
            FocusableButton button = AddWideButton(() => new FocusableButtonState { label = choice.Label() }, () => Toggle(choice), null, shown, choice.standard);
            button.ShowArrow(false);
            Slot slot = _slots[_slots.Count - 1];
            slot.choice = choice;
            _slots[_slots.Count - 1] = slot;
            return button;
        }
        private void Toggle(Choice choice)
        {
            if (_open == choice)
            {
                CloseList();
                return;
            }
            choice.opening?.Invoke();
            while (_options.Count < Mathf.Min(choice.count(), ListButtons))
            {
                int at = _options.Count;
                FocusableButton option = AddWideButton(() => StateOf(at), () => Pick(at), () => MissingOf(at) == null, () => _open != null && (OptionAt(at) >= 0 || TurnsPage(at)));
                _parts.SetNewRow(option, at == 0);
                Screen.Adopt(option);
                Slot slot = _slots[_slots.Count - 1];
                slot.isOption = true;
                _slots[_slots.Count - 1] = slot;
                _options.Add(option);
            }
            _open = choice;
            int now = choice.now();
            _listPage = now > 0 ? now / PerPage : 0;
            for (int Index = 0; Index < _options.Count; Index++)
            {
                ResetTarget.Set(_options[Index], choice.standard);
            }
        }
        internal bool IsListOpen => _open != null;
        internal void CloseList() => _open = null;

        private int PerPage => _open.count() > ListButtons ? ListButtons - 1 : ListButtons;
        private int Pages => Mathf.Max(1, (_open.count() + PerPage - 1) / PerPage);
        private bool TurnsPage(int at) => at == ListButtons - 1 && Pages > 1;
        /// <summary>Which choice a button of the list stands for, or -1.</summary>
        private int OptionAt(int at)
        {
            _listPage = Mathf.Min(_listPage, Pages - 1);
            int option = _listPage * PerPage + at;
            return at < PerPage && option < _open.count() ? option : -1;
        }
        private string MissingOf(int at)
        {
            int option = _open?.missing != null ? OptionAt(at) : -1;
            return option >= 0 ? _open.missing(option) : null;
        }
        private FocusableButtonState StateOf(int at)
        {
            if (_open == null)
            {
                return default;
            }
            int option = OptionAt(at);
            if (option >= 0)
            {
                return new FocusableButtonState { label = _open.nameOf(option), name = MissingOf(at), isFocused = _open.now() == option };
            }
            if (_more == null || _namedPage != _listPage || _namedPages != Pages)
            {
                _namedPage = _listPage;
                _namedPages = Pages;
                _more = string.Format(System.Globalization.CultureInfo.InvariantCulture, CameraText.Of(MoreKey), _listPage + 1, Pages);
            }
            return new FocusableButtonState { label = _more };
        }
        private void Pick(int at)
        {
            if (_open == null)
            {
                return;
            }
            int option = OptionAt(at);
            if (option < 0)
            {
                _listPage = (_listPage + 1) % Pages;
                return;
            }
            Choice choice = _open;
            CloseList();
            choice.pick(option);
            Screen.ShowMessage(choice.nameOf(option));
        }

        private FocusableButton AddButton(Func<FocusableButtonState> state, Action pressed, Func<bool> canUse, Func<bool> shown, CameraDrawerLayout.Kind kind)
        {
            // A reset ends the list before it.
            bool wide = kind == CameraDrawerLayout.Kind.Wide || (kind == CameraDrawerLayout.Kind.Reset && _wideColumn);
            if (_column == null || _inColumn == (wide ? WideButtonsPerColumn : ButtonsPerColumn) || (_inColumn > 0 && wide != _wideColumn))
            {
                AddColumn();
            }
            _wideColumn = wide;
            _inColumn++;
            FocusableButton button = UnityEngine.Object.Instantiate(_buttonPrefab, _column);
            button.onClick.AddListener(() => pressed());
            _parts.Add(button, kind, _rows && kind == CameraDrawerLayout.Kind.Wide);
            _slots.Add(new Slot { button = button, state = state, canUse = canUse, shown = shown });
            return button;
        }
        /// <summary>A button that puts the drawer's settings back, and can only be pressed while one of them has moved.</summary>
        /// <param name="shown">See <see cref="AddSlider"/>.</param>
        public FocusableButton AddReset(Func<bool> changed, Action reset, Func<bool> shown = null) => AddButton(() => new FocusableButtonState { labelKey = "ui.reset", spriteName = "Action/Reset" }, reset, changed, shown, CameraDrawerLayout.Kind.Reset);
        /// <summary>Starts a new column for the buttons that follow.</summary>
        public RectTransform AddColumn()
        {
            GameObject column = new GameObject("Column", typeof(RectTransform)) { layer = Root.gameObject.layer };
            _column = (RectTransform)column.transform;
            _column.SetParent(Root, false);
            _parts.AddColumn(_column);
            _inColumn = 0;
            _wideColumn = false;
            return _column;
        }
        /// <summary>Anything else. Give it a LayoutElement so that the drawer knows its size.</summary>
        public GameObject AddCustom(GameObject prefab)
        {
            _column = null;
            GameObject part = UnityEngine.Object.Instantiate(prefab, Root);
            _parts.NextGroup();
            _parts.Add((RectTransform)part.transform, CameraDrawerLayout.Kind.Other);
            return part;
        }

        internal void Tick(float deltaTime)
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                Slot slot = _slots[Index];
                if (slot.slider != null)
                {
                    if (slot.shown != null || _open != null || !slot.slider.gameObject.activeSelf)
                    {
                        bool shown = _open == null && (slot.shown == null || slot.shown());
                        if (slot.slider.gameObject.activeSelf != shown)
                        {
                            slot.slider.gameObject.SetActive(shown);
                        }
                        if (!shown)
                        {
                            continue;
                        }
                    }
                    float value = slot.value();
                    slot.slider.slider.SetValueWithoutNotify(value);
                    slot.slider.Show(value);
                    slot.slider.Tick(Screen.Theme, deltaTime);
                }
                else if (slot.button != null)
                {
                    bool hiddenByList = _open != null && !slot.isOption && slot.choice != _open;
                    if (!Show(slot.button, !hiddenByList && (slot.shown == null || slot.shown())))
                    {
                        continue;
                    }
                    if (slot.choice != null)
                    {
                        slot.button.ShowArrow(slot.choice == _open);
                    }
                    slot.button.ApplyState(slot.state(), Screen.Sprites);
                    slot.button.SetInteractable(slot.canUse == null || slot.canUse());
                    slot.button.Tick(Screen.Theme, deltaTime);
                }
            }
            _parts.Place();
        }
        private static bool Show(FocusableButton button, bool shown)
        {
            if (button.gameObject.activeSelf != shown)
            {
                button.gameObject.SetActive(shown);
            }
            return shown;
        }
        internal bool IsHoldingSlider()
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                if (_slots[Index].slider != null && _slots[Index].slider.IsHeld)
                {
                    return true;
                }
            }
            return false;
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
        /// <summary>The slider whose field holds a point of the screen.</summary>
        internal SliderField FieldAt(Vector3 at)
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                if (_slots[Index].slider != null && HandheldCameraScreen.Holds(_slots[Index].slider, at))
                {
                    return _slots[Index].slider;
                }
            }
            return null;
        }
        internal FocusableButton FindHovered()
        {
            for (int Index = 0; Index < _slots.Count; Index++)
            {
                FocusableButton button = _slots[Index].button;
                if (button != null && button.isActiveAndEnabled && button.IsHovered && !string.IsNullOrEmpty(button.TooltipText))
                {
                    return button;
                }
            }
            return null;
        }
    }
}
