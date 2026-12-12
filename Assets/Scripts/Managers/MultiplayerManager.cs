using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem.Users;
using Unity.Collections;
using Unity.Netcode.Components;
using Unity.Netcode;

/// <summary>
/// What clients need to know about each bird in an online match.
/// </summary>
public struct OnlineRosterEntry : INetworkSerializable
{
    public bool filled; // False for a slot nobody's in yet, like before the training court's free practice
    public NetworkObjectReference bird;
    public BirdType birdType;
    public bool onLeft;
    public bool isAI;
    public FixedString128Bytes playerName; // Empty for AI, or a player whose name never arrived

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref filled);
        serializer.SerializeValue(ref bird);
        serializer.SerializeValue(ref birdType);
        serializer.SerializeValue(ref onLeft);
        serializer.SerializeValue(ref isAI);
        serializer.SerializeValue(ref playerName);
    }
}

public class MultiplayerManager : NetworkBehaviour
{
    [Header("Player Transforms")]
    public Transform[] playerSpawnpoints; // Spawnpoints that the players and AI will use

    [SerializeField] private GameObject aiPrefab; // Prefab for an AI player
    [SerializeField] private RawImage[] playerIndicators; // Ready up indicators for post-game

    // How long to wait for a controller to be connected before giving up
    [SerializeField] private float controllerWaitTimeout = 10f;

    private static MultiplayerManager instance; // Singleton reference to the manager
    private List<bool> isKBMInput; // List of inputs for players (true is KBM, false is Controller) [Only ONE KBM allowed]
    private List<BirdType> selectedBirds; // List of birds each player selected

    // True when the match was launched from the main menu Demo button (0 human players).
    // Detected by an empty isKBMInput list. All 4 slots are Hard AI, but player 1's
    // gamepad can still open the pause menu so the demo can be exited.
    private bool isDemoMode = false;

    // Demo mode: how long the end screen shows before the next match starts on its own
    private const float demoEndScreenDuration = 10f;
    private float demoEndScreenTimer;

    // Track PlayerInput per player index so we can re-pair on reconnect
    private Dictionary<int, PlayerInput> playerInputMap = new();

    // HUDManager.Instance is null during Awake() because script execution order isn't guaranteed.
    // We store pending AI registrations here and flush them in Start() once HUDManager exists.
    private List<(int playerIndex, BirdType birdType)> pendingAIRegistrations = new();

    // Online: how long to wait for clients to load the match scene before starting without them
    private const float clientLoadTimeout = 120f;

    // Online: the bird in each player slot, sent to clients once they have all been spawned
    private readonly OnlineRosterEntry[] onlineRoster = new OnlineRosterEntry[4];

    // Online, host only: whose bird is in each slot, and the bird a player who left was playing (for their AI)
    private readonly ulong[] rosterClientIds = { LobbyPlayer.NoClient, LobbyPlayer.NoClient, LobbyPlayer.NoClient, LobbyPlayer.NoClient };
    private readonly BirdType?[] departedBirds = new BirdType?[4];

    void Awake()
    {
        // Assign the instance
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        else
        {
            instance = this;
            // DontDestroyOnLoad(gameObject);
        }

        // Subscribe to device changes to handle disconnects and reconnects
        InputSystem.onDeviceChange += OnDeviceChange;
    }

    void Start()
    {
        // Online matches get their players from the lobby, and only the host sets them up
        if (!DataTransferManager.isLocal)
        {
            HidePlayerIndicators();
            if (NetworkSession.IsServer)
            {
                NetworkSession.PlayerLeft += OnPlayerLeft;
                StartCoroutine(InitializeOnlinePlayers());
            }
            return;
        }

        // Null if a map scene was opened without going through the menus, which plays as a demo too
        instance.isKBMInput = DataTransferManager.isKBMInput ?? new List<bool>();
        instance.selectedBirds = DataTransferManager.selectedBirds;

        // An empty isKBMInput list means the demo button was pressed (no human players)
        isDemoMode = isKBMInput.Count == 0;

        // Initialize the players
        InitializePlayers();

        // Hide player ready indicators
        HidePlayerIndicators();

        // Flush deferred AI card registrations now that HUDManager.Instance is guaranteed to exist.
        // MakeAI() stores registrations here instead of calling HUDManager directly during Awake(),
        // because HUDManager.Instance is null at that point (Awake() order is not guaranteed).
        foreach (var (playerIndex, birdType) in pendingAIRegistrations)
        {
            HUDManager.Instance?.RegisterAICard(playerIndex, birdType);
        }
        pendingAIRegistrations.Clear();
    }

