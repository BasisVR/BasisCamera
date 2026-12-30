using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.Devices.Desktop;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.InputSystem;
using Basis.Scripts.Device_Management;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Cinematics;
using Basis.Scripts.Networking.NetworkedAvatar;

/// <summary>
/// Interactable handheld/fly camera controller:
/// - Pins the capture camera to handheld, playspace, or world space
/// - Provides a desktop “fly” mode with smoothed movement/rotation, momentum, and auto-leveling
/// - Locks/unlocks player controls while interacting
/// </summary>
[AutoStaticsCleanup]
public abstract partial class BasisHandHeldCameraInteractable : BasisPickupInteractable
{
    /// <summary>Owning handheld camera component and metadata.</summary>
    public BasisHandHeldCamera HHC;

    /// <summary>Reference to the camera UI for orientation updates.</summary>
    private BasisHandHeldCameraUI cameraUI;

    [Header("Camera Settings")]
    /// <summary>Space to which the capture camera is pinned.</summary>
    public CameraPinSpace PinSpace = CameraPinSpace.HandHeld;

    [Header("Flying Camera Settings")]
    /// <summary>Base fly speed (units/second).</summary>
    public float flySpeed = 2f;

    /// <summary>Multiplier applied when fast-move is held.</summary>
    public float flyFastMultiplier = 3f;

    /// <summary>Acceleration toward target velocity.</summary>
    public float flyAcceleration = 10f;

    /// <summary>Deceleration factor when no input (used with momentum).</summary>
    public float flyDeceleration = 8f;

    /// <summary>Position smoothing factor while flying.</summary>
    public float flyMovementSmoothing = 12f;

    /// <summary>How long the camera takes to get going and to drift to a stop, against its usual. 0 does both at once.</summary>
    [Range(0f, MaxFlyGlide)]
    public float flyGlide = 1f;

    public const float MaxFlyGlide = 3f, MaxFlyTurnSmoothing = 3f;
    public void SetFlyGlide(float factor) => flyGlide = Mathf.Clamp(factor, 0f, MaxFlyGlide);
    public void SetFlyTurnSmoothing(float factor) => flyTurnSmoothing = Mathf.Clamp(factor, 0f, MaxFlyTurnSmoothing);

    public const float MinFlySpeed = 0.25f, MaxFlySpeed = 20f;

    public void SetFlySpeed(float metresPerSecond) => flySpeed = Mathf.Clamp(metresPerSecond, MinFlySpeed, MaxFlySpeed);
    public const float MinFlyClimbSpeed = 0.25f, MaxFlyClimbSpeed = 8f, MinFlyFastMultiplier = 1f, MaxFlyFastMultiplier = 10f;
    public const float MinFlyTurnSpeed = 15f, MaxFlyTurnSpeed = 240f, MinFlyMouseSensitivity = 0.05f, MaxFlyMouseSensitivity = 3f;
    public void SetFlyClimbSpeed(float metresPerSecond) => vrFlyElevationSpeed = Mathf.Clamp(metresPerSecond, MinFlyClimbSpeed, MaxFlyClimbSpeed);
    public void SetFlyFastMultiplier(float multiplier) => flyFastMultiplier = Mathf.Clamp(multiplier, MinFlyFastMultiplier, MaxFlyFastMultiplier);
    public void SetFlyTurnSpeed(float degreesPerSecond) => vrFlyTurnSpeed = Mathf.Clamp(degreesPerSecond, MinFlyTurnSpeed, MaxFlyTurnSpeed);
    public void SetFlyMouseSensitivity(float sensitivity) => mouseSensitivity = Mathf.Clamp(sensitivity, MinFlyMouseSensitivity, MaxFlyMouseSensitivity);
    public const float MinFlyReturnDelay = 0f, MaxFlyReturnDelay = 10f;
    public bool flyReturns;
    public float flyReturnDelay = 2f;
    public void SetFlyReturnDelay(float seconds) => flyReturnDelay = Mathf.Clamp(seconds, MinFlyReturnDelay, MaxFlyReturnDelay);

    public bool showFlyOnMainMenu;
    public static event System.Action OnFlyStateChanged;
    public static event System.Action OnFlyMenuVisibilityChanged;

    public void SetShowFlyOnMainMenu(bool enabled)
    {
        if (showFlyOnMainMenu == enabled) return;
        showFlyOnMainMenu = enabled;
        OnFlyMenuVisibilityChanged?.Invoke();
    }

    [Header("Camera Rotation")]
    /// <summary>Mouse sensitivity for fly rotation.</summary>
    public float mouseSensitivity = 0.5f;

    /// <summary>Smoothing applied to fly rotation changes.</summary>
    [Range(5f, 25f)]
    public float rotationSmoothing = 15f;

    /// <summary>How long turning takes to follow the mouse or the stick, against its usual. 0 follows at once.</summary>
    [Range(0f, MaxFlyTurnSmoothing)]
    public float flyTurnSmoothing = 1f;

    /// <summary>Degrees per second the VR fly stick yaws the camera at full deflection.</summary>
    [Range(15f, 240f)]
    public float vrFlyTurnSpeed = 90f;

    /// <summary>Metres per second the VR fly stick raises or lowers the camera at full deflection.</summary>
    [Range(0.25f, 8f)]
    public float vrFlyElevationSpeed = 2f;

    /// <summary>
    /// On, VR fly's forward/strafe follow wherever the lens is actually aimed, pitch included — point
    /// the camera down and pushing forward dives it, matching how desktop's WASD has always flown
    /// relative to the full look direction. Off restores the earlier level-glide behaviour: forward
    /// always slides horizontally no matter how the lens is tipped, and only the separate elevation
    /// axis climbs — the shot some dolly-style shots want. Strafe is unaffected either way: yaw and
    /// pitch alone never tilt the right vector off horizontal, only roll does, and the operator never
    /// rolls the camera on its own. See <see cref="FlyTranslationFrame"/>.
    /// </summary>
    public bool vrFlyMovementFollowsPitch = true;

    public void SetVRFlyMovementFollowsPitch(bool enabled) => vrFlyMovementFollowsPitch = enabled;

    [Header("VR Hand Tracked Fly")]
    /// <summary>
    /// While flying in VR, the left hand's own tracked position and rotation — offset from
    /// wherever the hand was when tracking last engaged — steer the camera directly in place of
    /// the left stick: move your hand away from that point and the camera flies that way through
    /// the same accel/momentum the stick already uses; twist your hand and the camera turns.
    /// Elevation rides the hand's own height rather than the right stick's, since a hand — unlike
    /// a 2D stick — already has a vertical axis of its own to spend.
    /// </summary>
    public bool vrLeftHandFlyEnabled = false;

    /// <summary>
    /// While flying in VR, the right hand's own tracked rotation — offset from wherever it was
    /// when tracking last engaged — turns the camera in place of the right stick's yaw/pitch.
    /// Adds to whatever <see cref="vrLeftHandFlyEnabled"/> is already contributing rather than
    /// replacing it, so both hands can steer the look at once; the right stick's elevation axis
    /// is untouched.
    /// </summary>
    public bool vrRightHandFlyRotateEnabled = false;

    /// <summary>Metres of hand offset below which hand-fly translation reports zero — filters hand tremor near neutral.</summary>
    [Range(MinHandFlyMoveDeadzone, MaxHandFlyMoveDeadzone)]
    public float vrHandFlyMoveDeadzone = 0.02f;

    /// <summary>Metres a tracked hand must move from its neutral point for full-speed hand-fly translation.</summary>
    [Range(MinHandFlyMoveReach, MaxHandFlyMoveReach)]
    public float vrHandFlyMoveReach = 0.25f;

    /// <summary>Overall gain on the hand-fly translation contribution, on top of the deadzone/reach curve.</summary>
    [Range(MinHandFlySensitivity, MaxHandFlySensitivity)]
    public float vrHandFlyMoveSensitivity = 1f;

    /// <summary>Degrees of hand rotation below which hand-fly turning reports zero — filters wrist tremor near neutral.</summary>
    [Range(MinHandFlyTurnDeadzone, MaxHandFlyTurnDeadzone)]
    public float vrHandFlyTurnDeadzone = 4f;

    /// <summary>Degrees a tracked hand must turn from its neutral orientation for full-rate hand-fly rotation.</summary>
    [Range(MinHandFlyTurnReach, MaxHandFlyTurnReach)]
    public float vrHandFlyTurnReach = 45f;

    /// <summary>Overall gain on the hand-fly rotation contribution (both hands), on top of the deadzone/reach curve.</summary>
    [Range(MinHandFlySensitivity, MaxHandFlySensitivity)]
    public float vrHandFlyTurnSensitivity = 1f;

    public const float MinHandFlyMoveDeadzone = 0f, MaxHandFlyMoveDeadzone = 0.15f;
    public const float MinHandFlyMoveReach = 0.05f, MaxHandFlyMoveReach = 0.75f;
    public const float MinHandFlyTurnDeadzone = 0f, MaxHandFlyTurnDeadzone = 20f;
    public const float MinHandFlyTurnReach = 10f, MaxHandFlyTurnReach = 90f;
    public const float MinHandFlySensitivity = 0.1f, MaxHandFlySensitivity = 2.5f;

    public void SetVRLeftHandFlyEnabled(bool enabled)
    {
        if (vrLeftHandFlyEnabled == enabled) return;
        vrLeftHandFlyEnabled = enabled;
        leftHandFlyPrimed = false;
    }

    public void SetVRRightHandFlyRotateEnabled(bool enabled)
    {
        if (vrRightHandFlyRotateEnabled == enabled) return;
        vrRightHandFlyRotateEnabled = enabled;
        rightHandFlyRotatePrimed = false;
    }

    public void SetHandFlyMoveDeadzone(float metres) => vrHandFlyMoveDeadzone = Mathf.Clamp(metres, MinHandFlyMoveDeadzone, MaxHandFlyMoveDeadzone);
    public void SetHandFlyMoveReach(float metres) => vrHandFlyMoveReach = Mathf.Clamp(metres, MinHandFlyMoveReach, MaxHandFlyMoveReach);
    public void SetHandFlyMoveSensitivity(float multiplier) => vrHandFlyMoveSensitivity = Mathf.Clamp(multiplier, MinHandFlySensitivity, MaxHandFlySensitivity);
    public void SetHandFlyTurnDeadzone(float degrees) => vrHandFlyTurnDeadzone = Mathf.Clamp(degrees, MinHandFlyTurnDeadzone, MaxHandFlyTurnDeadzone);
    public void SetHandFlyTurnReach(float degrees) => vrHandFlyTurnReach = Mathf.Clamp(degrees, MinHandFlyTurnReach, MaxHandFlyTurnReach);
    public void SetHandFlyTurnSensitivity(float multiplier) => vrHandFlyTurnSensitivity = Mathf.Clamp(multiplier, MinHandFlySensitivity, MaxHandFlySensitivity);

    // Neutral pose each hand-fly toggle steers as a deflection from — see TryGetHandFlyPose.
    private bool leftHandFlyPrimed;
    private Vector3 leftHandFlyNeutralPos;
    private Quaternion leftHandFlyNeutralRot = Quaternion.identity;
    private bool rightHandFlyRotatePrimed;
    private Vector3 rightHandFlyRotateNeutralPos;
    private Quaternion rightHandFlyRotateNeutralRot = Quaternion.identity;

    [Header("Cinematic Controls")]
    /// <summary>Whether to use momentum/inertia for movement.</summary>
    public bool useMomentum = true;

    /// <summary>How quickly momentum falls off.</summary>
    [Range(2f, 12f)]
    public float inertiaDamping = 5f;

    /// <summary>Automatically level the horizon by easing camera roll toward zero.</summary>
    public bool useAutoLeveling = false;

    /// <summary>Strength of the auto-leveling force.</summary>
    public float autoLevelStrength = 2f;

    /// <summary>
    /// Whether the detached camera rolls with the grip that is flying it — the puck, or the knob on
    /// the wireframe. Off, the default, twisting the grip aims the camera without tilting the
    /// picture: the horizon is put back flat every frame, which is the whole of what this does. On,
    /// the grip's roll goes through, which is how the camera is turned on its side for a portrait
    /// frame. Only the selfie-stick grip reads it. The fly controls have no roll axis on either
    /// platform, and a camera in the hand rolls with that hand as it always has.
    /// </summary>
    public bool cameraRollEnabled = false;

    public void SetCameraRollEnabled(bool enabled) => cameraRollEnabled = enabled;

    /// <summary>Extra damping applied to cinematic motion.</summary>
    [Range(0.1f, 0.9f)]
    public float cinematicDamping = 0.8f;

    [Header("VR Handheld Stabilization")]
    public bool useVRHandheldSmoothing = false;

    /// <summary>Seconds the capture camera takes to close the distance to the pose the prop holds.</summary>
    [Range(MinStabilizationDamping, MaxStabilizationDamping)]
    public float vrHandheldPositionDamping = 0.2f;

    /// <summary>Seconds it takes to follow the prop turning left or right.</summary>
    [Range(MinStabilizationDamping, MaxStabilizationDamping)]
    public float vrHandheldYawDamping = 0.9f;

    /// <summary>Seconds it takes to follow the prop tilting up or down.</summary>
    [Range(MinStabilizationDamping, MaxStabilizationDamping)]
    public float vrHandheldPitchDamping = 0.9f;

    /// <summary>Seconds it takes to follow the prop rolling. Raise it to hold a horizon through a turn.</summary>
    [Range(MinStabilizationDamping, MaxStabilizationDamping)]
    public float vrHandheldRollDamping = 0.9f;

    /// <summary>
    /// Stabilization tracks the lens. A long lens magnifies the same shake, so zooming in holds the
    /// camera harder and zooming back out hands it to the operator again.
    /// </summary>
    public bool zoomStabilization = true;

    /// <summary>Exponent on the focal-length ratio: 1 is the optical amount, higher exaggerates it.</summary>
    [Range(MinZoomStabilizationResponse, MaxZoomStabilizationResponse)]
    public float zoomStabilizationResponse = 1f;

    /// <summary>Least the stabilization may be scaled to, at the wide end of the zoom.</summary>
    [Range(MinZoomStabilizationScale, 1f)]
    public float zoomStabilizationMinScale = 0.35f;

    /// <summary>Most it may be scaled to, at the long end.</summary>
    [Range(1f, MaxZoomStabilizationScale)]
    public float zoomStabilizationMaxScale = 4f;

    public const float MinStabilizationDamping = 0.02f;
    public const float MaxStabilizationDamping = 2f;
    public const float MinZoomStabilizationResponse = 0.25f;
    public const float MaxZoomStabilizationResponse = 3f;
    public const float MinZoomStabilizationScale = 0.1f;
    public const float MaxZoomStabilizationScale = 8f;

    /// <summary>The field of view the damping sliders read at, matching the camera's own default.</summary>
    public const float StabilizationReferenceFov = 40f;

    /// <summary>
    /// Sets how long the lens takes to catch up with the prop, clamped back into the range the panel
    /// promises — a settings file is text on disk and can name any number at all.
    /// </summary>
    public void SetVRStabilizationPositionDamping(float seconds)
        => vrHandheldPositionDamping = Mathf.Clamp(seconds, MinStabilizationDamping, MaxStabilizationDamping);

    /// <inheritdoc cref="SetVRStabilizationPositionDamping"/>
    public void SetVRStabilizationYawDamping(float seconds)
        => vrHandheldYawDamping = Mathf.Clamp(seconds, MinStabilizationDamping, MaxStabilizationDamping);

