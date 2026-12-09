using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine.InputSystem.UI;
using Unity.Netcode;

// This script is used to manage the character select screen.
// It will handle the character selection and transition to the next scene when the players are ready.
public class CharacterSelectManager : MonoBehaviour
{
    [Header("Player Name Texts")]
    public TMP_Text blue1Name;
    public TMP_Text blue2Name;
    public TMP_Text pink1Name;
    public TMP_Text pink2Name;
    private static CharacterSelectManager instance; // Singleton reference
    public static CharacterSelectManager Instance => instance;

    // All of the bird types that players can choose from (order matches the enum)
    public List<BirdType> availableBirds = new();
    public int numberOfPlayers = 4;
    public Canvas mainCanvas;
    public Transform cursor1Prefab;
    public Transform cursor2Prefab;
    public Transform cursor3Prefab;
    public Transform cursor4Prefab;
    public Button readyButton;

    [Header("Match Settings")]
    [SerializeField] private MatchSettingsMenu matchSettings;

    [Header("Player Icons")]
    public RawImage blue1Icon;
    public RawImage blue2Icon;
    public RawImage pink1Icon;
    public RawImage pink2Icon;

    [Header("Bird Textures")]
    public RawImage penguinTexture;
    public RawImage crowTexture;
    public RawImage scissortailTexture;
    public RawImage lovebirdTexture;
    public RawImage dodoTexture;
    public RawImage pelicanTexture;
    public RawImage seagullTexture;
    public RawImage owlTexture;
    public RawImage pukekoTexture;
    public RawImage toucanTexture;
    public RawImage kiwiTexture;
    public RawImage chickenTexture;
    public RawImage ostrichTexture;
    public RawImage eagleTexture;
    public RawImage macawTexture;
    public RawImage phoenixTexture;
    public RawImage robopigeonTexture;
    public RawImage hummingbirdTexture;
    public RawImage shimaenagaTexture;
    public RawImage randomTexture;

    [Header("Bird Database")]
    [SerializeField] private BirdDatabase database; // Holds all the bird data (used for bird stat overlay)
    
    [Header("Player Overlays")]
    [SerializeField] private CanvasGroup p1Overlay; // Stat overlay for player 1
    [SerializeField] private CanvasGroup p2Overlay; // Stat overlay for player 2
    [SerializeField] private CanvasGroup p3Overlay; // Stat overlay for player 3
    [SerializeField] private CanvasGroup p4Overlay; // Stat overlay for player 4

    [Header("Stat Indicators")]
    [SerializeField] private Texture spIndicator; // Ground speed texture
    [SerializeField] private Texture jIndicator; // Jump force texture
    [SerializeField] private Texture strIndicator; // Strength texture
    [SerializeField] private Texture eIndicator; // Empty texture

    [Header("Ready Indicators")]
    public RawImage p1Ready;
    public RawImage p2Ready;
    public RawImage p3Ready;
    public RawImage p4Ready;

    [Header("Go Button")]
    public RawImage goButton;

    [Header("Cursor Animation")]
    [Range(0.1f, 0.99f)]
    public float cursorPressScale = 0.65f;

    [Tooltip("Seconds to shrink down on press")]
    public float cursorShrinkDuration = 0.07f;

    [Tooltip("Seconds to bounce back after the press")]
    public float cursorBounceDuration = 0.14f;

    [Range(1.0f, 1.5f)]
    public float cursorBounceOvershoot = 1.15f;

    [Header("Cursor Snap & Movement")]
    [Tooltip("Seconds to interpolate the cursor between positions")]
    public float cursorMoveSmoothTime = 0.06f;

    [Tooltip("Minimum stick magnitude to trigger a snap move")]
    public float inputDeadzone = 0.5f;

    [Tooltip("Bobbing amplitude in pixels when hovering over a target")]
    public float hoverBobAmplitude = 6f;

    [Tooltip("Bobbing frequency in Hz when hovering over a target")]
    public float hoverBobFrequency = 3.0f;

    [Tooltip("Seconds to smooth cursor rotation when multiple players overlap")]
    public float cursorRotationSmoothTime = 0.08f;

    [Header("Bird Icon Bounce")]
    [SerializeField] private float iconShrinkDuration = 0.08f;
    [SerializeField] private float iconBounceDuration = 0.2f;
    [SerializeField] private float iconPressScale = 0.75f;
    [SerializeField] private float iconBounceOvershoot = 1.15f;

    private Coroutine[] iconBounceCoroutines = new Coroutine[4];

    // per-player data maintained while on the select screen
    private List<int> chosenBirdIndices = new();
    private List<bool> isKBMInput = new();
    private List<bool> playerReady = new();
    private List<Transform> playerCursors = new();
    private List<PlayerInputState> playerInputStates = new();

    // UI targets (bird buttons + other buttons) we can snap to
    private List<RectTransform> uiTargets = new();
    // Parallel list of Selectable components for navigation-based movement
    private List<Selectable> uiSelectables = new();

    // Per-player runtime state for snapping and smoothing
    private int[] currentTargetIndex = new int[4];
    private readonly MenuNavigation[] navigation = { new(), new(), new(), new() };
    private readonly bool[] usingKeys = new bool[4]; // The keyboard player is on the arrow keys or WASD, not the mouse
    private Vector2[] desiredScreenPositions = new Vector2[4];
    private bool[] isHoveringTarget = new bool[4];
    // Per-player currently selected Selectable (for navigation)
    private Selectable[] currentSelectable = new Selectable[4];
    // Preserve the original scale of each cursor instance.
    private Vector3[] cursorBaseScales = new Vector3[4];

    // One coroutine slot per player, so any in-progress animation can be stopped before starting a new one
    private readonly Coroutine[] cursorAnimCoroutines = new Coroutine[4];

    // name of the scene to load once selections are done, when the tutorial is on (MAKE SURE THIS MATCHES MULTIPLAYER MANAGER AND CHANGES WHEN NEEDED)
    private const string mainSceneName = "HowToPlay";

    // Name of the main menu scene (update as needed)
    private const string mainMenuSceneName = "MainMenu";

    // Unity's built-in UI input module (disabled below, see Awake()).
    private InputSystemUIInputModule uiInputModule;

    // Online, each player only controls their own card. The rest follow the lobby's player list.
    private bool isOnline;
    private int localOnlineSlot = -1;
    private readonly int[] onlineCardBirds = { -2, -2, -2, -2 }; // What each card is showing. -1 means no pick yet
    private readonly bool[] onlineCardHumans = new bool[4];
    private readonly string[] onlineCardNames = new string[4];
    private readonly Texture[] defaultIconTextures = new Texture[4];

    // Where the other players' cursors last were, as a fraction of the screen
    private const float cursorSendInterval = 0.05f;
    private const float cursorHoverThreshold = 10f;
    private readonly Vector2[] remoteCursorFractions = new Vector2[4];
    private readonly bool[] remoteCursorKnown = new bool[4];
    private float nextCursorSendTime;

    // Tracks important input info for each player
    private class PlayerInputState
    {
        public int playerIndex;
        public bool isKBM;
        public InputDevice device;
        public Vector2 cursorPosition; // Screen space
        public Vector2 inputDirection; // For gamepad stick input
        public bool readyPressed = false;
        public bool canSelect = true;

        public PlayerInputState(int index, bool kbm, InputDevice dev)
        {
            playerIndex = index;
            isKBM = kbm;
            device = dev;
            cursorPosition = new Vector2(Screen.width / 2f, Screen.height / 2f);
        }
    }

