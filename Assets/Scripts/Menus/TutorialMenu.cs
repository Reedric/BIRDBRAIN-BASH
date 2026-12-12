using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.Video;
using TMPro;
using System.Collections.Generic;

// The "view a tutorial?" screen before a match. Yes opens the training court, no goes straight to the match.
// Online, only the host chooses, for everyone.
public class TutorialMenu : MonoBehaviour
{
    public GameObject confirmationPanel; // Asks whether to do the tutorial
    public GameObject tutorialPanel; // Used online for clients, while the host chooses
    public TMP_Text title;
    public TMP_Text explanation;
    public VideoPlayer videoPlayer; // Not used any more, so it's hidden

    [Header("Map Scenes")]
    [Tooltip("Scene to load for the Beach map. Tied to GameSettings.BeachEnabled.")]
    [SerializeField] private string beachSceneName = "Game_Beach";

    [Tooltip("Scene to load for the Park map. Tied to GameSettings.ParkEnabled.")]
    [SerializeField] private string parkSceneName = "Game_Forest";

    [Tooltip("Scene to load for the Iceberg map. Tied to GameSettings.IcebergEnabled.")]
    [SerializeField] private string icebergSceneName = "Game_Iceberg";

    [Tooltip("Scene to load for the Volcano map. Tied to GameSettings.VolcanoEnabled.")]
    [SerializeField] private string volcanoSceneName = "Game_Volcano";

    private const string fallbackGameSceneName = "Game_Beach";

    // The question in the scene says these, which get swapped for the buttons player 1 is using
    private const string yesPlaceholder = "BUTTON SOUTH";
    private const string noPlaceholder = "BUTTON EAST";

    private bool chosen;
    private TMP_Text prompt;
    private string promptTemplate;

    private static bool WaitingForHost => NetworkSession.IsOnline && !NetworkSession.IsServer;

