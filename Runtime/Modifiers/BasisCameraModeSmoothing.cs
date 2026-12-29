using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// One smoothing time for how the camera moves and one for how it turns. Both are names for values each mode already has and saves, so nothing is kept
    /// here: the advanced rows, old files and this always agree. Reading takes the slowest of a mode's values; writing sets all of them,
    /// in the proportions the mode starts with.
    /// </summary>
    public static class BasisCameraModeSmoothing
    {
        /// <summary>The slider's end, in seconds. The advanced rows go further.</summary>
        public const float Longest = 2f;
        public const string HandKey = "camera.modeSmoothing.hand";

        /// <summary>The name of the position mode whose smoothing is in use, or null when it has none: a camera that rides an anchor, is flown or looks at something from where it stands.</summary>
        public static string NameKey(BasisCameraModifierStack stack, bool flying)
        {
            BasisCameraFollowMode? mode = BasisCameraFollowModes.Of(stack);
            switch (mode)
            {
                case BasisCameraFollowMode.Free:
                    return flying || BasisCameraModifiers.DrivesRotation(stack.rotationModifier) ? null : HandKey;
                case null:
                case BasisCameraFollowMode.Anchor:
                    return null;
                default:
                    return BasisCameraFollowModes.NameKey(mode.Value);
            }
        }

        /// <summary>The same for how it aims: null while it holds its aim or keeps one typed into the panel.</summary>
        public static string AimNameKey(BasisCameraModifierStack stack) => HasAim(stack.rotationModifier) ? BasisCameraModifiers.NameKey(stack.rotationModifier) : null;
        public static bool HasAim(BasisCameraRotationModifier aim) => aim != BasisCameraRotationModifier.Hold && aim != BasisCameraRotationModifier.Custom;

        public static float GetAim(BasisCameraModifierStack stack)
        {
            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.LookAtSubject:
                    BasisComposerSettings soft = stack.SoftenedComposer();
                    return Mathf.Max(soft.horizontalDamping, soft.verticalDamping);
                case BasisCameraRotationModifier.LookAtAnchor:
                    return Mathf.Max(stack.lookAt.damping.x, stack.lookAt.damping.y);
                case BasisCameraRotationModifier.MatchSubject:
                    return Mathf.Max(stack.matchSubject.damping.x, stack.matchSubject.damping.y);
                case BasisCameraRotationModifier.AimAlongTrack:
                    return Mathf.Max(stack.trackAim.damping.x, stack.trackAim.damping.y);
                default:
                    return 0f;
            }
        }

        public static void SetAim(BasisCameraModifierStack stack, float seconds)
        {
            // The roll at twice it, as the Turn Lag row does.
            Vector3 damping = new Vector3(seconds, seconds, seconds * 2f);
            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.LookAtSubject:
                case BasisCameraRotationModifier.LookAtAnchor:
                    stack.lookAt.damping = damping;
                    // A soft aim turns by the framing regions' own lag instead.
                    if (stack.AimsSoftly)
                    {
                        stack.compose.composer.horizontalDamping = seconds;
                        stack.compose.composer.verticalDamping = seconds;
                    }
                    break;
                case BasisCameraRotationModifier.MatchSubject:
                    stack.matchSubject.damping = damping;
                    break;
                case BasisCameraRotationModifier.AimAlongTrack:
                    stack.trackAim.damping = damping;
                    break;
            }
        }

        /// <summary>Puts back what <see cref="SetAim"/> writes, as a new camera has it.</summary>
        public static void ResetAim(BasisCameraModifierStack stack)
        {
            switch (stack.rotationModifier)
            {
                case BasisCameraRotationModifier.LookAtSubject:
                case BasisCameraRotationModifier.LookAtAnchor:
                    stack.lookAt.damping = BasisCameraLookAtSettings.Default.damping;
                    if (stack.AimsSoftly)
                    {
                        BasisComposerSettings composer = BasisCameraComposeSettings.Default.composer;
                        stack.compose.composer.horizontalDamping = composer.horizontalDamping;
                        stack.compose.composer.verticalDamping = composer.verticalDamping;
                    }
                    break;
                case BasisCameraRotationModifier.MatchSubject:
                    stack.matchSubject.damping = BasisCameraMatchSubjectSettings.Default.damping;
                    break;
                case BasisCameraRotationModifier.AimAlongTrack:
                    stack.trackAim.damping = BasisCameraTrackAimSettings.Default.damping;
                    break;
            }
        }

        public static float Get(BasisCameraModifierStack stack, BasisHandHeldCameraInteractable hand, bool inVr)
        {
            switch (BasisCameraFollowModes.Of(stack))
            {
                case BasisCameraFollowMode.Free:
                    if (inVr)
                    {
                        return hand.useVRHandheldSmoothing
                            ? Mathf.Max(Mathf.Max(hand.vrHandheldPositionDamping, hand.vrHandheldYawDamping), Mathf.Max(hand.vrHandheldPitchDamping, hand.vrHandheldRollDamping))
                            : 0f;
                    }
                    return hand.useSmoothDrag ? Mathf.Max(hand.smoothDragPositionDamping, hand.smoothDragRotationDamping) : 0f;
                case BasisCameraFollowMode.Follow:
                    return FacesThem(stack) ? stack.follow.faceSmoothing : Slowest(stack.follow.damping);
                case BasisCameraFollowMode.Dolly:
                    return stack.dolly.damping;
                default:
                    return 0f;
            }
        }

        public static void Set(BasisCameraModifierStack stack, BasisHandHeldCameraInteractable hand, bool inVr, float seconds)
        {
            switch (BasisCameraFollowModes.Of(stack))
            {
                // Off leaves the times as they are, for whoever turns it on again by its switch.
                case BasisCameraFollowMode.Free:
                    if (inVr)
                    {
                        hand.useVRHandheldSmoothing = seconds > 0f;
                        if (seconds > 0f)
                        {
                            hand.SetVRStabilizationYawDamping(seconds);
                            hand.SetVRStabilizationPitchDamping(seconds);
                            hand.SetVRStabilizationRollDamping(seconds);
                            hand.SetVRStabilizationPositionDamping(seconds * 2f / 9f);
                        }
                    }
                    else
                    {
                        hand.useSmoothDrag = seconds > 0f;
                        if (seconds > 0f)
                        {
                            hand.SetSmoothDragRotationDamping(seconds);
                            hand.SetSmoothDragPositionDamping(seconds * 0.8f);
                        }
                    }
                    break;
                case BasisCameraFollowMode.Follow:
                    if (FacesThem(stack))
                    {
                        stack.follow.faceSmoothing = seconds;
                    }
                    else
                    {
                        stack.follow.damping = new Vector3(seconds * 0.7f, seconds, seconds);
                    }
                    break;
                case BasisCameraFollowMode.Dolly:
                    stack.dolly.damping = seconds;
                    break;
            }
        }

        private static bool FacesThem(BasisCameraModifierStack stack) => stack.follow.bindingMode == BasisCameraBindingMode.FaceSubject;
        private static float Slowest(Vector3 damping) => Mathf.Max(damping.x, Mathf.Max(damping.y, damping.z));
    }
}
