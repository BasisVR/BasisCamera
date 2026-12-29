using Basis.BasisUI;
using Basis.Cinematics;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Networking;

/// <summary>
/// What the camera's place and its aim do, and who is followed, for the drawers beside Layers. All of them read and write the modifier stack and its subject picker, the same
/// ones the Movement tab does.
/// </summary>
public abstract partial class BasisHandHeldCameraInteractable
{
    private struct ModifierSlots
    {
        public BasisCameraPositionModifier position;
        public BasisCameraRotationModifier rotation;
        public static ModifierSlots Of(BasisCameraModifierStack stack) => new ModifierSlots { position = stack.positionModifier, rotation = stack.rotationModifier };
        public bool Matches(BasisCameraModifierStack stack) => position == stack.positionModifier && rotation == stack.rotationModifier;
    }

    // What was fitted before whoever was followed went away, and what that left.
    private ModifierSlots beforeStop;
    private ModifierSlots afterStop;
    private bool stoppedFollowing;
    // Whoever was followed is gone and nobody has been chosen since: there is no subject, and what reads one holds still.
    private bool followTargetLost;

    /// <summary>The players this camera can be told to follow, while it is out.</summary>
    public BasisCameraFollowRoster FollowRoster { get; private set; }

    /// <summary>What the camera's place does, or null for one that has no name of its own.</summary>
    public BasisCameraFollowMode? FollowMode => BasisCameraFollowModes.Of(Modifiers);

    public void SetFollowMode(BasisCameraFollowMode mode)
    {
        InitializeModifiers();
        if (BasisCameraFollowModes.Apply(modifiers, mode))
        {
            placePosition = false;
            OnModifiersChanged(intoHand: mode == BasisCameraFollowMode.Free);
        }
        else
        {
            KeepWhatWasLeft(true);
            if (mode == BasisCameraFollowMode.Free)
            {
                // Left standing until now.
                ReturnToHand();
            }
        }
    }

    /// <summary>What the camera points at, from its own screen.</summary>
    public void SetAim(BasisCameraRotationModifier aim)
    {
        if (Modifiers.rotationModifier == aim)
        {
            KeepWhatWasLeft(false);
        }
        else
        {
            SetRotationModifier(aim);
        }
    }

    /// <summary>Flying free, or holding the aim, is now what was asked for and not what whoever left has left behind.</summary>
    private void KeepWhatWasLeft(bool position)
    {
        if (!stoppedFollowing)
        {
            return;
        }
        if (position)
        {
            beforeStop.position = afterStop.position;
        }
        else
        {
            beforeStop.rotation = afterStop.rotation;
        }
        if (beforeStop.Matches(modifiers))
        {
            stoppedFollowing = false;
            followTargetLost = false;
        }
    }

    /// <summary>Whether what an aim needs is there. The one in use can always be chosen.</summary>
    public bool CanUse(BasisCameraRotationModifier aim) => Modifiers.rotationModifier == aim || aim != BasisCameraRotationModifier.MatchSubject || subjectSettings.modifier != BasisCameraSubjectModifier.FixedPoint;

    /// <summary>Goes up each time the camera's own screen changes one of these, so that a panel showing them reads them again.</summary>
    internal int FollowValueEdits { get; private set; }
    // A new camera with the same choices.
    private BasisCameraModifierStack freshFollow;
    private BasisCameraFollowMode? freshMode;

    private BasisCameraModifierStack FreshFollow()
    {
        BasisCameraFollowMode? mode = FollowMode;
        if (freshFollow == null || freshMode != mode)
        {
            freshFollow = new BasisCameraModifierStack();
            freshMode = mode;
            if (mode.HasValue)
            {
                BasisCameraFollowModes.Apply(freshFollow, mode.Value);
            }
        }
        freshFollow.rotationModifier = Modifiers.rotationModifier;
        freshFollow.lookAt.softness = BasisCameraLookAtSettings.Default.softness;
        return freshFollow;
    }

    internal float FollowValue(BasisCameraFollowSlider slider) => BasisCameraFollowSliders.Get(slider, Modifiers, this, !BasisDeviceManagement.IsUserInDesktop());

    internal void SetFollowValue(BasisCameraFollowSlider slider, float value)
    {
        if (slider.LabelKey == BasisCameraFollowSliders.OrbitSpeedKey)
        {
            SetOrbitSpeed(value);
        }
        else
        {
            BasisCameraFollowSliders.Set(slider, Modifiers, this, !BasisDeviceManagement.IsUserInDesktop(), value);
        }
        PlaceCamera(FollowMode == BasisCameraFollowMode.Anchor, false);
        FollowValueEdits++;
    }

    /// <summary>Degrees per second round whoever is followed. At 0 the camera stays at the angle it has reached.</summary>
    public void SetOrbitSpeed(float degreesPerSecond)
    {
        if (degreesPerSecond == 0f)
        {
            BasisCameraModifierSolver.StopOrbit(Modifiers, modifierState);
            return;
        }
        Modifiers.follow.orbitSpeed = degreesPerSecond;
    }

