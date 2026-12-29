namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Keeps a press of the options button for the control it began on. Such a press does nothing else until it ends, wherever the
    /// pointer goes; one that began elsewhere goes on as it was.
    /// </summary>
    public struct OptionsPress
    {
        private bool _wasDown;

        /// <summary>The press under way is the control's.</summary>
        public bool IsTaken { get; private set; }

        /// <param name="wanted">What is pointed at now takes such a press.</param>
        /// <returns>The button is held for its usual job.</returns>
        public bool IsHeld(bool down, bool wanted)
        {
            if (!down)
            {
                IsTaken = false;
            }
            else if (!_wasDown)
            {
                IsTaken = wanted;
            }
            _wasDown = down;
            return down && !IsTaken;
        }
    }

    /// <summary>A click of the options button: pressed and let go on the same control, and not held. The same rule the settings menu has.</summary>
    public struct OptionsClick
    {
        public const float LongestHold = 0.75f;

        private object _pressedOn;
        private float _pressedAt;
        private bool _wasDown;

        /// <param name="target">The control pointed at, or null.</param>
        /// <returns>It was just clicked on <paramref name="target"/>.</returns>
        public bool Tick(object target, bool down, float now)
        {
            bool pressed = down && !_wasDown, released = !down && _wasDown;
            _wasDown = down;
            if (pressed)
            {
                _pressedOn = target;
                _pressedAt = now;
            }
            else if (!ReferenceEquals(target, _pressedOn))
            {
                _pressedOn = null;
            }
            bool clicked = released && _pressedOn != null && now - _pressedAt <= LongestHold;
            if (released)
            {
                _pressedOn = null;
            }
            return clicked;
        }
    }
}
