using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>What the focus stays on.</summary>
public enum BasisCameraFocusMode
{
    PressedPerson = 0,
    NearestPerson = 1,
    Subject = 2,
    Manual = 3,
}

/// <summary>The kinds of focus, and the sums that keep it on somebody who moves.</summary>
public static class BasisCameraFocusModes
{
    public const string TitleKey = "camera.focus", KeepSharpKey = "camera.focus.keepSharp", OnKey = "camera.focus.on";
    [NoAutoStaticsCleanup] public static readonly string[] Keys = { "camera.focus.pressed", "camera.focus.nearest", "camera.focusAuto", "camera.focusManual" };
    /// <summary>What a body may sway without moving the focus: a share of half its depth while all of it is sharp, else metres.</summary>
    public const float SwayShare = 0.15f, Sway = 0.01f;
    /// <summary>A person further away than this from where they were a frame ago has not walked there.</summary>
    public const float JumpDistance = 2f;
    /// <summary>Metres of difference at which the focus is at its quickest.</summary>
    private const float FarBehind = 0.5f;
    private const float SlowPull = 6f, FastPull = 24f, EdgeOut = 12f, EdgeIn = 1.5f, EdgeGone = 6f, Settled = 0.001f;

    public static BasisCameraFocusMode Sanitize(int mode) => System.Enum.IsDefined(typeof(BasisCameraFocusMode), mode) ? (BasisCameraFocusMode)mode : BasisCameraFocusMode.PressedPerson;
    public static bool IsAutomatic(BasisCameraFocusMode mode) => mode == BasisCameraFocusMode.NearestPerson || mode == BasisCameraFocusMode.Subject;
    /// <summary>What a settings file holds. Files from before there was a choice only say whether the focus is on the subject.</summary>
    public static BasisCameraFocusMode Saved(BasisHandHeldCameraUI.CameraSettings settings) => settings.autoFocusFollowSubject ? BasisCameraFocusMode.Subject : Sanitize(settings.focusMode);

    /// <summary>One step towards a person: still while they only sway, the quicker the further the focus is behind.</summary>
    public static float Follow(float current, float depth, float sway, float deltaTime)
    {
        float behind = depth - current, move = Mathf.Abs(behind) - sway;
        return move <= 0f ? current : current + Mathf.Sign(behind) * move * (1f - Mathf.Exp(-Mathf.Lerp(SlowPull, FastPull, move / FarBehind) * deltaTime));
    }
    /// <summary>One step of an edge of the sharp zone. It gives way at once and comes back slowly, so that arms and steps do not make the blur breathe.</summary>
    public static float Edge(float current, float goal, bool held, float deltaTime)
    {
        float next = Mathf.Lerp(current, goal, 1f - Mathf.Exp(-(goal > current ? EdgeOut : held ? EdgeIn : EdgeGone) * deltaTime));
        return !held && next < Settled ? 0f : next;
    }
}

/// <summary>When the nearest person gives way to another: only to somebody clearly nearer the middle, seen so twice, or when they cannot be seen any more.</summary>
public struct BasisCameraNearestChoice
{
    /// <summary>In picture heights.</summary>
    public const float ClearlyNearer = 0.12f;
    private const int HiddenChecks = 3, NearerChecks = 2;
    private int hidden, nearer;
    private object challenger;

    /// <summary>Whether whoever is in focus is gone. A moment behind a pillar does not count.</summary>
    public bool IsLost(bool inPicture, bool inSight)
    {
        hidden = inPicture && !inSight ? hidden + 1 : 0;
        return !inPicture || hidden >= HiddenChecks;
    }
    /// <summary>How near to the middle somebody else has to be.</summary>
    public static float Limit(bool lost, float current) => lost ? float.PositiveInfinity : current - ClearlyNearer;
    /// <summary>Whether <paramref name="nearest"/>, who is nearer than the limit or null, takes over.</summary>
    public bool Takes(object nearest, bool lost)
    {
        nearer = nearest == null ? 0 : ReferenceEquals(nearest, challenger) ? nearer + 1 : 1;
        challenger = nearest;
        return nearest != null && (lost || nearer >= NearerChecks);
    }
}

/// <summary>Tells the answer to the last question from late ones. Answers come in the order they were asked for.</summary>
public sealed class BasisCameraLateAnswers
{
    private readonly System.Collections.Generic.Queue<int> asked = new System.Collections.Generic.Queue<int>();
    private int last;
    private bool waiting;

    public void Ask()
    {
        asked.Enqueue(++last);
        waiting = true;
    }
    /// <summary>Nobody wants the answer any more. It still comes.</summary>
    public void Drop() => waiting = false;
    /// <summary>An answer has come. Whether it is the one that is waited for.</summary>
    public bool Answer()
    {
        bool wanted = asked.Count > 0 && asked.Dequeue() == last && waiting;
        waiting &= !wanted;
        return wanted;
    }
}
