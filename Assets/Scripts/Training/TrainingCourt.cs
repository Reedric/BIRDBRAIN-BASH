using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// The interactive tutorial. Runs on a normal map in place of the match: everyone goes through the drills together,
// each with their own practice ball, then plays free practice with real points until they're all ready.
// Locally, call Request() and then load a map. Online, the host calls RequestOnline() and loads the map for everyone.
// GameManager opens the court instead of starting the match. The host (or local game) runs the drills and builds a
// CourtView each frame, which online clients get and show.
public class TrainingCourt : MonoBehaviour
{
    public class Trainee
    {
        public int ID;
        public BallInteract Bird;
        public PlayerInput Input;
        public CharacterMovement Movement;
        public Rigidbody Body;
        public NetworkObject NetObj;
        public PlayerNetworkController Network;
        public ulong ClientId;
        public PracticeBall Ball; // Null for free practice only
        public TrainingMarker Marker;
        public Vector3 Home; // Spawn point, used as their starting spot once real points start

        // Current drill
        public int Reps;
        public bool Done;
        public int Misses;
        public bool Skipped; // Online, a player who pressed Skip Tutorial counts as done for the rest of it
        public bool ReadyPressed;

        // Current ball
        public float FeedTime = -1f;
        public BallInteract.TouchType? LastTouch;
        public bool CountedThisBall;

        public int PlayerID => ID;
        public bool OnLeft => Bird.onLeft;

        // Locally their bird can be destroyed. Online, the host takes over a player's bird when they disconnect.
        public bool Gone => Bird == null
            || (NetObj != null && NetObj.IsSpawned && ClientId != NetworkManager.ServerClientId && NetObj.OwnerClientId != ClientId);

        // The left court is on the negative x side
        public float TowardNet => OnLeft ? 1f : -1f;
    }

    private const float playerWaitSeconds = 3f;
    private const float onlinePlayerWaitSeconds = 130f; // MultiplayerManager waits up to 120 for everyone to load
    private const float drillIntroSeconds = 1.5f;
    private const float drillOutroSeconds = 1.5f;
    private const int missesBeforeHint = 3;
    private const float laneSpacing = 2.5f; // How far apart teammates stand when a drill places them
    private const float viewSendInterval = 0.1f;
    private const float viewResendInterval = 1f;

    // Stays true while the map loads, so everything in it knows to set up for the court instead of a match
    public static bool IsActive { get; private set; }

    public static bool AbilitiesLocked => IsActive && (instance == null || instance.abilitiesLocked);

    // True until free practice, while the match ball is hidden
    public static bool PracticeBallsInUse => IsActive && (instance == null || instance.practiceBallsInUse);

    public static bool FreePracticeOnly { get; private set; }

    private static TrainingCourt instance;

    // Where to go afterwards instead of a match (like the Aviary), and what to call it on screen
    private static string returnScene;
    private static string returnName;

    // Client only: the newest view from the host
    private static CourtView viewFromHost;

    private readonly TrainingDrill[] drills =
    {
        new MoveDrill(),
        new JumpDrill(),
        new BumpDrill(),
        new SetDrill(),
        new SpikeDrill(),
        new ServeDrill(),
        new BlockDrill(),
        new FreePracticeDrill(),
    };

    private readonly List<Trainee> trainees = new();
    private readonly List<Component> hiddenMatchBallParts = new();
    private readonly List<GameObject> hiddenMatchBallFollowers = new();
    private readonly Dictionary<Trainee, (string message, float until)> feedback = new();
    private bool matchBallWasKinematic;
    private bool matchBallHidden;
    private TrainingDrill currentDrill;
    private TrainingCourtUI ui;
    private bool abilitiesLocked = true;
    private bool practiceBallsInUse = true;

    // What the banner says, and which drill the cards are for
    private readonly CourtView view = new();
    private TrainingDrill cardsDrill;
    private bool started;

    // Host only, online
    private byte[] lastSentView;
    private float nextViewSend;
    private float nextViewResend;

    // Client only
    private CourtView shownView;
    private readonly Dictionary<int, TrainingMarker> clientMarkers = new();
    private bool overlayHidden;

    private static bool IsHost => NetworkSession.HasAuthority;

    public static void Request(string returnScene = null, string returnName = null, bool freePracticeOnly = false)
    {
        if (NetworkSession.IsOnline)
        {
            Debug.LogWarning("TrainingCourt: use RequestOnline for an online match.");
            return;
        }

        ClearRequest();
        IsActive = true;
        TrainingCourt.returnScene = returnScene;
        TrainingCourt.returnName = returnName ?? returnScene;
        FreePracticeOnly = freePracticeOnly;
    }

