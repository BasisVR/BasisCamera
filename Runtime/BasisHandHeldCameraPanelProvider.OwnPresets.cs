using System.Collections.Generic;
using Basis.Cinematics;
using TMPro;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>The player's own presets on the Presets page: a name and a save button, and below them a row for each.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private const float OwnPresetRemoveWidth = 220f, OwnPresetShareWidth = 180f;

        private PanelSectionToggle _ownPresetSection;
        private PanelElementDescriptor _ownPresetGroup, _ownPresetStatus;
        private PanelTextField _ownPresetName;
        private PanelButton _ownPresetSave;
        private int _ownPresetFirstRow = -1, _ownPresetsSeen;

        private void BuildOwnPresetSection(RectTransform parent)
        {
            _ownPresetSection = PanelSectionToggle.CreateNewEntry(parent);
            _ownPresetGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                _ownPresetSection, parent, BasisLocalization.Get("camera.userMode.title"), false);
            DeferRows(_ownPresetSection, _ownPresetGroup, BuildOwnPresetRows, hasDefaults: false);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(_ownPresetSection, _ownPresetGroup, true, OnSectionExpanded);
        }

        private void BuildOwnPresetRows(RectTransform content)
        {
            _ownPresetName = PanelTextField.CreateNewEntry(content);
            _ownPresetName.Descriptor.SetTitle(BasisLocalization.Get("camera.userMode.name"));
            _ownPresetName.Descriptor.SetTooltip(BasisLocalization.Get("camera.ownPreset.name.tooltip"));
            if (_ownPresetName._inputField != null)
            {
                _ownPresetName._inputField.lineType = TMP_InputField.LineType.SingleLine;
                _ownPresetName._inputField.richText = false;
                _ownPresetName._inputField.characterLimit = BasisCameraOwnPreset.MaxNameLength;
            }
            _ownPresetName.OnValueChanged += _ => RefreshOwnPresetSave();

            RectTransform saveRow = PanelElementDescriptor.BuildActionRow(content, "CameraOwnPresetSaveRow");
            _ownPresetSave = PanelButton.CreateNew(saveRow);
            Basis.Scripts.UI.BasisExactClick.Mark(_ownPresetSave);
            _ownPresetSave.Descriptor.SetTitle(BasisLocalization.Get("camera.userMode.save"));
            _ownPresetSave.Descriptor.SetTooltip(BasisLocalization.Get("camera.userMode.save.tooltip"));
            _ownPresetSave.OnClicked += SaveOwnPreset;

            PanelButton share = PanelButton.CreateNew(saveRow);
            share.Descriptor.SetTitle(BasisLocalization.Get("library.share"));
            share.Descriptor.SetTooltip(BasisLocalization.Get("camera.ownPreset.shareNow.tooltip"));
            share.OnClicked += ShareCurrentSettings;

            _ownPresetStatus = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, content);
            _ownPresetStatus.SetTitle(string.Empty);
            if (_ownPresetStatus.IconBackground != null) _ownPresetStatus.IconBackground.SetActive(false);
            ReleaseControlSlot(_ownPresetStatus);
            _ownPresetStatus.SetActive(false);

            _ownPresetFirstRow = content.childCount;
            BuildOwnPresetList(content);
            RefreshOwnPresetSave();
        }

        private void BuildOwnPresetList(RectTransform content)
        {
            _ownPresetsSeen = BasisCameraOwnPresets.Version;
            IReadOnlyList<BasisCameraOwnPreset> presets = BasisCameraOwnPresets.Presets;
            for (int Index = 0; Index < presets.Count; Index++)
            {
                BasisCameraOwnPreset preset = presets[Index];
                RectTransform row = PanelElementDescriptor.BuildActionRow(content, "CameraOwnPresetRow");
                row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;

                PanelButton load = PanelButton.CreateNew(row);
                ShowAsPlainText(load.Descriptor.TitleLabel);
                load.Descriptor.SetTitle(preset.name);
                load.Descriptor.SetTooltip(BasisLocalization.Get("camera.ownPreset.load.tooltip"));
                load.Descriptor.Layout.flexibleWidth = 1f;
                load.OnClicked += () => LoadOwnPreset(preset);

                PanelButton share = PanelButton.CreateNew(row);
                share.Descriptor.SetTitle(BasisLocalization.Get("library.share"));
                share.Descriptor.SetTooltip(BasisLocalization.Get("camera.ownPreset.share.tooltip"));
                share.Descriptor.Layout.flexibleWidth = 0f;
                share.Descriptor.Layout.preferredWidth = OwnPresetShareWidth;
                share.OnClicked += () => ShareSettings(preset.name, preset.settings, preset.view);

                PanelButton remove = PanelButton.CreateNew(row);
                Basis.Scripts.UI.BasisExactClick.Mark(remove);
                remove.Descriptor.SetTitle(BasisLocalization.Get("library.remove"));
                remove.Descriptor.Layout.flexibleWidth = 0f;
                remove.Descriptor.Layout.preferredWidth = OwnPresetRemoveWidth;
                remove.OnClicked += () => PromptRemoveOwnPreset(preset);
            }
        }

        private static void ShowAsPlainText(TMP_Text label)
        {
            if (label == null) return;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void RebuildOwnPresetList()
        {
            if (_ownPresetGroup == null || _ownPresetFirstRow < 0) return;

            RectTransform content = _ownPresetGroup.ContentParent;
            RemoveRows(content, _ownPresetFirstRow);
            BuildOwnPresetList(content);
            for (int Index = 0; Index < _searches.Count; Index++)
            {
                _searches[Index]?.Invalidate();
            }
            RefreshSearch();
            ForceLayoutRebuild(_ownPresetGroup);
        }

        private void RefreshOwnPresetSave() => SetButtonInteractable(_ownPresetSave, BasisCameraOwnPreset.CleanName(_ownPresetName?.Value) != null);

        private void SaveOwnPreset()
        {
            string name = BasisCameraOwnPreset.CleanName(_ownPresetName?.Value);
            if (_activeCamera == null || _activeCamera.HandHeld == null || name == null) return;

            // What the camera is set to at this press, however long the question stays open.
            string settings = _activeCamera.HandHeld.SettingsAsText();
            BasisCameraOwnPresetView view = _activeCamera.HandHeld.CurrentView();
            BasisCameraOwnPreset former = BasisCameraOwnPresets.Find(name);
            if (former == null)
            {
                StoreOwnPreset(name, settings, view);
                return;
            }

            BasisMainMenu.Instance.OpenDialogue(
                BasisLocalization.Get("camera.ownPreset.replace"),
                BasisLocalization.Get("camera.ownPreset.replace.confirm", InDialogue(former.name)),
                BasisLocalization.Get("camera.ownPreset.replace"),
                BasisLocalization.Get("ui.cancel"),
                confirmed =>
                {
                    if (confirmed) StoreOwnPreset(name, settings, view);
                });
        }

        private void ShareCurrentSettings()
        {
            if (_activeCamera == null || _activeCamera.HandHeld == null) return;

            string name = BasisCameraOwnPreset.CleanName(_ownPresetName?.Value) ?? BasisLocalization.Get("content.share.type.cameraPreset");
            ShareSettings(name, _activeCamera.HandHeld.SettingsAsText(), _activeCamera.HandHeld.CurrentView());
        }

        /// <summary>Placing the orb takes over from here.</summary>
        private void ShareSettings(string name, string settings, BasisCameraOwnPresetView view)
        {
            if (!Basis.Scripts.Networking.BasisNetworkConnection.LocalPlayerIsConnected)
            {
                ShowOwnPresetMessage("camera.ownPreset.error.shareOffline");
                return;
            }
            if (!BasisCameraOwnPresetShare.Share(name, settings, view, out string error)) ShowOwnPresetMessage(error);
        }

        private void StoreOwnPreset(string name, string settings, BasisCameraOwnPresetView view)
        {
            if (!BasisCameraOwnPresets.Store(name, settings, out string error, view))
            {
                ShowOwnPresetMessage(error);
                return;
            }
            if (_ownPresetName != null) _ownPresetName.SetValueWithoutNotify(string.Empty);
            RefreshOwnPresetSave();
            RebuildOwnPresetList();
            ShowOwnPresetMessage("camera.ownPreset.saved");
        }

        private void LoadOwnPreset(BasisCameraOwnPreset preset)
        {
            if (_activeCamera == null || _activeCamera.HandHeld == null) return;

            if (!_activeCamera.HandHeld.ApplyPreset(preset))
            {
                BasisCameraOwnPresets.SetAside(preset);
                RebuildOwnPresetList();
                ShowOwnPresetMessage("camera.ownPreset.error.damaged");
                return;
            }

            ApplyActiveCameraToControls();
            RefreshModeVisuals(force: true);
            ShowOwnPresetMessage("camera.ownPreset.loaded");
        }

        private void PromptRemoveOwnPreset(BasisCameraOwnPreset preset)
        {
            BasisMainMenu.Instance.OpenDialogue(
                BasisLocalization.Get("camera.userMode.remove"),
                BasisLocalization.Get("camera.userMode.remove.confirm", InDialogue(preset.name)),
                BasisLocalization.Get("library.remove"),
                BasisLocalization.Get("ui.cancel"),
                confirmed =>
                {
                    if (!confirmed) return;

                    bool removed = BasisCameraOwnPresets.Remove(preset, out string error);
                    if (removed) RebuildOwnPresetList();
                    ShowOwnPresetMessage(removed ? "camera.userMode.removed" : error);
                }, destructive: true);
        }

        /// <summary>The dialogue reads tags and escapes in its text. In a name they are only characters.</summary>
        public static string InDialogue(string name) =>
            "<noparse>" + name.Replace("</", "<\u200B/").Replace("\\", "\\\u200B") + "</noparse>";

        private void ShowOwnPresetMessage(string key)
        {
            if (_ownPresetStatus == null) return;

            _ownPresetStatus.SetActive(true);
            _ownPresetStatus.SetDescription(BasisLocalization.Get(key));
            ForceLayoutRebuild(_ownPresetGroup);
        }

        private void ClearOwnPresetReferences()
        {
            _ownPresetSection = null;
            _ownPresetGroup = null;
            _ownPresetStatus = null;
            _ownPresetName = null;
            _ownPresetSave = null;
            _ownPresetFirstRow = -1;
        }
    }
}
