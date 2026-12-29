using System;
using System.Collections.Generic;
using System.Globalization;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;

/// <summary>
/// The players a camera can be told to follow, sorted by the name that is safe to show. It is read again when somebody
/// joins, leaves, is renamed or is blocked, never on a timer. A blocked player is not offered, as their avatar and camera are not shown either.
/// </summary>
public sealed class BasisCameraFollowRoster : IDisposable
{
    public readonly struct Entry
    {
        public readonly ushort Id;
        public readonly string Name;
        public Entry(ushort id, string name)
        {
            Id = id;
            Name = name;
        }
    }

    private readonly List<Entry> _players = new List<Entry>();

    public BasisCameraFollowRoster()
    {
        BasisNetworkPlayer.OnRemotePlayerJoined += OnPlayer;
        BasisNetworkPlayer.OnRemotePlayerLeft += OnPlayer;
        BasisNetworkModeration.OnPlayerRenamed += OnRenamed;
        BasisRemotePlayer.OnBlockedChanged += OnBlocked;
        BasisLocalization.OnLanguageChanged += Read;
        Read();
    }

    public void Dispose()
    {
        BasisNetworkPlayer.OnRemotePlayerJoined -= OnPlayer;
        BasisNetworkPlayer.OnRemotePlayerLeft -= OnPlayer;
        BasisNetworkModeration.OnPlayerRenamed -= OnRenamed;
        BasisRemotePlayer.OnBlockedChanged -= OnBlocked;
        BasisLocalization.OnLanguageChanged -= Read;
    }

    public IReadOnlyList<Entry> Players => _players;
    /// <summary>Goes up with every reading of the list.</summary>
    public int Version { get; private set; }
    public event Action Changed;

    /// <summary>Where a player stands in the list, or -1.</summary>
    public int IndexOf(ushort id)
    {
        for (int Index = 0; Index < _players.Count; Index++)
        {
            if (_players[Index].Id == id)
            {
                return Index;
            }
        }
        return -1;
    }

    private void OnPlayer(BasisNetworkPlayer network, BasisRemotePlayer player) => Read();
    private void OnBlocked(BasisRemotePlayer player) => Read();
    private void OnRenamed(ushort id, string name) => Read();

    private void Read()
    {
        _players.Clear();
        foreach (KeyValuePair<ushort, BasisRemotePlayer> pair in BasisNetworkPlayers.RemotePlayers)
        {
            BasisRemotePlayer player = pair.Value;
            if (player == null || player.IsDestroyed || player.IsEffectivelyBlocked)
            {
                continue;
            }
            string name = player.SafeDisplayName;
            _players.Add(new Entry(pair.Key, !string.IsNullOrWhiteSpace(name) ? name : BasisLocalization.Get("camera.anchorTarget.player", pair.Key.ToString(CultureInfo.InvariantCulture))));
        }
        _players.Sort((a, b) =>
        {
            int byName = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });
        Version++;
        Changed?.Invoke();
    }
}
