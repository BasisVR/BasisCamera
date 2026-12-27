using System;
using System.Collections.Generic;
using Basis.HandheldCameraSystem;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>Sections other packages add to the panel. One that throws is left out until the panel is next opened.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private readonly List<CameraPanelSection> _addedSections = new List<CameraPanelSection>();

        private void BuildAddedSections(string tabKey, RectTransform content)
        {
            bool open = content.childCount == 0;
            IReadOnlyList<CameraPanelSection> sections = CameraPanelSections.All;
            for (int Index = 0; Index < sections.Count; Index++)
            {
                CameraPanelSection section = sections[Index];
                if (section.Tab != tabKey) continue;

                PanelSectionToggle header = PanelSectionToggle.CreateNewEntry(content);
                PanelElementDescriptor group = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(header, content, CameraText.Of(section.Title), false);
                try
                {
                    section.Camera = _activeCamera;
                    section.Build(group.ContentParent);
                    _addedSections.Add(section);
                }
                catch (Exception e)
                {
                    LogSection(section, e);
                    header.gameObject.SetActive(false);
                    group.gameObject.SetActive(false);
                    CloseSection(section);
                    continue;
                }
                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(header, group, open, OnSectionExpanded);
                open = false;
            }
        }
        /// <summary>A tab for every name the panel does not already have.</summary>
        private void BuildAddedTabs()
        {
            IReadOnlyList<CameraPanelSection> sections = CameraPanelSections.All;
            for (int Index = 0; Index < sections.Count; Index++)
            {
                if (!_searchTabKeys.Contains(sections[Index].Tab)) AddTab(sections[Index].Tab, _ => { });
            }
        }
        private void RefreshAddedSections()
        {
            for (int Index = _addedSections.Count - 1; Index >= 0; Index--)
            {
                CameraPanelSection section = _addedSections[Index];
                try
                {
                    section.Camera = _activeCamera;
                    section.Refresh();
                }
                catch (Exception e)
                {
                    DropSection(Index, e);
                }
            }
        }
        private void TickAddedSections()
        {
            for (int Index = _addedSections.Count - 1; Index >= 0; Index--)
            {
                try
                {
                    _addedSections[Index].Tick();
                }
                catch (Exception e)
                {
                    DropSection(Index, e);
                }
            }
        }
        private void DropSection(int index, Exception e)
        {
            CameraPanelSection section = _addedSections[index];
            _addedSections.RemoveAt(index);
            LogSection(section, e);
            CloseSection(section);
        }
        private void ClearAddedSections()
        {
            for (int Index = 0; Index < _addedSections.Count; Index++)
            {
                CloseSection(_addedSections[Index]);
            }
            _addedSections.Clear();
        }
        private static void CloseSection(CameraPanelSection section)
        {
            try
            {
                section.OnClosed();
            }
            catch (Exception e)
            {
                LogSection(section, e);
            }
            section.Camera = null;
        }
        private static void LogSection(CameraPanelSection section, Exception e) => BasisDebug.LogError($"Camera settings section '{section.Name}' failed: {e}", BasisDebug.LogTag.Camera);
    }
}