    void Update()
    {
        // In demo mode there are no PlayerInput instances, so the normal input pipeline won't
        // route any button presses. Poll player 1's gamepad directly here so they can still
        // open the pause menu to exit the demo without quitting the whole application.
        if (!isDemoMode)
        {
            if (DataTransferManager.isLocal) SyncPlayerDevices();
            return;
        }

        // Any controller's start button or the keyboard's escape, so there's always a way out of the demo.
        bool pausePressed = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            || Gamepad.all.Any(pad => pad.startButton.wasPressedThisFrame);

        if (pausePressed && PauseMenu.Instance != null)
        {
            // Player 1's gamepad (Gamepad.all[0]) always owns the pause menu in demo mode
            PauseMenu.Instance.pausedPlayerID = 0;
            if (PauseMenu.Instance.GameIsPaused)
                PauseMenu.Instance.Resume();
            else
                PauseMenu.Instance.Pause();
        }

        // Nobody is there to ready up on the end screen, so after showing the winners for a bit the demo
        // starts another match on a new map. Scaled time, so it waits while the pause menu is open.
        if (GameManager.Instance != null && GameManager.Instance.gameState == GameManager.GameState.GameOver)
        {
            demoEndScreenTimer += Time.deltaTime;
            if (demoEndScreenTimer >= demoEndScreenDuration)
            {
                demoEndScreenTimer = 0f;
                SceneManager.LoadScene(GameSettings.EnsureInstance().PickMapScene());
            }
        }
    }

    // Gives each local player's bird exactly the devices LocalPlayerDevices says are theirs, so they can switch
    // between keyboard and controller (or pick up a new controller) at any point in the match, including while
    // paused. Checked every frame, since Phoenix's chickens and birds coming back from being one get new PlayerInputs.
    private static void SyncPlayerDevices()
    {
        foreach (PlayerInput input in PlayerInput.all)
        {
            if (!input.user.valid || !input.TryGetComponent(out BallInteract ballInteract)) continue;

            int slot = ballInteract.playerID;
            if (slot < 0 || slot >= 4) continue;

            List<InputDevice> wanted = LocalPlayerDevices.DevicesFor(slot);

            foreach (InputDevice device in input.user.pairedDevices.ToArray())
            {
                if (!wanted.Contains(device)) input.user.UnpairDevice(device);
            }

            foreach (InputDevice device in wanted)
            {
                if (!input.user.pairedDevices.Contains(device)) InputUser.PerformPairingWithDevice(device, input.user);
            }

            // A control scheme only lets through the bindings for its own devices (keyboard or gamepad), which would
            // stop the other one working. Only the player's paired devices can reach their actions anyway.
            if (input.actions != null && input.actions.bindingMask.HasValue) input.actions.bindingMask = null;
        }
    }

    public override void OnDestroy()
    {
        // Always unsubscribe to avoid stale callbacks after scene unload
        InputSystem.onDeviceChange -= OnDeviceChange;
        NetworkSession.PlayerLeft -= OnPlayerLeft;
        base.OnDestroy();
    }

    private void HidePlayerIndicators()
    {
        foreach (RawImage indicator in playerIndicators)
        {
            indicator.enabled = false;
        }
    }

    // Online players

