using System;
using System.Collections;
using System.Collections.Generic;
using Basis.HandheldCameraSystem;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>
    /// When the panel's rows are made. Opening the panel makes the tab on show and the sections open on
    /// it; another tab is made when it is first shown, a closed section when it is first opened. A long
    /// section makes its first rows then and the ones further down over the next frames. Search makes
    /// the rest the same way.
    /// </summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private sealed class CameraTab
        {
            public readonly string Key;
            public readonly string Scope;
            public readonly Action<RectTransform> Build;
            public bool Built;
            /// <summary>Its closed sections have their rows as well, which is what search needs.</summary>
            public bool FullyBuilt;
            public bool ScrollRemembered;
            /// <summary>Building it threw. Showing it tries again, search leaves it alone.</summary>
            public bool Failed;
            public int FirstRow = -1;
            public CameraTab(string key, string scope, Action<RectTransform> build)
            {
                Key = key;
                Scope = scope;
                Build = build;
            }
        }

        private const float RowBuildSecondsPerFrame = 0.003f;

        private readonly List<CameraTab> _tabs = new List<CameraTab>();
        private readonly HashSet<PanelSlider> _liveSliders = new HashSet<PanelSlider>();
        private readonly List<PanelSectionToggle> _sectionsToBuild = new List<PanelSectionToggle>();
        private readonly List<(PanelSectionToggle Section, PanelElementDescriptor Group)> _unfinished =
            new List<(PanelSectionToggle Section, PanelElementDescriptor Group)>();
        private static readonly Vector3[] Corners = new Vector3[4];
        private int _rowBatch;
        private bool _nextRowsOnly;
        private int _remainingRowsFrame = -10;

        // ---------- Tabs and sections ----------

        private void PrepareTabForShow(int index)
        {
            if (_tabGroup == null || index < 0 || index >= _tabs.Count) return;

            // Rows made under a page that is switched off initialise later and overwrite their titles.
            _tabGroup.Pages[index].gameObject.SetActive(true);
            EnsureTabBuilt(index, true);

            CameraTab tab = _tabs[index];
            if (BasisMenuStateMemory.Enabled && BasisMenuStateMemory.GetScroll(tab.Scope, 1f) < 0.999f)
            {
                // The place it is scrolled back to is a share of the whole length.
                FinishRows(_pageContents[index]);
            }
            if (tab.ScrollRemembered) return;
            tab.ScrollRemembered = true;
            PanelScrollMemory.Attach(_pageContents[index], tab.Scope);
        }

        private void EnsureTabBuilt(int index, bool onShow)
        {
            CameraTab tab = _tabs[index];
            if (tab.Built) return;
            tab.Built = true;

            RectTransform content = _pageContents[index];
            if (tab.FirstRow < 0) tab.FirstRow = content.childCount;
            else RemoveRows(content, tab.FirstRow);

            List<GameObject> raised = Raise(content);
            try
            {
                BuildWithoutCamera(() =>
                {
                    BasisMenuStateMemory.BeginScope(tab.Scope);
                    try
                    {
                        tab.Build(content);
                        BuildAddedSections(tab.Key, content);
                    }
                    finally
                    {
                        BasisMenuStateMemory.EndScope();
                    }
                });
                SettleNewRows(content, onShow);
                tab.Failed = false;
            }
            catch (Exception e)
            {
                tab.Built = false;
                if (!tab.Failed) BasisDebug.LogError($"Camera tab {tab.Key} could not be built: {e}");
                tab.Failed = true;
            }
            finally
            {
                Lower(raised, null);
            }
        }

        /// <summary>A section from another package is ticked from the moment the panel opens, so it cannot wait for its tab.</summary>
        private void BuildTabsWithAddedSections()
        {
            IReadOnlyList<CameraPanelSection> sections = CameraPanelSections.All;
            for (int Index = 0; Index < sections.Count; Index++)
            {
                int tab = _searchTabKeys.IndexOf(sections[Index].Tab);
                if (tab >= 0) EnsureTabBuilt(tab, false);
            }
        }

        /// <summary>Leaves a section's rows unmade until it is opened, reset or searched. <paramref name="hasDefaults"/>: whether any of them has a default to go back to.</summary>
        private void DeferRows(PanelSectionToggle section, PanelElementDescriptor group, Action<RectTransform> build, bool hasDefaults = true)
            => DeferRowsInParts(section, group, hasDefaults, build);

        /// <summary>
        /// <see cref="DeferRows"/> for a long section that starts open. Opening makes the first
        /// of <paramref name="parts"/>, <see cref="BuildUnfinishedRows"/> the others; anything else makes them all.
        /// </summary>
        private void DeferRowsInParts(PanelSectionToggle section, PanelElementDescriptor group, bool hasDefaults, params Action<RectTransform>[] parts)
        {
            int next = 0;
            int firstRow = -1;
            Action build = null;
            build = () =>
            {
                bool onePart = next == 0 ? section.Expanded : _nextRowsOnly;
                RectTransform rows = group.ContentParent;
                List<GameObject> raised = Raise(group.transform);
                try
                {
                    BuildWithoutCamera(() =>
                    {
                        while (next < parts.Length)
                        {
                            // Left by a try that failed half way.
                            if (firstRow >= 0) RemoveRows(rows, firstRow);
                            firstRow = rows.childCount;
                            parts[next](rows);
                            firstRow = -1;
                            next++;
                            if (onePart) break;
                        }
                    });
                    if (_rowBatch == 0) SettleNewRows(rows, raised.Count == 0, group);
                }
                finally
                {
                    Lower(raised, section.Expanded ? group.gameObject : null);
                }

                if (next >= parts.Length) return;
                section.DeferContent(build, hasDefaults);
                if (!_unfinished.Contains((section, group))) _unfinished.Add((section, group));
            };
            section.DeferContent(build, hasDefaults);
        }

        private static void RemoveRows(RectTransform content, int first)
        {
            for (int Index = content.childCount - 1; Index >= first; Index--)
            {
                GameObject row = content.GetChild(Index).gameObject;
                row.SetActive(false);
                row.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(row);
            }
        }

        /// <summary>The next rows of the uppermost long section on show, one part a frame.</summary>
        private void BuildUnfinishedRows()
        {
            for (int Index = 0; Index < _unfinished.Count; Index++)
            {
                (PanelSectionToggle section, PanelElementDescriptor group) = _unfinished[Index];
                if (section != null && group != null && !group.gameObject.activeInHierarchy) continue;

                _unfinished.RemoveAt(Index);
                if (section == null || group == null) return;

                // With something in sight below it, rows that come one by one would push that down.
                _nextRowsOnly = !PushesRowsInSight(group);
                try
                {
                    section.BuildDeferredContent();
                }
                finally
                {
                    _nextRowsOnly = false;
                }
                return;
            }
        }

        private void FinishRows(RectTransform page)
        {
            for (int Index = _unfinished.Count - 1; Index >= 0; Index--)
            {
                PanelSectionToggle section = _unfinished[Index].Section;
                if (section != null && !section.transform.IsChildOf(page)) continue;
                _unfinished.RemoveAt(Index);
                section?.BuildDeferredContent();
            }
        }

        private bool PushesRowsInSight(PanelElementDescriptor group)
        {
            Transform rows = group.transform;
            bool last = true;
            for (int Index = rows.GetSiblingIndex() + 1; Index < rows.parent.childCount && last; Index++)
            {
                last = !rows.parent.GetChild(Index).gameObject.activeSelf;
            }
            if (last) return false;

            ScrollRect scroll = group.GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.viewport == null) return true;
            ((RectTransform)rows).GetWorldCorners(Corners);
            return scroll.viewport.InverseTransformPoint(Corners[0]).y > scroll.viewport.rect.yMin;
        }

        /// <summary>The rows are made with no camera selected, so a control that reports its first value reports it to nobody.</summary>
        private void BuildWithoutCamera(Action build)
        {
            BasisHandHeldCamera camera = _activeCamera;
            _activeCamera = null;
            _rowBatch++;
            try
            {
                build();
            }
            finally
            {
                _rowBatch--;
                _activeCamera = camera;
            }
        }

        private void PrepareNewRows(RectTransform rows)
        {
            MakeSlidersLive(rows);
            AssignSliderResetDefaults();
            for (int Index = 0; Index < _searches.Count; Index++)
            {
                _searches[Index]?.Invalidate();
            }
            _lastChoiceSignature = -1;
        }

        /// <summary><paramref name="layout"/>: they are on screen. <paramref name="group"/>: the only place that changed, or null for the whole page.</summary>
        private void SettleNewRows(RectTransform rows, bool layout, PanelElementDescriptor group = null)
        {
            PrepareNewRows(rows);
            HoldLayout();
            try
            {
                ApplyActiveCameraToControls();
                if (layout && group != null) DeferLayout(group);
                else if (layout) ForcePageLayoutRebuild(rows);
            }
            finally
            {
                // Rows nobody sees yet are laid out by whatever shows them.
                if (!layout && _layoutHolds == 1) ForgetHeldLayout();
                ReleaseLayout();
            }
        }

        private void StartBuildingRemainingRows(string query)
        {
            // By frame rather than by handle: hiding the panel ends the coroutine without a word.
            if (_tabGroup == null || string.IsNullOrWhiteSpace(query)) return;

            for (int Index = 0; Index < _tabs.Count; Index++)
            {
                if (_tabs[Index].FullyBuilt || _tabs[Index].Failed) continue;
                BasisPanelSearchPopup.ExpectMoreResults();
                if (Time.frameCount - _remainingRowsFrame <= 1) return;
                _remainingRowsFrame = Time.frameCount;
                _tabGroup.StartCoroutine(BuildRemainingRows());
                return;
            }
        }

        private IEnumerator BuildRemainingRows()
        {
            yield return null;
            _remainingRowsFrame = Time.frameCount;
            float settleSeconds = 0f;
            for (int tab = 0; tab < _tabs.Count; tab++)
            {
                if (_tabs[tab].FullyBuilt || _tabs[tab].Failed) continue;
                if (!BasisPanelSearchPopup.HasInstance) break;

                if (!_tabs[tab].Built)
                {
                    EnsureTabBuilt(tab, false);
                    yield return null;
                    _remainingRowsFrame = Time.frameCount;
                    if (_tabs[tab].Failed)
                    {
                        BasisPanelSearchPopup.MarkDirty();
                        continue;
                    }
                }

                _pageContents[tab].GetComponentsInChildren(true, _sectionsToBuild);
                int next = 0;
                while (next < _sectionsToBuild.Count)
                {
                    if (BuildSectionsForOneFrame(ref next, RowBuildSecondsPerFrame - settleSeconds))
                    {
                        float start = Time.realtimeSinceStartup;
                        SettleNewRows(_pageContents[tab], _pageContents[tab].gameObject.activeInHierarchy);
                        settleSeconds = Time.realtimeSinceStartup - start;
                        yield return null;
                        _remainingRowsFrame = Time.frameCount;
                    }
                }

                _tabs[tab].FullyBuilt = true;
                BasisPanelSearchPopup.MarkDirty();
            }
            _sectionsToBuild.Clear();
            _remainingRowsFrame = -10;
        }

        private bool BuildSectionsForOneFrame(ref int next, float seconds)
        {
            bool built = false;
            float until = Time.realtimeSinceStartup + seconds;
            _rowBatch++;
            try
            {
                while (next < _sectionsToBuild.Count && (!built || Time.realtimeSinceStartup < until))
                {
                    PanelSectionToggle section = _sectionsToBuild[next++];
                    if (section != null) built |= section.BuildDeferredContent();
                }
            }
            finally
            {
                _rowBatch--;
            }
            return built;
        }

        /// <summary>Switches on whatever keeps <paramref name="node"/> inactive inside the panel, for <see cref="Lower"/> to switch off again.</summary>
        private List<GameObject> Raise(Transform node)
        {
            Transform top = _tabGroup != null ? _tabGroup.transform : null;
            List<GameObject> raised = new List<GameObject>();
            while (node != null && node != top && !node.gameObject.activeInHierarchy)
            {
                if (!node.gameObject.activeSelf)
                {
                    node.gameObject.SetActive(true);
                    raised.Add(node.gameObject);
                }
                node = node.parent;
            }
            return raised;
        }

        private static void Lower(List<GameObject> raised, GameObject keep)
        {
            for (int Index = raised.Count - 1; Index >= 0; Index--)
            {
                if (raised[Index] != null && raised[Index] != keep) raised[Index].SetActive(false);
            }
        }

        private void ClearBuildState()
        {
            _tabs.Clear();
            _liveSliders.Clear();
            _sectionsToBuild.Clear();
            _unfinished.Clear();
            _remainingRowsFrame = -10;
            ForgetHeldLayout();
        }

        // ---------- Layout ----------

        private readonly List<PanelElementDescriptor> _heldGroups = new List<PanelElementDescriptor>();
        private readonly List<RectTransform> _heldRects = new List<RectTransform>();
        private int _layoutHolds;
        private bool _pageLayoutHeld;
        private RectTransform _heldPage;

        /// <summary>Until the matching <see cref="ReleaseLayout"/>, rebuilds are collected and then done once.</summary>
        private void HoldLayout() => _layoutHolds++;

        private void ReleaseLayout()
        {
            if (--_layoutHolds > 0) return;

            bool page = _pageLayoutHeld;
            RectTransform content = _heldPage != null ? _heldPage : ActivePageContent();
            if (page || _heldGroups.Count > 0)
            {
                RebuildHeldGroups();
                if (page) RebuildPageLayout(content);
                RebuildNavigationLayout();
            }
            ForgetHeldLayout();
        }

        /// <summary>Every rect between the collected groups and their page, once each and innermost first.</summary>
        private void RebuildHeldGroups()
        {
            for (int Index = 0; Index < _heldGroups.Count; Index++)
            {
                PanelElementDescriptor group = _heldGroups[Index];
                if (group == null || !group.gameObject.activeInHierarchy) continue;

                RectTransform page = PageOf(group);
                for (RectTransform rect = group.ContentParent; rect != null; rect = rect.parent as RectTransform)
                {
                    if (rect.GetComponent<ILayoutController>() != null && !_heldRects.Contains(rect)) _heldRects.Add(rect);
                    if (rect == page) break;
                }
            }

            _heldRects.Sort((a, b) => Depth(b).CompareTo(Depth(a)));
            for (int Index = 0; Index < _heldRects.Count; Index++)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_heldRects[Index]);
            }
            _heldRects.Clear();
        }

        private static int Depth(Transform node)
        {
            int depth = 0;
            for (Transform parent = node.parent; parent != null; parent = parent.parent) depth++;
            return depth;
        }

        private void ForgetHeldLayout()
        {
            _heldGroups.Clear();
            _pageLayoutHeld = false;
            _heldPage = null;
        }

        /// <summary>True when the group needs no rebuild now: it is not on screen, rows are still being made, or the rebuild is being held.</summary>
        private bool DeferLayout(PanelElementDescriptor group)
        {
            if (group == null || !group.gameObject.activeInHierarchy) return true;
            if (_rowBatch > 0) return true;
            if (_layoutHolds == 0) return false;
            if (!_heldGroups.Contains(group)) _heldGroups.Add(group);
            return true;
        }

        private void ForcePageLayoutRebuild(RectTransform page = null)
        {
            if (_rowBatch > 0) return;
            if (_layoutHolds > 0)
            {
                _pageLayoutHeld = true;
                if (page != null) _heldPage = page;
                return;
            }
            RebuildPageLayout(page != null ? page : ActivePageContent());
            RebuildNavigationLayout();
        }

        private void RebuildPageLayout(RectTransform page)
        {
            if (page != null) LayoutRebuilder.ForceRebuildLayoutImmediate(page);
            _panel?.Descriptor?.ForceRebuild();
        }

        private void RebuildNavigationLayout()
        {
            if (_navColumn != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_navColumn);
        }

        private RectTransform PageOf(PanelElementDescriptor group)
        {
            for (int Index = 0; Index < _pageContents.Count; Index++)
            {
                if (_pageContents[Index] != null && group.transform.IsChildOf(_pageContents[Index])) return _pageContents[Index];
            }
            return ActivePageContent();
        }
    }
}
