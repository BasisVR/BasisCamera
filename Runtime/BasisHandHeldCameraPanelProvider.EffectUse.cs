using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>
    /// The same choice as on the camera's Effects drawer, at the top of the sections it belongs to: whether
    /// the camera draws the effect. The overrides below it only have the values the effect is drawn with.
    /// </summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private readonly PanelDropdown[] _effectUseDropdowns = new PanelDropdown[BasisCameraEffects.All.Length];
        private readonly int[] _lastEffectUses = { -1, -1, -1 };
        private int _lastEffectTexts;
        private PanelSectionToggle _reflectionsSection;
        private PanelElementDescriptor _reflectionsGroup;

        private void BuildReflectionsGroup(RectTransform parent)
        {
            _reflectionsSection = PanelSectionToggle.CreateNewEntry(parent);
            _reflectionsGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                _reflectionsSection, parent, BasisLocalization.Get(BasisCameraEffects.ReflectionsKey), false);
            DeferRows(_reflectionsSection, _reflectionsGroup, content => BuildEffectUseRow(content, BasisCameraEffect.Reflections));
        }

        private void BuildEffectUseRow(RectTransform content, BasisCameraEffect effect)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(content);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get(BasisCameraEffects.RowKey));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get(BasisCameraEffects.RowTooltipKey));
            NameEffectUses(dropdown, effect);
            dropdown.OnValueChanged = _ =>
            {
                if (_activeCamera == null)
                {
                    return;
                }
                _activeCamera.SetEffectUse(effect, BasisCameraEffects.Sanitize(dropdown.Index));
                SyncEffectUses();
            };
            _effectUseDropdowns[(int)effect] = dropdown;
            _lastEffectUses[(int)effect] = -1;
        }

        private static void NameEffectUses(PanelDropdown dropdown, BasisCameraEffect effect)
        {
            List<string> labels = new List<string>(BasisCameraEffects.UseOptions.Length);
            for (int Index = 0; Index < BasisCameraEffects.UseOptions.Length; Index++)
            {
                labels.Add(BasisCameraEffects.UseText(effect, (BasisCameraEffectUse)Index));
            }
            dropdown.AssignEntries(new List<string>(BasisCameraEffects.UseOptions), labels);
        }

        private void ForgetEffectUseRows()
        {
            _reflectionsSection = null;
            _reflectionsGroup = null;
            for (int Index = 0; Index < _effectUseDropdowns.Length; Index++)
            {
                _effectUseDropdowns[Index] = null;
                _lastEffectUses[Index] = -1;
            }
        }

        /// <summary>The drawer changes the same choice while the panel is open.</summary>
        private void SyncEffectUses()
        {
            if (_activeCamera == null)
            {
                return;
            }
            bool changed = false, named = _lastEffectTexts != _activeCamera.EffectTexts.Version;
            _lastEffectTexts = _activeCamera.EffectTexts.Version;
            for (int Index = 0; Index < _effectUseDropdowns.Length; Index++)
            {
                BasisCameraEffect effect = BasisCameraEffects.All[Index];
                int use = (int)_activeCamera.EffectUse(effect);
                PanelDropdown dropdown = _effectUseDropdowns[Index];
                if (dropdown == null || (_lastEffectUses[Index] == use && !named))
                {
                    continue;
                }
                if (named)
                {
                    NameEffectUses(dropdown, effect);
                }
                _lastEffectUses[Index] = use;
                changed = true;
                dropdown.SetValueWithoutNotify(BasisCameraEffects.UseOptions[use]);
                bool can = BasisHandHeldCamera.CanDrawEffect(effect);
                dropdown.SetInteractable(can, can ? null : BasisLocalization.Get(BasisCameraEffects.UnavailableKey));
            }
            if (!changed)
            {
                return;
            }
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            RefreshGlobalIlluminationVisibility();
#endif
#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            RefreshRTAOVisibility();
#endif
        }
    }
}
