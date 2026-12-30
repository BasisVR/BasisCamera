using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

/// <summary>The left grip speeds the flight up, but not while either hand is on a menu, and not with a press that began on one or held the camera.</summary>
public struct BasisCameraFlyGrip
{
    private bool pressed, spent;

    /// <summary>The press is the one that holds the camera, in flight or before it.</summary>
    public void Hold() => spent = true;

    /// <summary>A flight begins: what the grip did before counts only if it held the camera.</summary>
    public void Restart() => pressed = false;

    public bool Speeds(bool isPressed, bool holds, bool onUI)
    {
        spent = isPressed && (spent || holds || (onUI && !pressed));
        pressed = isPressed;
        return isPressed && !onUI && !spent;
    }
}

/// <summary>
/// In flight the right trigger also tilts the view with the stick. A press there takes the shot when it is let go, and none if it
/// tilted the view meanwhile or the flight ended. Turning sideways does not count.
/// </summary>
public struct BasisCameraFlyShutter
{
    private bool armed, canTilt;

    /// <summary>Whether the press takes the shot at once.</summary>
    public bool Press(bool flying, bool tilts)
    {
        armed = flying;
        canTilt = tilts;
        return !flying;
    }

    /// <summary>Whether the stick tilts the view: pushed up or down past <paramref name="rest"/> with the trigger past its threshold.</summary>
    public static bool Tilts(Vector2 stick, float rest, float trigger, float threshold) => trigger >= threshold && Mathf.Abs(stick.y) >= rest;

    public void Tilt() => armed &= !canTilt;

    public void Cancel() => armed = false;

    /// <summary>Whether the end of the press takes the shot. <paramref name="letGo"/> is false when it ended some other way.</summary>
    public bool Release(bool letGo)
    {
        bool shot = armed && letGo;
        armed = false;
        return shot;
    }
}

public abstract partial class BasisHandHeldCameraInteractable
{
    private BasisCameraFlyGrip flyGrip;
    private BasisCameraFlyShutter flyShutter;
    private BasisBoneTrackedRole shutterHand;

    private const float MinimumSpan = 0.012f;
    private enum Grip { Gone, Unseen, Seen }
    private bool twoHanded, rebased, welded, measured, releasingLostHand;
    private BasisBoneTrackedRole firstHand;
    private Quaternion leftOffset, rightOffset, gripRotation;
    protected bool AwaitShutterRelease { get; private set; }

    private static bool Held(BasisInputWrapper hand) => hand.GetState() == BasisInteractInputState.Interacting;

    private bool TryGetShutterHand(out BasisInputWrapper hand)
    {
        if (twoHanded)
        {
            return Inputs.TryGetByRole(BasisDominantHand.DominantRole, out hand) && Held(hand);
        }
        return GetActiveVRInput(out hand);
    }

    /// <summary>Whether this use of the trigger takes the shot: on the press, or in a headset's flight on letting go.</summary>
    protected bool TakesShot(BasisPickUpUseMode mode)
    {
        if (mode == BasisPickUpUseMode.OnPickUpUseDown)
        {
            if (AwaitShutterRelease)
            {
                return false;
            }
            if (!TryGetShutterHand(out BasisInputWrapper hand))
            {
                return true;
            }
            shutterHand = hand.Role;
            return flyShutter.Press(isVRFlying, hand.Role == BasisBoneTrackedRole.RightHand && !vrRightHandFlyRotateEnabled);
        }
        if (mode != BasisPickUpUseMode.OnPickUpUseUp)
        {
            return false;
        }
        // A press also ends over a menu, with the hold, and when the shutter goes to the other hand. None of these is letting go of the trigger.
        return flyShutter.Release(!releasingLostHand && TryGetShutterHand(out BasisInputWrapper letting) && letting.Role == shutterHand &&
            letting.Source != null && !HasState(letting.Source.CurrentInputState, InputKey) && !HandPointingAtUI(letting.Role));
    }

    private bool CanJoinHold => !BasisDeviceManagement.IsUserInDesktop() && !Held(Inputs.desktopCenterEye);

    private bool CanTargetBody => isActiveAndEnabled && (!Inputs.AnyInteracting() || CanJoinHold);
    public override bool CanHover(BasisInput input) => CanTargetBody && base.CanHover(input);
    public override bool CanInteract(BasisInput input) => CanTargetBody && base.CanInteract(input);
    public override bool CanDirectGrab(BasisInput input) => CanTargetBody && base.CanDirectGrab(input);

