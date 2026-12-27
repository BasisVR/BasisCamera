using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Movement for the camera's screen. The menu tweens only advance while the main menu is open, so
    /// the camera steps its own values from its own tick instead.
    /// </summary>
    public static class ScreenMotion
    {
        public const float Fast = 18f, Medium = 11f, Slow = 5f;
        private const float Settled = 0.001f;

        /// <summary>Eases towards a target at the same speed at any frame rate, landing exactly on it.</summary>
        public static float Approach(float current, float target, float rate, float deltaTime)
        {
            float next = Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * deltaTime));
            return Mathf.Abs(target - next) < Settled ? target : next;
        }
        public static float Approach(float current, bool on, float rate, float deltaTime) => Approach(current, on ? 1f : 0f, rate, deltaTime);
        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }

    /// <summary>A damped spring, for movement that should overshoot a little.</summary>
    public struct ScreenSpring
    {
        private const float MaxStep = 1f / 90f;
        public float Value, Velocity;

        public ScreenSpring(float value)
        {
            Value = value;
            Velocity = 0f;
        }
        public float Step(float target, float deltaTime, float stiffness = 420f, float damping = 26f)
        {
            float remaining = Mathf.Min(deltaTime, 0.1f);
            while (remaining > 0f)
            {
                float step = Mathf.Min(remaining, MaxStep);
                Velocity += ((target - Value) * stiffness - Velocity * damping) * step;
                Value += Velocity * step;
                remaining -= step;
            }
            if (Mathf.Abs(target - Value) < 0.0005f && Mathf.Abs(Velocity) < 0.005f)
            {
                Value = target;
                Velocity = 0f;
            }
            return Value;
        }
    }
}
