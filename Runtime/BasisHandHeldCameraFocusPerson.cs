using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Players;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Focus that stays on a person: whoever was pressed, or whoever is nearest to the middle of the picture.</summary>
public partial class BasisHandHeldCamera
{
    /// <summary>All of a person in focus is sharp, and the blur starts in front of and behind them.</summary>
    public bool keepAvatarSharp = true;

    private const float ChooseSeconds = 0.25f, FarthestPerson = 100f, PictureMargin = 0.02f, BesideBodyPadding = 0.3f;
    private const int SightTries = 3;

    /// <summary>What a press asked for, until the answer is there.</summary>
    private struct FocusPress
    {
        public Ray Ray;
        public float Range, Padding, WorldDistance;
        public BasisCameraFocusMode Mode;
        public bool HasWorld;
        public Vector3 WorldPoint;
        public Transform WorldObject;
    }

    private readonly List<IBasisPlayer> focusChoices = new List<IBasisPlayer>();
    private BasisCameraMeshPick focusPick;
    private FocusPress focusPress;
    private IBasisPlayer focusPerson;
    private Transform focusPart;
    private Vector3 focusPartPoint;
    private bool focusOnObject, focusWasPressed, focusFaceSeen, focusHasDepth, focusDriving;
    private float focusDepthBefore, focusChoiceWait, focusFront, focusBack;
    private BasisCameraNearestChoice focusChoice;
    private string focusName;

    /// <summary>Whether somebody, or a pressed object, is kept in focus now.</summary>
    public bool IsFocusHeld => focusPerson != null || focusOnObject;
    /// <summary>The person all of whom can be kept sharp now, in whichever mode.</summary>
    public IBasisPlayer PersonInFocus => HasLiveBlur ? focusMode == BasisCameraFocusMode.Subject ? FilmedPerson() : focusPerson : null;
    /// <summary>The name that is safe to show, made when the person was chosen.</summary>
    public string FocusName => focusPerson != null ? focusName : null;
    /// <summary>How far the sharp zone reaches in front of and behind the focus distance, in metres.</summary>
    public Vector2 SharpZone => new Vector2(focusFront, focusBack);
    private bool HasLiveBlur => HasBlur && MetaData.depthOfField.active && MetaData.depthOfField.mode.value != DepthOfFieldMode.Off;

    public void SetFocusMode(BasisCameraFocusMode mode)
    {
        if (focusMode == mode)
        {
            return;
        }
        focusMode = mode;
        focusPick?.Drop();
        ReleaseFocusPerson();
        focusChoiceWait = 0f;
    }

    /// <summary>Lets go of whoever is in focus. The distance stays where it is.</summary>
    public void ReleaseFocusPerson()
    {
        focusPerson = null;
        focusPart = null;
        focusOnObject = focusWasPressed = focusFaceSeen = focusHasDepth = false;
        focusChoice = default;
        focusName = null;
    }

    /// <summary>The distance is set by hand now, so neither who was in focus nor a press without an answer may move it.</summary>
    public void TakeFocusByHand()
    {
        focusPick?.Drop();
        ReleaseFocusPerson();
    }

