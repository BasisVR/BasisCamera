using Basis.Cinematics;
using Basis.Scripts.Audio;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using UnityEngine;

/// <summary>Looking at whoever of the group talks.</summary>
public partial class BasisHandHeldCameraInteractable
{
    // About -45 dB. An open microphone in a quiet room stays below it.
    private const float TalkingLevel = 0.25f;

    private readonly BasisCameraTalkerChoice talkers = new BasisCameraTalkerChoice();
    private readonly BasisCameraSubjectPan subjectPan = new BasisCameraSubjectPan();
    private BasisCameraSubject talkerSeen;

    internal bool LooksAtTalker => subjectSettings.modifier == BasisCameraSubjectModifier.TargetGroup && subjectSettings.groupLook == BasisCameraGroupLook.ActiveTalker;

    /// <summary>Whoever of the group is looked at alone, or null while it is all of them.</summary>
    internal IBasisPlayer Talker
    {
        get
        {
            if (!LooksAtTalker || talkers.Shown == BasisCameraTalkerChoice.WholeGroup)
            {
                return null;
            }
            if (talkers.Shown == BasisCameraTalkerChoice.Me)
            {
                return BasisLocalPlayer.Instance;
            }
            return BasisNetworkPlayers.RemotePlayers.TryGetValue((ushort)talkers.Shown, out BasisRemotePlayer remote) && remote != null && !remote.IsDestroyed ? remote : null;
        }
    }

    private void ForgetTalker()
    {
        talkers.Reset();
        subjectPan.Reset();
        talkerSeen = default;
    }

    private void ListenToGroup(float deltaTime)
    {
        if (!LooksAtTalker)
        {
            talkers.Reset();
            return;
        }
        if (subjectSettings.groupIncludesLocal && !BasisLocalMicrophoneDriver.isPaused && !BasisTalkModeManager.TransmitBlockedLocally
            && BasisVoiceLevel.RmsToUnit(BasisVoiceLevel.LocalVoiceRms) >= TalkingLevel)
        {
            talkers.Hear(BasisCameraTalkerChoice.Me);
        }
        for (int Index = 0; Index < TargetGroup.Count; Index++)
        {
            ushort netId = TargetGroup[Index];
            if (BasisNetworkPlayers.RemotePlayers.TryGetValue(netId, out BasisRemotePlayer remote) && IsTalking(remote) && IsShown(remote))
            {
                talkers.Hear(netId);
            }
        }
        talkers.Choose(deltaTime, subjectSettings.talkerHold, IsTalkerThere());
    }

    private bool IsTalkerThere()
    {
        int shown = talkers.Shown;
        if (shown == BasisCameraTalkerChoice.Me)
        {
            return subjectSettings.groupIncludesLocal;
        }
        return shown >= 0 && TargetGroup.Contains((ushort)shown)
            && BasisNetworkPlayers.RemotePlayers.TryGetValue((ushort)shown, out BasisRemotePlayer remote) && IsShown(remote)
            && TryResolveSubjectForNetId((ushort)shown, out _);
    }

    private static bool IsTalking(BasisRemotePlayer remote)
    {
        if (remote == null || remote.NetworkReceiver == null)
        {
            return false;
        }
        var receiver = remote.NetworkReceiver.AudioReceiverModule;
        return receiver != null && receiver.PerPlayerVolume > 0f && receiver.visemeDriver != null && receiver.visemeDriver.VoiceLevel01 >= TalkingLevel;
    }

    /// <summary>Not blocked, hidden or too far away to have an avatar.</summary>
    private static bool IsShown(BasisRemotePlayer remote)
        => remote != null && !remote.IsDestroyed && !remote.IsEffectivelyBlocked && !remote.HasFailedAvatarLoadGlobally
            && (remote.InAvatarRange || remote.AvatarAlwaysLoaded)
            && !(BasisPlayerSettingsManager.TryGetCached(remote.UUID, out BasisPlayerSettingsData settings) && !settings.AvatarVisible);

    /// <summary>The one who is looked at, where they were last while an avatar changes.</summary>
    private bool TryResolveTalker(out BasisCameraSubject subject)
    {
        subject = default;
        if (!LooksAtTalker || talkers.Shown == BasisCameraTalkerChoice.WholeGroup)
        {
            return false;
        }
        if (talkers.Shown == BasisCameraTalkerChoice.Me)
        {
            subject = ToSolveSubject(ResolveLocalSubject());
        }
        else
        {
            TryResolveSubjectForNetId((ushort)talkers.Shown, out subject);
        }
        if (subject.Valid)
        {
            talkerSeen = subject;
        }
        else
        {
            subject = talkerSeen;
        }
        return subject.Valid;
    }
}