    // Host only. Tells everyone the next map is the training court, before loading it.
    public static void RequestOnline()
    {
        if (!NetworkSession.IsServer) return;

        ClearRequest();
        IsActive = true;
        TrainingCourtNetwork.SendBegin();
        Log("Host chose the training court");
    }

    public static void BeginFromHost()
    {
        ClearRequest();
        IsActive = true;
        Log("Host started the training court");
    }

    public static void EndFromHost()
    {
        ClearRequest();
        Log("Host ended the training court");
    }

    public static void ViewFromHost(CourtView view)
    {
        if (viewFromHost == null) Log($"First view from the host: {view.Title}, {view.Cards.Count} cards");
        viewFromHost = view;
    }

    // Debug logs for testing the online court. Remove once it's been tested.
    private static void Log(string message) => Debug.Log($"[TrainingCourt] {message}");

    public static string LeaveLabel
    {
        get
        {
            if (NetworkSession.IsOnline && !NetworkSession.IsServer) return "Skip Tutorial";
            return returnScene != null ? $"Back to {returnName}" : "Leave Tutorial";
        }
    }

    public static string NextUpMessage => returnScene != null ? $"Heading back to the {returnName}..." : "Get ready for the match...";

    // Called by GameManager.Start
    public static void Open()
    {
        if (instance != null) return;
        new GameObject("Training Court").AddComponent<TrainingCourt>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ClearRequest();
        instance = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Leaving to a scene without a court (like the main menu) ends it
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (IsActive && FindFirstObjectByType<GameManager>() == null) ClearRequest();
    }

    private static void ClearRequest()
    {
        IsActive = false;
        returnScene = null;
        returnName = null;
        FreePracticeOnly = false;
        viewFromHost = null;
    }

    private void Awake()
    {
        instance = this;
        TrainingCourtNetwork.Listen();

        if (!IsHost) return;

        // Nothing in the match should react while no point is being played
        if (GameManager.Instance != null) GameManager.Instance.gameState = GameManager.GameState.PointEnd;

        BallInteract.BallTouched += OnBallTouched;
    }

    private void OnDestroy()
    {
        BallInteract.BallTouched -= OnBallTouched;
        if (instance == this) instance = null;
    }

    private IEnumerator Start()
    {
        if (!IsHost)
        {
            ui = TrainingCourtUI.Create();
            yield break;
        }

        yield return FindPlayers();
        Log($"Found {trainees.Count} players: {string.Join(", ", trainees.Select(trainee => $"P{trainee.ID + 1} (client {trainee.ClientId})"))}");

        if (trainees.Count == 0 || BallManager.Instance == null)
        {
            Debug.LogError("TrainingCourt: no players or no match ball in this scene, so skipping the tutorial.");
            Finish();
            yield break;
        }

        if (!FreePracticeOnly && !CreatePracticeBalls())
        {
            Finish();
            yield break;
        }

        PutAwayMatchBall();
        HideUnusedFollowers();

        ui = TrainingCourtUI.Create();
        if (ui == null)
        {
            Finish();
            yield break;
        }

        started = true;
        HideCountdownOverlay();

        // A match starts its music on GO, but the drills have no countdown
        AudioManager.PlayGameMusic();

        foreach (TrainingDrill drill in drills)
        {
            if (FreePracticeOnly && !drill.PlaysRealPoints) continue;
            yield return RunDrill(drill);
        }

        Finish();
    }

    private void Update()
    {
        if (!IsHost)
        {
            UpdateClient();
            return;
        }

        // Online, pausing only opens the menu for that player, so the court keeps going
        bool paused = !NetworkSession.IsOnline && PauseMenu.Instance != null && PauseMenu.Instance.GameIsPaused;

        if (currentDrill != null && !paused)
        {
            foreach (Trainee trainee in trainees)
            {
                if (trainee.Gone || trainee.Skipped) continue;

                if (!NetworkSession.IsOnline && trainee.Input != null)
                    trainee.ReadyPressed |= trainee.Input.actions.FindAction("Reset")?.WasPressedThisFrame() == true;

                // Once a player has finished a drill, they get no more balls while the others catch up
                if (trainee.Done && !currentDrill.PlaysRealPoints)
                {
                    trainee.FeedTime = -1f;
                    continue;
                }

                if (trainee.FeedTime >= 0f && Time.time >= trainee.FeedTime)
                {
                    trainee.FeedTime = -1f;
                    trainee.LastTouch = null;
                    trainee.CountedThisBall = false;
                    currentDrill.Feed(this, trainee);
                }

                currentDrill.Tick(this, trainee);
            }
        }

        foreach (Trainee trainee in trainees) trainee.ReadyPressed = false;

        if (ui == null) return;

        BuildView();
        ui.Render(view);
        SendViewToClients();
    }