    /// <summary>A press on the picture: the focus goes to the avatar whose mesh the ray meets, or else to what is behind it.</summary>
    public void PressFocus(Ray ray, float range, float padding, int layers)
    {
        bool hasWorld = BasisCameraSubjectPicker.TryRaycastWorld(ray, range, layers, this, out RaycastHit world, out float worldDistance);
        focusPress = new FocusPress
        {
            Ray = ray, Range = range, Padding = padding, Mode = focusMode, HasWorld = hasWorld, WorldDistance = hasWorld ? worldDistance : float.PositiveInfinity, WorldPoint = world.point,
            WorldObject = hasWorld && world.collider != null ? MovingObject(world.collider) : null,
        };
        focusPick ??= new BasisCameraMeshPick(OnFocusPicked);
        float reach = hasWorld ? Mathf.Min(range, worldDistance) : range;
        switch (focusPick.Ask(ray, reach, BesideBodyPadding, WorldCullingMask))
        {
            case BasisCameraMeshPickStart.Nobody:
                OnFocusPicked(true, default);
                break;
            case BasisCameraMeshPickStart.Unavailable:
                OnFocusPicked(false, default);
                break;
        }
    }
    /// <summary>What can be carried around, or the prop that is filmed. The rest of the world stands still.</summary>
    private Transform MovingObject(Collider pressed)
    {
        Transform filmed = FollowedPropBody;
        if (filmed != null && pressed.transform.IsChildOf(filmed))
        {
            return filmed;
        }
        return pressed.attachedRigidbody != null ? pressed.attachedRigidbody.transform : null;
    }
    private void OnFocusPicked(bool answered, BasisCameraSubjectHit hit)
    {
        if (this == null || !HasLiveBlur || captureCamera == null || focusPress.Mode != focusMode)
        {
            return;
        }
        if (!answered && !BasisCameraSubjectPicker.TryPickSubject(focusPress.Ray, focusPress.Range, focusPress.WorldDistance, focusPress.Padding, !IsDetachedFromHand, out hit))
        {
            hit = default;
        }
        if (hit.Player != null)
        {
            if (hit.Player.IsDestroyed)
            {
                return;
            }
            if (focusMode == BasisCameraFocusMode.PressedPerson || focusMode == BasisCameraFocusMode.NearestPerson)
            {
                HoldFocus(hit.Player, BasisCameraSubjectPicker.NearestPart(hit.Player, hit.Point), hit.Point, true);
                string on = Basis.BasisUI.BasisLocalization.Get(BasisCameraFocusModes.OnKey, focusName);
                if (OnCameraScreen != null)
                {
                    OnCameraScreen.ShowMessage(on);
                }
                return;
            }
            RackToPoint(hit.Point);
            return;
        }
        if (!focusPress.HasWorld || (focusMode == BasisCameraFocusMode.NearestPerson && focusPerson != null))
        {
            return;
        }
        ReleaseFocusPerson();
        if (focusMode == BasisCameraFocusMode.PressedPerson && focusPress.WorldObject != null)
        {
            HoldFocus(null, focusPress.WorldObject, focusPress.WorldPoint, true);
            return;
        }
        RackToPoint(focusPress.WorldPoint);
    }
    private void RackToPoint(Vector3 point)
    {
        if (TryGetFocusDepth(point, out float depth))
        {
            RackFocusTo(depth);
        }
    }
    private void HoldFocus(IBasisPlayer person, Transform part, Vector3 point, bool pressed)
    {
        ReleaseFocusPerson();
        focusPerson = person;
        focusOnObject = person == null;
        focusPart = part;
        focusPartPoint = part != null ? part.InverseTransformPoint(point) : Vector3.zero;
        focusWasPressed = pressed;
        if (person != null)
        {
            focusName = !string.IsNullOrWhiteSpace(person.SafeDisplayName) ? person.SafeDisplayName : Basis.BasisUI.BasisLocalization.Get("camera.anchorTarget.player", string.Empty).Trim();
        }
        if (TryGetHeldPoint(out Vector3 held) && TryGetFocusDepth(held, out float depth))
        {
            focusDepthBefore = depth;
            focusHasDepth = true;
            RackFocusTo(depth);
        }
    }

    /// <summary>The face while it is in the picture, else the part that was pressed.</summary>
    public bool TryGetHeldPoint(out Vector3 point)
    {
        point = default;
        if (focusPerson != null)
        {
            if (focusPerson.IsDestroyed || focusPerson.BasisAvatar == null || captureCamera == null)
            {
                return false;
            }
            if (BasisCameraSubjectPicker.TryGetFace(focusPerson.BasisAvatar, captureCamera.transform.position, out Vector3 face))
            {
                focusFaceSeen = IsInPicture(face, focusFaceSeen ? PictureMargin : -PictureMargin, out _);
                if (focusFaceSeen)
                {
                    point = face;
                    return true;
                }
            }
            // The part goes with the avatar it was on.
            if (focusPart == null)
            {
                return BasisCameraSubjectPicker.TryGetBody(focusPerson, out point);
            }
        }
        if (focusPart == null)
        {
            return false;
        }
        point = focusPart.TransformPoint(focusPartPoint);
        return true;
    }
    /// <summary>Where the focus mark belongs, from 0 to 1 over the picture as the camera sees it.</summary>
    public bool TryGetFocusMark(out Vector2 mark)
    {
        mark = default;
        if (!HasLiveBlur || !IsFocusHeld || !TryGetHeldPoint(out Vector3 point) || !IsInPicture(point, 0f, out Vector3 seen))
        {
            return false;
        }
        mark = seen;
        return true;
    }
    private bool IsInPicture(Vector3 point, float margin, out Vector3 seen)
    {
        seen = captureCamera.WorldToViewportPoint(point);
        float breath = Breath;
        if (breath != 1f)
        {
            seen.x = 0.5f + (seen.x - 0.5f) / breath;
            seen.y = 0.5f + (seen.y - 0.5f) / breath;
        }
        return seen.z > BasisCameraSubjectPicker.MinimumEntryDistance && seen.x >= -margin && seen.x <= 1f + margin && seen.y >= -margin && seen.y <= 1f + margin;
    }