    /// <summary>What a slider has on a new camera, or null where that is nothing to go back to.</summary>
    internal float? FollowStandard(BasisCameraFollowSliders.Table table, BasisCameraFollowSlider slider)
    {
        if (!slider.IsFor(Modifiers) || !BasisCameraFollowSliders.CanReset(table, Modifiers))
        {
            return null;
        }
        BasisCameraModifierStack fresh = FreshFollow();
        if (slider.LabelKey == BasisCameraFollowSliders.SmoothingKey)
        {
            // How soft the aim is decides which of its values the time is read from.
            fresh.lookAt.softness = Modifiers.lookAt.softness;
        }
        return BasisCameraFollowSliders.Get(slider, fresh, this, !BasisDeviceManagement.IsUserInDesktop());
    }

    internal int FollowChoiceStandard(BasisCameraFollowChoice choice) => choice.Get(FreshFollow());

    internal void SetFollowChoice(BasisCameraFollowChoice choice, int value)
    {
        if (choice.LabelKey == BasisCameraFollowSliders.BindingKey)
        {
            SetBindingMode((BasisCameraBindingMode)value);
            return;
        }
        choice.Set(Modifiers, value);
        OnFollowChoices();
    }

    /// <summary>What the offset turns with. The camera stays where it is and the offset is read from there.</summary>
    public void SetBindingMode(BasisCameraBindingMode binding)
    {
        BasisCameraModifierSolver.SetBindingInPlace(Modifiers, modifierState, binding, ResolveSolveSubject(),
            modifierState.HasPreviousPosition ? modifierState.PreviousPosition : smoothedPosition);
        OnFollowChoices();
    }

    private void OnFollowChoices()
    {
        if (DollyTrack != null)
        {
            DollyTrack.SyncMode = modifiers.dolly.syncMode;
        }
        FollowValueEdits++;
    }

    internal bool FollowValuesChanged(BasisCameraFollowSliders.Table table) => BasisCameraFollowSliders.HasChanged(table, Modifiers, FreshFollow(), this, !BasisDeviceManagement.IsUserInDesktop());

    internal void ResetFollowValues(BasisCameraFollowSliders.Table table)
    {
        BasisCameraFollowSliders.Reset(table, Modifiers, FreshFollow(), this, !BasisDeviceManagement.IsUserInDesktop());
        OnFollowChoices();
    }

    private bool PicksFollowTarget => subjectSettings.modifier == BasisCameraSubjectModifier.FollowPlayer;
    /// <summary>You are who the camera follows and faces.</summary>
    public bool FollowsYou => PicksFollowTarget && FollowTargetPropId == null && !followTargetBound;
    public bool Follows(ushort netId) => PicksFollowTarget && followTargetBound && followTargetPlayerId == netId;

    public void FollowYou()
    {
        ClearFollowTargetPlayer();
        SetSubjectModifier(BasisCameraSubjectModifier.FollowPlayer);
        ResumeFollow();
    }

    public void FollowPlayer(ushort netId)
    {
        SetFollowTargetPlayer(netId);
        SetSubjectModifier(BasisCameraSubjectModifier.FollowPlayer);
        ResumeFollow();
    }

    /// <summary>Everyone here at once, or whoever of them is talking.</summary>
    internal void FollowGroup(BasisCameraGroupLook look)
    {
        InitializeModifiers();
        if (TargetGroup.Count == 0)
        {
            RebuildTargetGroup();
        }
        else
        {
            GatherTargetGroup();
        }
        modifiers.subject.groupLook = look;
        SetSubjectModifier(BasisCameraSubjectModifier.TargetGroup);
        OnFollowChoices();
        ResumeFollow();
    }

    internal bool FollowsWholeGroup => subjectSettings.modifier == BasisCameraSubjectModifier.TargetGroup && !LooksAtTalker;

    /// <summary>Whoever was followed went away, and the camera still stands where that left it.</summary>
    private bool WaitsForFollowTarget => stoppedFollowing && afterStop.Matches(modifiers);
    /// <summary>It matters who is chosen: the camera follows or faces them now, or would again.</summary>
    internal bool UsesFollowTarget => Modifiers.NeedsSubject || WaitsForFollowTarget;
    /// <summary>Whether there is anyone to pick beside whom the camera follows now.</summary>
    internal bool HasFollowChoice => !FollowsYou || FollowRoster != null && FollowRoster.Players.Count > 0;

    /// <summary>Somebody else was picked after whoever was followed went away: the camera follows them the way it did.</summary>
    private void ResumeFollow()
    {
        if (WaitsForFollowTarget)
        {
            modifiers.positionModifier = beforeStop.position;
            modifiers.rotationModifier = beforeStop.rotation;
            OnModifiersChanged();
        }
    }

    private string namedPropId;
    private string namedPropLabel;