    // MultiplayerManager might not have spawned the birds yet. Online, it waits for everyone to load first.
    private IEnumerator FindPlayers()
    {
        bool online = NetworkSession.IsOnline;
        // Online, only players still connected get a bird (an AI takes the spot of anyone who left)
        int expected = online
            ? DataTransferManager.onlineRoster?.Count(player => !player.isAI && NetworkSession.IsConnected(player.clientId)) ?? 0
            : DataTransferManager.isKBMInput?.Count ?? 0;
        float giveUpTime = Time.unscaledTime + (online ? onlinePlayerWaitSeconds : playerWaitSeconds);
        List<BallInteract> birds;

        do
        {
            yield return null;

            // Only birds with a player, not AI like mini 31RD
            birds = FindObjectsByType<BallInteract>(FindObjectsSortMode.None)
                .Where(bird => bird.TryGetComponent(out PlayerInput _))
                .ToList();
        }
        while (birds.Count < expected && Time.unscaledTime < giveUpTime);

        foreach (BallInteract bird in birds.OrderBy(bird => bird.playerID))
        {
            NetworkObject netObj = bird.GetComponent<NetworkObject>();
            trainees.Add(new Trainee
            {
                ID = bird.playerID,
                Bird = bird,
                Input = bird.GetComponent<PlayerInput>(),
                Movement = bird.GetComponent<CharacterMovement>(),
                Body = bird.GetComponent<Rigidbody>(),
                NetObj = netObj,
                Network = bird.GetComponent<PlayerNetworkController>(),
                ClientId = netObj != null && netObj.IsSpawned ? netObj.OwnerClientId : NetworkManager.ServerClientId,
                Marker = TrainingMarker.Create(bird.playerID),
                Home = bird.transform.position,
            });
        }
    }

    private bool CreatePracticeBalls()
    {
        foreach (Trainee trainee in trainees)
        {
            trainee.Ball = PracticeBall.Create(BallManager.Instance, trainee.Bird);
            if (trainee.Ball == null) return false;

            trainee.Bird.practiceBall = trainee.Ball;

            Trainee owner = trainee;
            trainee.Ball.Landed += _ => OnBallLanded(owner);
        }

        // Each ball only touches its own player
        foreach (Trainee trainee in trainees)
        {
            foreach (Trainee other in trainees)
            {
                if (other == trainee) continue;

                foreach (Collider birdCollider in other.Bird.GetComponentsInChildren<Collider>(true))
                    trainee.Ball.IgnoreCollisionsWith(birdCollider);

                trainee.Ball.IgnoreCollisionsWith(other.Ball.GetComponent<Collider>());
            }
        }

        return true;
    }

    // Hides the match ball and its shadow until free practice
    private void PutAwayMatchBall()
    {
        BallManager matchBall = BallManager.Instance;
        if (matchBall == null || matchBallHidden) return;
        matchBallHidden = true;

        if (matchBall.TryGetComponent(out Rigidbody rb))
        {
            matchBallWasKinematic = rb.isKinematic;
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
        }

        hiddenMatchBallParts.Clear();
        hiddenMatchBallParts.AddRange(matchBall.GetComponentsInChildren<Renderer>().Where(part => part.enabled));
        hiddenMatchBallParts.AddRange(matchBall.GetComponentsInChildren<Collider>().Where(part => part.enabled));
        foreach (Component part in hiddenMatchBallParts) SetPartEnabled(part, false);

        hiddenMatchBallFollowers.Clear();
        foreach (FollowObject follower in FindObjectsByType<FollowObject>(FindObjectsSortMode.None))
        {
            if (follower.target != matchBall.transform) continue;
            hiddenMatchBallFollowers.Add(follower.gameObject);
            follower.gameObject.SetActive(false);
        }
    }

