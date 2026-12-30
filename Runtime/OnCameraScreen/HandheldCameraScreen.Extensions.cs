using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What other packages can put on the screen.</summary>
    public partial class HandheldCameraScreen
    {
        private const int FirstAddedTab = ExposureTab + 1, NoDrawers = -1;
        private const float RailClearance = 16f;

        [Header("For drawers added by other packages")]
        [SerializeField] private CameraDrawer _drawerPrefab;
        [SerializeField] private FocusableButton _tabPrefab;
        [SerializeField] private FocusableButton _drawerButtonPrefab;
        [SerializeField] private SliderField _sliderPrefab;

        private struct AddedDrawer
        {
            public CameraDrawerPage page;
            public CameraDrawer drawer;
            public FocusableButton tab;
            public CameraDrawerContent content;
        }
        private readonly List<AddedDrawer> _addedDrawers = new List<AddedDrawer>();
        private readonly List<RectTransform> _addedAreas = new List<RectTransform>();
        private int _shownDrawerVersion = NoDrawers;
        private string _announceText;

        public CameraScreenTheme Theme => _theme;
        public CameraSpriteSet Sprites => _sprites;

        /// <summary>Shows a line of text at the top of the screen for a moment. A recording's clock takes priority.</summary>
        public void ShowMessage(string text, float seconds = AnnounceSeconds)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            _announceText = text;
            _announceFor = seconds;
            if (_statusKind == StatusKind.Announce)
            {
                _statusKind = StatusKind.None;
            }
        }
        /// <summary>
        /// A layer over the picture and under the controls, for guides and readouts. It is only ever on this
        /// screen and never in a photo. Whoever adds it destroys it.
        /// </summary>
        public RectTransform AddOverlay(string overlayName)
        {
            GameObject overlay = new GameObject(overlayName, typeof(RectTransform)) { layer = gameObject.layer };
            RectTransform rect = (RectTransform)overlay.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetSiblingIndex(_level.transform.GetSiblingIndex() + 1);
            return rect;
        }
        /// <summary>Gives every <see cref="ScreenShape"/> under <paramref name="root"/> this screen's material, which glass needs to show the picture behind it.</summary>
        public void Adopt(Component root) => _backdrop.Assign(root);
        /// <summary>Marks an area as controls, so that pressing it does not also move the focus.</summary>
        public void AddControlArea(RectTransform area) => _addedAreas.Add(area);

        private void SyncAddedDrawers()
        {
            if (_shownDrawerVersion == CameraDrawers.Version)
            {
                return;
            }
            _shownDrawerVersion = CameraDrawers.Version;
            for (int Index = 0; Index < _addedDrawers.Count; Index++)
            {
                _tabs.Remove(_addedDrawers[Index].drawer);
                Discard(_addedDrawers[Index].drawer.gameObject);
                Discard(_addedDrawers[Index].tab.gameObject);
            }
            _addedDrawers.Clear();
            BuildExposure();
            BuildFocus();
            BuildZoom();
            IReadOnlyList<CameraDrawerPage> pages = CameraDrawers.All;
            for (int Index = 0; Index < pages.Count; Index++)
            {
                AddDrawer(pages[Index]);
            }
            CameraStickTarget.Relink(this);
        }
        private void AddDrawer(CameraDrawerPage page)
        {
            CameraDrawer drawer = Instantiate(_drawerPrefab, _leftSide);
            drawer.name = page.Name;
            CameraDrawerContent content = new CameraDrawerContent(_camera, this, new CameraDrawerParts((RectTransform)drawer.transform), (RectTransform)drawer.transform, _sliderPrefab, _drawerButtonPrefab);
            try
            {
                page.Build(content);
            }
            catch (Exception e)
            {
                Discard(drawer.gameObject);
                LogAddOn(page.Name, e);
                return;
            }
            FocusableButton tab = Instantiate(_tabPrefab, _tabs.transform);
            if (page.OnTop)
            {
                tab.transform.SetSiblingIndex(_tabs.ButtonAt(ZoomTab).transform.GetSiblingIndex());
            }
            _backdrop.Assign(drawer);
            _backdrop.Assign(tab);
            _theme.Add(drawer.GetComponent<ScreenShape>(), CameraScreenTheme.Role.Panel);
            _tabs.Add(tab, drawer);
            _addedDrawers.Add(new AddedDrawer { page = page, drawer = drawer, tab = tab, content = content });
        }
        /// <summary>Shrinks a long row of tabs so that it stays clear of the shot preview below it.</summary>
        private void FitRail()
        {
            RectTransform rail = (RectTransform)_tabs.transform, preview = (RectTransform)_shotPreview.transform;
            float taken = preview.anchoredPosition.y + preview.rect.height + RailClearance, room = ((RectTransform)transform).rect.height - 2f * taken;
            float scale = rail.rect.height > room ? room / rail.rect.height : 1f;
            if (!Mathf.Approximately(rail.localScale.x, scale))
            {
                rail.localScale = new Vector3(scale, scale, 1f);
            }
        }
        private void TickAddedDrawers(float deltaTime)
        {
            FitRail();
            for (int Index = 0; Index < _addedDrawers.Count; Index++)
            {
                AddedDrawer added = _addedDrawers[Index];
                int tab = FirstAddedTab + Index;
                try
                {
                    _tabs.SetTabVisible(tab, added.page.IsAvailable(_camera));
                    _tabs.ShowTab(tab, added.page.GetState(_camera), _sprites);
                    if (_tabs.Current == tab)
                    {
                        added.content.Tick(deltaTime);
                    }
                    else
                    {
                        added.content.CloseList();
                    }
                }
                catch (Exception e)
                {
                    LogAddOn(added.page.Name, e);
                    CameraDrawers.Remove(added.page.Name);
                    return;
                }
            }
        }
        private void RefreshAddedDrawers(bool resetPointer)
        {
            for (int Index = 0; Index < _addedDrawers.Count; Index++)
            {
                _addedDrawers[Index].content.Refresh(resetPointer);
            }
            _exposureContent?.Refresh(resetPointer);
            _focusContent?.Refresh(resetPointer);
            _zoomContent?.Refresh(resetPointer);
        }
        private FocusableButton FindHoveredInAddedDrawer()
        {
            if (_tabs.Current == ZoomTab)
            {
                return _zoomContent?.FindHovered();
            }
            int open = _tabs.Current - FirstAddedTab;
            return open >= 0 && open < _addedDrawers.Count ? _addedDrawers[open].content.FindHovered() : null;
        }
        private bool IsOverAddedControl(Vector2 screenPosition, Camera eventCamera)
        {
            for (int Index = 0; Index < _addedDrawers.Count; Index++)
            {
                if (Covers((RectTransform)_addedDrawers[Index].drawer.transform, screenPosition, eventCamera))
                {
                    return true;
                }
            }
            for (int Index = _addedAreas.Count - 1; Index >= 0; Index--)
            {
                if (_addedAreas[Index] == null)
                {
                    _addedAreas.RemoveAt(Index);
                }
                else if (Covers(_addedAreas[Index], screenPosition, eventCamera))
                {
                    return true;
                }
            }
            return false;
        }
        private static bool Covers(RectTransform area, Vector2 screenPosition, Camera eventCamera) => area.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(area, screenPosition, eventCamera);

        private bool TryGetState(CaptureMode choice, out FocusableButtonState state)
        {
            try
            {
                state = choice.ButtonState;
                return true;
            }
            catch (Exception e) when (!CaptureModes.IsBuiltIn(choice))
            {
                LogAddOn(choice.Name, e);
                CaptureModes.RemoveMode(choice.Name);
                state = default;
                return false;
            }
        }
        private bool TryGetState(CaptureMode mode, CaptureFeature feature, out FocusableButtonState state, out bool usable)
        {
            try
            {
                state = feature.GetState(_camera);
                usable = feature.CanUse(_camera);
                return true;
            }
            catch (Exception e)
            {
                LogAddOn(feature.Name, e);
                mode.RemoveFeature(feature.Name);
                state = default;
                usable = false;
                return false;
            }
        }
        private static void LogAddOn(string addOn, Exception e) => BasisDebug.LogError($"Camera screen add-on '{addOn}' failed and was removed: {e}", BasisDebug.LogTag.Camera);
        private static void Discard(GameObject made)
        {
            made.SetActive(false);
            if (Application.isPlaying)
            {
                Destroy(made);
            }
            else
            {
                DestroyImmediate(made);
            }
        }
    }
}
