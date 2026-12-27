using System;
using System.Collections.Generic;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Things packages have added to the camera, in order. Adding one with a name already in use replaces it.</summary>
    internal sealed class CameraRegistry<T> where T : class
    {
        private readonly List<T> _items = new List<T>();
        private readonly Func<T, string> _name;
        private readonly Func<T, int> _order;

        public CameraRegistry(Func<T, string> name, Func<T, int> order)
        {
            _name = name;
            _order = order;
        }
        /// <summary>Goes up whenever something is added or removed.</summary>
        public int Version { get; private set; }
        public IReadOnlyList<T> All => _items;

        public void Add(T item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }
            if (string.IsNullOrEmpty(_name(item)))
            {
                throw new ArgumentException("Needs a name of its own.", nameof(item));
            }
            Remove(_name(item));
            int index = 0;
            while (index < _items.Count && _order(_items[index]) <= _order(item))
            {
                index++;
            }
            _items.Insert(index, item);
            Version++;
        }
        public bool Remove(string name)
        {
            for (int Index = _items.Count - 1; Index >= 0; Index--)
            {
                if (_name(_items[Index]) == name)
                {
                    _items.RemoveAt(Index);
                    Version++;
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Text given by a package: a localization key when the menu knows it, otherwise the words themselves.</summary>
    internal static class CameraText
    {
        public static string Of(string keyOrText) => Basis.BasisUI.BasisLocalization.TryGet(keyOrText, out string text) ? text : keyOrText;
    }
}
