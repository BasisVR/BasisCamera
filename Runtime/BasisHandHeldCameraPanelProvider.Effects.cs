using System.Collections.Generic;
using Basis.HandheldCameraSystem;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>
    /// The look and what goes with it, as on the camera's Effects drawer. The single effects have sections of their own further down, with everything
    /// that shapes them; this has what those do not: the look, its strength, the print, and the effects of other packages.
    /// </summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private const string CustomLookEntry = "custom";
        /// <summary>Ticks without a move of the look's strength before the other rows are read again.</summary>
        private const int LookSettleTicks = 10;

        private PanelSectionToggle _effectsSection;
        private PanelElementDescriptor _effectsGroup;
        private PanelDropdown _behaviourDropdown, _lookDropdown, _stampDropdown, _borderDropdown, _fogUseDropdown, _motionBlurUseDropdown;
        private PanelSlider _lookStrengthSlider;
        private readonly List<(CameraEffect Effect, PanelSlider Slider, PanelDropdown Dropdown)> _addedEffectRows = new List<(CameraEffect, PanelSlider, PanelDropdown)>();
        private readonly List<float> _lastAddedEffects = new List<float>();
        private readonly List<string> _lookEntries = new List<string>(), _lookLabels = new List<string>();
        private CameraEffectTexts.Looks _looks;
        private int _lastLook = -1, _lastBehaviour = -1, _lastStamp = -1, _lastBorder = -1, _lastFogUse = -1, _lookMovesSeen, _lookSettle;
        private float _lastLookStrength = float.NaN, _lastMotionBlur = float.NaN;

        private void BuildBehaviourRow(RectTransform content)
        {
            _behaviourDropdown = BuildChoiceRow(content, CameraEffectTexts.BehaviourKey, CameraEffectTexts.BehaviourKeys, at =>
            {
                _activeCamera.SetBehaviour((BasisCameraBodyKind)at);
                ApplyActiveCameraToControls();
            });
            _behaviourDropdown.SetResetDefault(CameraEffectTexts.BehaviourKeys[0]);
        }

        private void BuildEffectsSection(RectTransform parent)
        {
            _effectsSection = PanelSectionToggle.CreateNewEntry(parent);
            _effectsGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(_effectsSection, parent, BasisLocalization.Get(CameraEffectTexts.TitleKey), false);
            DeferRows(_effectsSection, _effectsGroup, BuildEffectsRows);
        }

        private void BuildEffectsRows(RectTransform content)
        {
            _looks = new CameraEffectTexts.Looks();
            _lookDropdown = PanelDropdown.CreateNewEntry(content);
            _lookDropdown.Descriptor.SetTitle(BasisLocalization.Get(CameraEffectTexts.LookKey));
            _lookDropdown.Descriptor.SetTooltip(BasisLocalization.Get(CameraEffectTexts.LookKey + ".description"));
            NameLooks(0);
            _lookDropdown.OnValueChanged = _ => OnLookPicked();

            _lookStrengthSlider = PanelSlider.CreateNew(content);
            _lookStrengthSlider.SetSliderSettings(PanelSlider.SliderSettings.Percentage(BasisLocalization.Get(CameraEffectTexts.StrengthKey)));
            _lookStrengthSlider.Descriptor.SetTooltip(BasisLocalization.Get(CameraEffectTexts.StrengthKey + ".description"));
            _lookStrengthSlider.OnValueChanged = v => _activeCamera?.SetLookStrength(v / 100f);

            _stampDropdown = BuildChoiceRow(content, CameraEffectTexts.StampKey, CameraEffectTexts.StampKeys, at => _activeCamera.SetPhotoStamp((BasisCameraStamp)at));
            _borderDropdown = BuildChoiceRow(content, CameraEffectTexts.BorderKey, CameraEffectTexts.BorderKeys, at => _activeCamera.SetPhotoBorder((BasisCameraPrintBorder)at));

            _addedEffectRows.Clear();
            _lastAddedEffects.Clear();
            for (int Index = 0; Index < CameraEffects.All.Count; Index++)
            {
                BuildAddedEffectRow(content, CameraEffects.All[Index]);
            }
            ForgetShownEffects();
        }

        private PanelDropdown BuildChoiceRow(RectTransform content, string key, IReadOnlyList<string> optionKeys, System.Action<int> pick)
        {
            PanelDropdown dropdown = BuildTitledChoiceRow(content, BasisLocalization.Get(key), optionKeys, pick);
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get(key + ".description"));
            return dropdown;
        }

        private PanelDropdown BuildTitledChoiceRow(RectTransform content, string title, IReadOnlyList<string> optionKeys, System.Action<int> pick)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(content);
            dropdown.Descriptor.SetTitle(title);
            dropdown.AssignEntries(new List<string>(optionKeys), new List<string>(CameraEffectTexts.Texts(optionKeys)));
            dropdown.OnValueChanged = _ =>
            {
                if (_activeCamera != null && dropdown.Index >= 0)
                {
                    pick(dropdown.Index);
                }
            };
            return dropdown;
        }

        private void BuildAddedEffectRow(RectTransform content, CameraEffect effect)
        {
            string title = CameraText.Of(effect.Label);
            if (effect.Options != null)
            {
                PanelDropdown dropdown = BuildTitledChoiceRow(content, title, effect.Options, at => _activeCamera.SetEffect(effect, at));
                _addedEffectRows.Add((effect, null, dropdown));
            }
            else
            {
                PanelSlider slider = PanelSlider.CreateNew(content);
                bool whole = effect.Step >= 1f && effect.Step == (int)effect.Step;
                slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(title, effect.Min, effect.Max, whole, whole ? 0 : 2, ValueDisplayMode.Raw));
                slider.OnValueChanged = v => _activeCamera?.SetEffect(effect, v);
                _addedEffectRows.Add((effect, slider, null));
            }
            _lastAddedEffects.Add(float.NaN);
        }

        /// <summary>The camera's look goes by its own name while it is as it comes, and by the same name with a mark after something in it was changed.</summary>
        private void NameLooks(int shown)
        {
            _lookEntries.Clear();
            _lookLabels.Clear();
            for (int Index = 0; Index < _looks.Count; Index++)
            {
                _lookEntries.Add(Index == 0 ? CameraEffectTexts.NoneKey : _looks.IdOf(Index));
                _lookLabels.Add(_looks.NameOf(Index > 0 && shown == Index + _looks.Count ? shown : Index));
            }
            if (shown == _looks.Count)
            {
                _lookEntries.Add(CustomLookEntry);
                _lookLabels.Add(_looks.NameOf(shown));
            }
            _lookDropdown.AssignEntries(new List<string>(_lookEntries), new List<string>(_lookLabels));
            _lookDropdown.SetResetDefault(CameraEffectTexts.NoneKey);
        }

        private void OnLookPicked()
        {
            if (_activeCamera == null || _lookDropdown == null)
            {
                return;
            }
            int index = _lookDropdown.Index;
            if (index < 0 || index >= _looks.Count)
            {
                _lastLook = -1;
                return;
            }
            _activeCamera.SetLook(_looks.IdOf(index));
            ApplyActiveCameraToControls();
        }

        private void AssignEffectsResetDefaults()
        {
            _lookStrengthSlider?.SetResetDefault(100f);
            _stampDropdown?.SetResetDefault(CameraEffectTexts.StampKeys[0]);
            _borderDropdown?.SetResetDefault(CameraEffectTexts.BorderKeys[0]);
            _fogUseDropdown?.SetResetDefault(BasisHandHeldCamera.FogKeys[0]);
            _motionBlurUseDropdown?.SetResetDefault(BasisHandHeldCamera.OffOnKeys[0]);
            for (int Index = 0; Index < _addedEffectRows.Count; Index++)
            {
                (CameraEffect effect, PanelSlider slider, PanelDropdown dropdown) = _addedEffectRows[Index];
                slider?.SetResetDefault(effect.Default);
                dropdown?.SetResetDefault(effect.Options[(int)effect.Default]);
            }
        }

        /// <summary>The camera's drawer changes the same choices while the panel is open.</summary>
        private void SyncEffectsRows()
        {
            if (_activeCamera == null)
            {
                return;
            }
            SyncChoice(_behaviourDropdown, (int)_activeCamera.Body, ref _lastBehaviour, CameraEffectTexts.BehaviourKeys);
            if (_lastFogUse != (_activeCamera.FogOff ? 1 : 0))
            {
                SyncChoice(_fogUseDropdown, _activeCamera.FogOff ? 1 : 0, ref _lastFogUse, BasisHandHeldCamera.FogKeys);
                _lastFogUse = _activeCamera.FogOff ? 1 : 0;
                SyncOwnFog();
            }
            if (_lastMotionBlur != _activeCamera.MotionBlurAmount)
            {
                SyncMotionBlur();
                RefreshMotionBlurVisibility();
            }
            if (_lookMovesSeen != _activeCamera.LookMoves)
            {
                _lookMovesSeen = _activeCamera.LookMoves;
                _lookSettle = LookSettleTicks;
            }
            else if (_lookSettle > 0 && --_lookSettle == 0)
            {
                ApplyActiveCameraToControls();
            }
            if (_lookDropdown == null || !_lookDropdown.gameObject.activeInHierarchy)
            {
                return;
            }
            SyncLookName();
            SyncSlider(_lookStrengthSlider, _activeCamera.LookStrength * 100f, ref _lastLookStrength);
            SyncChoice(_stampDropdown, (int)_activeCamera.PhotoStamp, ref _lastStamp, CameraEffectTexts.StampKeys);
            SyncChoice(_borderDropdown, (int)_activeCamera.PhotoBorder, ref _lastBorder, CameraEffectTexts.BorderKeys);
            for (int Index = 0; Index < _addedEffectRows.Count; Index++)
            {
                (CameraEffect effect, PanelSlider slider, PanelDropdown dropdown) = _addedEffectRows[Index];
                float value = _activeCamera.EffectValue(effect);
                if (_lastAddedEffects[Index] == value)
                {
                    continue;
                }
                _lastAddedEffects[Index] = value;
                slider?.SetValueWithoutNotify(value);
                dropdown?.SetValueWithoutNotify(effect.Options == null ? string.Empty : effect.Options[(int)value]);
            }
        }
        private void SyncLookName()
        {
            int look = _looks.IndexOf(_activeCamera);
            if (_lastLook == look || (_lookDropdown.DropdownComponent != null && _lookDropdown.DropdownComponent.IsExpanded))
            {
                return;
            }
            _lastLook = look;
            NameLooks(look);
            int entry = look == _looks.Count ? _looks.Count : look % _looks.Count;
            _lookDropdown.SetValueWithoutNotify(_lookEntries[entry]);
            bool hasLook = _activeCamera.HasLook;
            if (_lookStrengthSlider != null && _lookStrengthSlider.gameObject.activeSelf != hasLook)
            {
                _lookStrengthSlider.gameObject.SetActive(hasLook);
                RebuildEffectsLayout();
            }
        }
        private void BuildMotionBlurUseRow(RectTransform content)
        {
            _motionBlurUseDropdown = BuildTitledChoiceRow(content, BasisLocalization.Get(BasisCameraEffects.RowKey), BasisHandHeldCamera.OffOnKeys, at =>
            {
                _activeCamera.SetMotionBlur(at == 1);
                SyncMotionBlur();
                RefreshMotionBlurVisibility();
            });
            _motionBlurUseDropdown.Descriptor.SetTooltip(BasisLocalization.Get("camera.motionBlur.description"));
        }
        /// <summary>While it is off the amount is not shown and stands at where it starts, so that nothing counts as changed.</summary>
        private void SyncMotionBlur()
        {
            _lastMotionBlur = _activeCamera.MotionBlurAmount;
            _motionBlurUseDropdown?.SetValueWithoutNotify(BasisHandHeldCamera.OffOnKeys[_activeCamera.HasMotionBlur ? 1 : 0]);
            _motionBlurSlider?.SetValueWithoutNotify(_activeCamera.HasMotionBlur ? _lastMotionBlur : _activeCamera.MotionBlurStandard);
        }

        private void BuildFogGroup(RectTransform parent)
        {
            _fogSection = PanelSectionToggle.CreateNewEntry(parent);
            _fogGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(_fogSection, parent, BasisLocalization.Get(BasisHandHeldCamera.FogKey), false);
            DeferRows(_fogSection, _fogGroup, BuildFogRows);
        }
        private void BuildFogRows(RectTransform content)
        {
            _lastFogUse = -1;
            _fogUseDropdown = BuildTitledChoiceRow(content, BasisLocalization.Get(BasisCameraEffects.RowKey), BasisHandHeldCamera.FogKeys, at => _activeCamera.SetFogOff(at == 1));
            _fogUseDropdown.Descriptor.SetTooltip(BasisLocalization.Get(BasisHandHeldCamera.FogKey + ".description"));
#if Basis_VOLUMETRIC_SUPPORTED
            BuildOwnFogRows(content);
#endif
        }

        /// <summary>The section with a fog of the camera's own: off while the camera has none at all, and switching it on brings fog back.</summary>
        private void SyncOwnFog()
        {
#if Basis_VOLUMETRIC_SUPPORTED
            _fogOverrideToggle?.SetValueWithoutNotify(HasOwnFog);
            RefreshVolumetricFogVisibility();
#endif
        }
        private bool HasOwnFog => _activeCamera != null && _activeCamera.OverrideVolumetricFog && !_activeCamera.FogOff;

        private static void SyncChoice(PanelDropdown dropdown, int value, ref int last, string[] keys)
        {
            if (dropdown == null || last == value)
            {
                return;
            }
            last = value;
            dropdown.SetValueWithoutNotify(keys[value]);
        }
        private void RebuildEffectsLayout()
        {
            if (_bodyPageContent == null || DeferLayout(_effectsGroup))
            {
                return;
            }
            PanelElementDescriptor.RebuildLayoutChain(_effectsGroup.ContentParent, _bodyPageContent);
        }

        private void ForgetShownEffects()
        {
            _lastLook = _lastBehaviour = _lastStamp = _lastBorder = _lastFogUse = -1;
            _lastLookStrength = float.NaN;
            for (int Index = 0; Index < _lastAddedEffects.Count; Index++)
            {
                _lastAddedEffects[Index] = float.NaN;
            }
        }
        private void SeedEffectsRows()
        {
            ForgetShownEffects();
            _lookSettle = 0;
            _lookMovesSeen = _activeCamera.LookMoves;
            SyncEffectsRows();
        }
        private void ClearEffectsReferences()
        {
            _effectsSection = null;
            _effectsGroup = null;
            _behaviourDropdown = _lookDropdown = _stampDropdown = _borderDropdown = _fogUseDropdown = _motionBlurUseDropdown = null;
            _lookStrengthSlider = null;
            _addedEffectRows.Clear();
            _lastAddedEffects.Clear();
            ForgetShownEffects();
        }
    }
}