    private void BringBackMatchBall()
    {
        BallManager matchBall = BallManager.Instance;
        if (matchBall == null || !matchBallHidden) return;
        matchBallHidden = false;

        if (matchBall.TryGetComponent(out Rigidbody rb)) rb.isKinematic = matchBallWasKinematic;

        foreach (Component part in hiddenMatchBallParts)
        {
            if (part != null) SetPartEnabled(part, true);
        }
        hiddenMatchBallParts.Clear();

        foreach (GameObject follower in hiddenMatchBallFollowers)
        {
            if (follower != null) follower.SetActive(true);
        }
        hiddenMatchBallFollowers.Clear();
    }

    private static void SetPartEnabled(Component part, bool on)
    {
        if (part is Renderer partRenderer) partRenderer.enabled = on;
        else if (part is Collider partCollider) partCollider.enabled = on;
    }

    // Player slots nobody's in have no target, since the AI doesn't fill them until free practice
    private static void HideUnusedFollowers()
    {
        foreach (FollowObject follower in FindObjectsByType<FollowObject>(FindObjectsSortMode.None))
        {
            if (follower.target == null) follower.gameObject.SetActive(false);
        }
    }

    // MultiplayerManager finds followers with GameObject.Find, which skips inactive ones
    private static void ShowAllFollowers()
    {
        foreach (FollowObject follower in FindObjectsByType<FollowObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            follower.gameObject.SetActive(true);
        }
    }

    // The countdown shows "Waiting for players..." online until it starts, but the drills don't have one
    private static void HideCountdownOverlay()
    {
        countdown matchCountdown = FindFirstObjectByType<countdown>(FindObjectsInactive.Include);
        if (matchCountdown != null) matchCountdown.HideWaitingOverlay();
    }

    // Switches over to a normal match setup for free practice. ScoreManager stops anyone from winning.
    private void StartRealPoints()
    {
        foreach (Trainee trainee in trainees)
        {
            if (trainee.Gone) continue;

            trainee.FeedTime = -1f;
            if (trainee.Ball != null) trainee.Ball.Park();
            trainee.Bird.practiceBall = null;
            trainee.Marker.Hide();

            if (trainee.Movement != null)
            {
                trainee.Movement.controlMovement(true, true);
                trainee.Movement.overrideRotation = false;
            }

            // GameManager uses where everyone is now as their spot for each point
            Teleport(trainee, trainee.Home);
        }

        BringBackMatchBall();
        practiceBallsInUse = false;

        ShowAllFollowers();
        MultiplayerManager multiplayerManager = FindFirstObjectByType<MultiplayerManager>();
        if (multiplayerManager != null) multiplayerManager.FillEmptySlotsWithAI();
        HideUnusedFollowers();
        Log($"Real points started with {FindObjectsByType<BallInteract>(FindObjectsSortMode.None).Length + FindObjectsByType<AIBehavior>(FindObjectsSortMode.None).Length} birds");

        abilitiesLocked = false;
        GameManager.Instance.StartMatch();

        // Nobody can serve until the countdown finishes. Online it runs on every machine at once.
        if (NetworkSession.IsOnline)
        {
            NetworkFx.StartCountdownEverywhere();
        }
        else
        {
            countdown matchCountdown = FindFirstObjectByType<countdown>(FindObjectsInactive.Include);
            if (matchCountdown != null) matchCountdown.StartCountdown();
            else Debug.LogError("TrainingCourt: no countdown in this scene, so nobody will be able to serve.");
        }
    }

    private IEnumerator RunDrill(TrainingDrill drill)
    {
        Log($"Starting {drill.Title}");

        foreach (Trainee trainee in trainees)
        {
            trainee.Reps = 0;
            trainee.Done = trainee.Skipped;
            trainee.Misses = 0;
            trainee.FeedTime = -1f;
        }

        // Starts now so the countdown runs while the banner is showing
        if (drill.PlaysRealPoints) StartRealPoints();

        ShowDrill(drill);
        yield return new WaitForSeconds(drillIntroSeconds);

        currentDrill = drill;
        foreach (Trainee trainee in trainees)
        {
            if (!trainee.Gone && !trainee.Skipped) drill.Begin(this, trainee);
        }

        yield return new WaitUntil(() => trainees.All(trainee => trainee.Done || trainee.Gone));

        ShowMessage(drill.ClearedTitle, drill.ClearedMessage);
        yield return new WaitForSeconds(drillOutroSeconds);

        currentDrill = null;
        foreach (Trainee trainee in trainees)
        {
            trainee.FeedTime = -1f;
            if (!trainee.Gone) drill.End(this, trainee);
        }
    }

    private void ShowDrill(TrainingDrill drill)
    {
        view.Title = drill.Title;
        view.Instructions = drill.Instructions;
        view.ShowCards = true;
        cardsDrill = drill;
    }