    /// <summary>Who or what is followed: you, a player, a prop, or what the subject is when it is none of them.</summary>
    public string FollowTargetName
    {
        get
        {
            if (LooksAtTalker)
            {
                return BasisLocalization.Get(BasisCameraFollowSliders.GroupLooks[(int)BasisCameraGroupLook.ActiveTalker]);
            }
            if (!PicksFollowTarget)
            {
                return BasisLocalization.Get(BasisCameraModifiers.NameKey(subjectSettings.modifier));
            }
            if (followPropId != null)
            {
                // Asked for every frame, and finding a prop walks all of it.
                if (namedPropId != followPropId)
                {
                    namedPropId = followPropId;
                    namedPropLabel = BasisCameraPropTargets.TryResolve(followPropId, out _, out string label) ? label : string.Empty;
                }
                return namedPropLabel;
            }
            if (TryGetFollowTargetPlayer(out ushort bound) && FollowRoster != null)
            {
                int at = FollowRoster.IndexOf(bound);
                if (at >= 0)
                {
                    return FollowRoster.Players[at].Name;
                }
            }
            return BasisLocalization.Get("camera.anchorTarget.local");
        }
    }

    private void OpenFollowRoster()
    {
        if (FollowRoster == null)
        {
            FollowRoster = new BasisCameraFollowRoster();
            FollowRoster.Changed += OnFollowRosterChanged;
        }
    }

    private void CloseFollowRoster()
    {
        FollowRoster?.Dispose();
        FollowRoster = null;
    }

    // Whether the subject slot reads the follow target: a group does while nobody is in it.
    private bool FilmsFollowTarget => PicksFollowTarget ||
        (subjectSettings.modifier == BasisCameraSubjectModifier.TargetGroup && TargetGroup.Count == 0 && !subjectSettings.groupIncludesLocal);

    /// <summary>Whoever was followed left or was blocked. When the session itself ends the camera comes along instead: the place it stands in goes too.</summary>
    private void OnFollowRosterChanged()
    {
        if (groupIsEveryone)
        {
            GatherTargetGroup();
        }
        if (WaitsForFollowTarget && NobodyToPick && FollowsYou)
        {
            ComeBackToYou();
            return;
        }
        if (!TryGetFollowTargetPlayer(out ushort bound) || FollowRoster.IndexOf(bound) >= 0)
        {
            return;
        }
        if (!FilmsFollowTarget || BasisNetworkPlayers.IsClearing)
        {
            ClearFollowTargetPlayer();
            return;
        }
        LoseFollowTarget();
        StopFollowing();
    }

#if UNITY_INCLUDE_TESTS
    /// <summary>Whoever is followed leaves, without a session to leave.</summary>
    public void FollowedLeftForTest()
    {
        LoseFollowTarget();
        StandWhereItIs();
    }

    /// <summary>Whoever else was here leaves too.</summary>
    public void LastOneLeftForTest() => ComeBackToYou();

    public BasisCameraModifierStack SavedModifiersForTest() => SavedModifiers();
#endif

    private void LoseFollowTarget()
    {
        ClearFollowTargetPlayer();
        followTargetLost = true;
    }

    /// <summary>With nobody else here there is no list to pick from, and the camera would wait for good.</summary>
    private bool NobodyToPick => FollowRoster == null || FollowRoster.Players.Count == 0;

    private void ComeBackToYou()
    {
        ClearFollowTargetPlayer();
        ResumeFollow();
    }

    /// <summary>Whoever was followed is gone: the camera waits for somebody else to be picked, or follows you when you are alone.</summary>
    private void StopFollowing()
    {
        if (NobodyToPick)
        {
            ComeBackToYou();
        }
        else
        {
            StandWhereItIs();
        }
    }

    /// <summary>Leaves the camera standing where it is. What was fitted stays the saved choice until something else is chosen.</summary>
    private void StandWhereItIs()
    {
        ModifierSlots before = ModifierSlots.Of(Modifiers);
        if (!FilmsFollowTarget)
        {
            followTargetLost = false;
        }
        else if (BasisCameraFollowModes.StopFollowing(modifiers))
        {
            beforeStop = before;
            afterStop = ModifierSlots.Of(modifiers);
            stoppedFollowing = true;
            LeaveStanding();
            OnModifiersChanged();
        }
        else if (!stoppedFollowing)
        {
            followTargetLost = false;
        }
    }

    private void ForgetStoppedFollow()
    {
        if (!stoppedFollowing || !afterStop.Matches(modifiers))
        {
            stoppedFollowing = false;
            followTargetLost = false;
        }
    }

    /// <summary>The stack as it is saved for the next camera.</summary>
    internal BasisCameraModifierStack SavedModifiers()
    {
        BasisCameraModifierStack saved = Modifiers.Clone();
        if (stoppedFollowing && afterStop.Matches(modifiers))
        {
            saved.positionModifier = beforeStop.position;
            saved.rotationModifier = beforeStop.rotation;
        }
        return saved;
    }
}
