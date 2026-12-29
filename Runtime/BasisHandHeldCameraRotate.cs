using UnityEngine;

/// <summary>
/// Quarter turns of the camera about its view, for whoever has no wrist to turn it with. The pose everything solves and remembers is the one
/// without them: they are added when it is written to the lens and taken off when it is read back, so nothing levels or damps them away.
/// </summary>
public abstract partial class BasisHandHeldCameraInteractable
{
    private const int FullTurn = 4;
    private const float HalfSquare = 0.70710678f;
    private static readonly Quaternion[] Turns = { Quaternion.identity, new Quaternion(0f, 0f, -HalfSquare, HalfSquare), new Quaternion(0f, 0f, -1f, 0f), new Quaternion(0f, 0f, HalfSquare, HalfSquare) };

    /// <summary>What the quarter turns are called, by their number. The same in every language.</summary>
    public static readonly string[] QuarterTurnNames = { "0\u00b0", "90\u00b0", "180\u00b0", "270\u00b0" };

    // A held marker was turned with the camera when it was grabbed, and only that far.
    private int markerTurns;

    /// <summary>Quarter turns to the right, as seen by whoever looks at the camera's screen: 0 to 3.</summary>
    public int QuarterTurns { get; private set; }
    public void RotateQuarterTurn() => SetQuarterTurns(QuarterTurns + 1);

    public void SetQuarterTurns(int turns)
    {
        turns = Wrap(turns);
        if (turns == QuarterTurns)
        {
            return;
        }
        Transform lens = HHC != null && HHC.captureCamera != null ? HHC.captureCamera.transform : null;
        Vector3 lensPosition = default;
        Quaternion lensRotation = Quaternion.identity;
        if (lens != null)
        {
            ReadLensPose(lens, out lensPosition, out lensRotation);
        }
        Quaternion lensBefore = LensTurn, by = TurnOf(turns - QuarterTurns);
        QuarterTurns = turns;

        // The body turns about the middle of its screen, in the hand on top of the hand's own angle.
        transform.rotation *= by;
        if (InputConstraint != null && InputConstraint.Enabled)
        {
            InputConstraint.sources[0].rotationOffset *= by;
        }
        smoothDragRotation *= by;
        smoothedHandheldWorldRot = smoothedHandheldWorldRot * Quaternion.Inverse(lensBefore) * LensTurn;
        if (lens != null)
        {
            lens.SetPositionAndRotation(lensPosition, lensRotation * LensTurn);
        }
        // The size somebody is held at was measured on the other side of the picture.
        modifierState.Fov = GetCaptureFov();
        modifierState.HasDollyZoomReference = false;
    }

    /// <summary>A turn of the body. From behind, the lens of a selfie turns the other way.</summary>
    public static Quaternion TurnOf(int turns) => Turns[Wrap(turns)];
    private static int Wrap(int turns) => (turns % FullTurn + FullTurn) % FullTurn;
    private bool IsOnItsSide => QuarterTurns % 2 != 0;
    /// <summary>The button's quarter turns, as whoever looks along the lens sees them.</summary>
    public int LensQuarterTurns => Wrap(selfieRotationEnabled ? -QuarterTurns : QuarterTurns);
    private Quaternion LensTurnFor(int turns) => TurnOf(selfieRotationEnabled ? -turns : turns);
    /// <summary>What the lens has on top of the pose that was solved for it.</summary>
    private Quaternion LensTurn => LensTurnFor(QuarterTurns);

    /// <summary>Where the lens is, as the pose everything else works with.</summary>
    private void ReadLensPose(Transform lens, out Vector3 position, out Quaternion rotation)
    {
        lens.GetPositionAndRotation(out position, out rotation);
        rotation *= Quaternion.Inverse(LensTurn);
    }
    /// <summary>The same for a marker that is held and leads the camera.</summary>
    private Quaternion FromMarker(Quaternion rotation) => ApplyGripRoll(rotation * Quaternion.Inverse(LensTurnFor(markerTurns)), cameraRollEnabled);
    /// <summary>How the lens looks along a held marker.</summary>
    protected Quaternion LensAlongMarker(Quaternion rotation) => FromMarker(rotation) * LensTurn;

#if UNITY_INCLUDE_TESTS
    public Quaternion SolvedRotationForTest => smoothedRotation;
#endif
}