    public override void OnInteractStart(BasisInput input)
    {
        if (!Inputs.AnyInteracting())
        {
            base.OnInteractStart(input);
            if (GetActiveVRInput(out BasisInputWrapper hand))
            {
                firstHand = hand.Role;
                welded = WeldToHand && !BasisLocalAvatarDriver.CurrentlyTposing &&
                    BasisHandGrip.TryGetLocalFrame(hand.BoneControl, hand.Role == BasisBoneTrackedRole.LeftHand, out _);
            }
            return;
        }

        // The second grip is part of the same pickup, including during its initial
        // grab cooldown. Keep its physics, use events and update loop alive.
        if (!CanJoinHold || twoHanded || BasisNetworkModeration.PropGrabbingBlockedLocally ||
            !input.TryGetRole(out var role) || role == firstHand ||
            !Inputs.TryGetByRole(role, out var joining) || joining.Source != input ||
            joining.GetState() != BasisInteractInputState.Hovering || Inputs.leftHand.Source == null || Inputs.leftHand.Source.PoseLost ||
            Inputs.rightHand.Source == null || Inputs.rightHand.Source.PoseLost ||
            GripOf(Inputs.leftHand, out Pose left) != Grip.Seen || GripOf(Inputs.rightHand, out Pose right) != Grip.Seen) return;

        Inputs.ChangeStateByRole(role, BasisInteractInputState.Interacting);
        twoHanded = true;
        if (role == BasisDominantHand.DominantRole)
            AwaitShutterRelease = HasState(input.CurrentInputState, InputKey);
        gripRotation = transform.rotation * Quaternion.Inverse(TurnOf(QuarterTurns));
        measured = false;
        input.PlaySoundEffect("grab", SMModuleAudio.ActiveMenusVolume);
        FollowGrips(left, right);
    }

    /// <summary>
    /// A hand is gone with its device. One without a pose for now, or without a palm while the avatar changes, still
    /// holds the camera, which stays where it is until the hand is seen again.
    /// </summary>
    private Grip GripOf(BasisInputWrapper hand, out Pose pose)
    {
        pose = default;
        if (hand.Source == null || !hand.Source.TryGetRole(out var role) || role != hand.Role ||
            hand.BoneControl == null || hand.BoneControl.HasTracked != BasisHasTracked.HasTracker) return Grip.Gone;

        BasisCalibratedCoords world = hand.BoneControl.InteractionWorldData;
        if (!TryNormalize(world.position, world.rotation, out pose)) return Grip.Gone;
        if (hand.Source.PointerPoseLost) return Grip.Unseen;
        if (!welded) return Grip.Seen;

        // Match the pickup's source space, including its palm offset after IK.
        return BasisHandGrip.TryGetLocalFrame(hand.BoneControl, role == BasisBoneTrackedRole.LeftHand, out var frame) &&
            TryNormalize(frame.Position, frame.Rotation, out pose) ? Grip.Seen : Grip.Unseen;
    }

    private static bool TryNormalize(Vector3 position, Quaternion rotation, out Pose pose)
    {
        pose = default;
        float lengthSquared = Quaternion.Dot(rotation, rotation);
        if (!float.IsFinite(position.sqrMagnitude) || !float.IsFinite(lengthSquared) || lengthSquared < 1e-6f) return false;
        pose = new Pose(position, Quaternion.Normalize(rotation));
        return true;
    }

    private void FollowGrips(Pose left, Pose right)
    {
        if (!measured)
        {
            // The two wrist bind rotations may be quite different. Measure both
            // against the same aim so closing the second grip keeps the shot.
            measured = true;
            leftOffset = Quaternion.Inverse(left.rotation) * gripRotation;
            rightOffset = Quaternion.Inverse(right.rotation) * gripRotation;
        }
        Vector3 span = right.position - left.position;
        if (span.sqrMagnitude >= MinimumSpan * MinimumSpan)
        {
            Quaternion a = left.rotation * leftOffset, b = right.rotation * rightOffset;
            // At a half turn the two possible wrist averages disagree by 180 degrees.
            if (Mathf.Abs(Quaternion.Dot(a, b)) > 0.01f)
            {
                Quaternion average = Quaternion.Slerp(a, b, 0.5f);
                Vector3 side = span.normalized;
                // Crossing through zero reverses the span, not the view.
                if (Vector3.Dot(side, gripRotation * Vector3.right) < 0f) side = -side;
                Vector3 wristRight = average * Vector3.right;
                if (Vector3.Dot(wristRight, side) > -0.999f)
                    gripRotation = Quaternion.FromToRotation(wristRight, side) * average;
            }
        }

        // The prefab's root is the centre of Screen. The collider and lens
        // sit further forward and keep their own offsets.
        transform.SetPositionAndRotation((left.position + right.position) * 0.5f, gripRotation * TurnOf(QuarterTurns));
    }

    public override void OnInteractEnd(BasisInput input)
    {
        if (twoHanded)
        {
            if (input == Inputs.leftHand.Source) LeavePair(Inputs.leftHand, Inputs.rightHand);
            else if (input == Inputs.rightHand.Source) LeavePair(Inputs.rightHand, Inputs.leftHand);
            return;
        }

        if (GetActiveVRInput(out var active) && GripOf(active, out _) != Grip.Seen)
            ReleaseLostHand(active);
        else base.OnInteractEnd(input);
        rebased = AwaitShutterRelease = false;
    }

