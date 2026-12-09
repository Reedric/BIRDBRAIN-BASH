using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Small static helpers for code that needs to know whether it is running a local or online match.
/// HasAuthority is the check to use for gameplay logic: it is true for every local match,
/// and only true on the host in an online match.
/// </summary>
public static class NetworkSession
{
    private const string mainMenuSceneName = "MainMenu";

    // Set by the lobby so MultiplayerManager knows every client has finished loading the match scene
    public static bool MatchSceneLoaded;

    // Set by the lobby so that new connections are turned away once it has moved on to character select
    public static bool MatchStarted;

    // Shown on the online menu after being sent back there (e.g. the host left)
    public static string LastDisconnectMessage;

    // Host only: the join code (null when hosting by IP) and, for a public match, the name it's listed under.
    // Kept so the lobby can show them again when everyone comes back to it after a match.
    public static string HostJoinCode;
    public static string HostPublicMatchName;

    // Whether this client got as far as connecting, which decides how a disconnect gets explained
    private static bool connectedToHost;

    public static bool IsOnline =>
        !DataTransferManager.isLocal && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    public static bool IsServer => IsOnline && NetworkManager.Singleton.IsServer;

    public static bool HasAuthority => DataTransferManager.isLocal || IsServer;

    // Looks up a spawned object by the id stored in a NetworkVariable. An id of 0 means "nothing".
    public static GameObject Resolve(ulong networkObjectId)
    {
        if (networkObjectId == 0 || NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null)
            return null;

        return NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(networkObjectId, out NetworkObject netObj)
            ? netObj.gameObject
            : null;
    }

    // Gets the id to store in a NetworkVariable for an object. Null or unspawned objects are stored as 0.
    public static ulong IdOf(GameObject obj)
    {
        return obj != null && obj.TryGetComponent(out NetworkObject netObj) && netObj.IsSpawned
            ? netObj.NetworkObjectId
            : 0;
    }

    // Host only. Takes everyone to a random map from the rotation, and sets MatchSceneLoaded once they've all loaded it.
    public static void LoadMatchScene()
    {
        NetworkSceneManager sceneManager = NetworkManager.Singleton.SceneManager;
        MatchSceneLoaded = false;
        sceneManager.OnLoadEventCompleted += OnMatchSceneLoaded;
        sceneManager.LoadScene(GameSettings.EnsureInstance().PickMapScene(), LoadSceneMode.Single);
    }

    private static void OnMatchSceneLoaded(string sceneName, LoadSceneMode mode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnMatchSceneLoaded;
        MatchSceneLoaded = true;
    }

    // Host only. Ends the match (finished or not) and takes everyone back to the online lobby, still connected, so
    // they can go again. The main menu scene opens straight onto the lobby while a session is going (see MainMenu).
    public static void ReturnToLobby()
    {
        if (!IsServer) return;

        // New players can join again from the lobby
        MatchStarted = false;
        MatchSceneLoaded = false;
        Time.timeScale = 1f;

        NetworkManager.Singleton.SceneManager.LoadScene(mainMenuSceneName, LoadSceneMode.Single);
    }

    // Moves an object instantly. Online, this stops clients from interpolating across the court.
    public static void Teleport(GameObject obj, Vector3 position)
    {
        if (IsServer && obj.TryGetComponent(out Unity.Netcode.Components.NetworkTransform netTransform) && netTransform.IsSpawned)
            netTransform.Teleport(position, obj.transform.rotation, obj.transform.localScale);
        else
            obj.transform.position = position;
    }

    // Host only: a player who had joined has left. MultiplayerManager puts an AI in their place.
    public static event System.Action<ulong> PlayerLeft;

    // Host only: everyone who got all the way in, so someone turned away (like the lobby being full) doesn't count
    // as leaving
    private static readonly HashSet<ulong> joinedClients = new();

    private const string noticeMessage = "OnlineNotice";