    private void Awake()
    {
        // singleton setup
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        uiInputModule = FindFirstObjectByType<InputSystemUIInputModule>();
        if (uiInputModule != null)
            uiInputModule.enabled = false;

        if (matchSettings == null && mainCanvas != null)
            matchSettings = mainCanvas.GetComponentInChildren<MatchSettingsMenu>(true);

        if (matchSettings == null)
            Debug.LogWarning("[CharacterSelectManager] No MatchSettingsMenu found under mainCanvas. Assign it in the Inspector.");

        // Auto-find icons if not assigned
        if (blue1Icon == null) blue1Icon = System.Array.Find(FindObjectsByType<RawImage>(FindObjectsSortMode.None), img => img.gameObject.name == "Blue1Icon");
        if (blue2Icon == null) blue2Icon = System.Array.Find(FindObjectsByType<RawImage>(FindObjectsSortMode.None), img => img.gameObject.name == "Blue2Icon");
        if (pink1Icon == null) pink1Icon = System.Array.Find(FindObjectsByType<RawImage>(FindObjectsSortMode.None), img => img.gameObject.name == "Pink1Icon");
        if (pink2Icon == null) pink2Icon = System.Array.Find(FindObjectsByType<RawImage>(FindObjectsSortMode.None), img => img.gameObject.name == "Pink2Icon");

        // If the previous menu passed player/input data use it; otherwise use defaults
        if (DataTransferManager.isKBMInput != null && DataTransferManager.isKBMInput.Count > 0)
        {
            numberOfPlayers = Mathf.Clamp(DataTransferManager.isKBMInput.Count, 1, 4);
            isKBMInput = new List<bool>(DataTransferManager.isKBMInput);
        }
        else
        {
            if (DataTransferManager.isKBMInput == null) DataTransferManager.isKBMInput = new List<bool>();
            if (DataTransferManager.selectedBirds == null) DataTransferManager.selectedBirds = new List<BirdType>();
        }

        // Every card is in play online, since any that aren't players become AI
        isOnline = NetworkSession.IsOnline;
        if (isOnline) numberOfPlayers = 4;

        ResizePlayerLists(numberOfPlayers);
        SetupPlayerInputStates();

        // Subscribe to device changes to handle disconnects and reconnects during character select
        InputSystem.onDeviceChange += OnDeviceChange;
    }

    private void Start()
    {
        CreatePlayerCursors();

        if (readyButton != null) readyButton.onClick.AddListener(CheckAllPlayersReady);

        // Build list of selectable UI targets and initialize per-player snap state
        CollectUITargets();
        for (int i = 0; i < currentTargetIndex.Length; ++i)
        {
            currentTargetIndex[i] = -1;
            desiredScreenPositions[i] = new Vector2(Screen.width / 2f, Screen.height / 2f);
            isHoveringTarget[i] = false;
        }

        // Initialize each player's starting target to the closest to screen center
        Vector2 center = new Vector2(Screen.width / 2f, Screen.height / 2f);
        for (int i = 0; i < playerInputStates.Count; ++i)
        {
            int selIdx = FindClosestSelectableIndex(center);
            if (selIdx >= 0)
            {
                currentTargetIndex[i] = selIdx;
                currentSelectable[i] = uiSelectables[selIdx];
                desiredScreenPositions[i] = GetPreferredScreenPosition(uiTargets[selIdx]);
            }
        }

        if (p1Ready != null) p1Ready.enabled = false;
        if (p2Ready != null) p2Ready.enabled = false;
        if (p3Ready != null) p3Ready.enabled = false;
        if (p4Ready != null) p4Ready.enabled = false;
        if (goButton != null) goButton.enabled = false;

        for (int i = 0; i < defaultIconTextures.Length; ++i)
        {
            RawImage icon = GetPlayerIcon(i);
            if (icon != null) defaultIconTextures[i] = icon.texture;
        }

        // Ensure that overlays are not visible
        p1Overlay.alpha = 0f;
        p2Overlay.alpha = 0f;
        p3Overlay.alpha = 0f;
        p4Overlay.alpha = 0f;

        // Disable the match settings (done here to allow the scripts to set themself up)
        // matchSettings.enabled = false;
    }

    private void OnDestroy()
    {
        // Always unsubscribe to avoid stale callbacks after scene unload
        InputSystem.onDeviceChange -= OnDeviceChange;

        if (uiInputModule != null)
            uiInputModule.enabled = true;
    }

    private void Update()
    {
        if (isOnline) UpdateOnlineState();

        // Back button: Escape/Backspace (keyboard)
        if (Keyboard.current != null &&
            (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current.backspaceKey.wasPressedThisFrame))
        {
            if (matchSettings != null && matchSettings.IsMenuOpen)
            {
                matchSettings.CloseMenu();
                return;
            }

            NavigateBackToMainMenu();
            return;
        }

        // Either all input states are enabled or disabled
        if (!playerInputStates[0].canSelect) return;

        bool settingsOpen = matchSettings != null && matchSettings.IsMenuOpen;
        int controllingPlayer = settingsOpen ? matchSettings.ControllingPlayer : -1;

        for (int i = 0; i < playerInputStates.Count; i++)
        {
            // Online, other players' cursors are moved in LateUpdate
            if (isOnline && i != localOnlineSlot)
                continue;

            // While the settings overlay is open, only the controlling player's cursor should move
            if (settingsOpen && i != controllingPlayer)
                continue;

            UpdatePlayerInput(i);
            UpdatePlayerCursor(i);
        }
    }

    // This is after Update since closing the settings overlay makes every cursor visible, including any AI cards'
    private void LateUpdate()
    {
        if (!isOnline) return;

        bool settingsOpen = matchSettings != null && matchSettings.IsMenuOpen;

        for (int i = 0; i < playerInputStates.Count; i++)
        {
            if (i != localOnlineSlot) UpdateRemoteCursor(i, settingsOpen);
        }

        // Nobody else can see the settings overlay, so the cursor just stays put for them while it's open
        if (!settingsOpen) SendLocalCursor();
    }

    private void SnapCursorToEventSystemSelection(int playerIndex)
    {
        if (EventSystem.current == null) return;

        // Refresh target list before snapping
        CollectUITargets();

        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null && uiSelectables.Count > 0)
        {
            selected = uiSelectables[0]?.gameObject;
        }

        if (selected == null) return;

        int idx = FindTargetIndexForGameObject(selected);
        if (idx < 0 && uiTargets.Count > 0) idx = 0;