    /// <inheritdoc cref="SetVRStabilizationPositionDamping"/>
    public void SetVRStabilizationPitchDamping(float seconds)
        => vrHandheldPitchDamping = Mathf.Clamp(seconds, MinStabilizationDamping, MaxStabilizationDamping);

    /// <inheritdoc cref="SetVRStabilizationPositionDamping"/>
    public void SetVRStabilizationRollDamping(float seconds)
        => vrHandheldRollDamping = Mathf.Clamp(seconds, MinStabilizationDamping, MaxStabilizationDamping);

    /// <inheritdoc cref="SetVRStabilizationPositionDamping"/>
    public void SetZoomStabilizationResponse(float response)
        => zoomStabilizationResponse = Mathf.Clamp(response, MinZoomStabilizationResponse, MaxZoomStabilizationResponse);

    /// <inheritdoc cref="SetVRStabilizationPositionDamping"/>
    public void SetZoomStabilizationMinScale(float scale)
        => zoomStabilizationMinScale = Mathf.Clamp(scale, MinZoomStabilizationScale, 1f);

    /// <inheritdoc cref="SetVRStabilizationPositionDamping"/>
    public void SetZoomStabilizationMaxScale(float scale)
        => zoomStabilizationMaxScale = Mathf.Clamp(scale, 1f, MaxZoomStabilizationScale);

    /// <summary>
    /// How far where the lens is stretches the damping times, 1 at <see cref="StabilizationReferenceFov"/>.
    /// Both the stabilizer and the smooth drag are scaled by it, so the setting reads the same
    /// whichever of the two is carrying the shot.
    /// </summary>
    public float ZoomStabilizationScale
        => zoomStabilization && HHC != null && HHC.captureCamera != null
            ? SolveZoomStabilizationScale(HHC.captureCamera.fieldOfView, zoomStabilizationResponse,
                zoomStabilizationMinScale, zoomStabilizationMaxScale)
            : 1f;

    /// <summary>
    /// Focal length is what magnifies a shake and it goes as the cotangent of the half angle, so a
    /// 20° lens is shaken about twice as hard as the 40° the sliders were set at. Clamped either
    /// side so neither end of the zoom can run the damping away from what was asked for.
    /// </summary>
    public static float SolveZoomStabilizationScale(float fieldOfView, float response, float minScale, float maxScale)
    {
        float half = Mathf.Tan(Mathf.Clamp(fieldOfView, 1f, 179f) * 0.5f * Mathf.Deg2Rad);
        float reference = Mathf.Tan(StabilizationReferenceFov * 0.5f * Mathf.Deg2Rad);
        float scale = Mathf.Pow(reference / Mathf.Max(1e-4f, half), Mathf.Max(0f, response));
        return Mathf.Clamp(scale, Mathf.Min(minScale, maxScale), Mathf.Max(minScale, maxScale));
    }

    /// <summary>
    /// One step of the rotational stabilizer. Each axis gets its own damp time in the camera's own
    /// frame, so a shot can swing freely with a turn while the tilt and the horizon are still held.
    ///
    /// <para>Three equal times take the slerp instead. It is the same motion, and it avoids the
    /// euler decomposition the per-axis path needs — which has nothing to split yaw from roll with
    /// while the camera is pointed at the floor.</para>
    /// </summary>
    public static Quaternion SolveStabilizedRotation(Quaternion current, Quaternion target,
        float pitchDamping, float yawDamping, float rollDamping, float deltaTime)
    {
        if (Mathf.Approximately(pitchDamping, yawDamping) && Mathf.Approximately(yawDamping, rollDamping))
        {
            return BasisCameraDamping.ApproachRotation(current, target, yawDamping, deltaTime);
        }

        return BasisCameraDamping.ApproachRotation(current, target,
            new Vector3(pitchDamping, yawDamping, rollDamping), deltaTime);
    }

    private Vector3 smoothedHandheldWorldPos;
    private Quaternion smoothedHandheldWorldRot = Quaternion.identity;
    private bool handheldSmoothingInitialized = false;

    [Header("Smooth Drag")]
    /// <summary>
    /// While the camera is held, the body eases toward the hand rather than being locked to it, so
    /// dragging it swings it in behind the move and lets it settle once the hand stops.
    /// </summary>
    public bool useSmoothDrag = false;

    /// <summary>Seconds the body takes to close the distance to the hand.</summary>
    [Range(MinSmoothDragDamping, MaxSmoothDragDamping)]
    public float smoothDragPositionDamping = 0.4f;

    /// <summary>Seconds the body takes to close the angle to the hand.</summary>
    [Range(MinSmoothDragDamping, MaxSmoothDragDamping)]
    public float smoothDragRotationDamping = 0.5f;

    /// <summary>How far the body may ever trail the hand, in metres at default avatar height.</summary>
    [Range(MinSmoothDragDistance, MaxSmoothDragDistance)]
    public float smoothDragMaxDistance = 0.25f;

    public const float MinSmoothDragDamping = 0.05f;
    public const float MaxSmoothDragDamping = 1.5f;
    public const float MinSmoothDragDistance = 0.05f;
    public const float MaxSmoothDragDistance = 1f;

    private Vector3 smoothDragPosition;
    private Quaternion smoothDragRotation = Quaternion.identity;
    private bool smoothDragInitialized;

    /// <summary>
    /// Sets how long the body takes to reach the hand, clamped back into the range the panel
    /// promises — a settings file is text on disk and can name any number at all.
    /// </summary>
    public void SetSmoothDragPositionDamping(float seconds)
        => smoothDragPositionDamping = Mathf.Clamp(seconds, MinSmoothDragDamping, MaxSmoothDragDamping);

    /// <inheritdoc cref="SetSmoothDragPositionDamping"/>
    public void SetSmoothDragRotationDamping(float seconds)
        => smoothDragRotationDamping = Mathf.Clamp(seconds, MinSmoothDragDamping, MaxSmoothDragDamping);

    /// <inheritdoc cref="SetSmoothDragPositionDamping"/>
    public void SetSmoothDragMaxDistance(float metres)
        => smoothDragMaxDistance = Mathf.Clamp(metres, MinSmoothDragDistance, MaxSmoothDragDistance);

    // --- internal values / locks ---
    private readonly BasisLocks.LockContext LookLock = BasisLocks.GetContext(BasisLocks.LookRotation);
    private readonly BasisLocks.LockContext MovementLock = BasisLocks.GetContext(BasisLocks.Movement);
    private readonly BasisLocks.LockContext CrouchingLock = BasisLocks.GetContext(BasisLocks.Crouching);
    private readonly BasisLocks.LockContext PointerLock = BasisLocks.GetContext(BasisLocks.DesktopPointer);

    /// <summary>Capture camera’s starting local position (handheld mode baseline).</summary>
    private Vector3 cameraStartingLocalPos;

    /// <summary>Capture camera’s starting local rotation (handheld mode baseline).</summary>
    private Quaternion cameraStartingLocalRot;

    // Modes / orientation
    private BasisCameraOrientation currentOrientation = BasisCameraOrientation.Landscape;
    private float orientationCheckCooldown = 0f;

    [SerializeReference] private BasisParentConstraint cameraPinConstraint;
    [SerializeReference] private BasisFlyCamera flyCamera;

    private const float cameraDefaultScale = 1f;

    [Tooltip("Width and height in metres, at normal size, that has to fit in the desktop view. Larger than the body, so the world stays visible around it.")]
    public Vector2 desktopFitSize = new Vector2(0.56f, 0.315f);

    [Tooltip("Fraction of the desktop view the camera is allowed to cover before it is scaled down.")]
    [Range(0.1f, 1f)] public float desktopScreenFitFraction = 0.85f;

    [Tooltip("Fraction of the spawn offset the camera is pulled toward the desktop eye. Lower is closer.")]
    public float desktopEyeDistanceScale = 0.325f;

    private Vector3 desktopSpawnOffset = Vector3.forward;
    private Quaternion desktopOffsetRotation = Quaternion.identity;

    [Header("Follow Target")]
    [Tooltip("What the depth of field keeps in focus.")]
    public BasisCameraFocusMode focusMode = BasisCameraFocusMode.PressedPerson;
    /// <summary>Whether the focus stays on whoever the camera films.</summary>
    public bool autoFocusFollowSubject
    {
        get => focusMode == BasisCameraFocusMode.Subject;
        set => focusMode = value ? BasisCameraFocusMode.Subject : focusMode == BasisCameraFocusMode.Subject ? BasisCameraFocusMode.PressedPerson : focusMode;
    }

    [Tooltip("Network id of the remote player to follow. Only meaningful while followTargetBound is set.")]
    public ushort followTargetPlayerId = 0;

    /// <summary>
    /// Whether <see cref="followTargetPlayerId"/> is bound to a networked player. Every net id is a
    /// valid target — LiteNetLib hands peer ids out from zero up, so the first player to join is id
    /// 0 — which is why the binding is carried by this flag rather than by a reserved id value.
    /// Read it through <see cref="TryGetFollowTargetPlayer"/> rather than testing the id.
    /// </summary>
    public bool followTargetBound = false;

    /// <summary>Bind the follow target to a networked player.</summary>
    public void SetFollowTargetPlayer(ushort netId)
    {
        ClearFollowTargetProp();
        followTargetPlayerId = netId;
        followTargetBound = true;
        followTargetLost = false;
    }

    /// <summary>Release the follow target back to the local player.</summary>
    public void ClearFollowTargetPlayer()
    {
        ClearFollowTargetProp();
        followTargetPlayerId = 0;
        followTargetBound = false;
        followTargetLost = false;
    }

    private string followPropId;
    private Transform followPropBody;
    private Bounds followPropBounds;

    /// <summary>The spawned prop being followed, or null while the target is a player.</summary>
    public string FollowTargetPropId => followPropId;

    public bool IsFollowingProp => followPropId != null;
    protected Transform FollowedPropBody => followPropBody;

    /// <summary>Bind the follow target to a spawned prop.</summary>
    public bool SetFollowTargetProp(string loadedNetId)
    {
        if (!BasisCameraPropTargets.TryResolve(loadedNetId, out Transform body, out _))
        {
            return false;
        }
        SetFollowTargetProp(loadedNetId, body);
        return true;
    }

    internal void SetFollowTargetProp(string loadedNetId, Transform body)
    {
        ClearFollowTargetPlayer();
        followPropId = loadedNetId;
        followPropBody = body;
        followPropBounds = BasisCameraPropTargets.Measure(body);
    }

    private void ClearFollowTargetProp()
    {
        followPropId = null;
        followPropBody = null;
    }

    /// <summary>The net id being followed, when one is bound. False means the local player.</summary>
    public bool TryGetFollowTargetPlayer(out ushort netId)
    {
        netId = followTargetPlayerId;
        return followTargetBound;
    }

    public bool IsFollowingRemotePlayer => followTargetBound;

    /// <summary>Resolved pose of whoever the camera follows — local player or a remote — in world space.</summary>
    private struct FollowSubject
    {
        public bool Valid;
        public bool IsRemote;       // resolved from a remote player rather than the local one
        public Vector3 AnchorPos;   // where the camera is placed relative to (centre of mass or root)
        public Vector3 GroundPos;   // the subject's feet, for the feet-relative aim helper
        public Quaternion Yaw;      // yaw-only facing of the subject
        public Vector3 LookPoint;   // head-height point to aim at and focus on
        public float Scale;         // avatar-to-default scale for offset sizing
    }

    /// <summary>True while the fly controls have the camera, so it is off in the world somewhere.</summary>
    public bool IsFlying => pauseMove || isVRFlying;

    /// <inheritdoc/>
    protected override bool DesktopMiddleClickReserved => true;

    /// <summary>
    /// Whether fly mode is armed. The panel's toggle reads and writes this, and it is the one
    /// answer for both platforms — desktop parks the player and hands the camera to the mouse and
    /// keyboard, VR hands it to a controller.
    /// </summary>
    public bool IsFlyModeEnabled => IsFlying;

    /// <summary>
    /// Arms or disarms fly mode from the settings panel. This is the only way into flight in VR;
    /// desktop's middle click enters through the same pair of helpers, so however it was started
    /// the camera lands in one state and the player's locks are balanced.
    /// </summary>
    public void SetFlyModeEnabled(bool enabled)
    {
        if (enabled)
        {
            EnterFlyMode();
        }
        else
        {
            ExitFlyMode();
        }
    }

    /// <summary>
    /// Takes the camera out into the world and blocks the player's own look, move and crouch, so
    /// the stick drives the camera rather than the avatar. Shared by desktop's middle click and the
    /// panel toggle; safe to call while already flying.
    /// </summary>
    private void EnterFlyMode()
    {
        if (IsFlying) return;

        string className = nameof(BasisHandHeldCameraInteractable);

        LookLock.Add(className);
        MovementLock.Add(className);
        CrouchingLock.Add(className);

        bool fromHand = PinSpace == CameraPinSpace.HandHeld;
        DetachFromHand();

        if (fromHand && HHC != null && HHC.captureCamera != null)
        {
            ReadLensPose(HHC.captureCamera.transform, out Vector3 heldPosition, out Quaternion heldRotation);
            SeedPose(heldPosition, heldRotation);
        }

        pendingYaw = 0f;
        pendingPitch = 0f;
        leftHandFlyPrimed = false;
        rightHandFlyRotatePrimed = false;

        if (BasisDeviceManagement.IsUserInDesktop())
        {
            pauseMove = true;
            PointerLock.Add(className);
            flyCamera?.Enable();
            OnFlyStateChanged?.Invoke();
            return;
        }

        flyGrip.Restart();
        isVRFlying = true;
        OnFlyStateChanged?.Invoke();
    }

    /// <summary>
    /// Hands the camera and the player's controls back. Safe to call when not flying.
    ///
    /// <para>The pin stays in world space: the camera stands where it was flown to until the hand is asked for.</para>
    /// </summary>
    private void ExitFlyMode()
    {
        if (!IsFlying) return;

        string className = nameof(BasisHandHeldCameraInteractable);

        if (pauseMove)
        {
            pauseMove = false;
            PointerLock.Remove(className);
            flyCamera?.Disable();
        }

        if (isVRFlying)
        {
            isVRFlying = false;
        }
        flyShutter.Cancel();
        LeaveStanding();

        if (!flyReturns)
        {
            BasisCameraModifierSolver.CommitOperatorOffset(Modifiers, modifierState, smoothedPosition);
        }

        if (!LookLock.Remove(className)) BasisDebug.LogWarning($"{className} couldn't remove LookLock");
        if (!MovementLock.Remove(className)) BasisDebug.LogWarning($"{className} couldn't remove MovementLock");
        if (!CrouchingLock.Remove(className)) BasisDebug.LogWarning($"{className} couldn't remove CrouchingLock");

        velocityMomentum = Vector3.zero;
        pendingYaw = 0f;
        pendingPitch = 0f;
        OnFlyStateChanged?.Invoke();
    }

    /// <summary>
    /// True whenever the camera is not pinned to the hand — flying, following, or world/playspace
    /// pinned. This is the "the camera has left your hand" condition the follow marker keys off.
    /// </summary>
    public bool IsDetachedFromHand => PinSpace != CameraPinSpace.HandHeld;

