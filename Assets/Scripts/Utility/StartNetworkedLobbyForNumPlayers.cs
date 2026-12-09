using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One player in the online lobby.
/// </summary>
public struct LobbyPlayer : INetworkSerializable, IEquatable<LobbyPlayer>
{
    // The clientId of a spot an AI took over, which no real client has
    public const ulong NoClient = ulong.MaxValue;

    public ulong clientId;
    public BirdType bird;
    public bool ready;
    public FixedString128Bytes name; // Empty until the player has sent it (see PlayerNames)
    public bool isAI; // The player left after character select started, so an AI plays in their spot

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref clientId);
        serializer.SerializeValue(ref bird);
        serializer.SerializeValue(ref ready);
        serializer.SerializeValue(ref name);
        serializer.SerializeValue(ref isAI);
    }

    public bool Equals(LobbyPlayer other) => clientId == other.clientId && bird == other.bird && ready == other.ready
        && name == other.name && isAI == other.isAI;
}

/// <summary>
/// The players in an online game, in player number order. There's one of these in the main menu for the lobby,
/// and another in the character select scene, where a player's bird and ready values are filled in.
/// </summary>
public class StartNetworkedLobbyForNumPlayers : NetworkBehaviour
{
    private const string characterSelectSceneName = "CharSelect";
    private const string tutorialSceneName = "HowToPlay";

    [Range(1, 4)]
    public int numHumanPlayers = 4; // Number of networked players that can join the lobby

    [Tooltip("Start as soon as numHumanPlayers have joined, instead of waiting for the host to press start. Handy for test scenes.")]
    public bool autoStartWhenFull;

    public static StartNetworkedLobbyForNumPlayers Instance { get; private set; }

    public NetworkList<LobbyPlayer> Players { get; private set; }

    private bool matchLoading;

    // Host only: each player's name, kept so the next lobby object (the one in character select) has them straight away
    private static readonly Dictionary<ulong, FixedString128Bytes> knownNames = new();