    private void TickFocusPerson(float deltaTime)
    {
        focusPick?.Tick();
        if (focusMode == BasisCameraFocusMode.NearestPerson)
        {
            TickNearestPerson(deltaTime);
        }
        if (!IsFocusHeld)
        {
            return;
        }
        if (focusPerson != null ? focusPerson.IsDestroyed : focusPart == null || !focusPart.gameObject.activeInHierarchy)
        {
            ReleaseFocusPerson();
            return;
        }
        if (!TryGetHeldPoint(out Vector3 point) || !TryGetFocusDepth(point, out float depth))
        {
            focusHasDepth = false;
            return;
        }
        bool jumped = focusHasDepth && Mathf.Abs(depth - focusDepthBefore) > BasisCameraFocusModes.JumpDistance;
        focusHasDepth = true;
        focusDepthBefore = depth;
        if (focusRacking && !jumped)
        {
            focusRackTo = depth;
            return;
        }
        focusRacking = false;
        float now = MetaData.depthOfField.focusDistance.value;
        float sway = Mathf.Max(BasisCameraFocusModes.Sway, (focusFront + focusBack) * 0.5f * BasisCameraFocusModes.SwayShare);
        float next = jumped ? depth : BasisCameraFocusModes.Follow(now, depth, sway, deltaTime);
        if (next != now)
        {
            SetFocusDistance(next);
        }
    }

    /// <summary>A few times a second: whoever is nearest to the middle and not behind a wall. Somebody else has to be clearly nearer, twice.</summary>
    private void TickNearestPerson(float deltaTime)
    {
        focusChoiceWait -= deltaTime;
        if (focusChoiceWait > 0f)
        {
            return;
        }
        focusChoiceWait = ChooseSeconds;
        bool inPicture = TryGetDistanceToMiddle(focusPerson, out float current, out _);
        if (inPicture && focusWasPressed)
        {
            return;
        }
        bool lost = focusChoice.IsLost(inPicture, inPicture && IsInSight(focusPerson));

        BasisCameraSubjectPicker.CollectPlayers(focusChoices);
        IBasisPlayer nearest = null;
        float best = 0f, atLeast = -1f, atMost = BasisCameraNearestChoice.Limit(lost, current);
        for (int Try = 0; Try < SightTries; Try++)
        {
            IBasisPlayer candidate = null;
            best = atMost;
            for (int Index = 0; Index < focusChoices.Count; Index++)
            {
                IBasisPlayer player = focusChoices[Index];
                if (!ReferenceEquals(player, focusPerson) && TryGetDistanceToMiddle(player, out float distance, out _) && distance > atLeast && distance < best)
                {
                    best = distance;
                    candidate = player;
                }
            }
            if (candidate == null || IsInSight(candidate))
            {
                nearest = candidate;
                break;
            }
            atLeast = best;
        }
        focusChoices.Clear();

        if (focusChoice.Takes(nearest, lost))
        {
            Vector3 body = BasisCameraSubjectPicker.TryGetBody(nearest, out Vector3 middle) ? middle : nearest.BasisAvatar.transform.position;
            HoldFocus(nearest, BasisCameraSubjectPicker.NearestPart(nearest, body), body, false);
        }
        else if (lost && focusPerson != null)
        {
            ReleaseFocusPerson();
        }
    }
    /// <summary>How far somebody is from the middle of the picture, in picture heights.</summary>
    private bool TryGetDistanceToMiddle(IBasisPlayer player, out float distance, out Vector3 aim)
    {
        distance = float.PositiveInfinity;
        aim = default;
        if (player == null || player.IsDestroyed || player.BasisAvatar == null || !player.BasisAvatar.gameObject.activeInHierarchy || player is BasisRemotePlayer { IsEffectivelyBlocked: true })
        {
            return false;
        }
        Vector3 seen = default;
        bool shown = BasisCameraSubjectPicker.TryGetFace(player.BasisAvatar, captureCamera.transform.position, out aim) && IsInPicture(aim, 0f, out seen)
            || BasisCameraSubjectPicker.TryGetBody(player, out aim) && IsInPicture(aim, 0f, out seen);
        if (!shown || seen.z > FarthestPerson)
        {
            return false;
        }
        distance = new Vector2((seen.x - 0.5f) * captureCamera.aspect, seen.y - 0.5f).magnitude;
        return true;
    }
    private bool IsInSight(IBasisPlayer player)
    {
        if (!TryGetDistanceToMiddle(player, out _, out Vector3 aim))
        {
            return false;
        }
        Vector3 eye = captureCamera.transform.position, way = aim - eye;
        int layers = BasisDepthOfFieldInteractionHandler.VisibleFocusLayers(BasisDepthOfFieldInteractionHandler.DefaultRaycastLayers, WorldCullingMask);
        return !BasisCameraSubjectPicker.TryRaycastWorld(new Ray(eye, way), way.magnitude - BasisCameraSubjectPicker.OccluderBias, layers, this, out _, out _);
    }