    /// <summary>
    /// Takes the camera out of the hand without choosing an anchor for it.
    ///
    /// <para>A camera already on one keeps it: arming flight is not a reason to drop the vehicle
    /// somebody bolted the camera to.</para>
    /// </summary>
    protected void DetachFromHand()
    {
        if (PinSpace == CameraPinSpace.HandHeld)
        {
            PinSpace = RidesAnchor ? CameraPinSpace.Attached : CameraPinSpace.WorldSpace;
        }
    }

    /// <summary>Who the strafe history was measured on. Only read alongside <see cref="lastFollowAnchorWasRemote"/>.</summary>
    private ushort lastFollowAnchorSubject;

    /// <summary>Whether <see cref="lastFollowAnchorSubject"/> names a remote, so net id 0 cannot alias the local player.</summary>
    private bool lastFollowAnchorWasRemote;

    /// <summary>Which prop the strafe history was measured on, or null for a player.</summary>
    private string lastFollowAnchorProp;

    /// <summary>Whether the last solve was framing a group, so switching modes also drops the history.</summary>
    private bool lastFollowAnchorWasGroup;

    /// <summary>
    /// Every intermediate the follow solve produces, so the debug gizmos can draw what the
    /// solve actually computed rather than re-deriving it (a re-derivation drifts silently the
    /// moment the solve changes). Only filled while <see cref="CaptureFollowGizmoSample"/> is on.
    /// </summary>
    internal struct FollowGizmoSample
    {
        public bool Valid;
        public bool Live;
        public Vector3 AnchorPos;
        public Vector3 GroundPos;
        public Vector3 LookPoint;
        public Quaternion Yaw;
        public float Scale;
        public Vector3 AuthoredOffset;
        public Vector3 AppliedOffset;
        public Vector3 TargetPosition;
        public Quaternion TargetRotation;
        public float LateralSpeed;
        public float CloseIn;
        public bool Snapped;
    }

    /// <summary>Set by the gizmo visualiser while the follow layer is on; keeps the solve free otherwise.</summary>
    internal bool CaptureFollowGizmoSample;

    private FollowGizmoSample followGizmoSample;
    private int followGizmoSampleFrame = -1;

    /// <summary>
    /// Records the solve's own intermediates for the debug gizmos, so they draw what the solve
    /// actually computed rather than re-deriving it.
    /// </summary>
    private void CaptureModifierGizmoSample(in BasisCameraSubject subject, in BasisCameraPose pose)
    {
        if (!CaptureFollowGizmoSample || !subject.Valid)
        {
            return;
        }

        Vector3 authored = modifiers.follow.positionOffset;

        Vector3 applied = authored;
        float closeIn = 0f;
        if (modifiers.positionModifier == BasisCameraPositionModifier.FollowSubject)
        {
            float reference = BasisCameraModifierSolver.LateralTrackingReferenceSpeed * subject.Scale;
            closeIn = modifiers.follow.lateralTracking *
                Mathf.Clamp01(Mathf.Abs(modifierState.SmoothedLateralSpeed) / Mathf.Max(1e-4f, reference));
            applied = BasisCameraModifierSolver.CloseSide(authored, closeIn, modifiers.follow.distanceChange);
        }

        followGizmoSample = new FollowGizmoSample
        {
            Valid = true,
            Live = true,
            AnchorPos = subject.AnchorPos,
            GroundPos = subject.GroundPos,
            LookPoint = subject.LookPoint,
            Yaw = modifierState.HasFollowFrame ? modifierState.FollowFrame : subject.Yaw * BasisCameraDamping.Yaw(modifiers.Direction),
            Scale = subject.Scale,
            AuthoredOffset = authored,
            AppliedOffset = applied,
            TargetPosition = pose.Position,
            TargetRotation = pose.Rotation,
            LateralSpeed = modifierState.SmoothedLateralSpeed,
            CloseIn = authored.x != 0f ? closeIn : 0f,
            Snapped = false,
        };
        followGizmoSampleFrame = Time.frameCount;
    }

    /// <summary>
    /// Drops every modifier and pins the camera at an explicit world pose, holding it there so it
    /// stops chasing anything and can be picked up. The transform is set immediately as well as
    /// the smoothed pin targets, so there is no ease-in from wherever it was.
    /// </summary>
    public void PlaceWorldPinned(Vector3 position, Quaternion rotation)
    {
        InitializeModifiers();
        modifiers.positionModifier = BasisCameraPositionModifier.FreeFly;
        modifiers.rotationModifier = BasisCameraRotationModifier.Hold;
        ClearAnchorTarget();
        PinSpace = CameraPinSpace.WorldSpace;
        LeaveStanding();
        SeedPose(position, rotation);
        if (HHC != null && HHC.captureCamera != null)
        {
            HHC.captureCamera.transform.SetPositionAndRotation(position, rotation * LensTurn);
        }
    }

    /// <summary>Sets the capture field of view directly. (Follow distance is a dolly, not a lens zoom.)</summary>
    public void SetFieldOfView(float value)
    {
        if (HHC != null && HHC.captureCamera != null)
        {
            HHC.captureCamera.fieldOfView = value;
        }
    }

    /// <summary>
    /// Resolves who the camera follows into a world pose. A remote or a prop that is gone leaves
    /// no subject: the camera stays where it is, and the target is the local player for when it is told to follow again.
    /// </summary>
    private FollowSubject ResolveFollowSubject()
    {
        if (followPropId != null)
        {
            if (followPropBody != null)
            {
                return ResolvePropSubject();
            }
            LoseFollowTarget();
        }

        if (TryGetFollowTargetPlayer(out ushort netId))
        {
            if (Basis.Scripts.Networking.BasisNetworkPlayers.RemotePlayers.TryGetValue(netId, out var remote) &&
                remote != null && !remote.IsDestroyed)
            {
                if (TryResolveRemoteSubject(netId, remote, out FollowSubject remoteSubject))
                {
                    return remoteSubject;
                }
            }
            else
            {
                LoseFollowTarget();
            }
        }

        return followTargetLost ? default : ResolveLocalSubject();
    }

    /// <summary>
    /// A prop as a subject. Its ground is half its longest side under its middle whichever way up it is, so one that rolls or is
    /// turned over in the hand does not pump the shot, which is sized to the player filming it, as a fixed point is.
    /// </summary>
    private FollowSubject ResolvePropSubject()
    {
        float scale = BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
        Vector3 centre = followPropBody.TransformPoint(followPropBounds.center);
        Vector3 size = Vector3.Scale(followPropBounds.size, followPropBody.lossyScale);
        float height = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        Vector3 ground = centre - Vector3.up * (height * 0.5f);

        return new FollowSubject
        {
            Valid = true,
            AnchorPos = centre,
            GroundPos = ground,
            Yaw = FlattenToYaw(followPropBody.rotation),
            LookPoint = BasisCameraSubjectAim.LookPoint(subjectSettings.aimPoint, centre, centre, null, subjectSettings.aimHeightOffset * scale),
            Scale = scale,
        };
    }

    private FollowSubject ResolveLocalSubject()
    {
        if (BasisLocalPlayer.Instance == null)
        {
            return default;
        }

        // Anchor to the player root, not AvatarTransform. The latter is the loaded avatar model
        // (BasisAvatarFactory assigns avatar.transform), so it carries every IK correction and
        // foot-plant as shake, its rotation is slammed to identity on teleport, and it is
        // replaced on every avatar swap. The root is what locomotion actually moves.
        BasisLocalPlayer.Instance.transform.GetPositionAndRotation(out Vector3 rootPos, out Quaternion anchorRot);
        Quaternion anchorYaw = ResolveLocalBodyYaw(anchorRot);

        float scale = BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
        Pose eyes = LocalEyes();

        // Height is measured from calibrated eye level, not the feet, so a zero offset films you
        // level with your eyeline on any avatar. GetTposeHeadHeight is already avatar-scaled, and
        // being calibration-derived it does not bob with crouching the way the live head does.
        float headHeight = GetTposeHeadHeight();
        Vector3 anchorPos = rootPos + Vector3.up * headHeight;

        float hipsHeight = GetTposeHipsHeight();
        if (subjectSettings.followPoint != BasisCameraFollowPoint.Playspace && hipsHeight > 0f && BasisLocalBoneDriver.HipsControl != null)
        {
            // Centre of mass. The hips carry their own height, so lift by only the calibrated
            // eye-above-hips gap and a zero offset still sits on your eyeline. Vertical now
            // tracks crouching, which the playspace root cannot do.
            Vector3 hips = BasisLocalBoneDriver.HipsControl.OutgoingWorldData.position;
            anchorPos = hips + Vector3.up * Mathf.Max(0f, headHeight - hipsHeight);

            // The height stays the hips' for every point, so a nod never lifts the shot. The chest is
            // the solved bone: with trackers the control still hangs off the head.
            Vector3 followed = hips;
            BasisLocalBoneControl chestControl = BasisLocalBoneDriver.ChestControl;
            if (subjectSettings.followPoint == BasisCameraFollowPoint.Body && chestControl != null)
            {
                followed = chestControl.HasIKWorldData ? chestControl.IKWorldData.position : chestControl.OutgoingWorldData.position;
            }
            else if (subjectSettings.followPoint == BasisCameraFollowPoint.Head && BasisLocalCameraDriver.HasInstance)
            {
                followed = eyes.position;
            }
            anchorPos.x = followed.x;
            anchorPos.z = followed.z;
        }

        Vector3 headPoint = BasisLocalCameraDriver.HasInstance ? eyes.position + Vector3.up * EyesOverHead() : anchorPos;

        return new FollowSubject
        {
            Valid = true,
            AnchorPos = anchorPos,
            GroundPos = rootPos,
            Yaw = subjectSettings.facing == BasisCameraFacing.Head && BasisLocalCameraDriver.HasInstance ? FlattenToYaw(eyes.rotation) : anchorYaw,
            LookPoint = BasisCameraSubjectAim.LookPoint(subjectSettings.aimPoint, anchorPos, headPoint, ResolveLocalBodyPart(subjectSettings.aimPoint, anchorYaw, scale), subjectSettings.aimHeightOffset * scale),
            Scale = scale,
        };
    }

    /// <summary>
    /// The yaw-only rotation matching a full rotation's heading, continuous through vertical.
    ///
    /// <para><c>eulerAngles.y</c> is not: that decomposition clamps pitch to ±90°, so it jumps the
    /// yaw by 180° the moment its source tips past vertical — and so does a plain flat projection
    /// of the forward axis, which is what forward genuinely does there. A head reaches vertical
    /// every time someone looks near-straight up or down, and the flip threw the follow camera to
    /// the far side of its subject and straight back again. The top of the head lies flat exactly
    /// where forward stops carrying a heading and crosses the pole continuously, so take whichever
    /// of the two has more heading left in it.</para>
    /// </summary>
    private static Quaternion FlattenToYaw(Quaternion rotation)
    {
        Vector3 forward = rotation * Vector3.forward;
        Vector3 up = rotation * Vector3.up;

        Vector3 flat = new Vector3(forward.x, 0f, forward.z);
        // Pitched past vertical the head is upside down relative to its heading, so the flattened
        // up axis points backwards along it; the sign of forward's tilt is which side it is on.
        Vector3 fromUp = new Vector3(up.x, 0f, up.z) * (forward.y > 0f ? -1f : 1f);
        if (fromUp.sqrMagnitude > flat.sqrMagnitude)
        {
            flat = fromUp;
        }

        if (flat.sqrMagnitude < 1e-6f)
        {
            return Quaternion.identity;
        }

        return Quaternion.LookRotation(flat.normalized, Vector3.up);
    }

    private static Quaternion ResolveLocalBodyYaw(Quaternion rootRotation)
    {
        BasisLocalBoneControl hips = BasisLocalBoneDriver.HipsControl;
        if (hips == null) return FlattenToYaw(rootRotation);
        BasisTransformMapping mapping = BasisLocalAvatarDriver.Mapping;
        if (mapping != null && mapping.HasHips && hips.HasIKWorldData)
        {
            // The solved bone, not the control: under a hip tracker the control carries the tracker's
            // mounting, which only the rig's calibrated offset takes back out.
            return FlattenToYaw(BoneFacing(hips.IKWorldData.rotation, mapping, HumanBodyBones.Hips));
        }
        return FlattenToYaw(hips.OutgoingWorldData.rotation * (Quaternion)BasisGenericBoneRotationUtils.GetCharacterBasis(mapping));
    }

    /// <summary>A bone's world rotation with its rest frame divided out: the way the avatar faces, however the rig was authored.</summary>
    public static Quaternion BoneFacing(Quaternion boneWorld, BasisTransformMapping mapping, HumanBodyBones bone)
    {
        return boneWorld * Quaternion.Inverse(BasisGenericBoneRotationUtils.GetRestFrame(mapping, bone));
    }

    private static Quaternion ResolveRemoteBodyYaw(BasisRemotePlayer remote, Quaternion rootRotation)
    {
        BasisRemoteAvatarDriver driver = remote.RemoteAvatarDriver;
        if (driver == null) return FlattenToYaw(rootRotation);
        Transform hips = driver.References?.Hips;
        return hips != null ? FlattenToYaw(hips.rotation * driver.HipsToCharacterBasis) : FlattenToYaw(rootRotation * driver.DerivedRootToCharacterBasis);
    }

    private static Quaternion ResolveRemoteHeadYaw(BasisRemotePlayer remote, Quaternion bodyYaw)
    {
        BasisRemoteAvatarDriver driver = remote.RemoteAvatarDriver;
        Transform head = driver?.References?.head;
        return head != null ? FlattenToYaw(head.rotation * driver.HeadToCharacterBasis) : bodyYaw;
    }

    /// <summary>How high the head stands over the root in the T-pose at the shown scale; 0 while the avatar is not measured.</summary>
    private static float RemoteTposeHeadHeight(BasisRemotePlayer remote, Transform root)
    {
        BasisTransformMapping mapping = remote.RemoteAvatarDriver?.References;
        if (mapping?.TposeWorld == null || !mapping.TposeWorld.TryGetValue(HumanBodyBones.Head, out var head))
        {
            return 0f;
        }
        float measuredScale = mapping.RootScale.y;
        return measuredScale > 1e-6f ? head.position.y * (root.lossyScale.y / measuredScale) : head.position.y;
    }

    /// <summary>Nominal root-to-head height used only while a remote has no avatar root to read.</summary>
    private const float RemoteFallbackHeadHeight = 1.5f;

    /// <summary>Last body yaw read off a remote's avatar root, and which net id it came from.</summary>
    private Quaternion lastRemoteBodyYaw = Quaternion.identity;
    private ushort lastRemoteBodyYawSubject;

