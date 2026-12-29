using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

public abstract partial class BasisHandHeldCameraInteractable
{
    private const float MinimumSpan = 0.012f;
    private bool twoHanded, rebased, welded, releasingLostHand;
    private BasisBoneTrackedRole firstHand;
    private Quaternion leftOffset, rightOffset, gripRotation;
    protected bool AwaitShutterRelease { get; private set; }

    private static bool Held(BasisInputWrapper hand) => hand.GetState() == BasisInteractInputState.Interacting;

    private bool CanJoinHold => PinSpace == CameraPinSpace.HandHeld && !IsFlying &&
        !BasisDeviceManagement.IsUserInDesktop() && !Held(Inputs.desktopCenterEye);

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
            joining.GetState() != BasisInteractInputState.Hovering ||
            !TryGrip(Inputs.leftHand, out Pose left) || !TryGrip(Inputs.rightHand, out Pose right)) return;

        Inputs.ChangeStateByRole(role, BasisInteractInputState.Interacting);
        twoHanded = true;
        if (role == BasisDominantHand.DominantRole)
            AwaitShutterRelease = HasState(input.CurrentInputState, InputKey);
        // The two wrist bind rotations may be quite different. Measure both
        // against the same aim so closing the second grip keeps the shot.
        gripRotation = transform.rotation * Quaternion.Inverse(TurnOf(QuarterTurns));
        leftOffset = Quaternion.Inverse(left.rotation) * gripRotation;
        rightOffset = Quaternion.Inverse(right.rotation) * gripRotation;
        input.PlaySoundEffect("grab", SMModuleAudio.ActiveMenusVolume);
        FollowGrips(left, right);
    }

    private bool TryGrip(BasisInputWrapper hand, out Pose pose)
    {
        pose = default;
        // A controller that drops tracking stays at its last pose, so the grip button alone decides when it lets go.
        if (hand.Source == null || !hand.Source.TryGetRole(out var role) || role != hand.Role ||
            hand.BoneControl == null || hand.BoneControl.HasTracked != BasisHasTracked.HasTracker) return false;

        // Match the pickup's source space, including its palm offset after IK.
        if (welded)
        {
            if (!BasisHandGrip.TryGetLocalFrame(hand.BoneControl, role == BasisBoneTrackedRole.LeftHand, out var frame)) return false;
            pose = new Pose(frame.Position, frame.Rotation);
        }
        else
        {
            BasisCalibratedCoords world = hand.BoneControl.OutgoingWorldData;
            pose = new Pose(world.position, world.rotation);
        }
        float lengthSquared = Quaternion.Dot(pose.rotation, pose.rotation);
        if (!float.IsFinite(pose.position.sqrMagnitude) || !float.IsFinite(lengthSquared) || lengthSquared < 1e-6f) return false;
        pose.rotation = Quaternion.Normalize(pose.rotation);
        return true;
    }

    private void FollowGrips(Pose left, Pose right)
    {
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

        if (GetActiveVRInput(out var active) && !TryGrip(active, out _))
            ReleaseLostHand(active);
        else base.OnInteractEnd(input);
        rebased = AwaitShutterRelease = false;
    }

    private void LeavePair(BasisInputWrapper leaving, BasisInputWrapper staying)
    {
        twoHanded = false;
        if (Held(leaving)) Inputs.ChangeStateByRole(leaving.Role, BasisInteractInputState.Ignored);
        if (!Held(staying) || !TryGrip(staying, out Pose hand))
        {
            ReleaseLostHand(staying);
            return;
        }

        firstHand = staying.Role;
        // Rebase the actual displayed pose, including drag and quarter turns.
        transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
        Quaternion inverse = Quaternion.Inverse(hand.rotation);
        InputConstraint.SetOffsetPositionAndRotation(0, inverse * (position - hand.position), inverse * rotation);
        InputConstraint.GlobalWeight = 1f;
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
        if (welded && BasisLocalAvatarDriver.CurrentlyTposing) welded = false;
        if (twoHanded)
        {
            if (!Held(Inputs.leftHand) || !TryGrip(Inputs.leftHand, out Pose left))
                LeavePair(Inputs.leftHand, Inputs.rightHand);
            else if (!Held(Inputs.rightHand) || !TryGrip(Inputs.rightHand, out Pose right))
                LeavePair(Inputs.rightHand, Inputs.leftHand);
            else if (!CanJoinHold)
            {
                if (firstHand == BasisBoneTrackedRole.LeftHand) LeavePair(Inputs.rightHand, Inputs.leftHand);
                else LeavePair(Inputs.leftHand, Inputs.rightHand);
            }
            else FollowGrips(left, right);
        }
        else if (!GetActiveVRInput(out var hand) || !TryGrip(hand, out _))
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
        if (twoHanded || releasingLostHand)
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
