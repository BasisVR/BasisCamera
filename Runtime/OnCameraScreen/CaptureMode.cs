using System.Collections.Generic;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// What the shutter button does, and which features sit beside it. One instance is shared by every
    /// camera, so keep state on the <see cref="BasisHandHeldCamera"/> it is handed. Add new ones with
    /// <see cref="CaptureModes.AddMode"/>.
    /// </summary>
    public abstract class CaptureMode
    {
        private readonly List<CaptureFeature> _features = new List<CaptureFeature>();

        public abstract string Name { get; }
        public abstract int Order { get; }
        /// <summary>What the mode's button shows. Its <see cref="FocusableButtonState.labelKey"/> is also announced on switching to it.</summary>
        public abstract FocusableButtonState ButtonState { get; }
        public IReadOnlyList<CaptureFeature> Features => _features;

        /// <summary>Draws the shutter button as a record button.</summary>
        public virtual bool Records => false;

        public abstract void PrimaryAction(BasisHandHeldCamera camera);

        /// <summary>True while leaving the mode would hide the button that stops what it is doing.</summary>
        public virtual bool IsBusy(BasisHandHeldCamera camera) => false;
        /// <summary>True while the last recording is still being written out.</summary>
        public virtual bool IsSaving(BasisHandHeldCamera camera) => false;
        public virtual bool CanUsePrimary(BasisHandHeldCamera camera) => !IsSaving(camera);

        /// <summary>Seconds to show at the top of the screen, and how much of the shutter ring to fill.</summary>
        public virtual bool TryGetProgress(BasisHandHeldCamera camera, out float seconds, out float fraction)
        {
            seconds = 0f;
            fraction = 0f;
            return false;
        }

        /// <summary>A number to show at the top of the screen while recording, instead of the seconds.</summary>
        public virtual bool TryGetCount(BasisHandHeldCamera camera, out int count)
        {
            count = 0;
            return false;
        }

        /// <summary>What to say on switching to the mode instead of its name, or null.</summary>
        public virtual string TakeHint(BasisHandHeldCamera camera) => null;

        public void AddFeature(CaptureFeature feature)
        {
            RemoveFeature(feature.Name);
            int index = 0;
            while (index < _features.Count && _features[index].Order <= feature.Order)
            {
                index++;
            }
            _features.Insert(index, feature);
            CaptureModes.MarkChanged();
        }
        public void RemoveFeature(string name)
        {
            for (int Index = _features.Count - 1; Index >= 0; Index--)
            {
                if (_features[Index].Name == name)
                {
                    _features.RemoveAt(Index);
                    CaptureModes.MarkChanged();
                }
            }
        }
    }

    /// <summary>A button beside the shutter. Shared like <see cref="CaptureMode"/>, so it holds no state of its own.</summary>
    public abstract class CaptureFeature
    {
        public abstract string Name { get; }
        public abstract int Order { get; }
        public abstract FocusableButtonState GetState(BasisHandHeldCamera camera);
        public abstract void Use(BasisHandHeldCamera camera);
        /// <summary>False greys the button out, for a setting that cannot change while recording.</summary>
        public virtual bool CanUse(BasisHandHeldCamera camera) => true;
        /// <summary>What a click of the thumbstick or the middle mouse button on the button offers to go back to, or null.</summary>
        public virtual ControlDefault DefaultFor(BasisHandHeldCamera camera) => null;
    }
}