    /// <summary>
    /// Resolves a remote's world pose, or false while it has no transforms to read yet — still
    /// joining, or between avatars — so the caller holds the target instead of dropping it.
    /// </summary>
    /// <remarks>
    /// A remote has no player root object: <c>PlayerSelf</c> is only ever assigned for the local
    /// player. The root here is the avatar's animator transform, which the remote bone jobs write
    /// a full world pose to every frame. Its yaw is body facing; the mouth marker's is head
    /// facing, which would swing the camera every time the subject glanced sideways.
    /// </remarks>
    private bool TryResolveRemoteSubject(ushort netId, BasisRemotePlayer remote, out FollowSubject subject)
    {
        subject = default;

        Transform root = remote.AvatarAnimatorTransform;
        Transform headTransform = remote.MouthTransform;
        if (root == null)
        {
            // The mouth marker is created at the world origin the moment the player joins, and is
            // only ever moved once the bone job system has them registered against a loaded
            // avatar. Reading it before that flew the camera off to 0,0,0 and held it there —
            // so treat an unregistered remote as "nothing to read yet", which keeps the target
            // and films the local player for the frame instead.
            if (headTransform == null || !RemoteBoneJobSystem.TryGetSOutIndex(netId, out _))
            {
                return false;
            }
        }

        // Remotes are network-interpolated, so these are already smooth — no IK shake to dodge,
        // and no local T-pose to read, so height comes from the synced head transform when present.
        Vector3 rootPos;
        Quaternion yaw;
        if (root != null)
        {
            root.GetPositionAndRotation(out rootPos, out Quaternion rootRot);
            yaw = ResolveRemoteBodyYaw(remote, rootRot);
            lastRemoteBodyYaw = yaw;
            lastRemoteBodyYawSubject = netId;
        }
        else
        {
            headTransform.GetPositionAndRotation(out rootPos, out Quaternion headRot);
            rootPos -= Vector3.up * RemoteFallbackHeadHeight;

            // The mouth marker's rotation is head facing, so driving the shot from it swings the
            // camera around the subject on every glance. Hold the last yaw read off their avatar
            // root; the head only seeds a subject we have never had a body yaw for at all. It is
            // rig-dependent the same way the root is and cannot be corrected — reaching here means
            // there is no avatar to have measured — but it only ever covers the frames before one
            // has loaded.
            yaw = lastRemoteBodyYawSubject == netId ? lastRemoteBodyYaw : FlattenToYaw(headRot);
        }

        Vector3 lookPoint = headTransform != null
            ? headTransform.position
            : rootPos + Vector3.up * RemoteFallbackHeadHeight;

        // Remote avatar scale is not published as a ratio, but the head's T-pose height over the
        // root is the measurement the local path takes, so the offsets and the teleport threshold
        // size to a tall or a tiny avatar the way they already do for your own. The root rides on
        // the hips, so this height follows a crouch and holds still through a nod; the synced head
        // stands in without a T-pose. Below knee height it is not a body, so fall back rather than
        // frame the shot from garbage.
        float headHeight = root != null ? RemoteTposeHeadHeight(remote, root) : 0f;
        if (headHeight <= 0.01f)
        {
            headHeight = lookPoint.y - rootPos.y;
        }
        float scale = headHeight > 0.2f ? Mathf.Min(headHeight / RemoteFallbackHeadHeight, 20f) : 1f;

        Vector3 followed = rootPos;
        if (root != null)
        {
            Transform chest = remote.RemoteAvatarDriver?.References?.chest;
            if (subjectSettings.followPoint == BasisCameraFollowPoint.Body && chest != null)
            {
                followed = chest.position;
            }
            else if (subjectSettings.followPoint == BasisCameraFollowPoint.Head)
            {
                followed = lookPoint;
            }
        }
        Vector3 normalPoint = new Vector3(followed.x, rootPos.y + headHeight, followed.z);

        subject = new FollowSubject
        {
            Valid = true,
            IsRemote = true,
            AnchorPos = normalPoint,
            GroundPos = rootPos,
            Yaw = subjectSettings.facing == BasisCameraFacing.Head ? ResolveRemoteHeadYaw(remote, yaw) : yaw,
            LookPoint = BasisCameraSubjectAim.LookPoint(subjectSettings.aimPoint, normalPoint, lookPoint, ResolveRemoteBodyPart(remote, subjectSettings.aimPoint, yaw, scale), subjectSettings.aimHeightOffset * scale),
            Scale = scale,
        };
        return true;
    }

    private static Vector3? ResolveLocalBodyPart(BasisCameraAimPoint aim, Quaternion bodyYaw, float scale)
    {
        BasisLocalBoneControl control;
        switch (aim)
        {
            case BasisCameraAimPoint.LeftHand: control = BasisLocalBoneDriver.LeftHandControl; break;
            case BasisCameraAimPoint.RightHand: control = BasisLocalBoneDriver.RightHandControl; break;
            case BasisCameraAimPoint.Hips:
            case BasisCameraAimPoint.LowerBack: control = BasisLocalBoneDriver.HipsControl; break;
            case BasisCameraAimPoint.Chest: control = BasisLocalBoneDriver.ChestControl; break;
            case BasisCameraAimPoint.LeftFoot: control = BasisLocalBoneDriver.LeftFootControl; break;
            case BasisCameraAimPoint.RightFoot: control = BasisLocalBoneDriver.RightFootControl; break;
            default: return null;
        }
        if (control == null)
        {
            return null;
        }
        Vector3 bonePosition = control.HasIKWorldData ? control.IKWorldData.position : control.OutgoingWorldData.position;
        return bonePosition + bodyYaw * (BasisCameraSubjectAim.FromBone(aim) * scale);
    }

    private static Vector3? ResolveRemoteBodyPart(BasisRemotePlayer remote, BasisCameraAimPoint aim, Quaternion bodyYaw, float scale)
    {
        BasisTransformMapping references = remote.RemoteAvatarDriver?.References;
        if (references == null)
        {
            return null;
        }
        Transform bone;
        switch (aim)
        {
            case BasisCameraAimPoint.LeftHand: bone = references.leftHand; break;
            case BasisCameraAimPoint.RightHand: bone = references.rightHand; break;
            case BasisCameraAimPoint.Hips:
            case BasisCameraAimPoint.LowerBack: bone = references.Hips; break;
            case BasisCameraAimPoint.Chest: bone = references.chest != null ? references.chest : references.spine; break;
            case BasisCameraAimPoint.LeftFoot: bone = references.leftFoot; break;
            case BasisCameraAimPoint.RightFoot: bone = references.rightFoot; break;
            default: return null;
        }
        return bone != null ? bone.position + bodyYaw * (BasisCameraSubjectAim.FromBone(aim) * scale) : (Vector3?)null;
    }

    /// <summary>Focus point (world head-height of the follow subject) for the DoF auto-focus, or null.</summary>
    public bool TryGetFollowFocusPoint(out Vector3 point)
    {
        if (LooksAtTalker)
        {
            BasisCameraSubject filmed = ResolveSolveSubject();
            point = filmed.LookPoint;
            return filmed.Valid;
        }
        FollowSubject subject = ResolveFollowSubject();
        point = subject.LookPoint;
        return subject.Valid;
    }

    /// <summary>
    /// The follow solve's own intermediates for this frame. When the solve did not run — follow is
    /// off, or the camera is in hand — the subject is resolved fresh and the offset is the authored
    /// one with no lateral close-in (which needs frame history), flagged by <c>Live == false</c> so
    /// the drawing can present it as a preview of where follow *would* place the camera.
    /// </summary>
    internal bool TryGetFollowGizmoSample(out FollowGizmoSample sample)
    {
        if (followGizmoSampleFrame == Time.frameCount && followGizmoSample.Valid)
        {
            sample = followGizmoSample;
            return true;
        }

        FollowSubject subject = ResolveFollowSubject();
        if (!subject.Valid)
        {
            sample = default;
            return false;
        }

        Vector3 authoredOffset = Modifiers.follow.positionOffset;
        Quaternion around = subject.Yaw * BasisCameraDamping.Yaw(Modifiers.Direction);
        Vector3 targetPosition = subject.AnchorPos + around * (authoredOffset * subject.Scale);
        Vector3 toSubject = subject.LookPoint - targetPosition;
        Quaternion targetRotation = toSubject.sqrMagnitude > 1e-6f
            ? Quaternion.LookRotation(toSubject, Vector3.up)
            : subject.Yaw;

        sample = new FollowGizmoSample
        {
            Valid = true,
            Live = false,
            AnchorPos = subject.AnchorPos,
            GroundPos = subject.GroundPos,
            LookPoint = subject.LookPoint,
            Yaw = around,
            Scale = subject.Scale,
            AuthoredOffset = authoredOffset,
            AppliedOffset = authoredOffset,
            TargetPosition = targetPosition,
            TargetRotation = targetRotation * Quaternion.Euler(Modifiers.lookAt.rotationOffset),
        };
        return true;
    }

    /// <summary>The pin constraint's current offset pose — the pose follow and fly both write into.</summary>
    internal void GetPinnedTargetPose(out Vector3 position, out Quaternion rotation)
    {
        position = smoothedPosition;
        rotation = smoothedRotation;
    }

    /// <summary>
    /// Height of the head above the avatar root in its T-pose, already scaled to the avatar
    /// as worn. Falls back to the measured avatar height before a T-pose snapshot exists.
    /// </summary>
    /// <summary>
    /// Height of the hips above the avatar root in its T-pose, already scaled to the avatar as
    /// worn. Returns 0 when no snapshot exists yet, which callers treat as "unavailable".
    /// </summary>
    private static float GetTposeHipsHeight()
    {
        if (BasisLocalAvatarDriver.HasTposeBoneSnapshot)
        {
            BasisLocalBoneControl hips = BasisLocalBoneDriver.HipsControl;
            if (hips != null && hips.TposeLocalScaled.position.y > 0.01f)
            {
                return hips.TposeLocalScaled.position.y;
            }
        }
        return 0f;
    }

    private static Pose LocalEyes()
    {
        if (!BasisLocalCameraDriver.HasInstance)
        {
            return Pose.identity;
        }
        BasisLocalBoneControl eye = BasisLocalBoneDriver.EyeControl;
        bool tracked = eye != null && eye.HasTracked == BasisHasTracked.HasTracker;
        Pose now = tracked ? new Pose(eye.OutgoingWorldData.position, eye.OutgoingWorldData.rotation) : Pose.identity;
        Pose driver = new Pose(BasisLocalCameraDriver.HeadPosition, BasisLocalCameraDriver.HeadRotation);
        return BasisCameraSubjectAim.EyesNow(BasisLocalCameraDriver.Instance.IsThirdPerson, tracked, now, driver);
    }

    /// <summary>In third person the head's position is its bone, at the top of the neck. Upwards only, so that a turn of the head does not move the aim.</summary>
    private static float EyesOverHead()
    {
        BasisLocalBoneControl head = BasisLocalBoneDriver.HeadControl, eye = BasisLocalBoneDriver.EyeControl;
        if (!BasisLocalCameraDriver.Instance.IsThirdPerson || !BasisLocalAvatarDriver.HasTposeBoneSnapshot || head == null || eye == null)
        {
            return 0f;
        }
        return Mathf.Max(0f, eye.TposeLocalScaled.position.y - head.TposeLocalScaled.position.y);
    }

    private static float GetTposeHeadHeight()
    {
        if (BasisLocalAvatarDriver.HasTposeBoneSnapshot)
        {
            BasisLocalBoneControl head = BasisLocalBoneDriver.HeadControl;
            if (head != null && head.TposeLocalScaled.position.y > 0.01f)
            {
                return head.TposeLocalScaled.position.y;
            }
        }
        return BasisHeightDriver.SelectedScaledAvatarHeight;
    }

    private float appliedCameraScale = -1f;

    /// <summary>
    /// User resize from the two-hand pickup gesture, held as a ratio of <see cref="GetBaseCameraScale"/>
    /// so it survives avatar height changes and the desktop fit, which both rewrite the base size.
    /// </summary>
    private float userScaleMultiplier = 1f;

    private float GetDesktopFitScale()
    {
        if (BasisDeviceManagement.IsCurrentModeVR() || !BasisLocalCameraDriver.HasInstance)
        {
            return float.PositiveInfinity;
        }

        Camera playerCamera = BasisLocalCameraDriver.CameraInstance;
        if (playerCamera == null || playerCamera.aspect <= 0f)
        {
            return float.PositiveInfinity;
        }

        playerCamera.transform.GetPositionAndRotation(out Vector3 eyePos, out Quaternion eyeRot);
        float distance = Vector3.Dot(transform.position - eyePos, eyeRot * Vector3.forward);

        Vector2 fitSize = IsOnItsSide ? new Vector2(desktopFitSize.y, desktopFitSize.x) : desktopFitSize;
        return ComputeDesktopFitScale(fitSize, distance, playerCamera.fieldOfView, playerCamera.aspect, desktopScreenFitFraction);
    }

    /// <summary>
    /// Largest root scale at which a rect of <paramref name="rectSize"/> local units still fits
    /// inside the view frustum at <paramref name="distance"/>, times <paramref name="fitFraction"/>.
    /// Returns +infinity for degenerate input so callers treat it as "no constraint".
    /// <para>
    /// Pure and static so the geometry can be tested without a camera or a scene — the same
    /// reason <see cref="Basis.BasisUI.BasisMenuMover.GetEyeModeScaleFactor"/> was extracted.
    /// </para>
    /// </summary>
    public static float ComputeDesktopFitScale(Vector2 rectSize, float distance, float verticalFovDegrees, float aspect, float fitFraction)
    {
        if (rectSize.x <= 0f || rectSize.y <= 0f || aspect <= 0f || verticalFovDegrees <= 0f || verticalFovDegrees >= 180f)
        {
            return float.PositiveInfinity;
        }

        if (distance <= 0.01f)
        {
            return float.PositiveInfinity;
        }

        float frustumHeight = 2f * distance * Mathf.Tan(verticalFovDegrees * 0.5f * Mathf.Deg2Rad);
        float frustumWidth = frustumHeight * aspect;

        return Mathf.Min(frustumWidth / rectSize.x, frustumHeight / rectSize.y) * fitFraction;
    }

    /// <summary>
    /// Size the camera takes with no user resize applied: avatar-relative in VR, frustum-fit on desktop.
    /// </summary>
    private float GetBaseCameraScale()
    {
        float scale = cameraDefaultScale * BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;

        float desktopFit = GetDesktopFitScale();
        if (!float.IsPositiveInfinity(desktopFit))
        {
            scale = desktopFit;
        }

        return scale;
    }

    private void ApplyCameraScale()
    {
        float scale = GetBaseCameraScale() * userScaleMultiplier;

        if (Mathf.Approximately(scale, appliedCameraScale))
        {
            return;
        }

        appliedCameraScale = scale;
        transform.localScale = Vector3.one * scale;
    }

    /// <inheritdoc/>
    protected override float GestureScaleReference => GetBaseCameraScale();

    /// <inheritdoc/>
    protected override void ApplyGestureScaleStep(BasisTransform.Direction scaleDirection, float stepSize, float minScale, float maxScale)
    {
        float baseScale = GetBaseCameraScale();
        if (baseScale <= 0f)
        {
            return;
        }

        float step = scaleDirection == BasisTransform.Direction.Embiggen ? stepSize : -stepSize;
        float stepped = Mathf.Clamp(baseScale * userScaleMultiplier + step, minScale, maxScale);

        userScaleMultiplier = stepped / baseScale;
        ApplyCameraScale();
    }

    public bool ResizeWithGesture => enableScaleWithGesture;

    public void SetResizeWithGesture(bool enabled)
    {
        enableScaleWithGesture = enabled;
        // The detached marker's grab handle takes the same preference — the same gesture, on
        // something the same hands are holding — but keeps whatever size it was left at.
        if (HHC != null) HHC.SetDetachedMarkerResizeWithGesture(enabled);
        if (enabled) return;
        userScaleMultiplier = 1f;
        ApplyCameraScale();
    }

    /// <summary>Let go of in VR, the camera comes along when the play space moves.</summary>
    public bool followPlaySpace = true;
    private bool hasPlaySpace;
    private Vector3 playSpacePosition;
    private Quaternion playSpaceRotation = Quaternion.identity;

    private bool IsHeldInVR => twoHanded || GetActiveVRInput(out _);

