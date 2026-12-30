using System.Collections.Generic;
using System.Globalization;
using Basis.BasisUI;
using Basis.BasisUI.HandHeldCamera;
using Basis.Cinematics;

namespace Basis.HandheldCameraSystem
{
    /// <summary>The camera's own presets, the looks packages add and the player's own presets, and a button that saves the camera as it is now.</summary>
    internal sealed class PresetsDrawer : CameraDrawerPage
    {
        public override string Name => "Presets";
        public override int Order => 200;
        internal override bool OnTop => true;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.modePreset", spriteName = "Setting/Presets" };
        public override void Build(CameraDrawerContent content) => new PresetControls(content).Build();
    }

    /// <summary>One camera's list of presets, turned over in pages when it is a long one.</summary>
    internal sealed class PresetControls
    {
        private const int Buttons = 12, ModeCheckTicks = 15;
        /// <summary>Custom, the last one, is what a camera arrives at and cannot be picked.</summary>
        private static int BuiltIn => BasisCameraModes.Ordered.Length - 1;

        private readonly CameraDrawerContent _content;
        private readonly BasisHandHeldCamera _camera;
        private readonly string[] _modeNames = CameraEffectTexts.Texts(ModeKeys());
        private readonly List<CameraLook> _looks = new List<CameraLook>();
        private readonly List<string> _lookNames = new List<string>();
        private readonly BasisCameraOwnPreset[] _named = new BasisCameraOwnPreset[Buttons];
        private readonly string[] _names = new string[Buttons];
        private int _looksSeen = -1, _page, _morePage = -1, _morePages, _modeCheck;
        private string _more;
        private BasisCameraOwnPreset _removing;

        public PresetControls(CameraDrawerContent content)
        {
            _content = content;
            _camera = content.Camera;
        }
        public void Build()
        {
            _content.UseRows();
            for (int Index = 0; Index < Buttons; Index++)
            {
                int slot = Index;
                _content.AddWideButton(() => StateOf(slot), () => Press(slot), CanApply, () => IsShown(slot),
                    ControlDefault.Question("camera.userMode.remove", () => AskRemove(slot), "library.remove", Remove));
            }
            string save = CameraText.Of("camera.ownPreset.saveNew");
            _content.StartRow(_content.AddWideButton(() => new FocusableButtonState { label = save }, Save));
        }
        private static string[] ModeKeys()
        {
            string[] keys = new string[BuiltIn];
            for (int Index = 0; Index < keys.Length; Index++)
            {
                keys[Index] = BasisCameraModes.Get(BasisCameraModes.Ordered[Index]).TitleKey;
            }
            return keys;
        }

        private static IReadOnlyList<BasisCameraOwnPreset> Own => BasisCameraOwnPresets.Presets;
        private int Count => BuiltIn + _looks.Count + Own.Count;
        private int PerPage => Count > Buttons ? Buttons - 1 : Buttons;
        private int Pages => (Count + PerPage - 1) / PerPage;
        private bool TurnsPage(int slot) => slot == Buttons - 1 && Pages > 1;
        /// <summary>Which preset a button stands for, or -1.</summary>
        private int EntryAt(int slot)
        {
            _page = UnityEngine.Mathf.Min(_page, Pages - 1);
            int entry = _page * PerPage + slot;
            return slot < PerPage && entry < Count ? entry : -1;
        }
        private bool CanApply() => !_camera.CaptureMode.IsBusy(_camera);
        /// <summary>Asked for every button in turn, the first one first.</summary>
        private bool IsShown(int slot)
        {
            if (slot == 0)
            {
                ReadLooks();
                if (--_modeCheck <= 0)
                {
                    _modeCheck = ModeCheckTicks;
                    _camera.RefreshCameraMode();
                }
            }
            return EntryAt(slot) >= 0 || TurnsPage(slot);
        }
        /// <summary>The camera's own looks each come with a preset, so only the added ones are listed.</summary>
        private void ReadLooks()
        {
            if (_looksSeen == CameraLooks.Version)
            {
                return;
            }
            _looksSeen = CameraLooks.Version;
            _looks.Clear();
            _lookNames.Clear();
            for (int Index = 0; Index < CameraLooks.All.Count; Index++)
            {
                CameraLook look = CameraLooks.All[Index];
                if (!HasPreset(look.Id))
                {
                    _looks.Add(look);
                    _lookNames.Add(CameraText.Of(look.Label));
                }
            }
        }
        private static bool HasPreset(string lookId)
        {
            for (int Index = 0; Index < BuiltIn; Index++)
            {
                if (BasisCameraModePresets.LookOf(BasisCameraModes.Ordered[Index]) == lookId)
                {
                    return true;
                }
            }
            return false;
        }

