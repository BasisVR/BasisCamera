using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Basis.Cinematics
{
    /// <summary>What the camera's place does, as its own screen offers it. Where it points is chosen apart from it.</summary>
    public enum BasisCameraFollowMode
    {
        Free,
        Follow,
        Anchor,
        Dolly,
    }

    /// <summary>
    /// Follow modes as names for what the stack already holds: nothing is kept here, so the Position drawer and the Movement tab can never
    /// disagree.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class BasisCameraFollowModes
    {
        public static readonly IReadOnlyList<BasisCameraFollowMode> Ordered = (BasisCameraFollowMode[])System.Enum.GetValues(typeof(BasisCameraFollowMode));

        public static string NameKey(BasisCameraFollowMode mode)
        {
            switch (mode)
            {
                case BasisCameraFollowMode.Follow: return BasisCameraModifiers.NameKey(BasisCameraPositionModifier.FollowSubject);
                case BasisCameraFollowMode.Anchor: return BasisCameraModifiers.NameKey(BasisCameraPositionModifier.AttachedToAnchor);
                case BasisCameraFollowMode.Dolly: return BasisCameraModifiers.NameKey(BasisCameraPositionModifier.DollyTrack);
                default: return BasisCameraModifiers.NameKey(BasisCameraPositionModifier.FreeFly);
            }
        }

        /// <summary>The mode a stack is in, or null for a place typed into the panel, which has no name on the screen.</summary>
        public static BasisCameraFollowMode? Of(BasisCameraModifierStack stack)
        {
            switch (stack.positionModifier)
            {
                case BasisCameraPositionModifier.FollowSubject:
                    return BasisCameraFollowMode.Follow;
                case BasisCameraPositionModifier.AttachedToAnchor:
                    return BasisCameraFollowMode.Anchor;
                case BasisCameraPositionModifier.DollyTrack:
                    return BasisCameraFollowMode.Dolly;
                case BasisCameraPositionModifier.FreeFly:
                    return BasisCameraFollowMode.Free;
                default:
                    return null;
            }
        }

        /// <summary>Puts a stack into a mode and leaves how it aims alone. Returns whether anything changed.</summary>
        public static bool Apply(BasisCameraModifierStack stack, BasisCameraFollowMode mode)
        {
            if (Of(stack) == mode)
            {
                return false;
            }
            stack.positionModifier = PositionOf(mode);
            return true;
        }

        private static BasisCameraPositionModifier PositionOf(BasisCameraFollowMode mode)
        {
            switch (mode)
            {
                case BasisCameraFollowMode.Follow: return BasisCameraPositionModifier.FollowSubject;
                case BasisCameraFollowMode.Anchor: return BasisCameraPositionModifier.AttachedToAnchor;
                case BasisCameraFollowMode.Dolly: return BasisCameraPositionModifier.DollyTrack;
                default: return BasisCameraPositionModifier.FreeFly;
            }
        }

        /// <summary>How the follow offset turns with the subject. Facing them starts straight in front.</summary>
        public static void SetBinding(BasisCameraModifierStack stack, BasisCameraBindingMode binding)
        {
            if (binding == BasisCameraBindingMode.FaceSubject && stack.follow.bindingMode != binding)
            {
                stack.follow.positionOffset.x = 0f;
            }
            stack.follow.bindingMode = binding;
        }

        /// <summary>Free Fly with the aim held, once whoever it followed is gone. Who calls this leaves the camera out in the world. Returns whether the stack read them at all.</summary>
        public static bool StopFollowing(BasisCameraModifierStack stack)
        {
            bool moved = BasisCameraModifiers.NeedsSubject(stack.positionModifier)
                || (stack.positionModifier == BasisCameraPositionModifier.DollyTrack && stack.dolly.mode == BasisCameraDollyMode.FollowSubject);
            bool turned = BasisCameraModifiers.NeedsSubject(stack.rotationModifier);
            if (moved)
            {
                stack.positionModifier = BasisCameraPositionModifier.FreeFly;
            }
            if (turned)
            {
                stack.rotationModifier = BasisCameraRotationModifier.Hold;
            }
            return moved || turned;
        }
    }
}