    /// <param name="rootShift">How much of the root's move kept the head in place and moved nothing the player sees.</param>
    private void CarryWithPlaySpace(Vector3 rootShift = default)
    {
        BasisLocalPlayer player = BasisLocalPlayer.Instance;
        if (player == null || BasisDeviceManagement.IsUserInDesktop())
        {
            hasPlaySpace = false;
            return;
        }
        player.PlayerSelf.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
        rotation = BasisLocalPlayspaceMover.ApplyFlipToWorldRotation(rotation);
        Vector3 moved = position - rootShift;
        if (hasPlaySpace && followPlaySpace && !IsHeldInVR
            && BasisCameraAnchorMath.HasMoved(playSpacePosition, playSpaceRotation, moved, rotation))
        {
            transform.GetPositionAndRotation(out Vector3 at, out Quaternion facing);
            transform.SetPositionAndRotation(
                BasisCameraAnchorMath.TransportPoint(at, playSpacePosition, playSpaceRotation, moved, rotation),
                BasisCameraAnchorMath.TransportRotation(facing, playSpaceRotation, rotation));
            smoothedHandheldWorldPos = BasisCameraAnchorMath.TransportPoint(smoothedHandheldWorldPos, playSpacePosition, playSpaceRotation, moved, rotation);
            smoothedHandheldWorldRot = BasisCameraAnchorMath.TransportRotation(smoothedHandheldWorldRot, playSpaceRotation, rotation);
        }
        playSpacePosition = position;
        playSpaceRotation = rotation;
        hasPlaySpace = true;
    }

    /// <summary>Everything in the play space moves away from the head, or nearer to it, by as much as the player's size has changed.</summary>
    private void OnDeviceScaleChanged(BasisHeightDriver.BasisDeviceScaleChange change)
    {
        if (this == null || !isActiveAndEnabled)
        {
            return;
        }
        CarryWithPlaySpace(change.RootShift);
        if (!hasPlaySpace || !followPlaySpace || IsHeldInVR || !change.HasHead || change.OldScale <= 1e-5f)
        {
            return;
        }
        float ratio = change.NewScale / change.OldScale;
        transform.position = change.HeadWorld + (transform.position - change.HeadWorld) * ratio;
        smoothedHandheldWorldPos = change.HeadWorld + (smoothedHandheldWorldPos - change.HeadWorld) * ratio;
    }

    private bool isPlayerManuallyUnlocked = false;
    private bool desktopSetup = false;
    private CameraPinSpace previousPinState = CameraPinSpace.HandHeld;

    // Motion state
    private Vector3 currentVelocity = Vector3.zero;
    private Vector3 targetVelocity = Vector3.zero;
    private Vector3 velocityMomentum = Vector3.zero;
    private float pendingYaw, pendingPitch;

    // Smoothed transform (for pin constraint offset)
    private Vector3 smoothedPosition = Vector3.zero;
    private Quaternion smoothedRotation = Quaternion.identity;

    private void SeedPose(Vector3 position, Quaternion rotation)
    {
        smoothedPosition = position;
        smoothedRotation = rotation;
        modifierState.Seed(position, rotation, GetCaptureFov());
        subjectMotion.Forget();
    }

    private bool pauseMove = false;

    // VR fly mode state
    private bool isVRFlying = false;

    /// <summary>Last frame's desktop middle-click state, so the toggle fires on the press edge only.</summary>
    private bool desktopMiddleClickPrev;

    private bool selfieRotationEnabled = false;

    /// <summary>
    /// Which frame the camera sits in. Everything but <see cref="HandHeld"/> holds a world pose; an attached one is carried
    /// along by the prop it rides.
    /// </summary>
    public enum CameraPinSpace
    {
        /// <summary>Parented to the handheld object (local transform preserved).</summary>
        HandHeld = 0,
        // 1 was the playspace: following yourself is Follow Subject.
        /// <summary>Free in world space, held wherever it was left.</summary>
        WorldSpace = 2,
        /// <summary>Rides whatever <see cref="AnchorKind"/> names: a vehicle, a platform, a prop.</summary>
        Attached = 3,
    }

    /// <summary>What an <see cref="CameraPinSpace.Attached"/> anchor is riding.</summary>
    public enum CameraAnchorKind
    {
        /// <summary>Nothing picked yet. The camera holds still, exactly as a world anchor does.</summary>
        None,
        /// <summary>Any transform in the scene: a vehicle, a moving platform, a prop.</summary>
        Object,
    }

    /// <summary>What an attached anchor is riding, if anything.</summary>
    public CameraAnchorKind AnchorKind { get; private set; } = CameraAnchorKind.None;

    private Transform anchorObject;
    private Vector3 anchorObjectCentre;

    /// <summary>The spawned prop the anchored object belongs to, or null when it is part of the world.</summary>
    public string AnchorPropId { get; private set; }

    /// <summary>What to call the anchored object in the panel and the readout.</summary>
    public string AnchorLabel { get; private set; } = string.Empty;

    /// <summary>
    /// True once the anchored object has been destroyed. The camera holds where it is rather than snapping anywhere.
    /// </summary>
    public bool AnchorTargetLost { get; private set; }

    private Vector3 anchorReferencePosition;
    private Quaternion anchorReferenceRotation = Quaternion.identity;
    private bool hasAnchorReference;

    /// <summary>Whether the camera's pose is being carried by something that can move.</summary>
    public bool IsAnchorMoving => PinSpace == CameraPinSpace.Attached && AnchorKind != CameraAnchorKind.None;

    /// <summary>
    /// Puts the camera on an anchor. The pose is kept: switching anchor changes what carries the
    /// camera, never where it is, so a shot lined up stays lined up.
    /// </summary>
    public void SetAnchorSpace(CameraPinSpace space)
    {
        if (PinSpace == space) return;

        PinSpace = space;
        hasAnchorReference = false;
        AnchorTargetLost = false;
    }

    /// <summary>
    /// Anchors to a transform, and switches the camera onto that anchor. The reference is live and
    /// deliberately not persisted: a vehicle in one world is nothing in the next.
    /// </summary>
    public void SetAnchorToObject(Transform target, string label)
    {
        if (target == null)
        {
            ClearAnchorTarget();
            return;
        }

        AnchorKind = CameraAnchorKind.Object;
        anchorObject = target;
        anchorObjectCentre = BasisCameraPropTargets.Measure(target).center;
        AnchorPropId = null;
        AnchorLabel = string.IsNullOrEmpty(label) ? target.name : label;
        hasAnchorReference = false;
        AnchorTargetLost = false;
        PinSpace = CameraPinSpace.Attached;
    }

    /// <summary>Anchors to a spawned prop, and switches the camera onto that anchor.</summary>
    public bool SetAnchorToProp(string loadedNetId)
    {
        if (!BasisCameraPropTargets.TryResolve(loadedNetId, out Transform body, out string label))
        {
            return false;
        }
        SetAnchorToObject(body, label);
        AnchorPropId = loadedNetId;
        return true;
    }

    /// <summary>Drops the anchor target, leaving the camera holding wherever it now is.</summary>
    public void ClearAnchorTarget()
    {
        AnchorKind = CameraAnchorKind.None;
        anchorObject = null;
        AnchorPropId = null;
        AnchorLabel = string.Empty;
        hasAnchorReference = false;
        AnchorTargetLost = false;

        if (PinSpace == CameraPinSpace.Attached)
        {
            PinSpace = CameraPinSpace.WorldSpace;
        }
    }

    /// <summary>
    /// The world frame the camera is riding this frame, or false when there is nothing to ride.
    ///
    /// <para>A world anchor answers false along with a lost one: both mean "nothing carries the
    /// camera", and the pose the operator already holds is the right answer for both. Pure — the
    /// gizmos draw from this every frame, and a read that repaired state would make what is drawn
    /// depend on whether anyone was looking.</para>
    /// </summary>
    public bool TryResolveAnchorPose(out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;

        if (PinSpace != CameraPinSpace.Attached || anchorObject == null) return false;

        anchorObject.GetPositionAndRotation(out position, out rotation);
        return true;
    }

    /// <summary>Where a camera aimed at the anchor looks: the middle of the prop. False with nothing to look at.</summary>
    public bool TryResolveAnchorPoint(out Vector3 point)
    {
        point = Vector3.zero;
        if (anchorObject == null) return false;

        point = anchorObject.TransformPoint(anchorObjectCentre);
        return true;
    }

    private void InitializeCameraPickup()
    {
        base.Start();

        // force rigid ref null, pickup will use raw transform instead
        RigidRef = null;

        // disable base desktop “zoop”/rotate
        DesktopZoopSpeed = 0;
        DesktopRotateSpeed = 0;

        // Let the other hand target the body. OnInteractStart joins the hold before
        // the pickup's normal self-steal path would drop the first hand.
        CanSelfSteal = true;

        if (HHC.captureCamera == null)
        {
            HHC.captureCamera = gameObject.GetComponentInChildren<Camera>(true);
        }
        if (HHC.captureCamera == null)
        {
            BasisDebug.LogError($"Camera not found in children of {nameof(BasisHandHeldCamera)}, camera pinning will be broken");
        }
        else
        {
            HHC.captureCamera.transform.GetLocalPositionAndRotation(out cameraStartingLocalPos, out cameraStartingLocalRot);
        }
    }

    public new void Start()
    {
        InitializeCameraPickup();
        AcquireCursorLock();
        OnInteractStartEvent.AddListener( OnInteractDesktopTweak );
        BasisDeviceManagement.OnBootModeChanged += OnBootModeChanged;

        BasisLocalPlayer.OnPlayersHeightChangedNextFrame += OnHeightChanged;
        BasisLocalPlayer.OnTeleportEvent += OnLocalPlayerTeleported;
        BasisHeightDriver.OnDeviceScaleChanged += OnDeviceScaleChanged;

        // scale camera to avatar size
        ApplyCameraScale();

        // run after player movement and after every device transform has been applied
        BasisLocalPlayer.AfterSimulateOnRender.AddAction(202, UpdateCamera);

        cameraPinConstraint = new BasisParentConstraint
        {
            sources = new BasisConstraintSourceData[] { new() { weight = 1f } },
            Enabled = false
        };

        flyCamera = new BasisFlyCamera();

        InitializeModifiers();
    }

    /// <summary>Assigns the UI instance so orientation changes can be reflected.</summary>
    public void SetCameraUI(BasisHandHeldCameraUI ui) => cameraUI = ui;

    /// <summary>Desktop tweak to disable pickup’s internal update loop while in desktop mode.</summary>
    private void OnInteractDesktopTweak(BasisInput _input)
    {
        if (BasisDeviceManagement.IsUserInDesktop())
        {
            // don’t poll pickup input update
            RequiresUpdateLoop = false;
        }
    }

    /// <summary>Rescales the camera when the local player’s avatar height changes.</summary>
    private void OnHeightChanged(BasisHeightDriver.HeightModeChange HeightModeChange)
    {
        // Must match the factor used when the prop is first sized, or this handler (which fires on every
        // avatar swap and scale change) permanently overwrites it with a different one. ScaledToMatchValue
        // is the authored->target ratio and is 1.0 for any avatar that was not auto-scaled, which left a
        // naturally-small avatar holding a full adult-sized camera.
        ApplyCameraScale();
    }

    /// <summary>
    /// Per-frame camera update (runs after player movement). Handles desktop head binding,
    /// initializes desktop constraint, and always updates pinning & fly movement where applicable.
    /// </summary>
    private void UpdateCamera()
    {
        if (this == null || HHC == null || !isActiveAndEnabled)
        {
            return;
        }

        CarryWithPlaySpace();
        bool inDesktop = BasisDeviceManagement.IsUserInDesktop();
        if (!inDesktop && RequiresUpdateLoop)
        {
            UpdateCameraGrips();
        }
        CheckCameraOrientation();
        TickDollyTrack();

        if (inDesktop)
        {
            if (Inputs.desktopCenterEye.Source == null) return;

            // A right click on a control of the camera's screen is about that control and does not start looking around.
            rightPress.IsHeld(Mouse.current != null && Mouse.current.rightButton.isPressed, ScreenTakesOptionsPress(Inputs.desktopCenterEye.Source));
            if (!rightPress.IsTaken)
            {
                flyCamera.DetectInput();
            }

            Inputs.desktopCenterEye.Source.transform.GetPositionAndRotation(out Vector3 inPos, out Quaternion inRot);

            if (BasisLocalCameraDriver.HasInstance)
            {
                PollDesktopControl(Inputs.desktopCenterEye.Source);

                if (!desktopSetup)
                {
                    // Camera constrains itself to initial spawn position until destroyed.
                    InteractableEnabled = false;

                    // compute initial offset in eye space
                    transform.GetPositionAndRotation(out Vector3 startPos, out Quaternion startRot);
                    desktopSpawnOffset = Quaternion.Inverse(inRot) * (startPos - inPos);
                    desktopOffsetRotation = Quaternion.Inverse(inRot) * startRot * Quaternion.Inverse(TurnOf(QuarterTurns));

                    InputConstraint.Enabled = true;

                    desktopSetup = true;
                }

                // Pull it closer to the player's camera.
                InputConstraint.SetOffsetPositionAndRotation(0, desktopSpawnOffset * desktopEyeDistanceScale, desktopOffsetRotation * TurnOf(QuarterTurns));
            }
            else
            {
                return;
            }

            // always constrain to head movement
            InputConstraint.UpdateSourcePositionAndRotation(0, inPos, inRot);
            if (InputConstraint.Evaluate(out Vector3 pos, out Quaternion rot))
            {
                transform.SetPositionAndRotation(pos, rot);
            }
        }

        // After the scale, which measures the desktop fit from the prop's own distance to the eye
        // and would follow the trail in and out otherwise; before the pin, which is what carries
        // the trail through to the capture camera.
        ApplyCameraScale();

        UpdateSmoothDrag();

        // Update pinning regardless of desktop/head-constraint logic
        PollCameraPin(Inputs.desktopCenterEye.Source);
    }
    public void SetSelfieRotationEnabled(bool enabled)
    {
        bool turned = selfieRotationEnabled != enabled;
        selfieRotationEnabled = enabled;
        handheldSmoothingInitialized = false;

        // In the hand the turn is applied to the hold every frame. Out of it the camera keeps a pose of its own, so that has to turn instead.
        if (turned && PinSpace != CameraPinSpace.HandHeld)
        {
            SeedPose(smoothedPosition, smoothedRotation * Quaternion.Euler(0f, 180f, 0f));
            // Whatever speed it had was towards the old view, and would now carry it backwards.
            ResetMomentum();
        }
    }
    /// <summary>
    /// Selfie mode mirrors the viewfinder, so left and right swap in the picture the operator is steering
    /// by. Swapping them in the controls as well keeps the picture going the way it was pushed.
    /// </summary>
    private float SidewaysSign => selfieRotationEnabled ? -1f : 1f;
    /// <summary>Detects landscape vs portrait by camera roll and triggers UI orientation updates.</summary>
    private void CheckCameraOrientation()
    {
        if (Time.time < orientationCheckCooldown)
            return;

        if (HHC == null || HHC.captureCamera == null)
            return;

        Transform orientationSource =
            (HHC.HandHeld != null && HHC.HandHeld.uiOrientationReference != null)
                ? HHC.HandHeld.uiOrientationReference.transform
            : (HHC.HandHeld != null && HHC.HandHeld.cameraReference != null)
                ? HHC.HandHeld.cameraReference.transform
                : HHC.captureCamera.transform;

        Vector3 right = orientationSource.right;
        Vector3 up = orientationSource.up;

        BasisCameraOrientation newOrientation = PickOrientation(currentOrientation, right.y, up.y);

        if (newOrientation != currentOrientation)
        {
            currentOrientation = newOrientation;
            orientationCheckCooldown = Time.time + 0.2f;
            HandleOrientationChanged(currentOrientation);
        }
    }