    private IBasisPlayer FilmedPerson()
    {
        if (!CanAutoFocusOnFollowSubject || IsFollowingProp)
        {
            return null;
        }
        if (LooksAtTalker)
        {
            return Talker;
        }
        if (TryGetFollowTargetPlayer(out ushort netId))
        {
            return Basis.Scripts.Networking.BasisNetworkPlayers.RemotePlayers.TryGetValue(netId, out BasisRemotePlayer remote) && remote != null && !remote.IsDestroyed ? remote : null;
        }
        return BasisLocalPlayer.Instance;
    }
    private void TickSharpZone(float deltaTime)
    {
        IBasisPlayer person = keepAvatarSharp ? PersonInFocus : null;
        bool held = person != null && !person.IsDestroyed && person.BasisAvatar != null;
        if (!held && focusFront == 0f && focusBack == 0f)
        {
            return;
        }
        float front = 0f, back = 0f;
        if (held)
        {
            captureCamera.transform.GetPositionAndRotation(out Vector3 eye, out Quaternion turned);
            if (!BasisCameraSubjectPicker.TryMeasureDepth(person, eye, turned * Vector3.forward, person.IsLocal && !IsDetachedFromHand, out float near, out float far))
            {
                return;
            }
            // Measured from where the focus is headed, so that the zone comes along while the focus is still on its way.
            float middle = focusMode != BasisCameraFocusMode.Subject && focusHasDepth ? focusDepthBefore : MetaData.depthOfField.focusDistance.value;
            front = Mathf.Max(0f, middle - near);
            back = Mathf.Max(0f, far - middle);
        }
        focusFront = BasisCameraFocusModes.Edge(focusFront, front, held, deltaTime);
        focusBack = BasisCameraFocusModes.Edge(focusBack, back, held, deltaTime);
    }
    /// <summary>The focus slider is only there while nothing else moves the focus.</summary>
    private void SyncFocusDriving()
    {
        BasisHandHeldCameraUI.DepthMode shown = BasisCameraFocusModes.IsAutomatic(focusMode) ? BasisHandHeldCameraUI.DepthMode.Auto : BasisHandHeldCameraUI.DepthMode.Manual;
        bool driving = HandHeld != null && HandHeld.AutoFocusIsDriving;
        if (HandHeld != null && (HandHeld.currentDepthMode != shown || driving != focusDriving))
        {
            focusDriving = driving;
            HandHeld.SetDepthMode(shown);
        }
    }
    private void ShutdownFocusPerson()
    {
        focusPick?.Dispose();
        focusPick = null;
        ReleaseFocusPerson();
    }
#if UNITY_INCLUDE_TESTS
    public void HoldFocusForTest(IBasisPlayer person, Transform part, Vector3 point) => HoldFocus(person, part, point, true);
    public void TickFocusForTest(float deltaTime)
    {
        TickFocusPerson(deltaTime);
        TickSharpZone(deltaTime);
    }
#endif
}