    // Statics survive between play sessions in the editor when domain reloading is turned off
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        joinedClients.Clear();
        PlayerLeft = null;
    }

    public static bool IsConnected(ulong clientId)
    {
        NetworkManager manager = NetworkManager.Singleton;
        return manager != null && manager.IsServer && manager.ConnectedClientsIds.Contains(clientId);
    }

    public static void OnClientConnected(ulong clientId)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager != null && manager.IsServer)
        {
            if (clientId != manager.LocalClientId) joinedClients.Add(clientId);
            return;
        }

        connectedToHost = true;
    }

    // Host: tells everyone that a player left, and lets the match replace them
    private static void OnPlayerLeft(ulong clientId)
    {
        if (!joinedClients.Remove(clientId)) return;

        string name = StartNetworkedLobbyForNumPlayers.NameOf(clientId) ?? "A player";

        // Before character select, nobody has a spot to fill yet
        ShowNoticeEverywhere(MatchStarted ? $"{name} left. An AI is playing for them." : $"{name} left the lobby.");
        PlayerLeft?.Invoke(clientId);
    }

    // Host: shows a message on its own screen and every client's (see OnlineNotice)
    public static void ShowNoticeEverywhere(string text)
    {
        OnlineNotice.Show(text);

        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsServer || manager.CustomMessagingManager == null) return;

        List<ulong> clients = new();
        foreach (ulong clientId in manager.ConnectedClientsIds)
        {
            if (clientId != NetworkManager.ServerClientId) clients.Add(clientId);
        }
        if (clients.Count == 0) return;

        using FastBufferWriter writer = new(256, Unity.Collections.Allocator.Temp, 4096);
        writer.WriteValueSafe(text);
        manager.CustomMessagingManager.SendNamedMessage(noticeMessage, clients, writer, NetworkDelivery.ReliableSequenced);
    }

    // Clients: shows the host's notices. Called once connecting has started.
    public static void ListenForNotices()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || manager.CustomMessagingManager == null) return;

        manager.CustomMessagingManager.RegisterNamedMessageHandler(noticeMessage, (_, reader) =>
        {
            reader.ReadValueSafe(out string text);
            OnlineNotice.Show(text);
        });
    }

    // Callback for clients that sends them back to the menu when they lose their connection to the host.
    // On the host, it's for other players leaving.
    // This is static since it needs to work in every scene, and the handler goes away with the NetworkManager.
    public static void OnClientDisconnected(ulong clientId)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager != null && manager.IsServer)
        {
            if (clientId != manager.LocalClientId) OnPlayerLeft(clientId);
            return;
        }

        if (manager == null || (clientId != manager.LocalClientId && manager.IsConnectedClient)) return;

        // Reasons from the host (like the lobby being full) are written for players. Ones from the transport aren't.
        string reason = manager.DisconnectReason;
        if (string.IsNullOrEmpty(reason) || reason.StartsWith("[Disconnect Event]"))
            reason = connectedToHost ? "Lost connection to the host." : "Could not connect to the host. Is that match still open?";

        LeaveToMainMenu(reason);
    }

    // Callback for when the connection itself fails, like a Relay server dropping the match. NGO shuts down
    // right after this, which would otherwise leave the host sitting in a dead match.
    public static void OnTransportFailure()
    {
        LeaveToMainMenu("Lost connection to the online service.");
    }

    // Leaves the online session and goes back to the main menu. The NetworkManager is destroyed here
    // because it lives in DontDestroyOnLoad and the main menu scene brings its own.
    public static void LeaveToMainMenu(string message = null)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager != null)
        {
            // Shutting down fires these too, but leaving on purpose isn't losing the connection
            manager.OnClientConnectedCallback -= OnClientConnected;
            manager.OnClientDisconnectCallback -= OnClientDisconnected;
            manager.OnTransportFailure -= OnTransportFailure;

            if (manager.IsListening) manager.Shutdown();
            Object.Destroy(manager.gameObject);
        }

        LastDisconnectMessage = message;
        MatchSceneLoaded = false;
        MatchStarted = false;
        HostJoinCode = null;
        HostPublicMatchName = null;
        connectedToHost = false;
        joinedClients.Clear();
        DataTransferManager.isLocal = true;
        DataTransferManager.onlineRoster = null;
        Time.timeScale = 1f;

        SceneManager.LoadScene(mainMenuSceneName);
    }
}