    // Held at a slant, the camera keeps its orientation until it is well past the diagonal, and pointed nearly straight up or down it has none to change to.
    private const float KeepWithin = 0.5735764f, LeastTilt = 0.34202015f;

    /// <summary>
    /// The way a camera is held, from how far its right and its up point to the sky. It leaves <paramref name="current"/> 55 degrees away from it,
    /// and not within 20 degrees of straight up or down.
    /// </summary>
    public static BasisCameraOrientation PickOrientation(BasisCameraOrientation current, float rightY, float upY)
    {
        float tilt = Mathf.Sqrt(rightY * rightY + upY * upY);
        float along = current switch
        {
            BasisCameraOrientation.PortraitCW => rightY,
            BasisCameraOrientation.PortraitCCW => -rightY,
            BasisCameraOrientation.LandscapeFlipped => -upY,
            _ => upY
        };
        if (tilt < LeastTilt || along >= KeepWithin * tilt)
        {
            return current;
        }
        if (Mathf.Abs(upY) >= Mathf.Abs(rightY))
        {
            return upY >= 0f ? BasisCameraOrientation.Landscape : BasisCameraOrientation.LandscapeFlipped;
        }
        return rightY >= 0f ? BasisCameraOrientation.PortraitCW : BasisCameraOrientation.PortraitCCW;
    }

    /// <summary>Applies the new orientation to the UI and logs it.</summary>
    private void HandleOrientationChanged(BasisCameraOrientation newOrientation)
    {
        if (cameraUI != null)
        {
            cameraUI.SetUIOrientation(newOrientation);
        }
        BasisDebug.Log($"[Camera UI] Orientation changed to {newOrientation}");
    }

    /// <inheritdoc />
    public override bool IsInteractingWith(BasisInput input)
    {
        var found = Inputs.FindExcludeExtras(input);
        return found.HasValue && found.Value.GetState() == BasisInteractInputState.Interacting;
    }

    /// <inheritdoc />
    public override bool IsHoveredBy(BasisInput input)
    {
        var found = Inputs.FindExcludeExtras(input);
        return found.HasValue && found.Value.GetState() == BasisInteractInputState.Hovering;
    }

    /// <summary>
    /// Pins the capture camera to the hand, or holds it on its anchor and applies fly motion
    /// through an internal parent-constraint.
    ///
    /// <para>Every detached anchor runs the same path: the remembered poses are carried through
    /// whatever move the anchor made since last frame, the operator and the stack then move the
    /// camera in world space as they always have, and the constraint publishes that world pose from
    /// an identity source. A world pin is simply the case where the anchor never moves.</para>
    /// </summary>
    private void PollCameraPin(BasisInput DesktopEye)
    {
        if (HHC.captureCamera == null) return;

        if (PinSpace == CameraPinSpace.HandHeld)
        {
            if (IsFlying)
            {
                ExitFlyMode();
            }
            if (previousPinState != CameraPinSpace.HandHeld)
            {
                cameraPinConstraint.Enabled = false;
                cameraPinConstraint.UpdateSourcePositionAndRotation(0, Vector3.zero, Quaternion.identity);
                cameraPinConstraint.SetOffsetPositionAndRotation(0, Vector3.zero, Quaternion.identity);
                handheldSmoothingInitialized = false;
            }

            hasAnchorReference = false;
            UpdateVRHandheldSmoothing();
            previousPinState = PinSpace;
            return;
        }

        // PinSpace is a public field and is written directly in places, so the reference the
        // transport measures from is dropped on any change of anchor rather than only in the
        // setters. Carrying a stale one would apply a whole anchor's worth of move in one frame.
        if (previousPinState != PinSpace)
        {
            hasAnchorReference = false;
        }

        if (previousPinState == CameraPinSpace.HandHeld)
        {
            cameraPinConstraint.Enabled = true;
            ReadLensPose(HHC.captureCamera.transform, out Vector3 heldPos, out Quaternion heldRot);
            SeedPose(heldPos, heldRot);
        }

        TickAnchorTransport();

        MoveCameraFlying();

        cameraPinConstraint.UpdateSourcePositionAndRotation(0, Vector3.zero, Quaternion.identity);
        cameraPinConstraint.SetOffsetPositionAndRotation(0, smoothedPosition, smoothedRotation * LensTurn);

        if (cameraPinConstraint.Evaluate(out Vector3 pinPos, out Quaternion pinRot))
        {
            HHC.captureCamera.transform.SetPositionAndRotation(pinPos, pinRot);
        }

        previousPinState = PinSpace;
    }

    /// <summary>
    /// Resolves the anchor and carries every remembered pose through the move it made since last
    /// frame. A world pin resolves to a frame that never moves, so it falls through this doing
    /// nothing rather than needing a case of its own.
    /// </summary>
    private void TickAnchorTransport()
    {
        // A destroyed transform can never come back, so the target is dropped here rather than held.
        if (PinSpace == CameraPinSpace.Attached && AnchorKind == CameraAnchorKind.Object && anchorObject == null)
        {
            ClearAnchorTarget();
            AnchorTargetLost = true;
            return;
        }

        bool resolved = TryResolveAnchorPose(out Vector3 anchorPos, out Quaternion anchorRot);
        AnchorTargetLost = IsAnchorMoving && !resolved;

        if (!resolved)
        {
            hasAnchorReference = false;
            return;
        }

        if (hasAnchorReference &&
            BasisCameraAnchorMath.HasMoved(anchorReferencePosition, anchorReferenceRotation, anchorPos, anchorRot))
        {
            TransportRememberedPoses(anchorReferencePosition, anchorReferenceRotation, anchorPos, anchorRot);
        }

        anchorReferencePosition = anchorPos;
        anchorReferenceRotation = anchorRot;
        hasAnchorReference = true;
    }

    /// <summary>
    /// Moves every pose the camera holds between frames onto the anchor's new frame — the
    /// published pose, the fly rig's momentum, and the solver's memory. Anything left behind would
    /// pull the camera back off the anchor on the next step.
    /// </summary>
    private void TransportRememberedPoses(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation)
    {
        smoothedPosition = BasisCameraAnchorMath.TransportPoint(smoothedPosition, fromPosition, fromRotation, toPosition, toRotation);
        smoothedRotation = BasisCameraAnchorMath.TransportRotation(smoothedRotation, fromRotation, toRotation);

        currentVelocity = BasisCameraAnchorMath.TransportDirection(currentVelocity, fromRotation, toRotation);
        targetVelocity = BasisCameraAnchorMath.TransportDirection(targetVelocity, fromRotation, toRotation);
        velocityMomentum = BasisCameraAnchorMath.TransportDirection(velocityMomentum, fromRotation, toRotation);

        modifierState.Transport(fromPosition, fromRotation, toPosition, toRotation);
    }

    /// <summary>
    /// Destroys self on boot mode changes to avoid managing inputs/state across modes.
    /// </summary>
    public void OnBootModeChanged(string mode)
    {
        Destroy(gameObject);
    }

    private Basis.HandheldCameraSystem.OptionsPress middlePress;
    private Basis.HandheldCameraSystem.OptionsPress rightPress;
    private bool ScreenTakesOptionsPress(BasisInput device) => HHC != null && HHC.OnCameraScreen != null && HHC.OnCameraScreen.TakesOptionsPress(device);

    /// <summary>
    /// Handles fly-mode toggling and desktop player lock/unlock cues based on mouse input.
    /// Middle click enters/exits fly mode; right mouse temporarily unlocks player controls.
    /// </summary>
    private void PollDesktopControl(BasisInput DesktopEye)
    {
        if (DesktopEye == null) return;
        bool inDesktop = BasisDeviceManagement.IsUserInDesktop();
        if (!inDesktop) return;
        if (HHC != null && HHC.IsCameraHidden) return;

        string className = nameof(BasisHandHeldCameraInteractable);

        bool isMiddleClick = DesktopEye.CurrentInputState.Secondary2DAxisClick;
        isMiddleClick = middlePress.IsHeld(isMiddleClick, ScreenTakesOptionsPress(DesktopEye));
        bool isRightClickHeld = Mouse.current != null && Mouse.current.rightButton.isPressed && !rightPress.IsTaken;

        // Enter/exit fly mode on the press edge, so the button is free for WASD and mouse-look once
        // flight is running. The panel's switch drives the same pair, and either can undo the other.
        if (isMiddleClick && !desktopMiddleClickPrev)
        {
            if (IsFlying) ExitFlyMode();
            else EnterFlyMode();
        }
        desktopMiddleClickPrev = isMiddleClick;

        // Temporary manual unlock while holding RMB (when not flying)
        if (!pauseMove)
        {
            if (isRightClickHeld && !isPlayerManuallyUnlocked)
            {
                isPlayerManuallyUnlocked = true;
                UnlockPlayer(className);
            }
            else if (!isRightClickHeld && isPlayerManuallyUnlocked)
            {
                isPlayerManuallyUnlocked = false;
                if (inDesktop)
                    LockPlayer(className);
            }
        }
    }

    /// <summary>The stick that translates the flying camera: the left hand.</summary>
    private bool TryGetFlyMoveInput(out BasisInputState state)
        => TryGetFlyStick(BasisBoneTrackedRole.LeftHand, out state);

    /// <summary>The stick that yaws the flying camera and drives its elevation: the right hand.</summary>
    private bool TryGetFlyTurnInput(out BasisInputState state)
        => TryGetFlyStick(BasisBoneTrackedRole.RightHand, out state);

    /// <summary>
    /// Reads one hand's live input state, re-resolved every frame rather than latched —
    /// <see cref="BasisInputWrapper"/> is a struct, so a copy keeps reporting the state it was
    /// taken with. <see cref="BasisInputSources.TryGetByRole"/> answers true for either hand
    /// whether or not that slot has a device in it, so the null checks are the real test. Answers
    /// nothing while that hand is pointing at UI, so the menu gets its stick and the other hand
    /// keeps flying.
    /// </summary>
    private bool TryGetFlyStick(BasisBoneTrackedRole role, out BasisInputState state)
    {
        if (HandPointingAtUI(role))
        {
            state = null;
            return false;
        }

        if (Inputs.TryGetByRole(role, out BasisInputWrapper wrapper) &&
            wrapper.Source != null && wrapper.BoneControl != null)
        {
            state = wrapper.Source.CurrentInputState;
            return state != null;
        }

        state = null;
        return false;
    }

    /// <summary>The stick without what moves a slider it is connected to.</summary>
    private static Vector2 FreeStick(BasisBoneTrackedRole role, BasisInputState state) =>
        Basis.BasisUI.BasisPanelJoystickBind.LeftOver(role, state.Primary2DAxisDeadZoned, state.Primary2DAxisRaw);

    private bool flyFast;

    /// <summary>The left grip speeds the flight up, but not while either hand is on a menu, nor with a press that began on one or held the camera.</summary>
    private void ReadFlyFast()
    {
        bool found = Inputs.TryGetByRole(BasisBoneTrackedRole.LeftHand, out BasisInputWrapper left);
        bool pressed = isVRFlying && found && left.Source != null && left.BoneControl != null
            && left.Source.CurrentInputState != null && left.Source.CurrentInputState.GripButton;
        bool onUI = pressed && (HandPointingAtUI(BasisBoneTrackedRole.LeftHand) || HandPointingAtUI(BasisBoneTrackedRole.RightHand));
        flyFast = flyGrip.Speeds(pressed, pressed && Held(left), onUI);
    }

