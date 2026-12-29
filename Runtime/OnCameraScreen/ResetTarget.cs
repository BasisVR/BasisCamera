using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Sits on a control whose value can be put back, for the pointer that rests on it to find.</summary>
    [DisallowMultipleComponent]
    public sealed class ResetTarget : MonoBehaviour
    {
        public ControlDefault Control { get; private set; }

        /// <summary>Gives a control its default, or with null takes it away.</summary>
        public static void Set(Component control, ControlDefault standard)
        {
            if (!control.TryGetComponent(out ResetTarget target))
            {
                if (standard == null)
                {
                    return;
                }
                target = control.gameObject.AddComponent<ResetTarget>();
            }
            target.Control = standard;
        }
    }
}