    private void LeavePair(BasisInputWrapper leaving, BasisInputWrapper staying)
    {
        twoHanded = false;
        if (Held(leaving)) Inputs.ChangeStateByRole(leaving.Role, BasisInteractInputState.Ignored);
        Grip grip = GripOf(staying, out Pose hand);
        if (!Held(staying) || grip == Grip.Gone)
        {
            ReleaseLostHand(staying);
            return;
        }

        firstHand = staying.Role;
        // Rebase the actual displayed pose, including drag and quarter turns.
        if (welded && grip == Grip.Seen)
        {
            transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            Quaternion inverse = Quaternion.Inverse(hand.rotation);
            InputConstraint.SetOffsetPositionAndRotation(0, inverse * (position - hand.position), inverse * rotation);
            InputConstraint.GlobalWeight = 1f;
        }
        else
        {
            welded = false;
            BasisCalibratedCoords bone = staying.BoneControl.InteractionWorldData;
            RebaseHoldOntoSource(bone.position, bone.rotation);
        }
        rebased = true;
        AwaitShutterRelease = HasState(staying.Source.CurrentInputState, InputKey);
    }

    private void ReleaseLostHand(BasisInputWrapper hand)
    {
        if (Held(hand) && hand.Source != null && hand.BoneControl != null &&
            hand.Source.TryGetRole(out var role) && role == hand.Role)
        {
            releasingLostHand = true;
            base.OnInteractEnd(hand.Source);
            releasingLostHand = false;
        }
        else
        {
            // Device removal can clear the wrapper before the release callback.
            if (Held(hand)) Inputs.RemoveByRole(hand.Role);
            RequiresUpdateLoop = false;
            InputConstraint.Enabled = false;
        }
        rebased = AwaitShutterRelease = false;
    }

    private void UpdateCameraGrips()
    {
        if (welded && BasisLocalAvatarDriver.CurrentlyTposing)
        {
            // The wrist bones are turned differently from the palms.
            welded = measured = false;
        }
        if (twoHanded)
        {
            Grip leftGrip = GripOf(Inputs.leftHand, out Pose left), rightGrip = GripOf(Inputs.rightHand, out Pose right);
            if (!Held(Inputs.leftHand) || leftGrip == Grip.Gone)
                LeavePair(Inputs.leftHand, Inputs.rightHand);
            else if (!Held(Inputs.rightHand) || rightGrip == Grip.Gone)
                LeavePair(Inputs.rightHand, Inputs.leftHand);
            else if (!CanJoinHold)
            {
                if (firstHand == BasisBoneTrackedRole.LeftHand) LeavePair(Inputs.rightHand, Inputs.leftHand);
                else LeavePair(Inputs.leftHand, Inputs.rightHand);
            }
            else if (leftGrip == Grip.Seen && rightGrip == Grip.Seen) FollowGrips(left, right);
        }
        else if (!GetActiveVRInput(out var hand) || GripOf(hand, out _) == Grip.Gone)
        {
            ReleaseLostHand(hand);
        }
    }

    public override void InputUpdate()
    {
        if (BasisDeviceManagement.IsUserInDesktop())
        {
            base.InputUpdate();
            return;
        }

        UpdateCameraGrips();
        if (!RequiresUpdateLoop) return;
        if (Held(Inputs.leftHand))
        {
            flyGrip.Hold();
        }
        if (AwaitShutterRelease && Inputs.TryGetByRole(twoHanded ? BasisDominantHand.DominantRole : firstHand, out var active) &&
            !HasState(active.Source.CurrentInputState, InputKey)) AwaitShutterRelease = false;

        // Keep the pickup's single, UI-aware trigger poll. Resize remains the
        // existing free-hand gesture, never a side effect of aiming or shooting.
        bool suspendResize = enableScaleWithGesture &&
            (twoHanded || Inputs.leftHand.Source == null || Inputs.rightHand.Source == null);
        if (suspendResize) enableScaleWithGesture = false;
        try { base.InputUpdate(); }
        finally { if (suspendResize) enableScaleWithGesture = true; }
    }

    protected override void ApplyHeldPose(ref Vector3 position, ref Quaternion rotation)
    {
        if (twoHanded || releasingLostHand || (GetActiveVRInput(out var hand) && GripOf(hand, out _) == Grip.Unseen))
        {
            transform.GetPositionAndRotation(out position, out rotation);
            return;
        }
        if (rebased && InputConstraint.GlobalWeight < 1f)
        {
            // A quick join and release can finish before the first grab's
            // fly-in. Its old rest pose must no longer pull on the camera.
            InputConstraint.GlobalWeight = 1f;
            InputConstraint.Evaluate(out position, out rotation);
        }
        base.ApplyHeldPose(ref position, ref rotation);
    }
}