    // A message in the banner with the cards hidden, like between drills
    private void ShowMessage(string title, string message)
    {
        view.Title = title;
        view.Instructions = message;
        view.ShowCards = false;
    }

    private void BuildView()
    {
        view.Started = started;
        view.PracticeBallsInUse = practiceBallsInUse;
        view.Cards.Clear();

        foreach (Trainee trainee in trainees)
        {
            CourtView.Card card = new() { PlayerID = trainee.ID, Shown = !trainee.Gone };

            if (card.Shown && cardsDrill != null)
            {
                bool keyboard = UsesKeyboard(trainee);
                string button = cardsDrill.ButtonLabel(keyboard) ?? TrainingCourtUI.ButtonFor(trainee, cardsDrill.ActionName, keyboard);
                if (cardsDrill.LeadActionName != null)
                    button = $"{TrainingCourtUI.ButtonFor(trainee, cardsDrill.LeadActionName, keyboard)} + {button}";

                card.Done = trainee.Done;
                card.DoneLabel = cardsDrill.DoneLabel;
                card.Button = button;
                card.Progress = cardsDrill.Progress(trainee);
                card.Tip = TipFor(trainee, cardsDrill, keyboard);
            }

            if (trainee.Marker != null && card.Shown)
            {
                card.MarkerShown = trainee.Marker.IsShowing;
                card.MarkerPosition = trainee.Marker.transform.position;
            }

            view.Cards.Add(card);
        }
    }

    // Feedback first, then the hint if they keep missing, then the drill's standing tip
    private string TipFor(Trainee trainee, TrainingDrill drill, bool keyboard)
    {
        if (feedback.TryGetValue(trainee, out var shown) && Time.unscaledTime < shown.until) return shown.message;
        if (!trainee.Done && drill.Hint != null && trainee.Misses >= missesBeforeHint) return drill.Hint;
        return drill.StandingTip(trainee, keyboard);
    }

    private static bool UsesKeyboard(Trainee trainee)
    {
        if (NetworkSession.IsOnline) return trainee.Network != null && trainee.Network.UsingKeyboard;
        return LocalPlayerDevices.IsUsingKeyboard(trainee.ID);
    }

    // Online, sends the view when it changes, and every so often anyway for anyone who missed it
    private void SendViewToClients()
    {
        if (!NetworkSession.IsServer || Time.unscaledTime < nextViewSend) return;
        nextViewSend = Time.unscaledTime + viewSendInterval;

        byte[] bytes = TrainingCourtNetwork.Serialize(view);
        if (lastSentView != null && bytes.SequenceEqual(lastSentView) && Time.unscaledTime < nextViewResend) return;

        if (lastSentView == null) Log($"Sending views to clients ({bytes.Length} bytes)");
        TrainingCourtNetwork.SendView(bytes);
        lastSentView = bytes;
        nextViewResend = Time.unscaledTime + viewResendInterval;
    }

    // Client: shows the newest view from the host, and handles what the host can't do for this screen
    private void UpdateClient()
    {
        CourtView latest = viewFromHost;
        if (latest == null) return;

        if (latest != shownView)
        {
            if (shownView == null || shownView.PracticeBallsInUse != latest.PracticeBallsInUse)
                Log(latest.PracticeBallsInUse ? "Showing the drills" : "Showing real points");

            shownView = latest;
            practiceBallsInUse = latest.PracticeBallsInUse;

            if (practiceBallsInUse) PutAwayMatchBall();
            else BringBackMatchBall();

            if (latest.Started && !overlayHidden)
            {
                overlayHidden = true;
                HideCountdownOverlay();
                AudioManager.PlayGameMusic();
            }

            ShowClientMarkers(latest);
        }

        // Followers get their birds from MultiplayerManager's roster, which can come in later
        foreach (FollowObject follower in FindObjectsByType<FollowObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (hiddenMatchBallFollowers.Contains(follower.gameObject)) continue;
            bool used = follower.target != null;
            if (follower.gameObject.activeSelf != used) follower.gameObject.SetActive(used);
        }

        if (ui != null) ui.Render(latest);
    }

    private void ShowClientMarkers(CourtView latest)
    {
        foreach (CourtView.Card card in latest.Cards)
        {
            if (!clientMarkers.TryGetValue(card.PlayerID, out TrainingMarker marker))
            {
                if (!card.MarkerShown) continue;
                marker = TrainingMarker.Create(card.PlayerID);
                clientMarkers[card.PlayerID] = marker;
            }

            if (card.MarkerShown) marker.Show(card.MarkerPosition);
            else marker.Hide();
        }
    }

