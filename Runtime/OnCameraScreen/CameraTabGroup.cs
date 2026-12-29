using System;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Buttons that each open one drawer. Pressing the open one closes it.</summary>
    public class CameraTabGroup : MonoBehaviour
    {
        [Serializable]
        public struct Tab
        {
            public FocusableButton button;
            public CameraDrawer drawer;
            public string labelKey;
            public string spriteName;
        }

        public const int None = -1;

        [SerializeField] private Tab[] _tabs = Array.Empty<Tab>();

        private bool _bound;
        private float _laidOut, _turned, _shown = 1f;

        public int Current { get; private set; } = None;
        public int Count => _tabs.Length;
        public CameraDrawer OpenDrawer => Current == None ? null : _tabs[Current].drawer;
        public FocusableButton ButtonAt(int index) => _tabs[index].button;

        public void Bind()
        {
            if (_bound)
            {
                return;
            }
            _bound = true;
            for (int Index = 0; Index < _tabs.Length; Index++)
            {
                Listen(_tabs[Index]);
            }
        }
        private void Listen(Tab tab) => tab.button.onClick.AddListener(() => Toggle(tab.drawer));
        /// <summary>The icons turn where they are, and each drawer as a whole. See <see cref="CameraDrawer.Turn"/>.</summary>
        internal void Turn(float laidOut, float turned, float shown)
        {
            _laidOut = laidOut;
            _turned = turned;
            _shown = shown;
            for (int Index = 0; Index < _tabs.Length; Index++)
            {
                Turn(_tabs[Index]);
            }
        }
        private void Turn(Tab tab)
        {
            tab.button.SetContentRotation(Quaternion.Euler(0f, 0f, _turned));
            tab.drawer.Turn(_laidOut, _turned, _shown);
        }
        private void Toggle(CameraDrawer drawer)
        {
            int index = IndexOf(drawer);
            Select(Current == index ? None : index);
        }
        private int IndexOf(CameraDrawer drawer)
        {
            for (int Index = 0; Index < _tabs.Length; Index++)
            {
                if (_tabs[Index].drawer == drawer)
                {
                    return Index;
                }
            }
            return None;
        }
        /// <summary>Adds a tab after the others.</summary>
        public void Add(FocusableButton button, CameraDrawer drawer)
        {
            Tab tab = new Tab { button = button, drawer = drawer };
            Array.Resize(ref _tabs, _tabs.Length + 1);
            _tabs[_tabs.Length - 1] = tab;
            Turn(tab);
            if (_bound)
            {
                Listen(tab);
            }
        }
        /// <summary>Forgets a tab, closing its drawer. The objects are left to whoever made them.</summary>
        public void Remove(CameraDrawer drawer)
        {
            int index = IndexOf(drawer);
            if (index == None)
            {
                return;
            }
            if (Current == index)
            {
                Select(None);
            }
            for (int Index = index; Index < _tabs.Length - 1; Index++)
            {
                _tabs[Index] = _tabs[Index + 1];
            }
            Array.Resize(ref _tabs, _tabs.Length - 1);
            if (Current > index)
            {
                Current--;
            }
        }
        public void Select(int index)
        {
            Current = index;
            for (int Index = 0; Index < _tabs.Length; Index++)
            {
                _tabs[Index].drawer.SetOpen(Index == index);
            }
        }
        public void SetTabVisible(int index, bool visible)
        {
            GameObject button = _tabs[index].button.gameObject;
            if (button.activeSelf == visible)
            {
                return;
            }
            button.SetActive(visible);
            if (!visible && Current == index)
            {
                Select(None);
            }
        }
        /// <summary>Draws one tab, with <paramref name="value"/> as the setting it currently stands at.</summary>
        public void ShowTab(int index, string value, CameraSpriteSet sprites)
        {
            ref Tab tab = ref _tabs[index];
            ShowTab(index, new FocusableButtonState { label = value, labelKey = tab.labelKey, spriteName = tab.spriteName }, sprites);
        }
        public void ShowTab(int index, FocusableButtonState state, CameraSpriteSet sprites)
        {
            state.isFocused = index == Current;
            _tabs[index].button.ApplyState(state, sprites);
        }
        public void Tick(CameraScreenTheme theme, float deltaTime)
        {
            for (int Index = 0; Index < _tabs.Length; Index++)
            {
                _tabs[Index].button.Tick(theme, deltaTime);
                _tabs[Index].drawer.Tick(deltaTime);
            }
        }
    }
}
