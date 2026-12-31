using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Kind = Basis.HandheldCameraSystem.CameraDrawerLayout.Kind;

namespace Basis.HandheldCameraSystem
{
    /// <summary>The controls in one drawer, and puts them where <see cref="CameraDrawerLayout"/> says whenever one of them has come or gone.</summary>
    internal sealed class CameraDrawerParts
    {
        private struct Part
        {
            public RectTransform rect;
            public SliderField field;
            public FocusableButton button;
        }
        private readonly RectTransform _drawer;
        private readonly CameraDrawer _turning;
        private readonly List<Part> _parts = new List<Part>();
        private readonly List<RectTransform> _columns = new List<RectTransform>();
        private CameraDrawerLayout.Cell[] _cells = new CameraDrawerLayout.Cell[8];
        private int _group;
        private bool _placed, _upright;

        internal CameraDrawerParts(RectTransform drawer)
        {
            _drawer = drawer;
            _turning = drawer.GetComponent<CameraDrawer>();
        }

        /// <summary>What follows does not stand in a list with what came before.</summary>
        internal void NextGroup() => _group++;
        /// <summary>A column holds its buttons but does not place them.</summary>
        internal void AddColumn(RectTransform column)
        {
            NextGroup();
            _columns.Add(column);
            _placed = false;
        }
        internal void Add(SliderField field)
        {
            Add(new Part { rect = (RectTransform)field.transform, field = field }, Kind.Slider);
        }
        internal void Add(FocusableButton button, Kind kind, bool inRows = false, int columns = 0)
        {
            Add(new Part { rect = (RectTransform)button.transform, button = button }, kind);
            _cells[_parts.Count - 1].InRows = inRows;
            _cells[_parts.Count - 1].Columns = columns;
        }
        /// <summary>A wide button that comes and goes without moving the slider.</summary>
        internal void SetBeside(FocusableButton button)
        {
            for (int Index = 0; Index < _parts.Count; Index++)
            {
                if (_parts[Index].button == button)
                {
                    _cells[Index].Beside = true;
                    _placed = false;
                }
            }
        }
        /// <summary>Whether a button starts a row of its own.</summary>
        internal void SetNewRow(FocusableButton button, bool newRow)
        {
            for (int Index = 0; Index < _parts.Count; Index++)
            {
                if (_parts[Index].button == button && _cells[Index].NewRow != newRow)
                {
                    _cells[Index].NewRow = newRow;
                    _placed = false;
                }
            }
        }
        internal void Add(RectTransform rect, Kind kind) => Add(new Part { rect = rect }, kind);
        private void Add(Part part, Kind kind)
        {
            if (_parts.Count == _cells.Length)
            {
                Array.Resize(ref _cells, _cells.Length * 2);
            }
            // Drawers are filled while they are closed, when LayoutUtility finds no sizes.
            Vector2 size = part.rect.TryGetComponent(out LayoutElement layout) ? new Vector2(Mathf.Max(layout.minWidth, layout.preferredWidth), Mathf.Max(layout.minHeight, layout.preferredHeight)) : part.rect.rect.size;
            _cells[_parts.Count] = new CameraDrawerLayout.Cell { Kind = kind, Group = _group, Width = size.x, Height = size.y };
            _parts.Add(part);
            _placed = false;
        }
        /// <summary>Drops everything after the first <paramref name="count"/> parts.</summary>
        internal void Keep(int count)
        {
            _parts.RemoveRange(count, _parts.Count - count);
            _columns.Clear();
            _placed = false;
        }
        /// <summary>Safe to call every frame.</summary>
        internal void Place()
        {
            for (int Index = 0; Index < _parts.Count; Index++)
            {
                bool shown = _parts[Index].rect.gameObject.activeSelf;
                if (_cells[Index].Shown != shown)
                {
                    _cells[Index].Shown = shown;
                    _placed = false;
                }
            }
            if (_placed && _upright == _turning.IsUpright)
            {
                return;
            }
            _placed = true;
            _upright = _turning.IsUpright;
            for (int Index = 0; Index < _parts.Count; Index++)
            {
                _cells[Index].Double = _parts[Index].field != null && _parts[Index].field.second != null;
            }
            (float width, float height) = CameraDrawerLayout.Arrange(_cells, _parts.Count, _upright);
            const float Padding = CameraDrawerLayout.Padding;
            StopLayout(_drawer);
            for (int Index = 0; Index < _columns.Count; Index++)
            {
                // Laid over the whole drawer, so that its buttons can stand anywhere in it.
                RectTransform column = _columns[Index];
                StopLayout(column);
                column.anchorMin = Vector2.zero;
                column.anchorMax = Vector2.one;
                column.anchoredPosition = column.sizeDelta = Vector2.zero;
            }
            _columns.Clear();
            _turning.Resize(new Vector2(width + 2f * Padding, height + 2f * Padding));
            for (int Index = 0; Index < _parts.Count; Index++)
            {
                CameraDrawerLayout.Cell cell = _cells[Index];
                if (!cell.Shown)
                {
                    continue;
                }
                Part part = _parts[Index];
                Vector2 size = new Vector2(cell.Width, cell.Height);
                part.rect.anchorMin = part.rect.anchorMax = new Vector2(0f, 1f);
                part.rect.anchoredPosition = new Vector2(Padding + cell.X, -Padding - cell.Y) + (part.rect.pivot - new Vector2(0.5f, 0.5f)) * size;
                if (part.field != null)
                {
                    part.field.SetSize(cell.Width, cell.Height);
                }
                else if (part.button != null && (cell.Kind == Kind.Wide || cell.Kind == Kind.Reset || cell.Kind == Kind.Option))
                {
                    part.button.Resize(size);
                }
                else
                {
                    part.rect.sizeDelta = size;
                }
            }
        }
        private static void StopLayout(RectTransform rect)
        {
            if (rect.TryGetComponent(out ContentSizeFitter fitter))
            {
                fitter.enabled = false;
            }
            if (rect.TryGetComponent(out LayoutGroup group))
            {
                group.enabled = false;
            }
        }
    }
}