    void Awake()
    {
        Instance = this;
        Players = new NetworkList<LobbyPlayer>();
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        // A new session, so names from an earlier one (whose client ids get reused) are out of date
        if (IsServer && !NetworkSession.MatchStarted) knownNames.Clear();

        SendLocalName();

        if (!IsServer) return;

        NetworkManager.OnConnectionEvent += OnConnectionEvent;

        // The host's own connection has already happened by the time this object is spawned
        foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            AddPlayer(clientId);

        TryAutoStart();
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null) NetworkManager.OnConnectionEvent -= OnConnectionEvent;
    }

    private void OnConnectionEvent(NetworkManager manager, ConnectionEventData eventData)
    {
        if (eventData.EventType == ConnectionEvent.ClientConnected)
        {
            AddPlayer(eventData.ClientId);
            TryAutoStart();
        }
        else if (eventData.EventType == ConnectionEvent.ClientDisconnected)
        {
            int index = IndexOf(eventData.ClientId);
            if (index < 0) return;

            // In the lobby the spot just opens up. From character select on, everyone keeps their player number
            // (and team), and an AI plays the bird they picked.
            if (!NetworkSession.MatchStarted)
            {
                Players.RemoveAt(index);
                return;
            }

            LobbyPlayer player = Players[index];
            player.clientId = LobbyPlayer.NoClient;
            player.isAI = true;
            player.ready = true;
            if (!Players[index].ready) player.bird = BirdType.OTHER; // Hadn't picked, so the AI gets a random bird
            player.name = default;
            Players[index] = player;
        }
    }

    // Host only: the name a player sent, cut down to fit on screen, or null if it never arrived
    public static string NameOf(ulong clientId)
    {
        return knownNames.TryGetValue(clientId, out FixedString128Bytes name) && name.Length > 0
            ? PlayerNames.Shorten(name.ToString())
            : null;
    }

    private void AddPlayer(ulong clientId)
    {
        if (IndexOf(clientId) >= 0) return;

        knownNames.TryGetValue(clientId, out FixedString128Bytes name);
        Players.Add(new LobbyPlayer { clientId = clientId, bird = BirdType.PENGUIN, ready = false, name = name });
    }

    // Every player sends the host their name, which may take a moment to look up the first time
    private async void SendLocalName()
    {
        string playerName = await PlayerNames.GetLocalNameAsync();
        if (IsSpawned && !string.IsNullOrEmpty(playerName)) SetNameRpc(playerName);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SetNameRpc(string playerName, RpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;
        FixedString128Bytes name = new(PlayerNames.Clean(playerName));
        knownNames[clientId] = name;

        int index = IndexOf(clientId);
        if (index < 0) return;

        LobbyPlayer player = Players[index];
        player.name = name;
        Players[index] = player;
    }

    // The name to show for the player in this slot
    public string DisplayName(int slot)
    {
        return PlayerNames.Display(slot < Players.Count ? Players[slot].name.ToString() : null, slot);
    }

    private int IndexOf(ulong clientId)
    {
        for (int i = 0; i < Players.Count; ++i)
        {
            if (Players[i].clientId == clientId) return i;
        }
        return -1;
    }

    /// <summary>
    /// Takes everyone in the lobby to character select. New players are turned away from this point on.
    /// </summary>
    public void GoToCharacterSelect()
    {
        if (!IsServer || NetworkSession.MatchStarted) return;

        NetworkSession.MatchStarted = true;
        NetworkManager.SceneManager.LoadScene(characterSelectSceneName, UnityEngine.SceneManagement.LoadSceneMode.Single);
    }

    // Sets the bird of whichever player sent this, which also makes them ready.
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void PickBirdRpc(BirdType bird, RpcParams rpcParams = default)
    {
        int index = IndexOf(rpcParams.Receive.SenderClientId);
        if (index < 0) return;

        LobbyPlayer player = Players[index];
        player.bird = bird;
        player.ready = true;
        Players[index] = player;
    }

    /// <summary>
    /// Passes a player's character select cursor on to everyone else. Sent as a fraction of the screen, since
    /// players' screens can be different sizes. Sent unreliably and repeatedly, since only the latest one matters.
    /// </summary>
    [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Everyone)]
    public void SendCursorRpc(Vector2 screenFraction, RpcParams rpcParams = default)
    {
        ShowCursorRpc(rpcParams.Receive.SenderClientId, screenFraction);
    }

    [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Unreliable)]
    private void ShowCursorRpc(ulong clientId, Vector2 screenFraction)
    {
        CharacterSelectManager manager = CharacterSelectManager.Instance;
        int slot = IndexOf(clientId);
        if (manager != null && slot >= 0) manager.SetRemoteCursor(slot, screenFraction);
    }

    /// <summary>
    /// Only the host can start the match. Anyone else's request is ignored.
    /// </summary>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestStartMatchRpc(RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
        if (CanStartMatch()) StartMatch();
    }

    public bool CanStartMatch()
    {
        if (Players.Count == 0) return false;

        foreach (LobbyPlayer player in Players)
        {
            if (!player.ready) return false;
        }
        return true;
    }

    private void TryAutoStart()
    {
        if (autoStartWhenFull && Players.Count == numHumanPlayers)
            StartMatch();
    }

    /// <summary>
    /// Starts the match on a random enabled map. Any empty slots are filled with AI by MultiplayerManager.
    /// If the host has the tutorial on in Match Settings, everyone goes through that first.
    /// </summary>
    public void StartMatch()
    {
        if (!IsServer || matchLoading) return;
        matchLoading = true;

        // Save the players for MultiplayerManager, since this object doesn't come along to the match scene
        List<LobbyPlayer> roster = new();
        foreach (LobbyPlayer player in Players)
            roster.Add(player);
        DataTransferManager.onlineRoster = roster;

        NetworkSession.MatchStarted = true;

        // TutorialMenu loads the map once everyone has finished or skipped the tutorial
        if (GameSettings.EnsureInstance().ShowTutorial)
            NetworkManager.SceneManager.LoadScene(tutorialSceneName, UnityEngine.SceneManagement.LoadSceneMode.Single);
        else
            NetworkSession.LoadMatchScene();
    }
}