        private FocusableButtonState StateOf(int slot)
        {
            int entry = EntryAt(slot);
            if (entry < 0)
            {
                return new FocusableButtonState { label = MoreLabel() };
            }
            if (entry < BuiltIn)
            {
                return new FocusableButtonState { label = _modeNames[entry], isFocused = _camera.CameraMode == BasisCameraModes.Ordered[entry] };
            }
            entry -= BuiltIn;
            if (entry < _looks.Count)
            {
                return new FocusableButtonState { label = _lookNames[entry], isFocused = _camera.LookId == _looks[entry].Id && !_camera.IsLookChanged() };
            }
            string name = NameOf(slot, Own[entry - _looks.Count]);
            return new FocusableButtonState { label = name, name = name };
        }
        /// <summary>A name is only characters here, whatever tags it holds.</summary>
        private string NameOf(int slot, BasisCameraOwnPreset preset)
        {
            if (!ReferenceEquals(_named[slot], preset))
            {
                _named[slot] = preset;
                _names[slot] = BasisHandHeldCameraPanelProvider.InDialogue(preset.name);
            }
            return _names[slot];
        }
        private string MoreLabel()
        {
            if (_more == null || _morePage != _page || _morePages != Pages)
            {
                _morePage = _page;
                _morePages = Pages;
                _more = string.Format(CultureInfo.InvariantCulture, CameraText.Of("camera.followWho.more"), _page + 1, _morePages);
            }
            return _more;
        }

        private void Press(int slot)
        {
            int entry = EntryAt(slot);
            if (entry < 0)
            {
                if (TurnsPage(slot))
                {
                    _page = (_page + 1) % Pages;
                }
                return;
            }
            if (!CanApply())
            {
                return;
            }
            string shown = StateOf(slot).label;
            if (entry < BuiltIn)
            {
                _camera.ApplyCameraMode(BasisCameraModes.Ordered[entry]);
            }
            else if (entry < BuiltIn + _looks.Count)
            {
                _camera.SetLook(_looks[entry - BuiltIn].Id);
            }
            else
            {
                BasisCameraOwnPreset preset = Own[entry - BuiltIn - _looks.Count];
                if (!_camera.HandHeld.ApplyPreset(preset))
                {
                    BasisCameraOwnPresets.SetAside(preset);
                    shown = CameraText.Of("camera.ownPreset.error.damaged");
                }
            }
            _content.Screen.ShowMessage(shown);
        }
        /// <summary>The name of the player's own preset on a button, or null on any other.</summary>
        private string AskRemove(int slot)
        {
            int own = EntryAt(slot) - BuiltIn - _looks.Count;
            _removing = own >= 0 ? Own[own] : null;
            return _removing != null ? NameOf(slot, _removing) : null;
        }
        private void Remove()
        {
            bool removed = BasisCameraOwnPresets.Remove(_removing, out string error);
            _content.Screen.ShowMessage(CameraText.Of(removed ? "camera.userMode.removed" : error));
        }
        /// <summary>Asks for a name. Left empty it is the first number that is free.</summary>
        private void Save()
        {
            string suggested;
            int number = 1;
            do
            {
                suggested = string.Format(CultureInfo.InvariantCulture, CameraText.Of("camera.ownPreset.numbered"), number++);
            }
            while (BasisCameraOwnPresets.Find(suggested) != null);

            // What the camera is set to at this press, however long the typing takes.
            string settings = _camera.HandHeld.SettingsAsText();
            BasisCameraOwnPresetView view = _camera.HandHeld.CurrentView();
            bool opensMenu = !BasisMainMenu.Instance;
            if (!BasisMenuVirtualKeyboardPanel.OpenOwnTextRequest(this, CameraText.Of("camera.userMode.name"), suggested, BasisCameraOwnPreset.MaxNameLength,
                typed => SaveAs(BasisCameraOwnPreset.CleanName(typed) ?? suggested, settings, view, opensMenu)))
            {
                Store(suggested, settings, view);
            }
        }
        private void SaveAs(string name, string settings, BasisCameraOwnPresetView view, bool closesMenu)
        {
            BasisCameraOwnPreset former = BasisCameraOwnPresets.Find(name);
            if (former == null || !BasisMainMenu.Instance)
            {
                Store(name, settings, view);
                if (closesMenu)
                {
                    BasisMainMenu.Close();
                }
                return;
            }
            BasisMainMenu.Instance.OpenDialogue(
                BasisLocalization.Get("camera.ownPreset.replace"),
                BasisLocalization.Get("camera.ownPreset.replace.confirm", BasisHandHeldCameraPanelProvider.InDialogue(former.name)),
                BasisLocalization.Get("camera.ownPreset.replace"),
                BasisLocalization.Get("ui.cancel"),
                confirmed =>
                {
                    if (confirmed)
                    {
                        Store(name, settings, view);
                    }
                    if (closesMenu)
                    {
                        BasisMainMenu.Close();
                    }
                });
        }
        private void Store(string name, string settings, BasisCameraOwnPresetView view)
        {
            bool stored = BasisCameraOwnPresets.Store(name, settings, out string error, view);
            // The camera can have been put away while the name was typed.
            if (_content.Screen == null)
            {
                return;
            }
            if (!stored)
            {
                _content.Screen.ShowMessage(CameraText.Of(error));
                return;
            }
            for (int Index = 0; Index < Own.Count; Index++)
            {
                if (Own[Index].name == name)
                {
                    _page = (BuiltIn + _looks.Count + Index) / PerPage;
                }
            }
            _content.Screen.ShowMessage(string.Format(CultureInfo.InvariantCulture, CameraText.Of("camera.ownPreset.savedAs"), BasisHandHeldCameraPanelProvider.InDialogue(name)));
        }
    }
}