    private static bool HandPointingAtUI(BasisBoneTrackedRole hand)
    {
        if (BasisDeviceManagement.Instance == null) return false;
        var devices = BasisDeviceManagement.Instance.AllInputDevices;
        if (devices == null) return false;

        foreach (BasisInput device in devices)
        {
            if (device == null || device.HasControl == false) continue;
            if (device.HasRaycaster == false || device.BasisUIRaycast == null) continue;
            if (device.BasisUIRaycast.HadRaycastUITarget == false) continue;
            if (device.TryGetRole(out BasisBoneTrackedRole role) == false) continue;
            if (role != hand) continue;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Retrieves the VR hand currently interacting with this object.
    /// </summary>
    private bool GetActiveVRInput(out BasisInputWrapper wrapper)
    {
        if (Inputs.leftHand.GetState() == BasisInteractInputState.Interacting)
        {
            wrapper = Inputs.leftHand;
            return true;
        }
        if (Inputs.rightHand.GetState() == BasisInteractInputState.Interacting)
        {
            wrapper = Inputs.rightHand;
            return true;
        }
        wrapper = default;
        return false;
    }

    /// <summary>Releases any player locks this interactable has taken.</summary>
    public void ReleasePlayerLocks()
    {
        string className = nameof(BasisHandHeldCameraInteractable);
        UnlockPlayer(className);
        isPlayerManuallyUnlocked = false;
    }

    /// <summary>
    /// Takes the camera's cursor-unlock request and, on desktop, its look/move locks, so the
    /// panel is clickable. Paired with <see cref="ReleaseCursorLock"/>.
    /// </summary>
    public void AcquireCursorLock()
    {
        if (BasisDeviceManagement.IsUserInDesktop())
        {
            LockPlayer(nameof(BasisHandHeldCameraInteractable));
        }

        BasisCursorManagement.UnlockCursor(nameof(BasisHandHeldCamera), false);
    }

    /// <summary>
    /// Drops the camera's cursor-unlock request. If someone else still wants the cursor free —
    /// the main menu, most often — the cursor stays free and look has to stay blocked with it,
    /// which is what the camera's own look lock was doing until it was released. Without this
    /// the cursor is loose and mouse-look is live at the same time, so navigating the settings
    /// UI spins the player.
    /// </summary>
    public void ReleaseCursorLock()
    {
        BasisCursorManagement.LockCursor(nameof(BasisHandHeldCamera));

        if (BasisDeviceManagement.IsUserInDesktop() && Cursor.lockState != CursorLockMode.Locked)
        {
            LookLock.Add(nameof(BasisCursorManagement));
        }
    }

    /// <summary>Applies look/move locks to the player (desktop).</summary>
    private void LockPlayer(string className)
    {
        LookLock.Add(className);
        MovementLock.Add(className);
        // CrouchingLock.Add(className);
    }

    /// <summary>Removes look/move locks from the player (desktop).</summary>
    private void UnlockPlayer(string className)
    {
        LookLock.Remove(className);
        MovementLock.Remove(className);
        // CrouchingLock.Remove(className);
    }

    /// <summary>
    /// One step of camera motion. The stack solves the pose, and the operator's fly controls steer
    /// over the top of whatever it produced.
    /// </summary>
    private void MoveCameraFlying()
    {
        float deltaTime = Time.deltaTime;

        // Selfie-stick grip: while the follow puck is held it is the master, so the camera snaps
        // to it. Releasing falls straight back through to the stack / fly below on the next frame.
        if (HHC != null && HHC.TryGetFollowPipPose(out Vector3 pipPos, out Quaternion pipRot))
        {
            if (Modifiers.HoldsAim)
            {
                MoveCameraModifiers(deltaTime, Vector3.zero, 0f, 0f, pipPos, FromMarker(pipRot));
            }
            else
            {
                SeedPose(pipPos, FromMarker(pipRot));
            }
            return;
        }
        markerTurns = QuarterTurns;

        ReadFlyFast();
        ReadOperatorInput(deltaTime, out Vector3 move, out float yaw, out float pitch);
        MoveCameraModifiers(deltaTime, move, yaw, pitch);
    }

    private void ReadOperatorInput(float deltaTime, out Vector3 move, out float yaw, out float pitch)
    {
        if (HandleMovementInput(out Vector3 inputMovement, out float speedMultiplier))
        {
            UpdateMovement(inputMovement, speedMultiplier, deltaTime);
        }
        else if (useMomentum)
        {
            ApplyInertia(deltaTime);
        }
        else
        {
            currentVelocity = Vector3.zero;
            targetVelocity = Vector3.zero;
            velocityMomentum = Vector3.zero;
        }
        move = (currentVelocity + (useMomentum ? velocityMomentum : Vector3.zero)) * deltaTime;

        if (HandleRotationInput(deltaTime, out Vector2 rotationDelta))
        {
            if (HHC != null && HHC.captureCamera != null)
            {
                rotationDelta *= BasisCameraFilm.TurnScale(HHC.captureCamera.fieldOfView);
            }
            pendingYaw += rotationDelta.x * SidewaysSign;
            pendingPitch -= rotationDelta.y;
        }
        float fraction = FlyFraction(rotationSmoothing, deltaTime, flyTurnSmoothing);
        yaw = pendingYaw * fraction;
        pitch = pendingPitch * fraction;
        pendingYaw -= yaw;
        pendingPitch -= pitch;
        if (Mathf.Abs(pendingYaw) < 0.001f)
        {
            yaw += pendingYaw;
            pendingYaw = 0f;
        }
        if (Mathf.Abs(pendingPitch) < 0.001f)
        {
            pitch += pendingPitch;
            pendingPitch = 0f;
        }
    }

    /// <summary>
    /// Reads fly movement inputs and outputs a movement vector + speed multiplier. X and Z are the
    /// horizontal plane, normalized together so diagonals are not faster; Y is elevation.
    /// </summary>
    private bool HandleMovementInput(out Vector3 movement, out float speedMultiplier)
    {
        movement = Vector3.zero;
        speedMultiplier = 1f;

        if (isVRFlying)
        {
            if (vrLeftHandFlyEnabled)
            {
                return HandleHandFlyMovementInput(out movement, out speedMultiplier);
            }

            Vector2 stick = TryGetFlyMoveInput(out BasisInputState moveState) ? FreeStick(BasisBoneTrackedRole.LeftHand, moveState) : Vector2.zero;

            Vector3 planar = new Vector3(stick.x * SidewaysSign, 0f, stick.y);
            if (planar.magnitude > 1f)
                planar.Normalize();

            float climb = TryGetFlyTurnInput(out BasisInputState turnState) && turnState.Trigger <= BasisTriggerPressure.FlyPitchTriggerThreshold
                ? FreeStick(BasisBoneTrackedRole.RightHand, turnState).y
                : 0f;

            movement = new Vector3(planar.x, climb, planar.z);

            if (movement.magnitude < 0.01f)
                return false;

            speedMultiplier = flyFast ? flyFastMultiplier : 1f;
            return true;
        }
        else
        {
            // Desktop path: read keyboard input
            var horizontalInput = flyCamera.horizontalMoveInput;
            var verticalInput = flyCamera.verticalMoveInput;
            var isFastMovement = flyCamera.isFastMovement;

            movement = new Vector3(horizontalInput.x * SidewaysSign, verticalInput, horizontalInput.y);

            if (movement.magnitude < 0.01f)
                return false;

            // prevent faster diagonal movement
            if (movement.magnitude > 1f)
                movement.Normalize();

            speedMultiplier = isFastMovement ? flyFastMultiplier : 1f;
            return true;
        }
    }

    /// <summary>
    /// Left-hand-tracked substitute for the left stick: the hand's offset from its neutral point,
    /// run through the same deadzone→reach smoothed response curve as <see cref="HandFlyRotationFraction"/>
    /// (<see cref="vrHandFlyMoveDeadzone"/>/<see cref="vrHandFlyMoveReach"/>/<see cref="vrHandFlyMoveSensitivity"/>,
    /// planar X/Z sharing one curve off their combined magnitude so diagonals aren't favoured, climb
    /// independent), then fed through exactly the same <see cref="UpdateMovement"/>/<see cref="ApplyInertia"/>
    /// pipeline the stick uses, so every speed/momentum slider tuned for the stick still applies.
    /// Elevation rides the hand's own height rather than borrowing the right stick's Y axis, since a
    /// hand — unlike a 2D stick — already has a real vertical axis to spend.
    /// </summary>
    private bool HandleHandFlyMovementInput(out Vector3 movement, out float speedMultiplier)
    {
        movement = Vector3.zero;
        speedMultiplier = 1f;

        if (!TryGetHandFlyPose(BasisBoneTrackedRole.LeftHand, ref leftHandFlyPrimed,
                ref leftHandFlyNeutralPos, ref leftHandFlyNeutralRot, out Vector3 handPos, out _))
        {
            return false;
        }

        Vector3 raw = handPos - leftHandFlyNeutralPos;

        Vector2 planarRaw = new Vector2(raw.x, raw.z);
        float planarMagnitude = planarRaw.magnitude;
        Vector2 planarDirection = planarMagnitude > 1e-5f ? planarRaw / planarMagnitude : Vector2.zero;
        Vector2 planar = planarDirection * (HandFlyResponseCurve01(planarMagnitude, vrHandFlyMoveDeadzone, vrHandFlyMoveReach) * vrHandFlyMoveSensitivity);

        float climb = HandFlyResponseFraction(raw.y, vrHandFlyMoveDeadzone, vrHandFlyMoveReach) * vrHandFlyMoveSensitivity;

        // Pre-rotate into the fly frame so UpdateMovement's FlyTranslationFrame() multiply cancels
        // back out to this exact world-space vector — a hand's offset has real spatial meaning,
        // unlike a thumbstick's arbitrary X/Y, so it should not be re-aimed by wherever the flying
        // camera itself happens to be looking. Whichever frame is active (pitch-following or level)
        // applies identically here, same as it does to the stick.
        Vector3 localXZ = Quaternion.Inverse(FlyTranslationFrame()) * new Vector3(planar.x, 0f, planar.y);
        movement = new Vector3(localXZ.x, climb, localXZ.z);

        if (movement.magnitude < 0.01f)
            return false;

        speedMultiplier = flyFast ? flyFastMultiplier : 1f;
        return true;
    }

    /// <summary>How much of the way a frame covers at a rate per second, the same over a second at any frame rate. <paramref name="longer"/> stretches the time it takes, and 0 covers it all.</summary>
    public static float FlyFraction(float rate, float deltaTime, float longer) => longer > 0f ? 1f - Mathf.Exp(-rate * deltaTime / longer) : 1f;

    /// <summary>Converts input to world velocity and applies acceleration and momentum.</summary>
    private void UpdateMovement(Vector3 inputMovement, float speedMultiplier, float deltaTime)
    {
        if (isVRFlying)
        {
            Vector3 planar = FlyTranslationFrame() * new Vector3(inputMovement.x, 0f, inputMovement.z);

            targetVelocity = ((planar * flySpeed) + (Vector3.up * (inputMovement.y * vrFlyElevationSpeed)))
                * speedMultiplier;
        }
        else
        {
            // Desktop: move relative to the camera's current orientation.
            targetVelocity = HHC.captureCamera.transform.rotation * Quaternion.Inverse(LensTurn) * inputMovement * flySpeed * speedMultiplier;
        }

        currentVelocity = Vector3.Lerp(currentVelocity, targetVelocity, FlyFraction(flyAcceleration, deltaTime, flyGlide));

        if (useMomentum)
        {
            velocityMomentum = Vector3.Lerp(velocityMomentum, currentVelocity * 0.1f, FlyFraction(2f, deltaTime, flyGlide));
        }
    }

    /// <summary>
    /// The frame the VR fly stick (and hand-tracked movement) pushes forward/strafe against, off the
    /// pose this component publishes rather than the capture transform, which the pin only writes
    /// later. See <see cref="vrFlyMovementFollowsPitch"/> for the choice this makes.
    /// </summary>
    private Quaternion FlyTranslationFrame()
    {
        if (!vrFlyMovementFollowsPitch)
        {
            return FlyLevelYawFrame();
        }

        // Heading + pitch, no roll: the exact recipe BasisCameraModifierSolver.Steer() uses to split
        // a rotation, reused here rather than re-derived so both places agree on what "no roll" means
        // and on how the near-vertical case is handled. Yaw(heading) * Pitch(pitch) reaches the same
        // forward vector as smoothedRotation (heading/pitch were read off that same forward), with
        // roll always zero by construction — so strafe (X) stays level and forward (Z) dives with the
        // aim. Deliberately not a LookRotation rebuilt from the forward vector directly: that
        // construction is exactly least stable where this fix matters most, close to straight down.
        float heading = BasisCameraAnchorMath.YawDegrees(smoothedRotation);
        float pitch = BasisCameraModifierSolver.PitchDegrees(smoothedRotation);
        return BasisCameraDamping.Yaw(heading) * BasisCameraDamping.Pitch(pitch);
    }

    /// <summary>The pre-fix level-only frame: <see cref="smoothedRotation"/>'s heading, flattened to the horizon.</summary>
    private Quaternion FlyLevelYawFrame()
    {
        Vector3 forward = smoothedRotation * Vector3.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = -(smoothedRotation * Vector3.up);
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.0001f)
            {
                return Quaternion.identity;
            }
        }

        return Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    /// <summary>Applies exponential deceleration when no movement input is present.</summary>
    private void ApplyInertia(float deltaTime)
    {
        float decelerationFactor = flyGlide > 0f ? Mathf.Pow(cinematicDamping, deltaTime * flyDeceleration / flyGlide) : 0f;
        currentVelocity *= decelerationFactor;

        velocityMomentum = Vector3.Lerp(velocityMomentum, Vector3.zero, FlyFraction(inertiaDamping, deltaTime, flyGlide));

        if (currentVelocity.magnitude < 0.01f)
        {
            currentVelocity = Vector3.zero;
            velocityMomentum = Vector3.zero;
        }
    }

    /// <summary>
    /// Reads fly rotation input and outputs the delta if significant. In VR the right hand supplies
    /// either the stick or (with <see cref="vrRightHandFlyRotateEnabled"/>) its own tracked
    /// rotation — the two never mix, since resting a thumb near the stick edge while also twisting
    /// the wrist would double up. The left hand's rotation, when <see cref="vrLeftHandFlyEnabled"/>
    /// is on, always ADDS on top of that — see the header comment there — so both hands can steer
    /// the look at once.
    /// </summary>
    private bool HandleRotationInput(float deltaTime, out Vector2 rotationDelta)
    {
        rotationDelta = Vector2.zero;

        if (isVRFlying)
        {
            Vector2 stickFraction = Vector2.zero;
            bool any = false;

            if (vrRightHandFlyRotateEnabled)
            {
                if (TryGetHandFlyPose(BasisBoneTrackedRole.RightHand, ref rightHandFlyRotatePrimed,
                        ref rightHandFlyRotateNeutralPos, ref rightHandFlyRotateNeutralRot,
                        out _, out Quaternion rightHandRot))
                {
                    stickFraction += HandFlyRotationFraction(rightHandFlyRotateNeutralRot, rightHandRot);
                    any = true;
                }
            }
            else if (TryGetFlyTurnInput(out BasisInputState turnState))
            {
                Vector2 stick = FreeStick(BasisBoneTrackedRole.RightHand, turnState);
                // A thumb that pans slips a little up or down.
                if (BasisCameraFlyShutter.Tilts(stick, Mathf.Max(0.01f, Basis.BasisUI.BasisSettingsDefaults.Ydeadzone.RawValue), turnState.Trigger, BasisTriggerPressure.FlyPitchTriggerThreshold))
                {
                    flyShutter.Tilt();
                }
                float pitchInput = turnState.Trigger >= BasisTriggerPressure.FlyPitchTriggerThreshold ? stick.y : 0f;
                if (Mathf.Abs(stick.x) >= 0.01f || Mathf.Abs(pitchInput) >= 0.01f)
                {
                    stickFraction += new Vector2(stick.x, pitchInput);
                    any = true;
                }
            }

            if (vrLeftHandFlyEnabled &&
                TryGetHandFlyPose(BasisBoneTrackedRole.LeftHand, ref leftHandFlyPrimed,
                    ref leftHandFlyNeutralPos, ref leftHandFlyNeutralRot, out _, out Quaternion leftHandRot))
            {
                stickFraction += HandFlyRotationFraction(leftHandFlyNeutralRot, leftHandRot);
                any = true;
            }

            if (!any)
                return false;

            rotationDelta = stickFraction * (vrFlyTurnSpeed * deltaTime);
            return true;
        }

        // Desktop: mouse delta
        var mouseInput = flyCamera.mouseInput;

        if (mouseInput.magnitude < 0.001f)
            return false;

        rotationDelta = mouseInput * mouseSensitivity;
        return true;
    }

    /// <summary>
    /// A tracked hand's yaw/pitch swing since its neutral pose, as a stick-equivalent fraction —
    /// each axis run through <see cref="HandFlyResponseFraction"/> against
    /// <see cref="vrHandFlyTurnDeadzone"/>/<see cref="vrHandFlyTurnReach"/> and scaled by
    /// <see cref="vrHandFlyTurnSensitivity"/>, so the result multiplies by
    /// <see cref="vrFlyTurnSpeed"/> exactly like a real stick's fraction would. Shared by both
    /// hands, so one pair of sliders shapes whichever of them is contributing.
    /// </summary>
    private Vector2 HandFlyRotationFraction(Quaternion neutral, Quaternion current)
    {
        Vector2 degrees = HandYawPitchOffsetDegrees(neutral, current);
        return new Vector2(
            HandFlyResponseFraction(degrees.x, vrHandFlyTurnDeadzone, vrHandFlyTurnReach) * vrHandFlyTurnSensitivity,
            HandFlyResponseFraction(degrees.y, vrHandFlyTurnDeadzone, vrHandFlyTurnReach) * vrHandFlyTurnSensitivity);
    }

    /// <summary>
    /// Maps an unsigned magnitude through a deadzone→reach response: 0 at or below
    /// <paramref name="deadzone"/>, 1 at or beyond <paramref name="reach"/>, eased with
    /// <see cref="Mathf.SmoothStep"/> between the two rather than a hard linear ramp — the point of
    /// exposing a deadzone at all is so crossing it doesn't snap the response straight on.
    /// </summary>
    private static float HandFlyResponseCurve01(float magnitude, float deadzone, float reach)
    {
        float span = Mathf.Max(reach - deadzone, 0.0001f);
        float t = Mathf.Clamp01((magnitude - deadzone) / span);
        return Mathf.SmoothStep(0f, 1f, t);
    }

    /// <summary>Signed counterpart of <see cref="HandFlyResponseCurve01"/>: the curve applies to the magnitude, the sign of <paramref name="value"/> is preserved.</summary>
    private static float HandFlyResponseFraction(float value, float deadzone, float reach)
        => Mathf.Sign(value) * HandFlyResponseCurve01(Mathf.Abs(value), deadzone, reach);

    /// <summary>
    /// Signed yaw/pitch swing of <paramref name="current"/> relative to <paramref name="neutral"/>,
    /// in degrees, matching the VR stick's own sign convention (x: right is positive, y: up is
    /// positive). Built from forward-vector geometry rather than a Euler difference, which would
    /// jump 180° the instant either pose tips past vertical — see <see cref="FlattenToYaw"/>.
    /// </summary>
    private static Vector2 HandYawPitchOffsetDegrees(Quaternion neutral, Quaternion current)
    {
        Vector3 neutralForward = neutral * Vector3.forward;
        Vector3 currentForward = current * Vector3.forward;

        Vector3 neutralFlat = new Vector3(neutralForward.x, 0f, neutralForward.z);
        Vector3 currentFlat = new Vector3(currentForward.x, 0f, currentForward.z);

        float yaw = neutralFlat.sqrMagnitude > 1e-6f && currentFlat.sqrMagnitude > 1e-6f
            ? Vector3.SignedAngle(neutralFlat, currentFlat, Vector3.up)
            : 0f;

        float pitch = (Mathf.Asin(Mathf.Clamp(currentForward.y, -1f, 1f)) -
                       Mathf.Asin(Mathf.Clamp(neutralForward.y, -1f, 1f))) * Mathf.Rad2Deg;

        return new Vector2(yaw, pitch);
    }

    /// <summary>
    /// A tracked hand's live world pose, priming <paramref name="neutralPos"/>/<paramref name="neutralRot"/>
    /// from it the first time this is called while <paramref name="primed"/> is false — arming the
    /// relevant toggle, or (re-)entering fly mode, clears it. Everything the hand-fly toggles do
    /// reads as a deflection from that captured neutral, like a stick centred wherever the hand
    /// happened to be, so there is no physical reach limit: bring the hand back through neutral and
    /// go again, exactly like releasing and re-gripping a real stick. Answers false (leaving
    /// <paramref name="primed"/> untouched) while the hand is pointing at UI or has no live tracker,
    /// so the menu keeps the hand and a controller with stale/default data cannot prime a neutral
    /// off it.
    /// </summary>
    private bool TryGetHandFlyPose(BasisBoneTrackedRole role, ref bool primed, ref Vector3 neutralPos,
        ref Quaternion neutralRot, out Vector3 currentPos, out Quaternion currentRot)
    {
        currentPos = Vector3.zero;
        currentRot = Quaternion.identity;

        if (HandPointingAtUI(role))
            return false;

        if (!Inputs.TryGetByRole(role, out BasisInputWrapper wrapper) ||
            wrapper.Source == null || wrapper.BoneControl == null ||
            wrapper.BoneControl.HasTracked != BasisHasTracked.HasTracker)
        {
            return false;
        }

        BasisCalibratedCoords pose = wrapper.BoneControl.OutgoingWorldData;
        currentPos = pose.position;
        currentRot = pose.rotation;

        if (!primed)
        {
            neutralPos = currentPos;
            neutralRot = currentRot;
            primed = true;
        }

        return true;
    }

    /// <summary>
    /// Rebuilds <paramref name="target"/> with its roll eased toward level, keeping the pitch and
    /// yaw it was aimed at. Roll is measured on <paramref name="applied"/> — the rotation the camera
    /// was given last frame — so repeated frames converge on a flat horizon rather than shaving a
    /// fixed fraction off the incoming roll.
    /// </summary>
    private Quaternion LevelRoll(Quaternion target, Quaternion applied, float deltaTime)
    {
        Vector3 targetEuler = target.eulerAngles;
        float roll = Mathf.Lerp(NormalizeAngle(applied.eulerAngles.z), 0f, autoLevelStrength * deltaTime);

        return Quaternion.Euler(NormalizeAngle(targetEuler.x), NormalizeAngle(targetEuler.y), roll);
    }

    /// <summary>
    /// The same aim with its horizon flat: the rotation pointing exactly where
    /// <paramref name="rotation"/> points, with no roll about that aim.
    ///
    /// <para>Rebuilt from the aim as heading then pitch, with no third turn — which is what "no
    /// roll" is, and makes the right axis horizontal by construction. Deliberately not a roll angle
    /// read off a yaw/pitch decomposition and turned back out: that decomposition carries a
    /// near-vertical fallback tuned for an anchor that rolls freely (see
    /// <see cref="BasisCameraAnchorMath.YawDegrees"/>), and borrowing it here left a steeply aimed
    /// shot as much as eight degrees off level — exact out to about 80° of pitch and drifting from
    /// there. The heading is taken off the aim directly instead, which is exact wherever there is a
    /// horizon at all. It is also the recipe <see cref="FlyTranslationFrame"/> already builds its
    /// frame with, and it reaches for nothing outside managed code.</para>
    ///
    /// <para>Straight up or down is the aim with no horizon: the flattened forward has no direction
    /// left to take a heading from. Inside that hair the aim is handed back as it came — there is
    /// no level to put it at, and nothing in frame that would show one.</para>
    /// </summary>
    public static Quaternion LevelHorizon(Quaternion rotation)
    {
        Vector3 forward = rotation * Vector3.forward;
        Vector3 flattened = new Vector3(forward.x, 0f, forward.z);

        if (flattened.sqrMagnitude < VerticalAimEpsilon)
        {
            return rotation;
        }

        float heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        float pitch = Mathf.Asin(Mathf.Clamp(-forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        return BasisCameraDamping.Yaw(heading) * BasisCameraDamping.Pitch(pitch);
    }

    /// <summary>Square of the flattened aim below which it is straight up or down and has no horizon: within about 0.06°.</summary>
    private const float VerticalAimEpsilon = 1e-6f;

    /// <summary>
    /// What the grip flying the camera is allowed to hand it: the grip's own rotation while
    /// <paramref name="rollEnabled"/>, otherwise that aim with the horizon put back flat.
    ///
    /// <para>Levelling never moves the aim, so the parking offset
    /// <see cref="BasisHandHeldCamera.TryGetFollowPipPose"/> has already taken off the grip's
    /// position is the same distance along the same axis either way — which is what lets this be
    /// applied to the rotation alone, after the fact.</para>
    ///
    /// <para>The grip itself is left alone: the puck stays wherever the hand has turned it, and
    /// only the shot is levelled. It is levelled outright rather than eased the way
    /// <see cref="useAutoLeveling"/> does it — the camera is re-seeded from the grip every frame,
    /// so there is nothing to converge from.</para>
    /// </summary>
    public static Quaternion ApplyGripRoll(Quaternion gripRotation, bool rollEnabled)
        => rollEnabled ? gripRotation : LevelHorizon(gripRotation);

    /// <summary>Normalizes an angle to the range [-180, 180].</summary>
    private float NormalizeAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }

    /// <summary>Clears all momentum/velocity state.</summary>
    public void ResetMomentum()
    {
        currentVelocity = Vector3.zero;
        targetVelocity = Vector3.zero;
        velocityMomentum = Vector3.zero;
        pendingYaw = 0f;
        pendingPitch = 0f;
    }
    /// <summary>
    /// Whether the body is being dragged right now. Desktop holds are a permanent head constraint,
    /// so they qualify from the moment that constraint is armed; a VR hold has to actually be in a
    /// hand. A camera that is flying or pinned away from the hand is driven by the modifier stack
    /// and is not being dragged at all.
    /// </summary>
    private bool ShouldSmoothDrag()
    {
        if (!useSmoothDrag || PinSpace != CameraPinSpace.HandHeld || IsFlying)
        {
            return false;
        }

        if (BasisDeviceManagement.IsUserInDesktop())
        {
            return desktopSetup;
        }

        return GetActiveVRInput(out _);
    }

    /// <summary>
    /// Trails the picture behind the pose the hold has already written this frame. The body itself stays
    /// in the hand, or before the eye on desktop, where a trail reads as lag, see <see cref="BehindBody"/>.
    ///
    /// The leash is what keeps a fast drag from parting the camera from the hand: past it the body
    /// is pulled back onto the line to the hand, so the lag is a soft mount rather than a tether of
    /// unbounded length that would swing the camera through the player or the room.
    /// </summary>
    private void UpdateSmoothDrag()
    {
        transform.GetPositionAndRotation(out Vector3 targetPosition, out Quaternion targetRotation);

        if (!ShouldSmoothDrag())
        {
            smoothDragInitialized = false;
            return;
        }

        if (!smoothDragInitialized)
        {
            smoothDragPosition = targetPosition;
            smoothDragRotation = targetRotation;
            smoothDragInitialized = true;
            return;
        }

        float zoom = ZoomStabilizationScale;
        SolveSmoothDrag(
            ref smoothDragPosition, ref smoothDragRotation, targetPosition, targetRotation,
            smoothDragPositionDamping * zoom, smoothDragRotationDamping * zoom,
            smoothDragMaxDistance * BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale,
            Time.deltaTime);

        // The two grips fix the screen centre. Keep the angular damping and
        // the capture camera's independent stabilization.
        if (twoHanded) smoothDragPosition = targetPosition;
    }

    /// <summary>Where something carried by a body stands when the body is taken back to the pose it trails at.</summary>
    public static void BehindBody(ref Vector3 position, ref Quaternion rotation, Vector3 bodyPosition, Quaternion bodyRotation,
        Vector3 trailPosition, Quaternion trailRotation)
    {
        Quaternion turn = trailRotation * Quaternion.Inverse(bodyRotation);
        position = trailPosition + turn * (position - bodyPosition);
        rotation = turn * rotation;
    }

    /// <summary>
    /// One step of the trail: damp toward the pose the hand is at, then pull back onto the line to
    /// it if the gap has opened past <paramref name="leash"/>.
    /// </summary>
    private static void SolveSmoothDrag(
        ref Vector3 position, ref Quaternion rotation,
        Vector3 targetPosition, Quaternion targetRotation,
        float positionDamping, float rotationDamping, float leash, float deltaTime)
    {
        position = BasisCameraDamping.Approach(position, targetPosition, positionDamping, deltaTime);
        rotation = BasisCameraDamping.ApproachRotation(rotation, targetRotation, rotationDamping, deltaTime);

        Vector3 trail = position - targetPosition;
        float distance = trail.magnitude;
        if (distance > leash && distance > 0f)
        {
            position = targetPosition + trail * (leash / distance);
        }
    }

    private void UpdateVRHandheldSmoothing()
    {
        if (HHC == null || HHC.captureCamera == null)
            return;

        bool shouldSmooth =
            !BasisDeviceManagement.IsUserInDesktop() &&
            PinSpace == CameraPinSpace.HandHeld &&
            useVRHandheldSmoothing;

        Transform cameraTransform = HHC.captureCamera.transform;
        Transform cameraParent = cameraTransform.parent;

        if (cameraParent == null)
            return;

        Vector3 targetWorldPos = cameraParent.TransformPoint(cameraStartingLocalPos);

        Quaternion localTargetRot = cameraStartingLocalRot;

        if (selfieRotationEnabled)
        {
            localTargetRot *= Quaternion.Euler(0f, 180f, 0f);
        }

        Quaternion targetWorldRot = cameraParent.rotation * localTargetRot;

        if (smoothDragInitialized)
        {
            transform.GetPositionAndRotation(out Vector3 bodyPosition, out Quaternion bodyRotation);
            BehindBody(ref targetWorldPos, ref targetWorldRot, bodyPosition, bodyRotation, smoothDragPosition, smoothDragRotation);
        }

        if (useAutoLeveling)
        {
            Quaternion unturned = Quaternion.Inverse(LensTurn);
            targetWorldRot = LevelRoll(targetWorldRot * unturned, cameraTransform.rotation * unturned, Time.deltaTime) * LensTurn;
        }

        if (!shouldSmooth)
        {
            handheldSmoothingInitialized = false;
            cameraTransform.SetPositionAndRotation(targetWorldPos, targetWorldRot);
            return;
        }

        if (!handheldSmoothingInitialized)
        {
            smoothedHandheldWorldPos = targetWorldPos;
            smoothedHandheldWorldRot = targetWorldRot;
            handheldSmoothingInitialized = true;
        }

        float dt = Time.deltaTime;
        float zoom = ZoomStabilizationScale;
        smoothedHandheldWorldPos = BasisCameraDamping.Approach(
            smoothedHandheldWorldPos, targetWorldPos, vrHandheldPositionDamping * zoom, dt);
        smoothedHandheldWorldRot = SolveStabilizedRotation(
            smoothedHandheldWorldRot, targetWorldRot,
            vrHandheldPitchDamping * zoom, vrHandheldYawDamping * zoom, vrHandheldRollDamping * zoom, dt);

        cameraTransform.SetPositionAndRotation(smoothedHandheldWorldPos, smoothedHandheldWorldRot);
    }
    /// <summary>
    /// Unsubscribes events, releases locks, destroys highlight artifacts, shuts down fly camera,
    /// and then calls base destroy.
    /// </summary>
    public override void OnDestroy()
    {
        if (RequiresUpdateLoop) Drop();
        BasisDeviceManagement.OnBootModeChanged -= OnBootModeChanged;
        OnInteractStartEvent.RemoveListener(OnInteractDesktopTweak);
        BasisLocalPlayer.OnPlayersHeightChangedNextFrame -= OnHeightChanged;
        BasisLocalPlayer.OnTeleportEvent -= OnLocalPlayerTeleported;
        BasisHeightDriver.OnDeviceScaleChanged -= OnDeviceScaleChanged;

        BasisLocalPlayer.AfterSimulateOnRender.RemoveAction(202, UpdateCamera);

        if (pauseMove || isVRFlying)
        {
            LookLock.Remove(nameof(BasisHandHeldCameraInteractable));
            MovementLock.Remove(nameof(BasisHandHeldCameraInteractable));
            CrouchingLock.Remove(nameof(BasisHandHeldCameraInteractable));
            PointerLock.Remove(nameof(BasisHandHeldCameraInteractable));
            isVRFlying = false;
        }
        if (HighlightClone != null)
        {
            Destroy(HighlightClone);
        }

        if (flyCamera != null)
        {
            flyCamera.OnDestroy();
        }

        DisposeModifiers();

        ReleaseCursorLock();
        base.OnDestroy();
    }

#if UNITY_INCLUDE_TESTS
    /// <summary>Yaw flattening, so the behaviour either side of vertical can be asserted.</summary>
    public static Quaternion FlattenToYawForTest(Quaternion rotation) => FlattenToYaw(rotation);

    /// <summary>
    /// One trail step, so the lag, the settle and the leash can be asserted without a hand, a
    /// device mode or a frame.
    /// </summary>
    public static void SolveSmoothDragForTest(
        ref Vector3 position, ref Quaternion rotation,
        Vector3 targetPosition, Quaternion targetRotation,
        float positionDamping, float rotationDamping, float leash, float deltaTime)
        => SolveSmoothDrag(ref position, ref rotation, targetPosition, targetRotation,
            positionDamping, rotationDamping, leash, deltaTime);

    /// <summary>
    /// Resolves a remote exactly as the follow solve does, surfacing the pieces of the private
    /// subject a test can pin: whether it resolved at all, the body yaw the shot is framed from,
    /// and the avatar-relative scale the authored offsets are multiplied by.
    /// </summary>
    public bool TryResolveRemoteSubjectForTest(ushort netId, BasisRemotePlayer remote,
        out Quaternion yaw, out float scale, out Vector3 anchor)
    {
        bool resolved = TryResolveRemoteSubject(netId, remote, out FollowSubject subject);
        yaw = subject.Yaw;
        scale = subject.Scale;
        anchor = subject.AnchorPos;
        return resolved;
    }
#endif
}
