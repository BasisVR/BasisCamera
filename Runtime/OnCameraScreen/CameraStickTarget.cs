using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.TransformBinders.BoneControl;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// A slider of the camera's screen on a thumbstick. It is moved as a pointer would, also while its drawer is closed, until it is taken off the
    /// stick or the camera is put away.
    /// </summary>
    internal sealed class CameraStickTarget : BasisJoystickTarget
    {
        private readonly HandheldCameraScreen _screen;
        private readonly string _name;

        internal CameraStickTarget(SliderField field)
        {
            Field = field;
            _screen = field.GetComponentInParent<HandheldCameraScreen>(true);
            _name = NameOf(field);
        }

        internal SliderField Field { get; private set; }
        public override string Label => Field != null ? Field.label.text : null;
        public override bool IsAlive => Field != null && _screen != null;
        public override bool CanMove => Field.CanMove == null || Field.CanMove();
        public override float Current => Field.Source != null ? Field.Source() : Field.slider.value;

        public override bool IsSameAs(BasisJoystickTarget other) => other is CameraStickTarget stick && stick._screen == _screen && stick._name == _name;
        public override bool TryReadRange(out float min, out float max, out bool wholeNumbers)
        {
            min = Field.slider.minValue;
            max = Field.slider.maxValue;
            wholeNumbers = Field.slider.wholeNumbers;
            return max > min;
        }
        /// <summary>In a closed drawer the slider still shows an old value.</summary>
        public override void Begin() => Field.slider.SetValueWithoutNotify(Current);
        public override void Move(float value, bool notify) => Field.slider.value = value;
        public override void End(float value) => Field.slider.value = value;

        internal static void Connect(SliderField field, BasisBoneTrackedRole hand, BasisStickAxis axis, bool invert, float sweepSeconds) =>
            BasisPanelJoystickBind.Bind(new CameraStickTarget(field), hand, axis, invert, sweepSeconds);
        internal static void Disconnect(SliderField field) => BasisPanelJoystickBind.Unbind(target => target is CameraStickTarget stick && stick.Field == field);

        /// <summary>What <paramref name="field"/> is connected to, or null.</summary>
        internal static BasisJoystickBinding BindOf(SliderField field)
        {
            IReadOnlyList<BasisJoystickBinding> binds = BasisPanelJoystickBind.Binds;
            for (int Index = 0; Index < binds.Count; Index++)
            {
                if (binds[Index].Target is CameraStickTarget stick && stick.Field == field)
                {
                    return binds[Index];
                }
            }
            return null;
        }

        /// <summary>The camera is put away.</summary>
        internal static void DisconnectAll(HandheldCameraScreen screen) => BasisPanelJoystickBind.Unbind(target => target is CameraStickTarget stick && ReferenceEquals(stick._screen, screen));

        /// <summary>The drawers were made anew, as for another language: each stick finds the slider that took the place of its own.</summary>
        internal static void Relink(HandheldCameraScreen screen)
        {
            if (!BasisPanelJoystickBind.HasBinding)
            {
                return;
            }
            SliderField[] fields = screen.GetComponentsInChildren<SliderField>(true);
            BasisPanelJoystickBind.Unbind(target => target is CameraStickTarget stick && stick._screen == screen && !stick.FindField(fields));
        }
        private bool FindField(SliderField[] fields)
        {
            // The ones that are on their way out are still there, before the ones that replace them.
            for (int Index = fields.Length - 1; Index >= 0; Index--)
            {
                if (NameOf(fields[Index]) == _name)
                {
                    Field = fields[Index];
                    return true;
                }
            }
            return false;
        }
        /// <summary>Its drawer and its own name.</summary>
        private static string NameOf(SliderField field)
        {
            CameraDrawer drawer = field.GetComponentInParent<CameraDrawer>(true);
            return (drawer != null ? drawer.name : null) + "/" + field.name;
        }
    }
}