        if (idx >= 0)
        {
            currentTargetIndex[playerIndex] = idx;
            currentSelectable[playerIndex] = (idx < uiSelectables.Count) ? uiSelectables[idx] : null;
            desiredScreenPositions[playerIndex] = GetPreferredScreenPosition(uiTargets[idx]);
            playerInputStates[playerIndex].cursorPosition = desiredScreenPositions[playerIndex];
        }
    }

    // Finds the uiTargets index whose underlying Selectable matches the given
    // GameObject. Matching by Selectable identity (rather than by uiTargets[i]
    // itself) is needed because a Toggle's position rect can be a child
    // (its checkbox visual) rather than the Toggle's own GameObject. Falls
    // back to matching uiTargets directly for entries with no Selectable
    // (e.g. BirdSelectButtons), where the target rect is the identity.
    private int FindTargetIndexForGameObject(GameObject go)
    {
        for (int i = 0; i < uiTargets.Count; i++)
        {
            Selectable s = (i < uiSelectables.Count) ? uiSelectables[i] : null;
            GameObject identity = s != null ? s.gameObject : (uiTargets[i] != null ? uiTargets[i].gameObject : null);
            if (identity == go)
                return i;
        }
        return -1;
    }

    // Handles controller disconnect and reconnect events during character select
    private void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (device is not Gamepad gamepad) return;

        switch (change)
        {
            case InputDeviceChange.Disconnected:
                Debug.LogWarning($"[CharacterSelectManager] Gamepad disconnected: {gamepad.displayName}");
                // Find the player whose device this was and clear it so UpdatePlayerInput doesn't
                // read from a stale device reference, freezing their cursor silently
                foreach (PlayerInputState state in playerInputStates)
                {
                    if (state.device == gamepad)
                    {
                        state.device = null;
                        Debug.LogWarning($"[CharacterSelectManager] Cleared device for Player {state.playerIndex + 1} — awaiting reconnect.");
                        break;
                    }
                }
                break;

            case InputDeviceChange.Reconnected:
                Debug.Log($"[CharacterSelectManager] Gamepad reconnected: {gamepad.displayName}");
                // Re-pair the reconnected gamepad to whichever player lost their device
                foreach (PlayerInputState state in playerInputStates)
                {
                    if (isOnline && state.playerIndex != localOnlineSlot) continue;

                    if (!state.isKBM && state.device == null)
                    {
                        state.device = gamepad;
                        Debug.Log($"[CharacterSelectManager] Re-paired {gamepad.displayName} to Player {state.playerIndex + 1}");
                        break;
                    }
                }
                break;
        }
    }

    /// <summary>
    /// EJ: For now, I'm just assuming player 0 is KBM and the rest are gamepads 
    /// just because alexa told me there's only one KBM allowed, but this can be changed to be more flexible if needed. 
    /// The important part is that the playerInputStates list is set up correctly and matches the order of players for the rest of the code to work, 
    /// and that the isKBMInput list is populated to match what the multiplayer manager will expect when it reads from the transfer manager.
    /// Though I'm sure you can change this with the MultiplayerManager to just read whatever you set up there if you need to be more flexible.
    /// You have my discord if you have concerns.
    /// </summary>
    private void SetupPlayerInputStates()
    {
        playerInputStates.Clear();
        if (isOnline)
        {
            // This player's device gets assigned once the lobby says which card is theirs
            isKBMInput.Clear();
            for (int i = 0; i < numberOfPlayers; ++i)
            {
                playerInputStates.Add(new PlayerInputState(i, false, null));
                isKBMInput.Add(false);
            }
        }
        else if (DataTransferManager.isKBMInput != null && DataTransferManager.isKBMInput.Count == numberOfPlayers)
        {
            int gamepadIndex = 0;
            for (int i = 0; i < numberOfPlayers; ++i)
            {
                bool kbm = DataTransferManager.isKBMInput[i];
                InputDevice dev;
                if (kbm)
                {
                    dev = Keyboard.current;
                }
                else if (gamepadIndex < Gamepad.all.Count)
                {
                    dev = Gamepad.all[gamepadIndex++];
                }
                else
                {
                    // No gamepad available for this player slot, so log it instead of silently assigning null
                    Debug.LogWarning($"[CharacterSelectManager] No gamepad available for Player {i + 1}. Their cursor will be inactive until a controller is connected.");
                    dev = null;
                }
                playerInputStates.Add(new PlayerInputState(i, kbm, dev));
            }
            isKBMInput = new List<bool>(DataTransferManager.isKBMInput);
        }
        else
        {
            for (int i = 0; i < numberOfPlayers; ++i)
            {
                InputDevice dev;
                if (i < Gamepad.all.Count)
                {
                    dev = Gamepad.all[i];
                }
                else
                {
                    // No gamepad available for this player slot, so log it instead of silently assigning null
                    Debug.LogWarning($"[CharacterSelectManager] No gamepad available for Player {i + 1}. Their cursor will be inactive until a controller is connected.");
                    dev = null;
                }
                playerInputStates.Add(new PlayerInputState(i, false, dev));
            }
            isKBMInput.Clear();
            foreach (var state in playerInputStates) isKBMInput.Add(state.isKBM);
        }

        if (isOnline) return;

        // From here on LocalPlayerDevices decides who has which device, and keeps that going into the match
        LocalPlayerDevices.Configure(isKBMInput);
        foreach (PlayerInputState state in playerInputStates)
        {
            state.isKBM = LocalPlayerDevices.IsUsingKeyboard(state.playerIndex);
            state.device = state.isKBM ? Keyboard.current : LocalPlayerDevices.GetGamepad(state.playerIndex);
        }

        // The keyboard player's cursor follows the mouse, which the main menu can leave locked in the middle of the screen
        MenuMouse.Release();
    }

    private void CreatePlayerCursors()
    {
        Transform[] cursorPrefabs = new Transform[] { cursor1Prefab, cursor2Prefab, cursor3Prefab, cursor4Prefab };

        playerCursors.Clear();

        for (int i = 0; i < numberOfPlayers; ++i)
        {
            Transform prefab = (i < cursorPrefabs.Length) ? cursorPrefabs[i] : null;
            if (prefab == null)
            {
                Debug.LogWarning($"Cursor prefab for player {i + 1} not assigned in CharacterSelectManager!");
                // Push a null placeholder so playerCursors stays index-aligned with playerInputStates
                playerCursors.Add(null);
                continue;
            }

            Transform cursor = Instantiate(prefab, mainCanvas.transform);
            cursor.name = $"Cursor_Player{i}";
            MenuMouse.MakeClickThrough(cursor.gameObject);

            // Color cursors per player
            Image cursorImage = cursor.GetComponent<Image>();
            if (cursorImage != null)
                cursorImage.color = GetPlayerColor(i);

            // Pivot (0, 1) = top-left corner.
            RectTransform rt = cursor.GetComponent<RectTransform>();
            if (rt != null)
                rt.pivot = new Vector2(0f, 1f);

            cursorBaseScales[i] = cursor.localScale;
            playerCursors.Add(cursor);
        }
    }

    private void UpdatePlayerInput(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerInputStates.Count) return;
        PlayerInputState state = playerInputStates[playerIndex];

        RefreshPlayerDevice(playerIndex, state);

        if (state.isKBM && Mouse.current != null)
        {
            Keyboard keyboard = Keyboard.current;
            Vector2 keys = MenuNavigation.Read(keyboard);
            bool keyPress = keyboard != null && (keyboard.enterKey.wasPressedThisFrame
                || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame);

            // The arrow keys or WASD move between targets the same as a controller does, until the mouse is moved again
            if (MenuMouse.UsedThisFrame()) usingKeys[playerIndex] = false;
            else if (!usingKeys[playerIndex] && (keys != Vector2.zero || keyPress) && !StartUsingKeys(playerIndex, state, keys)) keyPress = false;

            if (usingKeys[playerIndex])
            {
                state.inputDirection = keys;
                if (keyPress) PressTarget(playerIndex, state);
                return;
            }

            state.cursorPosition = Mouse.current.position.ReadValue();
            UpdateMouseHover(playerIndex, state.cursorPosition);

            // Clicks whatever is under the mouse
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                PlayCursorPressAnimation(playerIndex);

                int targetIndex = currentTargetIndex[playerIndex];
                if (targetIndex >= 0 && TryActivateTargetAtIndex(targetIndex, playerIndex))
                    AudioManager.PlayButtonSelectSound();
            }
        }
        else
        {
            Gamepad pad = state.device as Gamepad;
            if (pad != null)
            {
                // Read stick direction but do not freely move the cursor. Directional input
                // will be used to snap between selectable UI targets instead.
                state.inputDirection = MenuNavigation.Read(pad);

                if (pad.aButton.wasPressedThisFrame) PressTarget(playerIndex, state);

                // Start does the same as the Start Game button, once everyone has picked a bird
                bool settingsOpen = matchSettings != null && matchSettings.IsMenuOpen;
                if (!isOnline && !settingsOpen && pad.startButton.wasPressedThisFrame)
                    BeginMatch();
            }
        }
    }

    // Presses whatever the player's cursor is on: A on a controller, or Enter or Space on the keyboard
    private void PressTarget(int playerIndex, PlayerInputState state)
    {
        // Snap cursor position to current desired target before pressing
        if (currentTargetIndex[playerIndex] >= 0)
            state.cursorPosition = desiredScreenPositions[playerIndex];

        PlayCursorPressAnimation(playerIndex);

        int targetIndex = currentTargetIndex[playerIndex];
        if (targetIndex >= 0 && TryActivateTargetAtIndex(targetIndex, playerIndex))
            AudioManager.PlayButtonSelectSound();
        else
            HandlePlayerButtonPress(playerIndex);
    }

    // Switches the keyboard player from the mouse to the keys. They carry on from whatever the mouse was on. If it
    // wasn't on anything, the cursor goes to the nearest target and this press does nothing else, which this returns
    // false for.
    private bool StartUsingKeys(int playerIndex, PlayerInputState state, Vector2 keys)
    {
        usingKeys[playerIndex] = true;
        if (currentTargetIndex[playerIndex] >= 0) return true;

        int closest = FindClosestSelectableIndex(state.cursorPosition);
        currentTargetIndex[playerIndex] = closest;
        currentSelectable[playerIndex] = closest >= 0 && closest < uiSelectables.Count ? uiSelectables[closest] : null;
        if (closest >= 0) desiredScreenPositions[playerIndex] = GetPreferredScreenPosition(uiTargets[closest]);

        // Uses up this push of the keys, so holding them waits before moving on
        navigation[playerIndex].ShouldMove(MenuNavigation.ToDirection(keys, inputDeadzone));
        return false;
    }

    // Picks up whichever of the player's devices they used last, so they can swap between mouse and controller (or
    // pick up a new controller) at any time.
    private void RefreshPlayerDevice(int playerIndex, PlayerInputState state)
    {
        bool wasKBM = state.isKBM;

        if (isOnline)
        {
            // Online, this machine's one player owns every device on it
            state.isKBM = LocalPlayerDevices.KeyboardUsedLast || (Gamepad.all.Count == 0 && Mouse.current != null);
            state.device = state.isKBM ? Keyboard.current : (LocalPlayerDevices.LastUsedGamepad ?? (Gamepad.all.Count > 0 ? Gamepad.all[0] : null));
        }
        else
        {
            state.isKBM = LocalPlayerDevices.IsUsingKeyboard(playerIndex) && Mouse.current != null;
            state.device = state.isKBM ? Keyboard.current : LocalPlayerDevices.GetGamepad(playerIndex);
        }

        if (state.isKBM && !wasKBM)
        {
            // The mouse drives this cursor now, so it has to be free to move
            MenuMouse.Release();
        }
        else if (!state.isKBM && wasKBM)
        {
            // Back on a controller: start from whatever is under the cursor rather than wherever the stick last left off
            int closest = FindClosestSelectableIndex(state.cursorPosition);
            currentTargetIndex[playerIndex] = closest;
            currentSelectable[playerIndex] = closest >= 0 && closest < uiSelectables.Count ? uiSelectables[closest] : null;
            if (closest >= 0) desiredScreenPositions[playerIndex] = GetPreferredScreenPosition(uiTargets[closest]);
        }
    }

    private void UpdatePlayerCursor(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerCursors.Count) return;
        if (playerIndex >= playerInputStates.Count) return;

        // Guard against null placeholder slots (cursor prefab was missing for this player)
        Transform cursor = playerCursors[playerIndex];
        if (cursor == null) return;

        PlayerInputState state = playerInputStates[playerIndex];

        // On the mouse, the cursor goes exactly where the mouse is
        if (state.isKBM && !usingKeys[playerIndex])
        {
            Vector2 screenPos = state.cursorPosition;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                mainCanvas.GetComponent<RectTransform>(),
                screenPos,
                mainCanvas.worldCamera,
                out Vector2 localPosKBM
            );
            RectTransform cursorRect = cursor.GetComponent<RectTransform>();
            cursorRect.localPosition = localPosKBM;
            cursorRect.localRotation = Quaternion.identity;
            return;
        }

        // Gamepad or keys: handle directional snapping
        Vector2Int direction = MenuNavigation.ToDirection(state.inputDirection, inputDeadzone);

        // When stick is pushed beyond deadzone, attempt to navigate using Selectable.navigation
        if (navigation[playerIndex].ShouldMove(direction) && uiSelectables.Count > 0)
        {
            Selectable cur = currentSelectable[playerIndex];
            if (cur == null)
            {
                int selIdx = FindClosestSelectableIndex(state.cursorPosition);
                if (selIdx >= 0)
                {
                    cur = uiSelectables[selIdx];
                    currentSelectable[playerIndex] = cur;
                    currentTargetIndex[playerIndex] = selIdx;
                    desiredScreenPositions[playerIndex] = GetPreferredScreenPosition(uiTargets[selIdx]);
                }
            }

            if (cur != null)
            {
                Navigation nav = cur.navigation;
                Selectable next = direction.x > 0 ? nav.selectOnRight
                    : direction.x < 0 ? nav.selectOnLeft
                    : direction.y > 0 ? nav.selectOnUp
                    : nav.selectOnDown;

                // No link that way, or one to something that isn't showing (like the settings behind the
                // Match Settings button while they're closed): the nearest target that way instead
                int idx = next != null ? uiSelectables.IndexOf(next) : -1;
                if (idx < 0) idx = FindClosestTargetInDirection(currentTargetIndex[playerIndex], direction);

                if (idx >= 0 && idx != currentTargetIndex[playerIndex])
                {
                    currentTargetIndex[playerIndex] = idx;
                    currentSelectable[playerIndex] = uiSelectables[idx];
                    desiredScreenPositions[playerIndex] = GetPreferredScreenPosition(uiTargets[idx]);
                    isHoveringTarget[playerIndex] = false;
                    AudioManager.PlayButtonHoverSound();
                    // Also update EventSystem selection for consistency
                    if (EventSystem.current != null && uiSelectables[idx] != null)
                        EventSystem.current.SetSelectedGameObject(uiSelectables[idx].gameObject);
                }
            }
        }

        // If we have a target, compute desired position; otherwise hold current position
        Vector2 desiredScreen = state.cursorPosition;
        int tidx = currentTargetIndex[playerIndex];
        if (tidx >= 0 && tidx < uiTargets.Count)
        {
            desiredScreen = GetPreferredScreenPosition(uiTargets[tidx]);
            desiredScreenPositions[playerIndex] = desiredScreen;
        }

        MoveCursorToDesiredPosition(playerIndex, cursor);
    }

    // Online, other players' cursors go wherever those players last said they were.
    // They stay hidden until then, which also means AI cards never get a cursor.
    private void UpdateRemoteCursor(int slot, bool settingsOpen)
    {
        Transform cursor = playerCursors[slot];
        if (cursor == null) return;

        // The settings overlay only shows the cursor of whoever opened it
        bool visible = remoteCursorKnown[slot] && !settingsOpen;
        cursor.gameObject.SetActive(visible);
        if (!visible)
        {
            isHoveringTarget[slot] = false;
            return;
        }

        // Which target they're on is worked out here since each screen's list of targets is different.
        // It gives their cursor the same bobbing and fanning out as a local one.
        Vector2 reported = GetRemoteCursorScreenPosition(slot);
        int closest = FindClosestSelectableIndex(reported);
        bool onTarget = closest >= 0 && Vector2.Distance(GetPreferredScreenPosition(uiTargets[closest]), reported) <= cursorHoverThreshold;

        currentTargetIndex[slot] = onTarget ? closest : -1;
        desiredScreenPositions[slot] = onTarget ? GetPreferredScreenPosition(uiTargets[closest]) : reported;
        MoveCursorToDesiredPosition(slot, cursor);
    }

    private Vector2 GetRemoteCursorScreenPosition(int slot)
    {
        return new Vector2(remoteCursorFractions[slot].x * Screen.width, remoteCursorFractions[slot].y * Screen.height);
    }

    // Called with the latest position of a player's cursor, which includes this player's own.
    public void SetRemoteCursor(int slot, Vector2 screenFraction)
    {
        if (!isOnline || slot == localOnlineSlot || slot >= remoteCursorFractions.Length) return;

        remoteCursorFractions[slot] = screenFraction;

        // Start out where they are, instead of gliding over from the middle of the screen
        if (!remoteCursorKnown[slot])
        {
            remoteCursorKnown[slot] = true;
            playerInputStates[slot].cursorPosition = GetRemoteCursorScreenPosition(slot);
        }
    }

    // This keeps sending even when the cursor is still, since any one of these could get lost
    private void SendLocalCursor()
    {
        if (localOnlineSlot < 0 || Time.time < nextCursorSendTime) return;

        StartNetworkedLobbyForNumPlayers lobby = StartNetworkedLobbyForNumPlayers.Instance;
        if (lobby == null || !lobby.IsSpawned) return;

        nextCursorSendTime = Time.time + cursorSendInterval;

        Vector2 position = playerInputStates[localOnlineSlot].cursorPosition;
        lobby.SendCursorRpc(new Vector2(position.x / Screen.width, position.y / Screen.height));
    }

    private void MoveCursorToDesiredPosition(int playerIndex, Transform cursor)
    {
        PlayerInputState state = playerInputStates[playerIndex];
        int tidx = currentTargetIndex[playerIndex];

        // Smoothly interpolate the internal cursor screen position toward the desired position
        float t = Mathf.Clamp01(Time.deltaTime / Mathf.Max(0.0001f, cursorMoveSmoothTime));
        state.cursorPosition = Vector2.Lerp(state.cursorPosition, desiredScreenPositions[playerIndex], t);

        // Check hovering threshold (close enough to snap into hover state)
        float dist = Vector2.Distance(state.cursorPosition, desiredScreenPositions[playerIndex]);
        isHoveringTarget[playerIndex] = (tidx >= 0 && dist <= cursorHoverThreshold);

        Vector2 finalScreenPos = state.cursorPosition;

        // When hovering, pin to preferred position and add diagonal bobbing
        if (isHoveringTarget[playerIndex])
        {
            finalScreenPos = desiredScreenPositions[playerIndex];
            float phase = (Time.time * hoverBobFrequency) % 1f;
            float intensity;
            if (phase < 0.5f)
            {
                float normalized = phase / 0.5f;
                intensity = normalized * normalized; // accelerate into the button
            }
            else
            {
                float normalized = (phase - 0.5f) / 0.5f;
                intensity = 1f - (normalized * normalized); // decelerate away
            }
            Vector2 bob = new Vector2(-intensity, -intensity) * hoverBobAmplitude;
            finalScreenPos += bob;

            // Clamp to screen bounds
            float margin = 4f;
            finalScreenPos.x = Mathf.Clamp(finalScreenPos.x, margin, Screen.width - margin);
            finalScreenPos.y = Mathf.Clamp(finalScreenPos.y, margin, Screen.height - margin);
        }

        // Convert final screen position to canvas local and apply
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            mainCanvas.GetComponent<RectTransform>(),
            finalScreenPos,
            mainCanvas.worldCamera,
            out Vector2 localPos
        );

        cursor.GetComponent<RectTransform>().localPosition = localPos;

        // If multiple players hover the same target, rotate each cursor around its top-left anchor
        if (tidx >= 0 && isHoveringTarget[playerIndex])
        {
            List<int> overlappingPlayers = new List<int>();
            for (int i = 0; i < playerInputStates.Count; ++i)
            {
                if (i == playerIndex) continue;
                if (playerInputStates[i] == null) continue;
                if (currentTargetIndex[i] == tidx && isHoveringTarget[i])
                    overlappingPlayers.Add(i);
            }

            Quaternion desiredRotation = Quaternion.identity;
            if (overlappingPlayers.Count > 0)
            {
                overlappingPlayers.Add(playerIndex);
                overlappingPlayers.Sort();
                int position = overlappingPlayers.IndexOf(playerIndex);
                int count = overlappingPlayers.Count;
                float angle = (position - (count - 1) * 0.5f) * 30f;
                desiredRotation = Quaternion.Euler(0f, 0f, angle);
            }

            RectTransform cursorRect = cursor.GetComponent<RectTransform>();
            cursorRect.localRotation = Quaternion.Slerp(cursorRect.localRotation, desiredRotation, Mathf.Clamp01(Time.deltaTime / Mathf.Max(0.0001f, cursorRotationSmoothTime)));
        }
        else
        {
            RectTransform cursorRect = cursor.GetComponent<RectTransform>();
            cursorRect.localRotation = Quaternion.Slerp(cursorRect.localRotation, Quaternion.identity, Mathf.Clamp01(Time.deltaTime / Mathf.Max(0.0001f, cursorRotationSmoothTime)));
        }
    }

    // Collect BirdSelectButton rects and other Buttons under the main canvas as snap targets
    public void CollectUITargets()
    {
        uiTargets.Clear();
        uiSelectables.Clear();

        // If the overlay is open, restrict snap targets strictly to the settings overlay panel
        Transform searchRoot = (matchSettings != null && matchSettings.IsMenuOpen && matchSettings.transform != null) 
            ? matchSettings.transform 
            : mainCanvas.transform;

        Selectable[] selectables = searchRoot.GetComponentsInChildren<Selectable>(false);
        foreach (var s in selectables)
        {
            RectTransform rt = GetCursorTargetRect(s);
            if (rt != null && !uiTargets.Contains(rt))
            {
                uiTargets.Add(rt);
                uiSelectables.Add(s);
            }
        }

        // The toggle button that opens/closes the overlay usually lives outside the
        // overlay's own subtree, so add it back in as a snap target while open.
        if (matchSettings != null && matchSettings.IsMenuOpen &&
            matchSettings.MatchSettingsButtonRef != null)
        {
            Button toggleButton = matchSettings.MatchSettingsButtonRef;
            RectTransform toggleRect = GetCursorTargetRect(toggleButton);
            if (toggleRect != null && !uiTargets.Contains(toggleRect))
            {
                uiTargets.Add(toggleRect);
                uiSelectables.Add(toggleButton);
            }
        }

        // Include BirdSelectButtons if not on overlay
        if (matchSettings == null || !matchSettings.IsMenuOpen)
        {
            BirdSelectButton[] birdButtons = FindObjectsByType<BirdSelectButton>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var b in birdButtons)
            {
                RectTransform rt = b.GetComponent<RectTransform>();
                if (rt != null && !uiTargets.Contains(rt))
                {
                    uiTargets.Add(rt);
                    uiSelectables.Add(null);
                }
            }
        }

        // The list changed, so each player's place in it did too. Anyone whose target isn't showing any more starts
        // again from whatever's nearest their cursor.
        for (int i = 0; i < currentTargetIndex.Length; ++i)
        {
            int index = currentSelectable[i] != null ? uiSelectables.IndexOf(currentSelectable[i]) : -1;
            currentTargetIndex[i] = index;
            if (index < 0) currentSelectable[i] = null;
        }
    }

    // Returns the preferred screen-space position for a target: use the transform center and clamp to screen bounds.
    private Vector2 GetPreferredScreenPosition(RectTransform rt)
    {
        if (rt == null) return new Vector2(Screen.width / 2f, Screen.height / 2f);

        Vector2 center = RectTransformUtility.WorldToScreenPoint(mainCanvas.worldCamera, rt.position);
        float margin = 6f;
        center.x = Mathf.Clamp(center.x, margin, Screen.width - margin);
        center.y = Mathf.Clamp(center.y, margin, Screen.height - margin);
        return center;
    }

    // The nearest target that way from the given one, for when it has no link in that direction
    private int FindClosestTargetInDirection(int fromIndex, Vector2Int direction)
    {
        if (fromIndex < 0 || fromIndex >= uiTargets.Count) return -1;

        return MenuNavigation.ClosestInDirection(GetPreferredScreenPosition(uiTargets[fromIndex]), direction, uiTargets.Count, i =>
        {
            Selectable selectable = uiSelectables[i];
            bool usable = i != fromIndex && uiTargets[i] != null && uiTargets[i].gameObject.activeInHierarchy
                && (selectable == null || selectable.IsInteractable());
            return usable ? GetPreferredScreenPosition(uiTargets[i]) : null;
        });
    }

    // Find the closest selectable index to a screen point (used for initial placement and fallbacks)
    private int FindClosestSelectableIndex(Vector2 fromPoint)
    {
        if (uiTargets == null || uiTargets.Count == 0) return -1;
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < uiTargets.Count; ++i)
        {
            Vector2 p = GetPreferredScreenPosition(uiTargets[i]);
            float d = (p - fromPoint).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    // Cursor press animation
    // Triggers the shrink and bounce animation for a player's cursor.
    private void PlayCursorPressAnimation(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerCursors.Count) return;

        // Guard against null placeholder slots (cursor prefab was missing for this player)
        if (playerCursors[playerIndex] == null) return;

        if (cursorAnimCoroutines[playerIndex] != null)
        {
            StopCoroutine(cursorAnimCoroutines[playerIndex]);
            playerCursors[playerIndex].localScale = Vector3.one; // reset before restarting
        }

        cursorAnimCoroutines[playerIndex] = StartCoroutine(CursorPressRoutine(playerIndex));
    }

    private IEnumerator CursorPressRoutine(int playerIndex)
    {
        Transform cursor = playerCursors[playerIndex];
        Vector3 baseScale = cursorBaseScales[playerIndex];
        Vector3 pressedScale = baseScale * cursorPressScale;

        // Phase 1: shrink down to cursorPressScale * base scale
        float elapsed = 0f;
        while (elapsed < cursorShrinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / cursorShrinkDuration);
            cursor.localScale = Vector3.Lerp(baseScale, pressedScale, t);
            yield return null;
        }
        cursor.localScale = pressedScale;

        // Phase 2: bounce back, briefly overshooting base scale before settling
        elapsed = 0f;
        while (elapsed < cursorBounceDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / cursorBounceDuration);
            Vector3 baseLerp = Vector3.Lerp(pressedScale, baseScale, t);
            float overshoot = Mathf.Sin(t * Mathf.PI) * (cursorBounceOvershoot - 1f);
            cursor.localScale = baseLerp + baseScale * overshoot;
            yield return null;
        }

        cursor.localScale = baseScale; // snap clean
        cursorAnimCoroutines[playerIndex] = null;
    }

    private void HandlePlayerButtonPress(int playerIndex)
    {
        if (playerIndex >= playerInputStates.Count) return;

        int targetIndex = currentTargetIndex[playerIndex];
        if (targetIndex >= 0 && TryActivateTargetAtIndex(targetIndex, playerIndex))
            return;

        Vector2 screenPos = playerInputStates[playerIndex].cursorPosition;
        PointerEventData pointerData = new(EventSystem.current) { position = screenPos };
        List<RaycastResult> results = new();
        EventSystem.current.RaycastAll(pointerData, results);

        foreach (RaycastResult result in results)
        {
            BirdSelectButton birdButton = result.gameObject.GetComponent<BirdSelectButton>();
            if (birdButton != null)
            {
                birdButton.OnPressed(playerIndex);
                AudioManager.PlayButtonSelectSound();
                return;
            }

            Button uiButton = result.gameObject.GetComponent<Button>();
            if (uiButton != null)
            {
                uiButton.onClick.Invoke();
                AudioManager.PlayButtonSelectSound();
                return;
            }
        }
    }

    // Points the player at whatever target is under the mouse, which is what a click then presses. The EventSystem's
    // input module is off in this scene, so this also gives the target its highlight.
    private void UpdateMouseHover(int playerIndex, Vector2 screenPosition)
    {
        // Only a cursor snapped onto a target bobs and fans out from the others
        isHoveringTarget[playerIndex] = false;

        int hovered = FindTargetUnderPointer(screenPosition);
        if (hovered == currentTargetIndex[playerIndex]) return;

        currentTargetIndex[playerIndex] = hovered;
        currentSelectable[playerIndex] = hovered >= 0 && hovered < uiSelectables.Count ? uiSelectables[hovered] : null;
        if (hovered < 0) return;

        desiredScreenPositions[playerIndex] = GetPreferredScreenPosition(uiTargets[hovered]);
        if (EventSystem.current != null && currentSelectable[playerIndex] != null)
            EventSystem.current.SetSelectedGameObject(currentSelectable[playerIndex].gameObject);
        AudioManager.PlayButtonHoverSound();
    }

    // The uiTargets index of what's under a screen position, or -1 if there's nothing there
    private int FindTargetUnderPointer(Vector2 screenPosition)
    {
        if (EventSystem.current != null)
        {
            PointerEventData pointerData = new(EventSystem.current) { position = screenPosition };
            List<RaycastResult> results = new();
            EventSystem.current.RaycastAll(pointerData, results);

            // The first thing hit that's part of a target, going from the top down
            foreach (RaycastResult result in results)
            {
                for (Transform t = result.gameObject.transform; t != null; t = t.parent)
                {
                    int index = FindTargetIndexForGameObject(t.gameObject);
                    if (index >= 0) return index;
                }
            }
        }

        // Targets with nothing on them that can be hit by a raycast
        for (int i = 0; i < uiTargets.Count; ++i)
        {
            if (uiTargets[i] != null && uiTargets[i].gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(uiTargets[i], screenPosition, mainCanvas.worldCamera))
                return i;
        }

        return -1;
    }

    private bool TryActivateTargetAtIndex(int index, int playerIndex)
    {
        if (index < 0 || index >= uiTargets.Count) return false;

        Selectable selectable = (index < uiSelectables.Count) ? uiSelectables[index] : null;
        if (TryActivateSelectable(selectable, playerIndex))
            return true;

        RectTransform rt = uiTargets[index];
        if (rt == null) return false;

        BirdSelectButton birdButton = rt.GetComponent<BirdSelectButton>();
        if (birdButton != null)
        {
            birdButton.OnPressed(playerIndex);
            return true;
        }

        Button uiButton = rt.GetComponent<Button>();
        if (uiButton != null)
        {
            uiButton.onClick.Invoke();
            return true;
        }

        // Also check children if the button component is nested.
        birdButton = rt.GetComponentInChildren<BirdSelectButton>(true);
        if (birdButton != null)
        {
            birdButton.OnPressed(playerIndex);
            return true;
        }

        uiButton = rt.GetComponentInChildren<Button>(true);
        if (uiButton != null)
        {
            uiButton.onClick.Invoke();
            return true;
        }

        return false;
    }

    private bool TryActivateSelectable(Selectable selectable, int playerIndex)
    {
        if (selectable == null) return false;

        // The button itself always opens it for player 1, so this makes it open for whoever pressed it
        if (matchSettings != null && selectable == matchSettings.MatchSettingsButtonRef)
        {
            ToggleMatchSettings(playerIndex);
            return true;
        }

        if (selectable.TryGetComponent<BirdSelectButton>(out BirdSelectButton birdButton))
        {
            birdButton.OnPressed(playerIndex);
            return true;
        }

        if (selectable.TryGetComponent<Button>(out Button uiButton))
        {
            uiButton.onClick.Invoke();
            return true;
        }

        // Use EventSystem submit as a final fallback for interactable Selectables.
        if (EventSystem.current != null && selectable.IsInteractable())
        {
            BaseEventData eventData = new BaseEventData(EventSystem.current);
            ExecuteEvents.Execute(selectable.gameObject, eventData, ExecuteEvents.submitHandler);
            return true;
        }

        return false;
    }

    public void ResizePlayerLists(int count)
    {
        numberOfPlayers = Mathf.Clamp(count, 1, 4);

        while (chosenBirdIndices.Count < numberOfPlayers) chosenBirdIndices.Add(0);
        while (isKBMInput.Count < numberOfPlayers)        isKBMInput.Add(true);
        while (playerReady.Count < numberOfPlayers)        playerReady.Add(false);
        while (chosenBirdIndices.Count > numberOfPlayers) chosenBirdIndices.RemoveAt(chosenBirdIndices.Count - 1);
        while (isKBMInput.Count > numberOfPlayers)         isKBMInput.RemoveAt(isKBMInput.Count - 1);
        while (playerReady.Count > numberOfPlayers)        playerReady.RemoveAt(playerReady.Count - 1);
    }

    /// <summary>
    /// EJ: Alexa has not yet told me which player will be what color, 
    /// so for now I'm just assigning some arbitrary colors to the cursors based on player index, 
    /// but this can be changed to whatever. 
    /// </summary>
    private Color GetPlayerColor(int playerIndex)
    {
        return playerIndex switch
        {
            0 => Color.cyan,
            1 => Color.yellow,
            2 => Color.magenta,
            3 => Color.green,
            _ => Color.white
        };
    }

    public void SetPlayerBirdIndex(int playerIndex, int birdIndex)
    {
        if (playerIndex < 0 || playerIndex >= chosenBirdIndices.Count) return;
        if (birdIndex < 0 || birdIndex >= availableBirds.Count) return;

        if (isOnline)
        {
            // The card updates once the host has it, the same way everyone else sees it
            StartNetworkedLobbyForNumPlayers.Instance.PickBirdRpc(availableBirds[birdIndex]);
            return;
        }

        chosenBirdIndices[playerIndex] = birdIndex;
        playerReady[playerIndex] = true;
        UpdatePlayerReadyUI(playerIndex);
        UpdatePlayerBirdUI(playerIndex);
        UpdatePlayerOverlay(playerIndex);
        CheckAllPlayersReady();
    }

    private void CheckAllPlayersReady()
    {
        if (isOnline) return;

        bool all = true;
        for (int i = 0; i < playerReady.Count; ++i)
        {
            if (!playerReady[i]) { all = false; break; }
        }

        if (goButton != null) goButton.enabled = all;

        if (!all)
            for (int i = 0; i < playerReady.Count; ++i)
                if (!playerReady[i]) Debug.Log($"Player {i + 1} is not ready yet.");
        else
            Debug.Log("All players ready - GO button shown");
            AudioManager.PlayBuffStartSound();
    }

    private void UpdatePlayerReadyUI(int playerIndex)
    {
        RawImage img = playerIndex switch
        {
            0 => p1Ready,
            1 => p2Ready,
            2 => p3Ready,
            3 => p4Ready,
            _ => null
        };
        if (img != null) img.enabled = playerReady[playerIndex];
    }

    public BirdType GetSelectedBird(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= chosenBirdIndices.Count) return BirdType.OTHER;
        int idx = chosenBirdIndices[playerIndex];
        if (idx < 0 || idx >= availableBirds.Count) return BirdType.OTHER;
        return availableBirds[idx];
    }

    /// <summary>
    /// Updates the player icon when a bird is selected.
    /// </summary>
    protected virtual void UpdatePlayerBirdUI(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= chosenBirdIndices.Count) return;

        BirdType selectedBird = availableBirds[chosenBirdIndices[playerIndex]];
        AudioManager.PlayBirdSound(selectedBird, SoundType.HAPPY);

        RawImage birdRawImage = GetBirdTexture(selectedBird);
        RawImage playerIcon = GetPlayerIcon(playerIndex);

        if (playerIcon != null && birdRawImage != null)
        {
            playerIcon.texture = birdRawImage.texture;

            RectTransform birdRect = birdRawImage.GetComponent<RectTransform>();
            RectTransform iconRect = playerIcon.GetComponent<RectTransform>();
            if (birdRect != null && iconRect != null)
            {
                iconRect.sizeDelta = birdRect.sizeDelta * 1.2f;
                iconRect.localScale = birdRect.localScale * 1.2f;
            }
        }

        string birdName = selectedBird.ToString();
        TMP_Text nameText = playerIndex switch
        {
            0 => blue1Name,
            1 => blue2Name,
            2 => pink1Name,
            3 => pink2Name,
            _ => null
        };
        if (nameText != null) nameText.text = birdName;

        // Trigger bounce on the player icon
        if (playerIcon != null)
        {
            if (iconBounceCoroutines[playerIndex] != null)
                StopCoroutine(iconBounceCoroutines[playerIndex]);
            iconBounceCoroutines[playerIndex] = StartCoroutine(BirdIconBounceRoutine(playerIndex, playerIcon.GetComponent<RectTransform>()));
        }
    }

    private IEnumerator BirdIconBounceRoutine(int playerIndex, RectTransform iconRect)
    {
        if (iconRect == null) yield break;

        Vector3 originalScale = iconRect.localScale;

        // Phase 1: shrink down
        float elapsed = 0f;
        while (elapsed < iconShrinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / iconShrinkDuration);
            float s = Mathf.Lerp(1f, iconPressScale, t);
            iconRect.localScale = originalScale * s;
            yield return null;
        }
        iconRect.localScale = originalScale * iconPressScale;

        // Phase 2: bounce back with overshoot
        // sin(t * π) peaks at t = 0.5, giving a smooth overshoot arc
        elapsed = 0f;
        while (elapsed < iconBounceDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / iconBounceDuration);
            float baseScale = Mathf.Lerp(iconPressScale, 1f, t);
            float overshoot = Mathf.Sin(t * Mathf.PI) * (iconBounceOvershoot - 1f);
            float s = baseScale + overshoot;
            iconRect.localScale = originalScale * s;
            yield return null;
        }

        iconRect.localScale = originalScale; // snap clean
        iconBounceCoroutines[playerIndex] = null;
    }

    private RawImage GetPlayerIcon(int playerIndex)
    {
        return playerIndex switch
        {
            0 => blue1Icon,
            1 => blue2Icon,
            2 => pink1Icon,
            3 => pink2Icon,
            _ => null
        };
    }

    private RawImage GetBirdTexture(BirdType birdType)
    {
        return birdType switch
        {
            BirdType.PENGUIN => penguinTexture,
            BirdType.CROW => crowTexture,
            BirdType.SCISSORTAIL => scissortailTexture,
            BirdType.LOVEBIRD => lovebirdTexture,
            BirdType.DODO => dodoTexture,
            BirdType.PELICAN => pelicanTexture,
            BirdType.SEAGULL => seagullTexture,
            BirdType.OWL => owlTexture,
            BirdType.TOUCAN => toucanTexture,
            BirdType.PUKEKO => pukekoTexture,
            BirdType.KIWI => kiwiTexture,
            BirdType.CHICKEN => chickenTexture,
            BirdType.OSTRICH => ostrichTexture,
            BirdType.EAGLE => eagleTexture,
            BirdType.MACAW => macawTexture,
            BirdType.PHOENIX => phoenixTexture,
            BirdType.ROBOPIGEON => robopigeonTexture,
            BirdType.HUMMINGBIRD => hummingbirdTexture,
            BirdType.SHIMAENAGA => shimaenagaTexture,
            BirdType.OTHER => randomTexture,
            _ => null
        };
    }

    // Null for random (BirdType.OTHER)
    private BirdData GetBirdData(BirdType birdType)
    {
        BirdDatabase birdDatabase = database != null ? database : BirdDatabase.Instance;
        return birdDatabase != null ? birdDatabase.GetBirdData(birdType) : null;
    }

    private CanvasGroup GetPlayerOverlay(int playerIndex)
    {
        return playerIndex switch
        {
            0 => p1Overlay,
            1 => p2Overlay,
            2 => p3Overlay,
            3 => p4Overlay,
            _ => null
        };
    }

    private void UpdatePlayerOverlay(int playerIndex)
    {
        // Get the overlay and indicators for this player
        CanvasGroup overlay = GetPlayerOverlay(playerIndex);
        Transform speedIndicators = overlay.transform.Find("SpeedIndicators");
        Transform jumpIndicators = overlay.transform.Find("JumpIndicators");
        Transform strengthIndicators = overlay.transform.Find("StrengthIndicators");

        // Get the bird data for the chosen bird
        BirdType bird = GetSelectedBird(playerIndex);
        BirdData data = GetBirdData(bird);

        // Random shows empty bars
        int speedBars = data != null ? BirdData.ToBars(data.groundSpeed) : 0;
        int jumpBars = data != null ? BirdData.ToBars(data.jumpForce) : 0;
        int strengthBars = data != null ? BirdData.ToBars(data.strength) : 0;

        // Update overlay using bird data
        for (int i = 0; i < BirdData.MaxStatBars; i++)
        {
            speedIndicators.Find("Speed" + (i + 1)).GetComponent<RawImage>().texture = i < speedBars ? spIndicator : eIndicator;
            jumpIndicators.Find("Jump" + (i + 1)).GetComponent<RawImage>().texture = i < jumpBars ? jIndicator : eIndicator;
            strengthIndicators.Find("Strength" + (i + 1)).GetComponent<RawImage>().texture = i < strengthBars ? strIndicator : eIndicator;
        }

        // Abilities, for an overlay that has somewhere to show them. Add any of these as children of the overlay
        // (they can be nested) and they fill themselves in: OffensiveName, OffensiveDescription, OffensiveIcon,
        // and the same three starting with Defensive.
        ShowAbility(overlay.transform, "Offensive", data != null ? data.offensive : null);
        ShowAbility(overlay.transform, "Defensive", data != null ? data.defensive : null);
    }

    private static void ShowAbility(Transform overlay, string prefix, AbilityInfo ability)
    {
        TMP_Text nameText = FindDescendant(overlay, prefix + "Name")?.GetComponent<TMP_Text>();
        if (nameText != null) nameText.text = ability != null ? ability.name : "?";

        TMP_Text descriptionText = FindDescendant(overlay, prefix + "Description")?.GetComponent<TMP_Text>();
        if (descriptionText != null) descriptionText.text = ability != null ? ability.FormattedDescription : "";

        RawImage iconImage = FindDescendant(overlay, prefix + "Icon")?.GetComponent<RawImage>();
        if (iconImage != null)
        {
            iconImage.texture = ability != null ? ability.icon : null;
            iconImage.enabled = iconImage.texture != null;
        }
    }

    private static Transform FindDescendant(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;
            Transform found = FindDescendant(child, childName);
            if (found != null) return found;
        }
        return null;
    }

    private void CheckOverlayToggle(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerInputStates.Count)
            return;

        Gamepad gamepad = playerInputStates[playerIndex].device as Gamepad;
        if (gamepad == null)
            return;

        // Y opens and closes the match settings overlay for this player.
        if (gamepad.yButton.wasPressedThisFrame && matchSettings != null)
        {
            matchSettings.ToggleForPlayer(playerIndex);
            return;
        }

        // If player pressed the overlay button, toggle the bird details panel.
        bool action = gamepad.xButton.wasPressedThisFrame;

        if (action)
        {
            GetPlayerOverlay(playerIndex).alpha = 1 - GetPlayerOverlay(playerIndex).alpha;
        }
    }

    public void BeginMatch()
    {
        if (isOnline)
        {
            // Only the host starts an online match
            if (NetworkManager.Singleton.IsServer) StartNetworkedLobbyForNumPlayers.Instance.RequestStartMatchRpc();
            return;
        }

        // Ensure every player has actually chosen a bird before allowing the match to start
        for (int i = 0; i < numberOfPlayers; ++i)
        {
            if (!playerReady[i])
            {
                Debug.LogWarning($"Cannot start match — Player {i + 1} has not selected a bird yet.");
                return;
            }
        }

        mainCanvas.enabled = false;

        DataTransferManager.isKBMInput = new List<bool>(isKBMInput);
        DataTransferManager.selectedBirds = new List<BirdType>();
        for (int i = 0; i < numberOfPlayers; ++i)
            DataTransferManager.selectedBirds.Add(GetSelectedBird(i));

        // Straight to a map if the tutorial has been turned off in Match Settings
        GameSettings settings = GameSettings.EnsureInstance();
        SceneManager.LoadScene(settings.ShowTutorial ? mainSceneName : settings.PickMapScene());
    }

    public bool IsPlayerReady(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerReady.Count) return false;
        return playerReady[playerIndex];
    }

    // private void ToggleCanSelect(PlayerInputState state)
    // {
    //     state.canSelect = !state.canSelect;
    // }

    /// <summary>
    /// Once again, this is just a placeholder for now since we don't have a lot of UI elements yet,
    /// but this is where you would update any UI to reflect whether the player is ready or not when they press the ready button.
    /// Again, override this in the future.
    /// </summary>
    public void SetPlayerReady(int playerIndex, bool ready)
    {
        if (playerIndex < 0 || playerIndex >= playerReady.Count) return;
        playerReady[playerIndex] = ready;
    }

    public void NavigateBackToMainMenu()
    {
        if (isOnline)
        {
            NetworkSession.LeaveToMainMenu();
            return;
        }

        SceneManager.LoadScene(mainMenuSceneName);
    }

    public void ToggleMatchSettings(int playerIndex)
    {
        if (matchSettings == null) return;

        if (!matchSettings.IsMenuOpen)
        {
            // Pass the dynamically generated playerCursors list straight to MatchSettingsMenu
            matchSettings.OpenForPlayer(playerIndex, playerCursors);
            
            // Immediately snap the opening player's cursor to the first settings control
            SnapCursorToEventSystemSelection(playerIndex);
        }
        else if (matchSettings.ControllingPlayer == playerIndex)
        {
            matchSettings.CloseMenu();
        }
    }

    // Online, the lobby's player list decides what each card shows and which one this player controls.
    // Player numbers can shift if someone leaves, so this is checked rather than set just once.
    private void UpdateOnlineState()
    {
        StartNetworkedLobbyForNumPlayers lobby = StartNetworkedLobbyForNumPlayers.Instance;
        if (lobby == null || !lobby.IsSpawned) return;

        int localSlot = -1;
        for (int slot = 0; slot < onlineCardBirds.Length; ++slot)
        {
            // A player who left is played by an AI, which shows like an empty spot
            bool isHuman = slot < lobby.Players.Count && !lobby.Players[slot].isAI;
            int birdIndex = -1;
            if (isHuman)
            {
                LobbyPlayer player = lobby.Players[slot];
                if (player.clientId == NetworkManager.Singleton.LocalClientId) localSlot = slot;
                if (player.ready) birdIndex = availableBirds.IndexOf(player.bird);
            }
            else
            {
                remoteCursorKnown[slot] = false;
            }

            string playerName = isHuman ? lobby.DisplayName(slot) : null;

            if (birdIndex != onlineCardBirds[slot] || isHuman != onlineCardHumans[slot])
            {
                onlineCardBirds[slot] = birdIndex;
                onlineCardHumans[slot] = isHuman;
                onlineCardNames[slot] = playerName;
                ShowOnlineCard(slot, isHuman, birdIndex, playerName);
            }
            else if (playerName != onlineCardNames[slot])
            {
                // A name can arrive after the card is up. It's only shown until the player picks their bird.
                onlineCardNames[slot] = playerName;
                if (birdIndex < 0) SetCardName(slot, playerName);
            }
        }

        if (localSlot != localOnlineSlot) SetLocalOnlineSlot(localSlot);

        // Only the host gets the GO button
        if (goButton != null) goButton.enabled = lobby.CanStartMatch() && NetworkManager.Singleton.IsServer;
    }

    // Until a player picks their bird, their card shows their name (or "AI" for an empty slot)
    private void ShowOnlineCard(int slot, bool isHuman, int birdIndex, string playerName)
    {
        playerReady[slot] = birdIndex >= 0;
        UpdatePlayerReadyUI(slot);

        if (birdIndex >= 0)
        {
            chosenBirdIndices[slot] = birdIndex;
            UpdatePlayerBirdUI(slot);
            UpdatePlayerOverlay(slot);
            return;
        }

        RawImage icon = GetPlayerIcon(slot);
        if (icon != null) icon.texture = defaultIconTextures[slot];

        SetCardName(slot, isHuman ? playerName : "AI");
    }

    private void SetCardName(int slot, string text)
    {
        TMP_Text nameText = slot switch
        {
            0 => blue1Name,
            1 => blue2Name,
            2 => pink1Name,
            3 => pink2Name,
            _ => null
        };
        if (nameText != null) nameText.text = text;
    }

    private void SetLocalOnlineSlot(int slot)
    {
        if (localOnlineSlot >= 0) playerInputStates[localOnlineSlot].device = null;
        localOnlineSlot = slot;

        foreach (Transform cursor in playerCursors)
        {
            if (cursor != null) Destroy(cursor.gameObject);
        }
        CreatePlayerCursors();

        if (slot < 0) return;

        // Starts on a controller if there is one. RefreshPlayerDevice switches to the mouse as soon as it's used.
        PlayerInputState state = playerInputStates[slot];
        state.isKBM = Gamepad.all.Count == 0;
        state.device = state.isKBM ? Keyboard.current : Gamepad.all[0];
        isKBMInput[slot] = state.isKBM;

        MenuMouse.Release();

        // Only the host's match settings get used, so clients have no need for them
        if (!NetworkManager.Singleton.IsServer)
        {
            if (matchSettings != null && matchSettings.MatchSettingsButtonRef != null)
                matchSettings.MatchSettingsButtonRef.gameObject.SetActive(false);

            TeamArrangementToggle teamToggle = FindFirstObjectByType<TeamArrangementToggle>();
            if (teamToggle != null) teamToggle.gameObject.SetActive(false);
        }

        CollectUITargets();
        int targetIndex = FindClosestSelectableIndex(new Vector2(Screen.width / 2f, Screen.height / 2f));
        currentTargetIndex[slot] = targetIndex;
        currentSelectable[slot] = targetIndex >= 0 ? uiSelectables[targetIndex] : null;
        if (targetIndex >= 0) desiredScreenPositions[slot] = GetPreferredScreenPosition(uiTargets[targetIndex]);
    }

    // Returns the RectTransform the cursor should visually target for a given
    // Selectable. For Toggles this resolves to the checkbox visual (a child
    // named something like "Background" or "Checkmark") instead of the
    // Toggle's own root RectTransform, which spans the whole row (checkbox
    // and label) and would land the cursor in the middle of that row,
    // over empty space or the label text rather than the actual tickbox.
    private RectTransform GetCursorTargetRect(Selectable selectable)
    {
        RectTransform ownRect = selectable.GetComponent<RectTransform>();

        if (selectable is Toggle toggle)
        {
            RectTransform[] children = toggle.GetComponentsInChildren<RectTransform>(true);
            foreach (RectTransform child in children)
            {
                if (child == ownRect) continue;

                string n = child.gameObject.name;
                if (n.IndexOf("Background", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Check", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return child;
                }
            }
        }

        return ownRect;
    }

    // public void ShowMatchSettings()
    // {
    //     matchSettings.enabled = true;
    //     playerInputStates.ForEach(ToggleCanSelect);
    // }
}