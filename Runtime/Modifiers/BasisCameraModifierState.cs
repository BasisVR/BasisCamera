using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// Everything the solve has to remember between frames. Held by the camera rather than the
    /// stack so a saved stack is pure configuration and carries no runtime pose with it.
    /// </summary>
    public sealed class BasisCameraModifierState
    {
        public bool Initialized;

        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public float Fov = 40f;

        public float DollyPosition;

        /// <summary>
        /// Set when a play-through reaches the end of an open track. The camera clears the
        /// transport when it sees this — the solver only ever writes its own state, so it says
        /// the move is over rather than reaching into the stack to stop it.
        /// </summary>
        public bool DollyCompleted;

        public float OcclusionDistance;
        public bool HasOcclusionDistance;

        /// <summary>Which way out of the keep-out zone the camera stands, in degrees, while it is held out of it.</summary>
        public float KeepOutYaw, KeepOutPitch;
        public bool IsKeptOut;

        public Vector3 LastAnchor;
        public bool HasLastAnchor;
        public float SmoothedLateralSpeed;
        public float TurnYaw, TurnTarget, TurnVelocity;
        public bool HasTurnYaw;
        public float FaceYaw, FaceVelocity;
        public float FaceTarget;
        public float FaceOutside;
        public bool HasFaceYaw;
        public bool FaceFollowing;

        /// <summary>The angle around the subject the camera has swung to so far.</summary>
        public float Direction;
        public bool HasDirection;
        /// <summary>How far Orbit Speed has taken it round from there. Kept here and not in the stack, which is what gets saved.</summary>
        public float Turned;

        /// <summary>The settled subject position, which the raw one is corrected toward.</summary>
        public Vector3 SteadyAnchor;
        public Vector3 SteadySource;
        public bool HasSteadyAnchor;

        /// <summary>
        /// Where the solve left the camera last frame, which is what a collision sweep travels from.
        /// Written after every solve rather than by the modifier that moved it, so it is the whole
        /// frame's movement that gets swept whichever modifier produced it.
        /// </summary>
        public Vector3 PreviousPosition;
        public bool HasPreviousPosition;

        /// <summary>
        /// Subject size to hold, as the product of distance and the tangent of the half angle. Taken
        /// from the shot as it stood when the effect was fitted, so a vertigo move starts from the
        /// framing already set up rather than from an authored number.
        /// </summary>
        public float DollyZoomReference;
        public bool HasDollyZoomReference;

        public Quaternion RigWeightRotation = Quaternion.identity;
        public Vector3 RigWeightVelocity;
        public bool HasRigWeight;

        public Vector3 OperatorOffset, OperatorOffsetVelocity;
        public float OperatorYawOffset, OperatorPitchOffset, OperatorYawVelocity, OperatorPitchVelocity;
        public float OperatorIdle;

        public Vector3 FollowAnchor;
        public Quaternion FollowFrame = Quaternion.identity;
        public float FollowScale = 1f, FollowCloseIn;
        public bool HasFollowFrame;

        /// <summary>Degrees the frame has turned further than the camera has gone round the subject, and which way it faced when that was measured.</summary>
        public float TurnBehind, TurnBehindVelocity, TurnFrameYaw;
        public bool HasTurnFrame;

        /// <summary>The subject jumped: the next solve stands and points where it should at once.</summary>
        public bool Cut;

        /// <summary>
        /// The subject's place last frame, and what its speed has left the camera, the playhead and the aim behind by
        /// (<see cref="BasisCameraLag"/>).
        /// </summary>
        public Vector3 SubjectAnchor;
        public bool HasSubjectAnchor;

        /// <summary>How much of Steady Subject and of Look Ahead applies, on its way to all or nothing.</summary>
        public float SteadyShare, SteadyShareVelocity, LeadShare, LeadShareVelocity;
        public Vector3 CameraLag, TrackLag, AimLag;

        /// <summary>How far ahead of the subject Look Ahead has the camera, before its share, and how fast that changes.</summary>
        public Vector3 Lead, LeadVelocity;

        /// <summary>What the camera's place leaves out of the subject's, for only their steps took them there, and how fast and along which line they walk.</summary>
        public Vector3 StepsHeld, WalkVelocity, WalkWay;

        /// <summary>The part of <see cref="CameraLag"/> kept from the camera so that it holds its distance.</summary>
        public Vector3 DistanceHeld;

        /// <summary>How far the subject's speed has the camera from where it would otherwise stand, as shown last.</summary>
        public Vector3 Trail;

        /// <summary>How fast the camera goes toward its place, in the world, and turns toward its aim, in its own frame. The first of each is the part that catches up with the subject.</summary>
        public Vector3 CameraLagVelocity, PlaceVelocity, AimLagVelocity, AimVelocity;

        /// <summary>Where Steady keeps the camera, and what its place was set to then.</summary>
        public Vector3 SteadyPlace, SteadyPlaceOffset;
        public float SteadyPlaceDirection;
        public bool HasSteadyPlace, PlaceMoving;
        /// <summary>How much of the subject's speed Steady goes along with: all of it on the way, none at rest, eased between the two.</summary>
        public float PlaceShare, PlaceShareVelocity;

        /// <summary>The same for the aim.</summary>
        public Quaternion SteadyAim = Quaternion.identity;
        public Vector3 SteadyAimOffset;
        public Vector4 SteadyAimFraming;
        public bool HasSteadyAim, AimMoving;

        /// <summary>Which way the aim was last frame, to tell a jump from a turn.</summary>
        public Vector3 AimDirection;
        public bool HasAimDirection;

        public float TrackTarget;
        public bool HasTrackTarget;
        public Vector3 AimSight;
        public bool HasAimSight;

        /// <summary>
        /// Continue from an explicit pose — the stack being fitted, or the camera being taken back
        /// from something else, so it eases from where it actually is rather than cutting.
        /// </summary>
        public void Seed(Vector3 position, Quaternion rotation, float fov)
        {
            Position = position;
            Rotation = rotation;
            Fov = fov;
            Initialized = true;
            Cut = false;
            HasOcclusionDistance = false;
            IsKeptOut = false;

            PreviousPosition = position;
            HasPreviousPosition = true;
            RigWeightRotation = rotation;
            RigWeightVelocity = Vector3.zero;
            HasRigWeight = true;
            HasDollyZoomReference = false;
            ClearOperatorOffsets();
            ResetPlaceGlide();
            ResetAimGlide();

            ResetSubjectHistory();
            ResetSubjectSmoothing();
            ResetSubjectLag();
        }

        /// <summary>Somebody holds the camera at a place: what the position modifiers remember of theirs is no longer so.</summary>
        public void StandAt(Vector3 position)
        {
            Position = position;
            OperatorOffset = Vector3.zero;
            HasFollowFrame = false;
            HasOcclusionDistance = false;
            IsKeptOut = false;
            HasDollyZoomReference = false;
            HasTrackTarget = false;
            CameraLag = TrackLag = DistanceHeld = Trail = Vector3.zero;
            ResetPlaceGlide();
            ResetSubjectHistory();
        }

        /// <summary>The camera sets off from a standstill, to wherever its place is then.</summary>
        public void ResetPlaceGlide()
        {
            CameraLagVelocity = PlaceVelocity = Vector3.zero;
            PlaceShare = PlaceShareVelocity = 0f;
            HasSteadyPlace = false;
            HasTurnFrame = false;
        }

        public void ResetAimGlide()
        {
            AimLagVelocity = AimVelocity = Vector3.zero;
            HasSteadyAim = false;
            HasAimDirection = false;
        }

        public void ClearOperatorOffsets()
        {
            OperatorOffset = Vector3.zero;
            OperatorYawOffset = 0f;
            OperatorPitchOffset = 0f;
            OperatorOffsetVelocity = Vector3.zero;
            OperatorYawVelocity = OperatorPitchVelocity = 0f;
            OperatorIdle = 0f;
        }

        /// <summary>
        /// Carry the camera's own remembered poses through a rigid move of the frame they were
        /// measured in, so a solve running on an anchored camera continues from where the anchor
        /// has taken it rather than pulling back to where the world was.
        ///
        /// <para>Only the camera's poses move. <see cref="LastAnchor"/> and
        /// <see cref="SteadyAnchor"/> are subject history, and the subject is resolved fresh in
        /// world space every frame — a subject standing on the same moving thing has already
        /// travelled with it, so transporting those as well would count the move twice.</para>
        /// </summary>
        public void Transport(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation)
        {
            if (!Initialized) return;

            Position = BasisCameraAnchorMath.TransportPoint(Position, fromPosition, fromRotation, toPosition, toRotation);
            Rotation = BasisCameraAnchorMath.TransportRotation(Rotation, fromRotation, toRotation);

            if (HasPreviousPosition)
            {
                PreviousPosition = BasisCameraAnchorMath.TransportPoint(
                    PreviousPosition, fromPosition, fromRotation, toPosition, toRotation);
            }

            if (HasRigWeight)
            {
                RigWeightRotation = BasisCameraAnchorMath.TransportRotation(RigWeightRotation, fromRotation, toRotation);
                RigWeightVelocity = BasisCameraAnchorMath.TransportDirection(RigWeightVelocity, fromRotation, toRotation);
            }

            OperatorOffset = BasisCameraAnchorMath.TransportDirection(OperatorOffset, fromRotation, toRotation);
            TurnFrameYaw += BasisCameraModifierSolver.YawDegrees(toRotation * Quaternion.Inverse(fromRotation));
            PlaceVelocity = BasisCameraAnchorMath.TransportDirection(PlaceVelocity, fromRotation, toRotation);
            SteadyPlace = BasisCameraAnchorMath.TransportPoint(SteadyPlace, fromPosition, fromRotation, toPosition, toRotation);
            SteadyAim = BasisCameraAnchorMath.TransportRotation(SteadyAim, fromRotation, toRotation);
            AimDirection = BasisCameraAnchorMath.TransportDirection(AimDirection, fromRotation, toRotation);
        }

        /// <summary>
        /// Drop everything derived so the next solve re-derives from the subject. The teleport case,
        /// and the opposite of <see cref="Seed"/>: easing from the old pose after the subject jumps
        /// a hundred metres is the sweep being avoided, not the behaviour wanted.
        /// </summary>
        public void Reseed()
        {
            Initialized = false;
            Cut = true;
            HasOcclusionDistance = false;
            IsKeptOut = false;
            DollyCompleted = false;
            HasPreviousPosition = false;
            HasDollyZoomReference = false;
            HasRigWeight = false;
            HasDirection = false;
            ClearOperatorOffsets();
            ResetPlaceGlide();
            ResetAimGlide();
            ResetSubjectHistory();
            ResetSubjectSmoothing();
            ResetSubjectLag();
        }

        public void ResetSteps() => StepsHeld = WalkVelocity = WalkWay = Vector3.zero;

        /// <summary>What the camera is behind by is eased out as any other distance, whoever left it there.</summary>
        public void ResetSubjectLag()
        {
            HasSubjectAnchor = false;
            HasTrackTarget = false;
            HasAimSight = false;
            CameraLag = TrackLag = AimLag = DistanceHeld = Trail = Vector3.zero;
            ResetSteps();
            CameraLagVelocity = AimLagVelocity = Vector3.zero;
            HasTurnFrame = false;
            HasSteadyPlace = false;
            HasSteadyAim = false;
        }

        /// <summary>
        /// Forget the strafe history. Carried across a change of subject the gap between the two
        /// reads as a single-frame strafe of tens of metres per second, and the camera lurches
        /// sideways before easing back out.
        /// </summary>
        public void ResetSubjectHistory()
        {
            HasLastAnchor = false;
            SmoothedLateralSpeed = 0f;
            HasTurnYaw = false;
            HasFaceYaw = false;
        }

        /// <summary>
        /// Forget the settled subject position. Deliberately not part of
        /// <see cref="ResetSubjectHistory"/>, which the position modifiers call every frame: the
        /// smoothing runs before they do, so clearing it there would wipe the filter each frame and
        /// leave the effect fitted and doing nothing.
        /// </summary>
        public void ResetSubjectSmoothing() => HasSteadyAnchor = false;
    }
}