    public void FeedSoon(Trainee trainee, float delay)
    {
        trainee.FeedTime = Time.time + delay;
    }

    public void CountRep(Trainee trainee)
    {
        trainee.CountedThisBall = true;
        if (trainee.Done || currentDrill == null) return;

        trainee.Reps++;
        if (trainee.Reps >= currentDrill.RepsNeeded) SetDone(trainee, true);
    }

    public void SetDone(Trainee trainee, bool done)
    {
        trainee.Done = done;
        if (!done || currentDrill == null || currentDrill.PlaysRealPoints) return;

        // Finished: no more balls or rings for them. A ball still in the air gets put away when it lands.
        trainee.FeedTime = -1f;
        trainee.Marker.Hide();
        if (trainee.Ball != null && !trainee.Ball.InPlay) trainee.Ball.Park();
    }

    public void ShowFeedback(Trainee trainee, string message)
    {
        float seconds = ui != null ? ui.FeedbackSeconds : 3f;
        feedback[trainee] = (message, Time.unscaledTime + seconds);
    }

    public static void Teleport(Trainee trainee, Vector3 position)
    {
        NetworkSession.Teleport(trainee.Bird.gameObject, position);
        if (trainee.Body != null)
        {
            trainee.Body.position = position;
            trainee.Body.linearVelocity = Vector3.zero;
            trainee.Body.angularVelocity = Vector3.zero;
        }
    }

    // Where across the court (z) a player stands when a drill places them, so teammates don't overlap
    public float LaneZ(Trainee trainee)
    {
        List<Trainee> team = trainees.Where(other => !other.Gone && other.OnLeft == trainee.OnLeft).ToList();
        if (team.Count < 2) return 0f;
        return team.IndexOf(trainee) == 0 ? -laneSpacing : laneSpacing;
    }

    private void OnBallTouched(BallInteract bird, BallInteract.TouchType touch)
    {
        if (currentDrill == null) return;

        Trainee trainee = trainees.Find(candidate => candidate.Bird == bird);
        if (trainee == null) return;

        trainee.LastTouch = touch;
        currentDrill.OnTouch(this, trainee, touch);
    }

    private void OnBallLanded(Trainee trainee)
    {
        if (currentDrill == null || trainee.Gone) return;

        // The drill goes first, since some drills count where the ball lands
        currentDrill.OnLanded(this, trainee);
        if (!trainee.CountedThisBall) trainee.Misses++;

        if (trainee.Done && !currentDrill.PlaysRealPoints)
        {
            trainee.FeedTime = -1f;
            trainee.Ball.Park();
        }
    }

    // From PlayerNetworkController, online
    public static void ReadyPressed(BallInteract bird)
    {
        if (instance == null) return;

        Trainee trainee = instance.trainees.Find(candidate => candidate.Bird == bird);
        if (trainee != null) trainee.ReadyPressed = true;
    }

    // A client pressed Skip Tutorial: they're done with the rest of it, and ready for the match
    public static void SkipFromClient(ulong clientId)
    {
        if (instance == null) return;

        Trainee trainee = instance.trainees.Find(candidate => candidate.ClientId == clientId);
        if (trainee == null || trainee.Skipped) return;
        Log($"P{trainee.ID + 1} skipped the tutorial");

        trainee.Skipped = true;
        trainee.Done = true;
        trainee.FeedTime = -1f;
        if (trainee.Ball != null && instance.practiceBallsInUse) trainee.Ball.Park();
        trainee.Marker.Hide();
    }

    // From the pause menu's Leave Tutorial button. Online, anyone but the host only skips it for themselves.
    public static void Leave()
    {
        if (!IsActive) return;

        if (NetworkSession.IsOnline && !NetworkSession.IsServer)
        {
            TrainingCourtNetwork.SendSkip();
            if (PauseMenu.Instance != null && PauseMenu.Instance.GameIsPaused) PauseMenu.Instance.Resume();
            return;
        }

        Time.timeScale = 1f;
        Finish();
    }

    private static void Finish()
    {
        Log("Finished");

        if (NetworkSession.IsServer)
        {
            TrainingCourtNetwork.SendEnd();
            ClearRequest();
            NetworkSession.LoadMatchScene();
            return;
        }

        string nextScene = returnScene ?? GameSettings.EnsureInstance().PickMapScene();

        ClearRequest();
        SceneManager.LoadScene(nextScene);
    }
}
