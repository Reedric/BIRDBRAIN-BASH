using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class AviaryManager : MonoBehaviour
{
    [SerializeField] private Camera mainCamera; // Camera in scene
    [SerializeField] private float totalTransitionTime; // How long a transition will take in total
    [SerializeField] private BirdDatabase birds; // Where all the bird information is stored (BirdDatabase.Instance if left empty)

    [Header("Bird Models")] // IMPORTANT: Use contact point as some transforms are in the ground (hopefully eye level with bird)
    [SerializeField] private GameObject penguin; // Penguin model
    [SerializeField] private GameObject owl; // Owl model
    [SerializeField] private GameObject pelican; // Pelican model
    [SerializeField] private GameObject toucan; // Toucan model
    [SerializeField] private GameObject lovebird; // Lovebird model
    [SerializeField] private GameObject seagull; // Seagull model
    [SerializeField] private GameObject kiwi; // Kiwi model
    [SerializeField] private GameObject dodo; // Dodo model
    [SerializeField] private GameObject pukeko; // Pukeko model
    [SerializeField] private GameObject crow; // Crow model
    [SerializeField] private GameObject scissortail; // Scissortail model
    [SerializeField] private GameObject chicken; // Chicken model
    [SerializeField] private GameObject ostrich; // Ostrich model
    [SerializeField] private GameObject eagle; // Eagle model
    [SerializeField] private GameObject macaw; // Macaw model
    [SerializeField] private GameObject phoenix; // Phoenix model
    [SerializeField] private GameObject robopigeon; // 31rd model
    [SerializeField] private GameObject hummingbird; // Hummingbird model
    [SerializeField] private GameObject shimaEnaga; // Shima Enaga model

    [Header("Menus")]
    [SerializeField] private CanvasGroup birdSelect; // Menu for selecting which bird to view
    [SerializeField] private CanvasGroup birdInfo; // Menu for seeing bird information

    [Header("Bird Information")]
    [SerializeField] private TextMeshProUGUI birdName; // Name of bird to be displayed
    [SerializeField] private TextMeshProUGUI description; // Description of bird to be displayed
    [SerializeField] private RawImage icon; // Icon of bird to display
    [SerializeField] private TextMeshProUGUI offDescription; // Description of offensive ability of bird
    [SerializeField] private RawImage offIcon; // Offensive ability icon of bird
    [SerializeField] private TextMeshProUGUI defDescription; // Description of defensive ability of bird
    [SerializeField] private RawImage defIcon; // Defensive ability icon of bird
    [SerializeField] private GameObject speedIndicators; // How much ground speed bird has
    [SerializeField] private GameObject jumpIndicators; // How much jump force bird has
    [SerializeField] private GameObject strengthIndicators; // How much strength bird has

    [Header("Indicator Prefabs")]
    [SerializeField] private Texture spIndicator; // Texture indicating ground speed
    [SerializeField] private Texture jIndicator; // Texture indicating jump force
    [SerializeField] private Texture strIndicator; // Texture indicating strength
    [SerializeField] private Texture eIndicator; // Texture indicating empty/absence

    [Header("Try It Out")]
    [Tooltip("Shown with the bird information. Opens free practice in the training court with that bird.")]
    [SerializeField] private CanvasGroup tryItOut;

    [Tooltip("The button that can be clicked. A or Enter also press it.")]
    [SerializeField] private RectTransform tryItOutButton;

    [Tooltip("Says which button to press")]
    [SerializeField] private TMP_Text tryItOutPrompt;

    private Vector3 birdsEyeViewPos; // The position for the birds eye view
    private Quaternion birdsEyeViewRot; // The orientation of the birds eye view
    private CameraState cameraState; // State the camera is in 
    private float transitionTime = 0f; // Time elapsed for camera transition
    private float distanceFromBird = 3f; // Distance camera will be from bird
    private BirdType birdType; // Bird type for audio manager
    private Vector3 birdPos; // Position of the chosen bird
    private Vector3 birdDir; // Direction in which the bird is facing
    private Vector3 cameraDir; // Direction camera faces for bird (should be opposite of birdDir)

    private enum CameraState
    {
        BirdsEye,
        ToFrontOfBird,
        FrontOfBird,
        ToBirdsEye
    }

    private static AviaryManager instance; // Singleton reference
    public static AviaryManager Instance => instance;

    // All of the bird types that players can choose from (order matches the enum)
    public List<BirdType> availableBirds = new();
    public int numberOfPlayers = 1;
    public Canvas mainCanvas;
    public Transform cursor1Prefab;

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

    // per-player data maintained while on the select screen
    private int chosenBirdIndex = -1;
    private Transform playerCursor;
    private PlayerInputState playerInputState;

    // UI targets (bird buttons + other buttons) we can snap to
    private List<RectTransform> uiTargets = new();
    // Parallel list of Selectable components for navigation-based movement
    private List<Selectable> uiSelectables = new();

    // Per-player runtime state for snapping and smoothing
    private int currentTargetIndex;
    private readonly MenuNavigation navigation = new();
    private bool usingKeys; // On the arrow keys or WASD, rather than the mouse
    private Vector2 desiredScreenPosition;
    private bool isHoveringTarget;
    // Per-player currently selected Selectable (for navigation)
    private Selectable currentSelectable;
    // Preserve the original scale of each cursor instance.
    private Vector3 cursorBaseScale;

    // One coroutine slot per player, so any in-progress animation can be stopped before starting a new one
    private Coroutine cursorAnimCoroutine;

    // Name of the main menu scene (update as needed)
    private const string mainMenuSceneName = "MainMenu";

    // Tracks important input info for each player
    private class PlayerInputState
    {
        public bool isKBM;
        public InputDevice device;
        public Vector2 cursorPosition; // Screen space
        public Vector2 inputDirection; // For gamepad stick input
        public bool readyPressed = false;

        public PlayerInputState(bool kbm, InputDevice dev)
        {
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

        CreatePlayerCursor();

        // Subscribe to device changes to handle disconnects and reconnects during character select
        InputSystem.onDeviceChange += OnDeviceChange;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // Log assignment errors
        if (mainCamera == null) Debug.LogError("Camera was never assigned for AviaryManager.");
        if (penguin == null) Debug.LogError("Penguin was never assigned for AviaryManager.");

        // Assign variables
        birdsEyeViewPos = mainCamera.transform.position;
        birdsEyeViewRot = mainCamera.transform.rotation;
        birdPos = penguin.transform.position;
        birdDir = Vector3.back;
        cameraDir = Vector3.forward;

        CollectUITargets();
        currentTargetIndex = -1;
        desiredScreenPosition = new Vector2(Screen.width / 2f, Screen.height / 2f);
        isHoveringTarget = false;

        // Only shown on the bird information screen
        if (tryItOut != null) tryItOut.gameObject.SetActive(false);
    }

    private void UpdateTryItOut()
    {
        if (tryItOut == null) return;

        bool showing = cameraState != CameraState.BirdsEye;
        if (tryItOut.gameObject.activeSelf != showing) tryItOut.gameObject.SetActive(showing);
        if (!showing) return;

        tryItOut.alpha = birdInfo.alpha;

        if (tryItOutPrompt != null)
        {
            bool keyboard = LocalPlayerDevices.KeyboardUsedLast || Gamepad.all.Count == 0;
            Gamepad pad = LocalPlayerDevices.LastUsedGamepad ?? Gamepad.current;
            string padButton = pad != null ? (pad.buttonSouth.shortDisplayName ?? pad.buttonSouth.displayName) : "A";
            tryItOutPrompt.text = keyboard ? "Press Enter or click" : $"Press {padButton}";
        }

        // Wait until the camera has reached the bird
        if (cameraState != CameraState.FrontOfBird) return;

        bool pressed = Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame
            || Keyboard.current.numpadEnterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame);

        foreach (Gamepad gamepad in Gamepad.all)
        {
            if (gamepad.buttonSouth.wasPressedThisFrame) pressed = true;
        }

        if (tryItOutButton != null && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            Canvas canvas = tryItOutButton.GetComponentInParent<Canvas>();
            Camera canvasCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.RectangleContainsScreenPoint(tryItOutButton, Mouse.current.position.ReadValue(), canvasCamera))
                pressed = true;
        }

        if (pressed) TryBirdOut();
    }

    // Free practice with the bird being shown, for one player, then back to the Aviary
    private void TryBirdOut()
    {
        if (NetworkSession.IsOnline) return;

        AudioManager.PlayButtonSelectSound();

        bool keyboard = LocalPlayerDevices.KeyboardUsedLast || Gamepad.all.Count == 0;
        DataTransferManager.isLocal = true;
        DataTransferManager.isKBMInput = new List<bool> { keyboard };
        DataTransferManager.selectedBirds = new List<BirdType> { birdType };

        TrainingCourt.Request(SceneManager.GetActiveScene().name, "Aviary", freePracticeOnly: true);
        SceneManager.LoadScene(GameSettings.EnsureInstance().PickMapScene());
    }

    // Update is called once per frame
    void Update()
    {
        // Update cursor positions and handle input for each player
        UpdatePlayerInput();
        UpdatePlayerCursor();
        UpdateTryItOut();


        // Wait for button press to change state
        InputAction action = InputSystem.actions.FindActionMap("UI").FindAction("Cancel");

        if (action.WasPressedThisFrame() && cameraState == CameraState.BirdsEye)
        {
            NavigateBackToMainMenu();
        }
        else if (action.WasPressedThisFrame() && cameraState == CameraState.FrontOfBird)
        {
            // Change to transition to birds eye view
            cameraState = CameraState.ToBirdsEye;
            transitionTime = 0f;
            StartCoroutine(TransitionToSky());
        }

        // If in transition states, transition
        if (cameraState == CameraState.ToFrontOfBird)
        {
            // Increment time elapsed
            transitionTime += Time.deltaTime;

            // Calculate t
            float t = transitionTime / totalTransitionTime;

            // Get destination vector
            Vector3 d = birdPos + birdDir * distanceFromBird;

            // Get quaternions for rotation
            Quaternion a = birdsEyeViewRot;
            a.Normalize();
            Quaternion b = Quaternion.LookRotation(cameraDir);
            b.Normalize();

            // Interpolate position and rotation
            mainCamera.transform.position = Vector3.Slerp(birdsEyeViewPos, d, t);
            mainCamera.transform.rotation = Quaternion.Slerp(a, b, t);

            // If interpolation is complete, change state
            if (transitionTime >= totalTransitionTime)
            {
                cameraState = CameraState.FrontOfBird;
            }
        }
        else if (cameraState == CameraState.ToBirdsEye)
        {
            // Increment time elapsed
            transitionTime += Time.deltaTime;

            // Calculate t
            float t = transitionTime / totalTransitionTime;

            // Get start vector
            Vector3 s = birdPos + birdDir * distanceFromBird;

            // Get quaternions for rotation
            Quaternion a = birdsEyeViewRot;
            a.Normalize();
            Quaternion b = Quaternion.LookRotation(cameraDir);
            b.Normalize();

            // Interpolate position and rotation
            mainCamera.transform.position = Vector3.Slerp(s, birdsEyeViewPos, t);
            mainCamera.transform.rotation = Quaternion.Slerp(b, a, t);

            // If interpolation is complete, change state
            if (transitionTime >= totalTransitionTime)
            {
                cameraState = CameraState.BirdsEye;
            }
        }
    }

    private IEnumerator TransitionToBird()
    {
        // Set this bird's information 
        GetBirdInformation();

        // Fade out the Character Select screen
        float half = totalTransitionTime / 2;

        while (transitionTime < half) // Transition time being incremented in Update, should be fine...
        {
            float alpha = Mathf.Max(0f, 1 - (transitionTime / half));

            birdSelect.alpha = alpha;

            yield return null;
        }

        // Fade in the Bird Information screen
        while (transitionTime < totalTransitionTime)
        {
            float alpha = Mathf.Min(1f, (transitionTime - half) / half);

            birdInfo.alpha = alpha;

            yield return null;
        }

        // Play bird happy sound
        AudioManager.PlayBirdSound(birdType, SoundType.HAPPY);
    }

    private IEnumerator TransitionToSky()
    {
        // Fade out the Bird Information screen
        float half = totalTransitionTime / 2;

        while (transitionTime < half) // Transition time being incremented in Update, should be fine...
        {
            float alpha = Mathf.Max(0f, 1 - (transitionTime / half));

            birdInfo.alpha = alpha;

            yield return null;
        }

        // Fade in the Character Select screen
        while (transitionTime < totalTransitionTime)
        {
            float alpha = Mathf.Min(1f, (transitionTime - half) / half);

            birdSelect.alpha = alpha;

            yield return null;
        }
    }

    private void CreatePlayerCursor()
    {
        if (cursor1Prefab == null) return;

        playerCursor = cursor1Prefab;

        Transform cursor = Instantiate(cursor1Prefab, birdSelect.transform);
        cursor.name = $"Cursor_Player1";
        MenuMouse.MakeClickThrough(cursor.gameObject);

        RectTransform rt = cursor.GetComponent<RectTransform>();
        if (rt != null)
            rt.pivot = new Vector2(0f, 1f); // Top-left pivot for pointer-style cursor accuracy

        cursorBaseScale = cursor.localScale;

        // Set up player input state
        InputDevice dev;
        bool kbm;
        if (Gamepad.all.Count > 0)
        {
            dev = Gamepad.all[0];
            kbm = false;
            MenuMouse.Lock();
        }
        else
        {
            dev = Keyboard.current;
            kbm = true;
            MenuMouse.Release();
        }

        playerInputState = new PlayerInputState(kbm, dev);

        playerCursor = cursor;
    }

    // Handles controller disconnect and reconnect events during character select
    private void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (device is not Gamepad gamepad) return;

        switch (change)
        {
            case InputDeviceChange.Disconnected:
                Debug.LogWarning($"[AviaryManager] Gamepad disconnected: {gamepad.displayName}");
                // Find the player whose device this was and clear it so UpdatePlayerInput doesn't
                // read from a stale device reference, freezing their cursor silently
                if (playerInputState.device == gamepad)
                {
                    playerInputState.device = null;
                    Debug.LogWarning($"[AviaryManager] Cleared device for Player 1 — awaiting reconnect.");
                    break;
                }
                
                break;

            case InputDeviceChange.Reconnected:
                Debug.Log($"[AviaryManager] Gamepad reconnected: {gamepad.displayName}");
                // Re-pair the reconnected gamepad to whichever player lost their device
                if (!playerInputState.isKBM && playerInputState.device == null)
                {
                    playerInputState.device = gamepad;
                    Debug.Log($"[AviaryManager] Re-paired {gamepad.displayName} to Player 1");
                    break;
                }
        
                break;
        }
    }

    private void UpdatePlayerInput()
    {
        // If the screen is not completely visible (no transitions) then accept no input
        if (cameraState != CameraState.BirdsEye) return;

        PlayerInputState state = playerInputState;

        // Follow whichever was used last, so the player can swap between mouse and controller at any time.
        bool wasKBM = state.isKBM;
        state.isKBM = Mouse.current != null && (LocalPlayerDevices.KeyboardUsedLast || Gamepad.all.Count == 0);
        state.device = state.isKBM ? Keyboard.current : (LocalPlayerDevices.LastUsedGamepad ?? (Gamepad.all.Count > 0 ? Gamepad.all[0] : null));

        // The mouse moves freely while it's being used, with the cursor drawn here standing in for the system one.
        // On a controller it's locked away, so a pointer left on a button doesn't keep it highlighted.
        if (state.isKBM != wasKBM)
        {
            if (state.isKBM) MenuMouse.Release();
            else MenuMouse.Lock();
        }

        if (state.isKBM)
        {
            Keyboard keyboard = Keyboard.current;
            Vector2 keys = MenuNavigation.Read(keyboard);
            bool keyPress = keyboard != null && (keyboard.enterKey.wasPressedThisFrame
                || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame);

            // The arrow keys or WASD move between targets the same as a controller does, until the mouse is moved again
            if (MenuMouse.UsedThisFrame()) usingKeys = false;
            else if (!usingKeys && (keys != Vector2.zero || keyPress) && !StartUsingKeys(state, keys)) keyPress = false;

            if (usingKeys)
            {
                state.inputDirection = keys;
                if (keyPress) PressTarget(state);
                return;
            }

            state.cursorPosition = Mouse.current.position.ReadValue();
            UpdateMouseHover(state.cursorPosition);

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                PlayCursorPressAnimation();
                ClickTargetUnderMouse();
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

                if (pad.aButton.wasPressedThisFrame) PressTarget(state);
            }
        }
    }

    // Presses whatever the cursor is on: A on a controller, or Enter or Space on the keyboard
    private void PressTarget(PlayerInputState state)
    {
        // Snap cursor position to current desired target before pressing
        if (currentTargetIndex >= 0)
            state.cursorPosition = desiredScreenPosition;

        PlayCursorPressAnimation();

        if (currentTargetIndex >= 0 && TryActivateTargetAtIndex(currentTargetIndex))
            AudioManager.PlayButtonSelectSound();
        else
            HandlePlayerButtonPress();
    }

    // Switches from the mouse to the keys. They carry on from whatever the mouse was on. If it wasn't on anything, the
    // cursor goes to the nearest target and this press does nothing else, which this returns false for.
    private bool StartUsingKeys(PlayerInputState state, Vector2 keys)
    {
        usingKeys = true;
        if (currentTargetIndex >= 0) return true;

        currentTargetIndex = FindClosestSelectableIndex(state.cursorPosition);
        currentSelectable = currentTargetIndex >= 0 ? uiSelectables[currentTargetIndex] : null;
        if (currentTargetIndex >= 0) desiredScreenPosition = GetPreferredScreenPosition(uiTargets[currentTargetIndex]);

        // Uses up this push of the keys, so holding them waits before moving on
        navigation.ShouldMove(MenuNavigation.ToDirection(keys, inputDeadzone));
        return false;
    }

    private void UpdatePlayerCursor()
    {
        // Guard against null placeholder slots (cursor prefab was missing for this player)
        Transform cursor = playerCursor;
        if (cursor == null) return;

        // If the screen is not completely visible (no transitions) then accept no input
        if (cameraState != CameraState.BirdsEye) return;

        PlayerInputState state = playerInputState;

        // On the mouse, the cursor goes exactly where the mouse is
        if (state.isKBM && !usingKeys)
        {
            Vector2 screenPos = state.cursorPosition;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                cursor.parent as RectTransform,
                screenPos,
                mainCanvas.worldCamera,
                out Vector2 localPosKBM
            );
            cursor.GetComponent<RectTransform>().localPosition = localPosKBM;
            return;
        }

        // Gamepad: handle directional snapping
        Vector2Int direction = MenuNavigation.ToDirection(state.inputDirection, inputDeadzone);

        // When stick is pushed beyond deadzone, attempt to navigate using Selectable.navigation
        if (navigation.ShouldMove(direction) && uiSelectables.Count > 0)
        {
            Selectable cur = currentSelectable;
            if (cur == null)
            {
                int selIdx = FindClosestSelectableIndex(state.cursorPosition);
                if (selIdx >= 0)
                {
                    cur = uiSelectables[selIdx];
                    currentSelectable = cur;
                    currentTargetIndex = selIdx;
                    desiredScreenPosition = GetPreferredScreenPosition(uiTargets[selIdx]);
                }
            }

            if (cur != null)
            {
                Navigation nav = cur.navigation;
                Selectable next = direction.x > 0 ? nav.selectOnRight
                    : direction.x < 0 ? nav.selectOnLeft
                    : direction.y > 0 ? nav.selectOnUp
                    : nav.selectOnDown;

                // No link that way (like on the back button): the nearest target that way instead
                int idx = next != null ? uiSelectables.IndexOf(next) : -1;
                if (idx < 0) idx = FindClosestTargetInDirection(currentTargetIndex, direction);

                if (idx >= 0 && idx != currentTargetIndex)
                {
                    currentTargetIndex = idx;
                    currentSelectable = uiSelectables[idx];
                    desiredScreenPosition = GetPreferredScreenPosition(uiTargets[idx]);
                    isHoveringTarget = false;
                    AudioManager.PlayButtonHoverSound();
                    // Also update EventSystem selection for consistency
                    if (EventSystem.current != null && currentSelectable != null)
                        EventSystem.current.SetSelectedGameObject(currentSelectable.gameObject);
                }
            }
        }

        // If we have a target, compute desired position; otherwise hold current position
        Vector2 desiredScreen = state.cursorPosition;
        int tidx = currentTargetIndex;
        if (tidx >= 0 && tidx < uiTargets.Count)
        {
            desiredScreen = GetPreferredScreenPosition(uiTargets[tidx]);
            desiredScreenPosition = desiredScreen;
        }

        // Smoothly interpolate the internal cursor screen position toward desiredScreen
        float t = Mathf.Clamp01(Time.deltaTime / Mathf.Max(0.0001f, cursorMoveSmoothTime));
        state.cursorPosition = Vector2.Lerp(state.cursorPosition, desiredScreenPosition, t);

        // Check hovering threshold (close enough to snap into hover state)
        float hoverThreshold = 10f;
        float dist = Vector2.Distance(state.cursorPosition, desiredScreenPosition);
        isHoveringTarget = tidx >= 0 && dist <= hoverThreshold;

        Vector2 finalScreenPos = state.cursorPosition;

        // When hovering, pin to preferred position and add diagonal bobbing
        if (isHoveringTarget)
        {
            finalScreenPos = desiredScreenPosition;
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
            cursor.parent as RectTransform,
            finalScreenPos,
            mainCanvas.worldCamera,
            out Vector2 localPos
        );

        cursor.GetComponent<RectTransform>().localPosition = localPos;
    }

    // Cursor press animation
    // Triggers the shrink and bounce animation for a player's cursor.
    private void PlayCursorPressAnimation()
    {

        if (cursorAnimCoroutine != null)
        {
            StopCoroutine(cursorAnimCoroutine);
            playerCursor.localScale = Vector3.one; // reset before restarting
        }

        cursorAnimCoroutine = StartCoroutine(CursorPressRoutine());
    }

    private IEnumerator CursorPressRoutine()
    {
        Transform cursor = playerCursor;
        Vector3 baseScale = cursorBaseScale;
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
        cursorAnimCoroutine = null;
    }

    private void HandlePlayerButtonPress()
    {
        int targetIndex = currentTargetIndex;
        if (targetIndex >= 0 && TryActivateTargetAtIndex(targetIndex))
            return;

        Vector2 screenPos = playerInputState.cursorPosition;
        PointerEventData pointerData = new(EventSystem.current) { position = screenPos };
        List<RaycastResult> results = new();
        EventSystem.current.RaycastAll(pointerData, results);

        foreach (RaycastResult result in results)
        {
            BirdSelectButton birdButton = result.gameObject.GetComponent<BirdSelectButton>();
            if (birdButton != null)
            {
                birdButton.OnPressed();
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

    // Points at whatever target is under the mouse, so a controller carries on from there if the player switches to one
    private void UpdateMouseHover(Vector2 screenPosition)
    {
        isHoveringTarget = false;

        int hovered = FindTargetUnderPointer(screenPosition);
        if (hovered == currentTargetIndex) return;

        currentTargetIndex = hovered;
        currentSelectable = hovered >= 0 ? uiSelectables[hovered] : null;
        if (hovered < 0) return;

        desiredScreenPosition = GetPreferredScreenPosition(uiTargets[hovered]);
        if (EventSystem.current != null && currentSelectable != null)
            EventSystem.current.SetSelectedGameObject(currentSelectable.gameObject);
        AudioManager.PlayButtonHoverSound();
    }

    // Presses whatever is under the mouse. The bird buttons work through BirdSelectButton, which the EventSystem
    // doesn't know about. The screen's artwork (like the waves in front) also covers the buttons, so the EventSystem
    // usually can't reach them either. It only gets left to click a button that's in front of everything.
    private void ClickTargetUnderMouse()
    {
        if (currentTargetIndex < 0) return;

        BirdSelectButton birdButton = uiTargets[currentTargetIndex].GetComponentInParent<BirdSelectButton>();
        if (birdButton != null) birdButton.OnPressed();
        else if (!eventSystemReachesHovered) TryActivateTargetAtIndex(currentTargetIndex);

        AudioManager.PlayButtonSelectSound();
    }

    // Whether the target under the mouse is the topmost thing there, in which case the EventSystem clicks it by itself
    private bool eventSystemReachesHovered;

    // The uiTargets index of what's under a screen position, or -1 if there's nothing there. Looks through everything
    // under the mouse rather than only the topmost thing, since the screen's artwork is drawn over the buttons.
    private int FindTargetUnderPointer(Vector2 screenPosition)
    {
        eventSystemReachesHovered = false;
        if (EventSystem.current == null) return -1;

        PointerEventData pointerData = new(EventSystem.current) { position = screenPosition };
        List<RaycastResult> results = new();
        EventSystem.current.RaycastAll(pointerData, results);

        for (int hit = 0; hit < results.Count; ++hit)
        {
            for (Transform t = results[hit].gameObject.transform; t != null; t = t.parent)
            {
                for (int i = 0; i < uiTargets.Count; ++i)
                {
                    GameObject identity = uiSelectables[i] != null ? uiSelectables[i].gameObject : uiTargets[i].gameObject;
                    if (identity != t.gameObject || !identity.activeInHierarchy) continue;

                    eventSystemReachesHovered = hit == 0;
                    return i;
                }
            }
        }

        return -1;
    }

    private bool TryActivateTargetAtIndex(int index)
    {
        if (index < 0 || index >= uiTargets.Count) return false;

        Selectable selectable = (index < uiSelectables.Count) ? uiSelectables[index] : null;
        if (TryActivateSelectable(selectable))
            return true;

        RectTransform rt = uiTargets[index];
        if (rt == null) return false;

        BirdSelectButton birdButton = rt.GetComponent<BirdSelectButton>();
        if (birdButton != null)
        {
            birdButton.OnPressed();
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
            birdButton.OnPressed();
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

    private bool TryActivateSelectable(Selectable selectable)
    {
        if (selectable == null) return false;

        if (selectable.TryGetComponent<BirdSelectButton>(out BirdSelectButton birdButton))
        {
            birdButton.OnPressed();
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

    // Setting the player's bird index (used by BirdSelectButton.cs)
    public void SetPlayerBirdIndex(int birdIndex)
    {
        const int randomBirdIndex = 19;
        const int birdCount = 19;

        if (birdIndex == randomBirdIndex)
            birdIndex = Random.Range(0, birdCount);

        if (birdIndex < 0 || birdIndex >= availableBirds.Count) return;

        chosenBirdIndex = birdIndex;
        cameraState = CameraState.ToFrontOfBird;
        transitionTime = 0f;
        StartCoroutine(TransitionToBird());
        // Debug.Log(chosenBirdIndex);
    }

    // Get the bird's stats from the given index and set them in the bird info menu
    private void GetBirdInformation()
    {
        switch (chosenBirdIndex)
        {
            case 0: // Penguin
                birdType = BirdType.PENGUIN;
                birdPos = penguin.transform.position;
                birdDir = Vector3.back;
                cameraDir = Vector3.forward;
                break;
            case 1: // Owl
                birdType = BirdType.OWL;
                birdPos = owl.transform.position;
                birdDir = Vector3.back;
                cameraDir = Vector3.forward;
                break;
            case 2: // Pelican
                birdType = BirdType.PELICAN;
                birdPos = pelican.transform.position;
                birdDir = Vector3.back;
                cameraDir = Vector3.forward;
                break;
            case 3: // Toucan
                birdType = BirdType.TOUCAN;
                birdPos = toucan.transform.position;
                birdDir = Vector3.back;
                cameraDir = Vector3.forward;
                break;
            case 4: // Lovebird
                birdType = BirdType.LOVEBIRD;
                birdPos = lovebird.transform.position;
                birdDir = Vector3.left;
                cameraDir = Vector3.right;
                break;
            case 5: // Seagull
                birdType = BirdType.SEAGULL;
                birdPos = seagull.transform.position;
                birdDir = Vector3.left;
                cameraDir = Vector3.right;
                break;
            case 6: // Kiwi
                birdType = BirdType.KIWI;
                birdPos = kiwi.transform.position;
                birdDir = Vector3.left;
                cameraDir = Vector3.right;
                break;
            case 7: // Dodo
                birdType = BirdType.DODO;
                birdPos = dodo.transform.position;
                birdDir = Vector3.left;
                cameraDir = Vector3.right;
                break;
            case 8: // Pukeko
                birdType = BirdType.PUKEKO;
                birdPos = pukeko.transform.position;
                birdDir = Vector3.left;
                cameraDir = Vector3.right;
                break;
            case 9: // Crow
                birdType = BirdType.CROW;
                birdPos = crow.transform.position;
                birdDir = Vector3.left;
                cameraDir = Vector3.right;
                break;
            case 10: // Scissortail
                birdType = BirdType.SCISSORTAIL;
                birdPos = scissortail.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 11: // Chicken
                birdType = BirdType.CHICKEN;
                birdPos = chicken.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 12: // Ostrich
                birdType = BirdType.OSTRICH;
                birdPos = ostrich.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 13: // Eagle
                birdType = BirdType.EAGLE;
                birdPos = eagle.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 14: // Macaw
                birdType = BirdType.MACAW;
                birdPos = macaw.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 15: // Phoenix
                birdType = BirdType.PHOENIX;
                birdPos = phoenix.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 16: // 31rd
                birdType = BirdType.ROBOPIGEON;
                birdPos = robopigeon.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 17: // Hummingbird
                birdType = BirdType.HUMMINGBIRD;
                birdPos = hummingbird.transform.position;
                birdDir = Vector3.forward;
                cameraDir = Vector3.back;
                break;
            case 18: // Shima Enaga
                birdType = BirdType.SHIMAENAGA;
                birdPos = shimaEnaga.transform.position;
                birdDir = Vector3.right;
                cameraDir = Vector3.left;
                break;
            default: // Something weird happened, just display penguin ig
                birdType = BirdType.PENGUIN;
                birdPos = penguin.transform.position;
                birdDir = Vector3.back;
                cameraDir = Vector3.forward;
                Debug.LogWarning("Chosen bird on aviary does not have a bird associated with the given bird index; defaulting to penguin.");
                break;
        }

        BirdDatabase database = birds != null ? birds : BirdDatabase.Instance;
        BirdData birdData = database != null ? database.GetBirdData(birdType) : null;
        if (birdData == null)
        {
            Debug.LogWarning($"No BirdData for {birdType} in the BirdDatabase.");
            return;
        }

        birdName.text = birdData.birdName;
        description.text = birdData.description;
        icon.texture = birdData.icon;
        offDescription.text = birdData.offensive.FullText;
        offIcon.texture = birdData.offensive.icon;
        defDescription.text = birdData.defensive.FullText;
        defIcon.texture = birdData.defensive.icon;

        int speedBars = BirdData.ToBars(birdData.groundSpeed);
        int jumpBars = BirdData.ToBars(birdData.jumpForce);
        int strengthBars = BirdData.ToBars(birdData.strength);

        for (int i = 0; i < BirdData.MaxStatBars; i++)
        {
            if (i < speedBars)
            {
                speedIndicators.transform.Find("Speed" + (i + 1)).GetComponent<RawImage>().texture = spIndicator;
            }
            else
            {
                speedIndicators.transform.Find("Speed" + (i + 1)).GetComponent<RawImage>().texture = eIndicator;
            }

            if (i < jumpBars)
            {
                jumpIndicators.transform.Find("Jump" + (i + 1)).GetComponent<RawImage>().texture = jIndicator;
            }
            else
            {
                jumpIndicators.transform.Find("Jump" + (i + 1)).GetComponent<RawImage>().texture = eIndicator;
            }

            if (i < strengthBars)
            {
                strengthIndicators.transform.Find("Strength" + (i + 1)).GetComponent<RawImage>().texture = strIndicator;
            }
            else
            {
                strengthIndicators.transform.Find("Strength" + (i + 1)).GetComponent<RawImage>().texture = eIndicator;
            }
        }
    }

    // Collect BirdSelectButton rects and other Buttons under the main canvas as snap targets
    private void CollectUITargets()
    {
        uiTargets.Clear();

        uiTargets.Clear();
        uiSelectables.Clear();

        // Prefer Selectable-based navigation (Buttons, Toggle, etc.) under the main canvas
        if (mainCanvas != null)
        {
            Selectable[] selectables = mainCanvas.GetComponentsInChildren<Selectable>(true);
            foreach (var s in selectables)
            {
                // Try It Out has its own input (UpdateTryItOut), so the cursor skips it
                if (tryItOut != null && s.transform.IsChildOf(tryItOut.transform)) continue;

                RectTransform rt = s.GetComponent<RectTransform>();
                if (rt != null && !uiTargets.Contains(rt))
                {
                    uiTargets.Add(rt);
                    uiSelectables.Add(s);
                }
            }
        }

        // Fallback: include BirdSelectButton instances as rect targets if not already present
        BirdSelectButton[] birdButtons = FindObjectsByType<BirdSelectButton>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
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

    public void NavigateBackToMainMenu()
    {
        SceneManager.LoadScene(mainMenuSceneName);
    }
}