    void Awake()
    {
        if (videoPlayer != null) videoPlayer.gameObject.SetActive(false);

        // Online, everyone needs to hear from the host if it picks the training court
        if (NetworkSession.IsOnline) TrainingCourtNetwork.Listen();

        confirmationPanel.SetActive(!WaitingForHost);
        tutorialPanel.SetActive(WaitingForHost);
        if (WaitingForHost)
        {
            title.text = "Tutorial";
            explanation.text = "Waiting for the host to choose...";
        }

        // Player 1's devices are looked up on every press instead (see LocalPlayerDevices), so they can use either the
        // keyboard or their controller, and nothing breaks if no controller is plugged in.
        if (!NetworkSession.IsOnline && !LocalPlayerDevices.IsConfigured && DataTransferManager.isKBMInput != null)
            LocalPlayerDevices.Configure(DataTransferManager.isKBMInput);

        foreach (TMP_Text text in confirmationPanel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!text.text.Contains(yesPlaceholder) && !text.text.Contains(noPlaceholder)) continue;

            prompt = text;
            promptTemplate = text.text;
        }
    }

    // Shows Enter and Esc, or the controller's own button names, depending on what player 1 used last
    private void UpdatePrompt()
    {
        if (prompt == null) return;

        bool keyboard = Player1Keyboard != null && (Player1Gamepad == null
            || (NetworkSession.IsOnline || !LocalPlayerDevices.IsConfigured ? LocalPlayerDevices.KeyboardUsedLast : LocalPlayerDevices.IsUsingKeyboard(0)));

        string yes = keyboard ? "Enter" : ButtonName(Player1Gamepad?.buttonSouth, "A");
        string no = keyboard ? "Esc" : ButtonName(Player1Gamepad?.buttonEast, "B");

        string text = promptTemplate.Replace(yesPlaceholder, yes).Replace(noPlaceholder, no);
        if (prompt.text != text) prompt.text = text;
    }

    private static string ButtonName(InputControl button, string fallback)
    {
        if (button == null) return fallback;
        return button.shortDisplayName ?? button.displayName ?? fallback;
    }

    // Player 1's controller, or whichever one was used last if they don't have one. Online, this machine's one player
    // can use any of its devices.
    private static Gamepad Player1Gamepad =>
        NetworkSession.IsOnline ? LocalPlayerDevices.LastUsedGamepad ?? Gamepad.current
        : LocalPlayerDevices.GetGamepad(0) ?? (LocalPlayerDevices.IsConfigured ? null : LocalPlayerDevices.LastUsedGamepad);

    private static Keyboard Player1Keyboard =>
        NetworkSession.IsOnline || LocalPlayerDevices.OwnsKeyboard(0) || !LocalPlayerDevices.IsConfigured ? Keyboard.current : null;

    void Update()
    {
        if (chosen || WaitingForHost) return;

        UpdatePrompt();

        if (NextPress()) StartTrainingCourt();
        else if (BackPress()) StartGame();
    }

    // Enter or Space, or A on a controller, the same as pressing a button in the other menus
    bool NextPress()
    {
        Keyboard keyboard = Player1Keyboard;
        return (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
            || (Player1Gamepad != null && Player1Gamepad.buttonSouth.wasPressedThisFrame);
    }

    // Escape or Backspace, or B on a controller, the same as going back in the other menus
    bool BackPress()
    {
        Keyboard keyboard = Player1Keyboard;
        return (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame))
            || (Player1Gamepad != null && Player1Gamepad.buttonEast.wasPressedThisFrame);
    }

    void StartGame()
    {
        // LET'S BASH SOME BIRDBRAINS!!!!
        if (NetworkSession.IsOnline)
        {
            chosen = true;
            NetworkSession.LoadMatchScene();
            return;
        }

        string scene = PickPlayableScene();
        if (scene == null) return;

        chosen = true;
        SceneManager.LoadScene(scene);
    }

    void StartTrainingCourt()
    {
        if (NetworkSession.IsOnline)
        {
            chosen = true;
            TrainingCourt.RequestOnline();
            NetworkSession.LoadMatchScene();
            return;
        }

        string scene = PickPlayableScene();
        if (scene == null) return;

        chosen = true;
        TrainingCourt.Request();
        SceneManager.LoadScene(scene);
    }

    // A random map enabled in Match Settings, or null if there are none
    private string PickPlayableScene()
    {
        GameSettings gs = GameSettings.EnsureInstance();

        List<string> playableScenes = new();
        AddSceneIfEnabled(playableScenes, gs.BeachEnabled, beachSceneName);
        AddSceneIfEnabled(playableScenes, gs.ParkEnabled, parkSceneName);
        AddSceneIfEnabled(playableScenes, gs.IcebergEnabled, icebergSceneName);
        AddSceneIfEnabled(playableScenes, gs.VolcanoEnabled, volcanoSceneName);

        if (playableScenes.Count == 0 && Application.CanStreamedLevelBeLoaded(fallbackGameSceneName))
            playableScenes.Add(fallbackGameSceneName);

        if (playableScenes.Count == 0)
        {
            Debug.LogError("No playable game scenes are configured in TutorialMenu.");
            return null;
        }

        return playableScenes[Random.Range(0, playableScenes.Count)];
    }

    // Adds sceneName to the pool only if its map is enabled in GameSettings
    // and the scene is included in Build Settings.
    private void AddSceneIfEnabled(List<string> playableScenes, bool mapEnabled, string sceneName)
    {
        if (!mapEnabled) return;
        if (string.IsNullOrWhiteSpace(sceneName)) return;

        string trimmedSceneName = sceneName.Trim();
        if (Application.CanStreamedLevelBeLoaded(trimmedSceneName))
            playableScenes.Add(trimmedSceneName);
        else
            Debug.LogWarning($"Game scene '{trimmedSceneName}' is not included in Build Settings and will be skipped.");
    }
}
