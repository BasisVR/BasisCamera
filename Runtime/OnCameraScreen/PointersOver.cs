using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// The pointers resting on one element. Asks each pointer rather than counting enters and exits, since an
    /// element hidden under a pointer is never told that it left.
    /// </summary>
    public sealed class PointersOver
    {
        private readonly List<PointerEventData> _pointers = new List<PointerEventData>(2);

        public void Enter(PointerEventData pointer)
        {
            if (pointer != null && !_pointers.Contains(pointer))
            {
                _pointers.Add(pointer);
            }
        }
        public void Exit(PointerEventData pointer) => _pointers.Remove(pointer);
        public int Count => _pointers.Count;
        public PointerEventData this[int index] => _pointers[index];
        public bool Has(PointerEventData pointer) => _pointers.Contains(pointer);
        public void Clear() => _pointers.Clear();
        public bool Any(GameObject element)
        {
            for (int Index = _pointers.Count - 1; Index >= 0; Index--)
            {
                if (_pointers[Index].hovered.Contains(element))
                {
                    return true;
                }
                _pointers.RemoveAt(Index);
            }
            return false;
        }
    }
}