    // Host only. Waits for everyone to load, then spawns a bird for each player in the lobby and AI for
    // the rest of the slots. Spawning them through NGO is what makes them exist on the clients.
    private IEnumerator InitializeOnlinePlayers()
    {
        float elapsed = 0f;
        while (!NetworkSession.MatchSceneLoaded && elapsed < clientLoadTimeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        List<LobbyPlayer> lobbyPlayers = DataTransferManager.onlineRoster ?? new List<LobbyPlayer>();

        // Everyone online counts as a controller player for AI difficulty purposes. A spot an AI took over from a
        // player who left counts as keyboard, so it isn't counted as a person.
        isKBMInput = new List<bool>();
        selectedBirds = new List<BirdType>();
        foreach (LobbyPlayer lobbyPlayer in lobbyPlayers)
        {
            isKBMInput.Add(lobbyPlayer.isAI);
            selectedBirds.Add(lobbyPlayer.bird);
        }

        ScoreManager.Instance.readiedUp = new bool[4];

        // The training court adds the AI and starts the countdown itself, for free practice
        for (int playerIndex = 0; playerIndex < 4; ++playerIndex)
        {
            if (playerIndex >= lobbyPlayers.Count)
            {
                if (!TrainingCourt.IsActive) MakeAI(playerIndex);
                continue;
            }

            LobbyPlayer lobbyPlayer = lobbyPlayers[playerIndex];
            if (!lobbyPlayer.isAI && NetworkSession.IsConnected(lobbyPlayer.clientId))
            {
                SpawnOnlinePlayer(playerIndex, lobbyPlayer);
                continue;
            }

            // Left before the match loaded, so an AI plays their bird
            departedBirds[playerIndex] = lobbyPlayer.bird;
            if (!TrainingCourt.IsActive) MakeAI(playerIndex, lobbyPlayer.bird);
        }

        ApplyRosterRpc(onlineRoster, GameSettings.EnsureInstance().CurrentTeamArrangement);
        if (!TrainingCourt.IsActive) NetworkFx.StartCountdownEverywhere();
    }

    private void SpawnOnlinePlayer(int playerIndex, LobbyPlayer lobbyPlayer)
    {
        ulong clientId = lobbyPlayer.clientId;
        BirdType type = selectedBirds[playerIndex];
        if (type == BirdType.OTHER)
        {
            type = (BirdType)UnityEngine.Random.Range(0, (int)BirdType.OTHER);
            selectedBirds[playerIndex] = type;
        }

        GameObject bird = Instantiate(GetBirdModel(type, true));
        int spawnSlot = GetSpawnSlot(playerIndex);

        // Place the bird before spawning it so clients don't see it slide over from somewhere else
        bird.transform.SetPositionAndRotation(playerSpawnpoints[spawnSlot].position, playerSpawnpoints[spawnSlot].rotation);

        // If this player leaves, keep their bird on the court so the match can continue
        NetworkObject netObj = bird.GetComponent<NetworkObject>();
        netObj.DontDestroyWithOwner = true;
        netObj.SpawnAsPlayerObject(clientId, true);

        MakePlayer(bird, playerIndex);
        rosterClientIds[playerIndex] = clientId;

        onlineRoster[playerIndex] = new OnlineRosterEntry
        {
            filled = true,
            bird = netObj,
            birdType = type,
            onLeft = spawnSlot < 2,
            isAI = false,
            playerName = lobbyPlayer.name
        };
    }

    // Everything about the birds that clients need but can't work out on their own. Also used by the
    // host, since it fills in the HUD the same way.
    [Rpc(SendTo.ClientsAndHost)]
    private void ApplyRosterRpc(OnlineRosterEntry[] roster, GameSettings.TeamArrangement teamArrangement)
    {
        GameSettings.EnsureInstance().CurrentTeamArrangement = teamArrangement;
        StartCoroutine(ApplyRoster(roster));
    }

    private IEnumerator ApplyRoster(OnlineRosterEntry[] roster)
    {
        // The birds were spawned just before this message was sent, but wait for them to exist to be safe
        NetworkObject[] birds = new NetworkObject[roster.Length];
        float elapsed = 0f;
        while (elapsed < clientLoadTimeout)
        {
            bool allFound = true;
            for (int i = 0; i < roster.Length; ++i)
            {
                if (roster[i].filled) allFound &= roster[i].bird.TryGet(out birds[i]);
            }

            if (allFound) break;

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        // HUDManager.RefreshPlayerCard reads this list for every card in an online match
        DataTransferManager.selectedBirds = new List<BirdType>();
        foreach (OnlineRosterEntry entry in roster)
            DataTransferManager.selectedBirds.Add(entry.birdType);

        for (int playerIndex = 0; playerIndex < roster.Length; ++playerIndex)
        {
            OnlineRosterEntry entry = roster[playerIndex];
            if (!entry.filled) continue;

            HUDManager.Instance?.RegisterAICard(playerIndex, entry.birdType);

            // Online, a player's card shows their name (see PlayerNames). AI cards keep their bird's name, including
            // one that took over from a player who left.
            if (!entry.isAI && entry.playerName.Length > 0)
                HUDManager.Instance?.SetPlayerName(playerIndex, entry.playerName.ToString());
            else if (entry.isAI)
                HUDManager.Instance?.SetPlayerName(playerIndex, null);

            NetworkObject bird = birds[playerIndex];
            if (IsServer || bird == null) continue;

            bird.name = entry.isAI ? $"AI {playerIndex + 1}" : $"Player {playerIndex + 1}";

            if (bird.TryGetComponent(out BallInteract ballInteract))
            {
                ballInteract.playerID = playerIndex;
                ballInteract.onLeft = entry.onLeft;
            }

            if (bird.TryGetComponent(out AIBehavior aiBehavior))
                aiBehavior.SetIdentity(entry.onLeft, playerIndex);

            FollowObject follower = GetFollowObjectForPlayerIndex(playerIndex);
            if (follower != null) follower.target = bird.transform;
        }

        HUDManager.Instance?.UpdateTeamCardBackgrounds();
    }

    // Lights up a player's ready indicator on the end screen for clients.
    public static void ShowReadyIndicatorOnClients(int playerIndex)
    {
        if (NetworkSession.IsServer && instance != null) instance.ShowReadyIndicatorRpc(playerIndex);
    }

    [Rpc(SendTo.NotServer)]
    private void ShowReadyIndicatorRpc(int playerIndex)
    {
        if (playerIndex >= 0 && playerIndex < playerIndicators.Length)
            playerIndicators[playerIndex].enabled = true;
    }

    // Handles controller disconnect and reconnect events
    private void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (device is not Gamepad gamepad) return;

        switch (change)
        {
            case InputDeviceChange.Disconnected:
                Debug.LogWarning($"[MultiplayerManager] Gamepad disconnected: {gamepad.displayName}");
                // todo: pause game, show reconnect UI here
                break;

            case InputDeviceChange.Reconnected:
                // LocalPlayerDevices hands it back to its player the first time it's used, and SyncPlayerDevices pairs it
                Debug.Log($"[MultiplayerManager] Gamepad reconnected: {gamepad.displayName}");
                break;
        }
    }

    // Re-pairs a reconnected gamepad to its original PlayerInput if it lost its device
    private void TryRepairGamepad(Gamepad gamepad)
    {
        foreach (var (playerIndex, playerInput) in playerInputMap)
        {
            // If this PlayerInput has no active gamepad device, pair the reconnected one
            if (playerInput != null && !playerInput.devices.Any(d => d is Gamepad))
            {
                InputUser.PerformPairingWithDevice(gamepad, playerInput.user);
                Debug.Log($"[MultiplayerManager] Re-paired {gamepad.displayName} to Player {playerIndex + 1}");
                return;
            }
        }
    }

    void InitializePlayers()
    {
        int playerCount = 0;

        // One entry for each slot. MakeAI marks the AI slots as already ready.
        ScoreManager.Instance.readiedUp = new bool[4];

        // Keeps the controllers players had in character select
        if (!isDemoMode) LocalPlayerDevices.Configure(isKBMInput);

        // In demo mode isKBMInput is empty, so this loop is skipped entirely and
        // all four slots fall through to the MakeAI loop below.
        foreach (bool kbm in isKBMInput)
        {
            // set the bird type that was chosen on the selection screen, if available
            BirdType type = BirdType.OTHER;
            if (selectedBirds != null && selectedBirds.Count > playerCount)
            {
                type = selectedBirds[playerCount];
            }

            // If still other, must've opted for random bird, give them a random bird
            if (type == BirdType.OTHER)
            {
                type = (BirdType) UnityEngine.Random.Range(0, (int) type);
                selectedBirds[playerCount] = type; // write resolved type back so HUD can read it
            }

            // Get the prefab for this player
            GameObject birdPrefab = GetBirdModel(type, true);

            PlayerInput player;
            if (kbm)
            {
                player = InitializeKeyboardPlayer(birdPrefab);
            }
            else
            {
                // Controller init can fail if no pad is connected yet
                player = InitializeControllerPlayer(birdPrefab, playerCount);
            }

            // If the player failed to initialize (e.g. no controller found), skip them
            if (player == null)
            {
                Debug.LogError($"[MultiplayerManager] Failed to initialize player {playerCount + 1} — skipping.");
                playerCount++;
                continue;
            }

            // Give the player the necessary scripts to move and interact with the ball
            MakePlayer(player.gameObject, playerCount);
            player.actions.FindActionMap("Player").Enable();
            player.actions.FindActionMap("UI").Enable();

            // Track for reconnect handling
            playerInputMap[playerCount] = player;

            // Increment player count
            playerCount++;

            Debug.Log("Made player");
        }

        // Now add AI players, if necessary.
        // In demo mode playerCount starts at 0, so all four slots are filled with AI here.
        // No AI in the training court until free practice (see FillEmptySlotsWithAI)
        while (playerCount < 4 && !TrainingCourt.IsActive)
        {
            // Spawn AI and give it the appropriate components
            MakeAI(playerCount);

            // Increment player count
            playerCount++;
        }
    }

    // Host: an AI takes over from a player who left the match
    private void OnPlayerLeft(ulong clientId)
    {
        int playerIndex = Array.IndexOf(rosterClientIds, clientId);
        if (playerIndex < 0) return;

        rosterClientIds[playerIndex] = LobbyPlayer.NoClient;
        departedBirds[playerIndex] = onlineRoster[playerIndex].birdType;

        // The training court's drills have no AI. Free practice puts one in (FillEmptySlotsWithAI).
        if (TrainingCourt.PracticeBallsInUse) return;

        if (ReplaceWithAI(playerIndex))
            ApplyRosterRpc(onlineRoster, GameSettings.EnsureInstance().CurrentTeamArrangement);
    }

    // Swaps the bird of a player who left for an AI playing the same bird, right where they were
    private bool ReplaceWithAI(int playerIndex)
    {
        OnlineRosterEntry entry = onlineRoster[playerIndex];
        if (!entry.filled || entry.isAI || !entry.bird.TryGet(out NetworkObject leftBird)) return false;

        GameObject left = leftBird.gameObject;
        Vector3 position = left.transform.position;
        GameManager gameManager = GameManager.Instance;
        bool wasServing = gameManager.server == left;
        bool hitLast = gameManager.lastHit == left;

        // Takes over their slot on the team, their follower and their card
        GameObject ai = MakeAI(playerIndex, entry.birdType);
        if (ai == null) return false;

        NetworkSession.Teleport(ai, position);
        if (wasServing) gameManager.server = ai;
        if (hitLast) gameManager.lastHit = ai;

        if (leftBird.IsSpawned) leftBird.Despawn(true);
        else Destroy(left);
        return true;
    }

    // Used by the training court's free practice
    public void FillEmptySlotsWithAI()
    {
        // Online, anyone who left during the drills gets an AI now
        if (NetworkSession.IsServer)
        {
            for (int playerIndex = 0; playerIndex < 4; playerIndex++)
            {
                if (onlineRoster[playerIndex].filled && !onlineRoster[playerIndex].isAI && rosterClientIds[playerIndex] == LobbyPlayer.NoClient)
                    ReplaceWithAI(playerIndex);
            }
        }

        // A replaced bird is still around until the end of the frame, so its slot counts as taken here
        HashSet<int> takenSlots = new(FindObjectsByType<BallInteract>(FindObjectsSortMode.None)
            .Where(bird => bird.TryGetComponent(out PlayerInput _))
            .Select(bird => bird.playerID));

        for (int playerIndex = 0; playerIndex < 4; playerIndex++)
        {
            if (!takenSlots.Contains(playerIndex)) MakeAI(playerIndex, departedBirds[playerIndex] ?? BirdType.OTHER);
        }

        // Start() has already run, so register them now
        foreach (var (playerIndex, birdType) in pendingAIRegistrations)
        {
            HUDManager.Instance?.RegisterAICard(playerIndex, birdType);
        }
        pendingAIRegistrations.Clear();

        // Online, clients need to hear about the new birds
        if (NetworkSession.IsServer) ApplyRosterRpc(onlineRoster, GameSettings.EnsureInstance().CurrentTeamArrangement);
    }

    PlayerInput InitializeKeyboardPlayer(GameObject prefab)
    {
        // Initialize player 1 on keyboard and mouse
        return PlayerInput.Instantiate(
            prefab,
            controlScheme: "Keyboard&Mouse",
            pairWithDevices: new InputDevice[]
            {
                Keyboard.current,
                Mouse.current
            }
        );
    }

    // Takes playerCount for logging, and starts a retry coroutine if no pad is found
    PlayerInput InitializeControllerPlayer(GameObject prefab, int playerCount)
    {
        // The controller this player had in character select, if any
        // (Not just any free one: Configure already handed those out, so a free one here would be another player's)
        Gamepad controller = LocalPlayerDevices.GetGamepad(playerCount);

        // With no controller, the bird is still made straight away, and the player gets the next controller anyone
        // presses (see LocalPlayerDevices). Waiting for one would leave the match a player short, which it can't
        // start without.
        if (controller == null)
        {
            Debug.LogWarning($"[MultiplayerManager] No controller for Player {playerCount + 1} yet. Press any button on one to take control.");
            return PlayerInput.Instantiate(prefab, playerIndex: playerCount);
        }

        // Initialize the controller player
        return PlayerInput.Instantiate(
            prefab,
            controlScheme: "Gamepad",
            pairWithDevice: controller
        );
    }

    // Polls for a controller to become available, up to controllerWaitTimeout seconds
    private IEnumerator WaitForControllerAndInitialize(GameObject prefab, int playerCount)
    {
        float elapsed = 0f;

        while (elapsed < controllerWaitTimeout)
        {
            Gamepad controller = AvailableGamepad();
            if (controller != null)
            {
                Debug.Log($"[MultiplayerManager] Controller found for Player {playerCount + 1} after {elapsed:F1}s wait.");

                // Initialize player input now that a controller is available
                PlayerInput player = PlayerInput.Instantiate(
                    prefab,
                    controlScheme: "Gamepad",
                    pairWithDevice: controller
                );

                // Give the player the necessary scripts to move and interact with the ball
                MakePlayer(player.gameObject, playerCount);
                player.actions.FindActionMap("Player").Enable();
                player.actions.FindActionMap("UI").Enable();

                // Track for reconnect handling
                playerInputMap[playerCount] = player;

                yield break;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        // If we reach here, no controller was found in time
        Debug.LogError($"[MultiplayerManager] Timed out waiting for controller for Player {playerCount + 1}.");
    }

    Gamepad AvailableGamepad()
    {
        foreach (Gamepad pad in Gamepad.all)
        {
            bool inUse = false;

            foreach (PlayerInput player in PlayerInput.all)
            {
                if (player.devices.Contains(pad))
                {
                    Debug.LogFormat("{0} in use.", pad);
                    inUse = true;
                    break;
                }
            }

            if (!inUse)
            {
                return pad;
            }
        }

        return null;
    }

    // The prefab for a bird, from its BirdData. Keyboard players use the same one as controller players:
    // InitializeKeyboardPlayer pairs it with the keyboard, and the networking parts are switched off in local
    // matches (see MakePlayer). So every bird has one player prefab, with all of its abilities.
    // The AI prefab can be null, for birds that don't have one yet (see AIBirdBuilder).
    GameObject GetBirdModel(BirdType type, bool isPlayer)
    {
        BirdData data = BirdDatabase.Get(type);
        if (data == null || data.playerPrefab == null)
        {
            Debug.LogError($"MultiplayerManager: {type} has no BirdData with a player prefab. Using Penguin instead.");
            data = BirdDatabase.Get(BirdType.PENGUIN);
        }

        return isPlayer ? data.playerPrefab : data.aiPrefab;
    }

    // The given bird as an AI, if it has an AI prefab, or else a random one
    GameObject CreateAI(BirdType preferredBird, out BirdType birdType)
    {
        BirdData preferred = preferredBird != BirdType.OTHER ? BirdDatabase.Get(preferredBird) : null;
        if (preferred != null && preferred.aiPrefab != null)
        {
            birdType = preferredBird;
            return Instantiate(preferred.aiPrefab);
        }

        return CreateRandomAI(out birdType);
    }

    // An AI bird to fill an empty slot. Online, only birds with an AI prefab can be used (see AIBirdBuilder).
    GameObject CreateRandomAI(out BirdType birdType)
    {
        bool online = !DataTransferManager.isLocal;
        List<BirdData> candidates = BirdDatabase.Instance.birds
            .Where(data => data != null && data.birdType != BirdType.OTHER && data.playerPrefab != null
                && (data.aiPrefab != null || !online))
            .ToList();

        BirdData chosen = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        birdType = chosen.birdType;

        if (chosen.aiPrefab != null)
            return Instantiate(chosen.aiPrefab);

        // A template for the AI's settings, from a bird that has a proper AI prefab
        GameObject template = BirdDatabase.Instance.birds.FirstOrDefault(data => data != null && data.aiPrefab != null)?.aiPrefab;
        return AIBirdBuilder.CreateFromPlayerPrefab(chosen.playerPrefab, template);
    }

    void MakePlayer(GameObject player, int playerIndex)
    {
        GameManager gameManager = GameManager.Instance;

        // Local or online multiplayer components
        if (GameManager.Instance.isLocal)
        {
            // Switched off for local play (they only matter online)
            if (player.TryGetComponent(out NetworkTransform networkTransform)) networkTransform.enabled = false;
            if (player.TryGetComponent(out PlayerNetworkController networkController)) networkController.enabled = false;
        }

        // Determine physical spawn slot

        int spawnSlot = GetSpawnSlot(playerIndex);

        bool onLeft = spawnSlot < 2;

        // Ball interaction

        BallInteract ballInteract = player.GetComponent<BallInteract>();

        if (ballInteract != null)
        {
            // Player ID remains their actual player number.
            ballInteract.playerID = playerIndex;

            // Court side is based on the team arrangement,
            // not simply whether playerIndex < 2.
            ballInteract.onLeft = onLeft;

            // Stats and ability timings come from the bird's BirdData, the same numbers the menus show
            BirdDatabase.Get(ballInteract.GetBirdType())?.ApplyTo(player);
        }

        // Spawn

        if (spawnSlot < 0 || spawnSlot >= playerSpawnpoints.Length)
        {
            Debug.LogError(
                $"MultiplayerManager: Invalid spawn slot {spawnSlot} " +
                $"for Player {playerIndex + 1}."
            );

            return;
        }

        player.transform.position =
            playerSpawnpoints[spawnSlot].position;

        player.transform.rotation =
            playerSpawnpoints[spawnSlot].rotation;

        player.transform.name =
            $"Player {playerIndex + 1}";

        // Follow object

        // Followers are keyed to the player's own number (color-coded per
        // player), not to the physical spawn slot, so they stay correct
        // no matter how the team arrangement reshuffles spawn slots.
        FollowObject fo = GetFollowObjectForPlayerIndex(playerIndex);

        if (fo == null)
        {
            Debug.LogError(
                $"MultiplayerManager: Could not find FollowObject " +
                $"for player {playerIndex + 1}."
            );

            return;
        }

        fo.target = player.transform;

        // Game manager team assignment

        if (onLeft)
        {
            // First physical left spawn is leftPlayer1.
            // Second physical left spawn is leftPlayer2.

            if (spawnSlot == 0)
                gameManager.leftPlayer1 = player.gameObject;
            else
                gameManager.leftPlayer2 = player.gameObject;
        }
        else
        {
            // First physical right spawn is rightPlayer1.
            // Second physical right spawn is rightPlayer2.

            if (spawnSlot == 2)
                gameManager.rightPlayer1 = player.gameObject;
            else
                gameManager.rightPlayer2 = player.gameObject;
        }

        // Ready indicator

        EndScreen endScreen = player.GetComponent<EndScreen>();

        if (endScreen != null &&
            playerIndex >= 0 &&
            playerIndex < playerIndicators.Length)
        {
            endScreen.readyIndicator =
                playerIndicators[playerIndex];
        }
    }

    // An AI in a player slot. Plays preferredBird if it has an AI prefab, or a random bird. Returns null if it
    // couldn't be made.
    GameObject MakeAI(int playerIndex, BirdType preferredBird = BirdType.OTHER)
    {
        // Their bird, or a random one

        GameObject ai = CreateAI(preferredBird, out BirdType birdType);

        // Fallback if the AI could not be made
        if (ai == null)
        {
            birdType = BirdType.PENGUIN;
            ai = Instantiate(GetBirdModel(BirdType.PENGUIN, false));
        }

        if (!ai.activeInHierarchy)
            ai.SetActive(true);

        AIBehavior aiBehavior =
            ai.GetComponent<AIBehavior>();

        if (aiBehavior == null)
        {
            Debug.LogError(
                $"MultiplayerManager: AI prefab for slot " +
                $"{playerIndex + 1} has no AIBehavior."
            );

            return null;
        }

        // Determine physical spawn slot

        int spawnSlot = GetSpawnSlot(playerIndex);

        bool onLeft = spawnSlot < 2;

        aiBehavior.onLeft = onLeft;
        aiBehavior.playerID = playerIndex;

        // Stats and ability timings come from the bird's BirdData, the same numbers the menus show
        BirdDatabase.Get(birdType)?.ApplyTo(ai);

    // Difficulty

    int humanCount =
        isKBMInput.Count(kbm => !kbm);

    bool isAllyAI =
        (humanCount == 1 && playerIndex == 1) ||
        (humanCount == 3 && playerIndex == 3);

    AIBehavior.AIDifficulty difficulty;

    if (isDemoMode || isAllyAI)
    {
        // Demo showcases and AI teammates always play Hard, regardless
        // of the Bot Difficulty chosen in Match Settings.
        difficulty = AIBehavior.AIDifficulty.Hard;
    }
    else
    {
        // Opponent AI follows whatever Bot Difficulty was picked in the
        // Match Settings menu (GameSettings.CurrentBotDifficulty), set by
        // MatchSettingsMenu.
        GameSettings gs = GameSettings.EnsureInstance();
        difficulty = (AIBehavior.AIDifficulty)(int)gs.CurrentBotDifficulty;
    }

    aiBehavior.SetAIDifficulty(difficulty);

        // Spawn

        if (spawnSlot < 0 ||
            spawnSlot >= playerSpawnpoints.Length)
        {
            Debug.LogError(
                $"MultiplayerManager: Invalid AI spawn slot " +
                $"{spawnSlot} for Player {playerIndex + 1}."
            );

            Destroy(ai);
            return null;
        }

        ai.transform.position =
            playerSpawnpoints[spawnSlot].position;

        ai.transform.rotation =
            playerSpawnpoints[spawnSlot].rotation;

        ai.transform.name =
            $"AI {playerIndex + 1}";

        // AI never needs to ready up on the end screen
        ScoreManager.Instance.readiedUp[spawnSlot] = true;

        if (DataTransferManager.isLocal)
        {
            if (ai.TryGetComponent(out NetworkTransform networkTransform)) networkTransform.enabled = false;
        }
        else
        {
            // Must happen before GameManager is told about this bird, since it stores the network id
            NetworkObject netObj = ai.GetComponent<NetworkObject>();
            netObj.Spawn(true);

            onlineRoster[playerIndex] = new OnlineRosterEntry
            {
                filled = true,
                bird = netObj,
                birdType = birdType,
                onLeft = onLeft,
                isAI = true
            };
        }

        // Follow object

        // Followers are keyed to the player's own number (color-coded per
        // player), not to the physical spawn slot, so they stay correct
        // no matter how the team arrangement reshuffles spawn slots.
        FollowObject fo =
            GetFollowObjectForPlayerIndex(playerIndex);

        if (fo != null)
            fo.target = ai.transform;

        // Game manager team assignment

        GameManager gameManager =
            GameManager.Instance;

        if (onLeft)
        {
            if (spawnSlot == 0)
                gameManager.leftPlayer1 = ai;
            else
                gameManager.leftPlayer2 = ai;
        }
        else
        {
            if (spawnSlot == 2)
                gameManager.rightPlayer1 = ai;
            else
                gameManager.rightPlayer2 = ai;
        }

        // HUD registration

        // Online, the roster fills in every card instead
        if (DataTransferManager.isLocal)
        {
            pendingAIRegistrations.Add(
                (playerIndex, birdType)
            );
        }

        return ai;
    }

    // Team arrangement / spawn mapping

    /// <summary>
    /// Returns the physical spawnpoint that a player should use
    /// based on the selected team arrangement.
    ///
    /// Player index:
    /// 0 = Player 1
    /// 1 = Player 2
    /// 2 = Player 3
    /// 3 = Player 4
    ///
    /// Spawn slots:
    /// 0 = Left team, position 1
    /// 1 = Left team, position 2
    /// 2 = Right team, position 1
    /// 3 = Right team, position 2
    /// </summary>
    private int GetSpawnSlot(int playerIndex)
    {
        GameSettings settings = GameSettings.EnsureInstance();

        switch (settings.CurrentTeamArrangement)
        {
            // P1 P2 vs P3 P4
            case GameSettings.TeamArrangement.P1P2_vs_P3P4:

                switch (playerIndex)
                {
                    case 0: return 0; // P1 -> Left 1
                    case 1: return 1; // P2 -> Left 2
                    case 2: return 2; // P3 -> Right 1
                    case 3: return 3; // P4 -> Right 2
                }

                break;

            // P1 P3 vs P2 P4
            case GameSettings.TeamArrangement.P1P3_vs_P2P4:

                switch (playerIndex)
                {
                    case 0: return 0; // P1 -> Left 1
                    case 1: return 2; // P2 -> Right 1
                    case 2: return 1; // P3 -> Left 2
                    case 3: return 3; // P4 -> Right 2
                }

                break;

            // P1 P4 vs P2 P3
            case GameSettings.TeamArrangement.P1P4_vs_P2P3:

                switch (playerIndex)
                {
                    case 0: return 0; // P1 -> Left 1
                    case 1: return 2; // P2 -> Right 1
                    case 2: return 3; // P3 -> Right 2
                    case 3: return 1; // P4 -> Left 2
                }

                break;
        }

        // Fallback
        return Mathf.Clamp(playerIndex, 0, 3);
    }


    /// <summary>
    /// Returns whether a player belongs on the left side of the court.
    /// </summary>
    public bool IsPlayerOnLeft(int playerIndex)
    {
        int spawnSlot = GetSpawnSlot(playerIndex);

        return spawnSlot < 2;
    }


    /// <summary>
    /// Returns the color-coded FollowObject that belongs to a given player
    /// number (0 = Player 1/blue, 1 = Player 2/green, 2 = Player 3/pink,
    /// 3 = Player 4/yellow). Kept independent of spawn slot so the follower
    /// always tracks the same player regardless of team arrangement.
    /// </summary>
    private FollowObject GetFollowObjectForPlayerIndex(int playerIndex)
    {
        switch (playerIndex)
        {
            case 0:
                return GameObject.Find("PlayerOneFollow")
                    .GetComponent<FollowObject>();

            case 1:
                return GameObject.Find("PlayerTwoFollow")
                    .GetComponent<FollowObject>();

            case 2:
                return GameObject.Find("PlayerThreeFollow")
                    .GetComponent<FollowObject>();

            case 3:
                return GameObject.Find("PlayerFourFollow")
                    .GetComponent<FollowObject>();

            default:
                Debug.LogError(
                    $"MultiplayerManager: Invalid player index {playerIndex}."
                );

                return null;
        }
    }
}