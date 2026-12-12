using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shows what the player is doing on their Discord profile, like "Online match · Beach" and "Playing as Toucan · 7–5".
/// It needs the Discord desktop app open. Without it nothing happens.
///
/// The pictures are art assets uploaded to the app in the Discord Developer Portal (Rich Presence > Art Assets):
/// "logo" outside of matches, and in a match the player's bird, named the BirdType in lowercase (toucan,
/// shimaenaga...) unless birdPictures says otherwise. A picture that isn't uploaded just doesn't show.
/// </summary>
public class DiscordPresence : MonoBehaviour
{
    // The app in the Discord Developer Portal. Its name there is what shows after "Playing".
    private const string applicationId = "1580953840197570603";

    private const float checkSeconds = 2f;
    private const int onlineMaxPlayers = 4;

    private static readonly Dictionary<string, string> mapNames = new()
    {
        { "Game_Beach", "Beach" },
        { "Game_Forest", "Park" },
        { "Game_Iceberg", "Iceberg" },
        { "Game_Volcano", "Volcano" },
    };

    // Birds whose picture on Discord is named differently from their BirdType
    private static readonly Dictionary<BirdType, string> birdPictures = new()
    {
        { BirdType.ROBOPIGEON, "31rd" },
        { BirdType.SCISSORTAIL, "flycatcher" },
    };

    private DiscordIpc discord;
    private long gameStart;
    private long sceneStart;
    private string lastActivity;
    private float nextCheck;
    private readonly string partyId = Guid.NewGuid().ToString("N");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        // Not for the headless copies used in testing
        if (Application.isBatchMode) return;

        GameObject runner = new("Discord");
        DontDestroyOnLoad(runner);
        runner.AddComponent<DiscordPresence>();
    }

    private void Awake()
    {
        gameStart = sceneStart = Now();
        discord = new DiscordIpc(applicationId);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        discord?.Stop();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        sceneStart = Now();
        nextCheck = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + checkSeconds;

        string activity = Describe().ToJson();
        if (activity == lastActivity) return;
        lastActivity = activity;
        discord.SetActivity(activity);
    }

    private Status Describe()
    {
        Status status = new() { largeImage = "logo", largeText = "BIRDBRAIN BASH", start = gameStart };
        string scene = SceneManager.GetActiveScene().name;

        if (mapNames.TryGetValue(scene, out string map))
        {
            DescribeMatch(status, map);
        }
        else if (scene == "CharSelect")
        {
            status.details = "Picking a bird";
            status.state = NetworkSession.IsOnline ? "Online" : "Local match";
            AddLobby(status);
        }
        else if (scene == "Aviary")
        {
            status.details = "Checking out the Aviary";
        }
        else if (scene == "HowToPlay")
        {
            status.details = "Getting ready to play";
        }
        else if (AddLobby(status))
        {
            status.details = "In an online lobby";
            status.state = "Waiting for players";
        }
        else
        {
            status.details = "In the menus";
        }

        return status;
    }

    private void DescribeMatch(Status status, string map)
    {
        status.start = sceneStart;

        BallInteract me = FindMyBird(out int humans);

        if (TrainingCourt.IsActive) status.details = $"Training court · {map}";
        else if (NetworkSession.IsOnline) status.details = $"Online match · {map}";
        else if (humans > 1) status.details = $"Local match · {map}";
        else status.details = $"Vs bots · {map}";

        if (me != null)
        {
            BirdType type = me.GetBirdType();
            string bird = BirdName(type);
            status.largeImage = birdPictures.TryGetValue(type, out string picture) ? picture : type.ToString().ToLowerInvariant();
            status.largeText = bird;
            status.state = $"Playing as {bird}";
        }
        else
        {
            status.state = "Spectating";
        }

        if (TrainingCourt.IsActive) return;
        string score = Score(me);
        if (score != null) status.state += $" · {score}";
    }

    // Online, the bird this computer controls. Locally, the human with the lowest player number.
    private static BallInteract FindMyBird(out int humans)
    {
        humans = 0;
        if (NetworkSession.IsOnline)
        {
            NetworkObject mine = NetworkManager.Singleton.LocalClient?.PlayerObject;
            return mine != null ? mine.GetComponent<BallInteract>() : null;
        }

        BallInteract first = null;
        foreach (BallInteract bird in FindObjectsByType<BallInteract>(FindObjectsSortMode.None))
        {
            if (bird.TryGetComponent(out AIBehavior ai) && ai.enabled) continue;
            humans++;
            if (first == null || bird.playerID < first.playerID) first = bird;
        }
        return first;
    }

    // From the player's side, so "7–5" means their team has 7
    private static string Score(BallInteract me)
    {
        ScoreManager score = ScoreManager.Instance;
        GameManager game = GameManager.Instance;
        if (score == null || game == null) return null;
        if (NetworkSession.IsOnline && !score.IsSpawned) return null;

        bool left = me == null || me.onLeft;
        int ours = left ? score.side1Score : score.side2Score;
        int theirs = left ? score.side2Score : score.side1Score;
        int ourSets = left ? score.side1SetsWon : score.side2SetsWon;
        int theirSets = left ? score.side2SetsWon : score.side1SetsWon;
        bool multipleSets = ourSets + theirSets > 1;

        if (game.gameState == GameManager.GameState.GameOver)
        {
            if (me == null) return "Match over";
            string result = ourSets > theirSets ? "Won" : "Lost";
            return multipleSets ? $"{result} {ourSets}–{theirSets}" : $"{result} the match";
        }

        string text = $"{ours}–{theirs}";
        if (ourSets + theirSets > 0) text += $" (sets {ourSets}–{theirSets})";
        return text;
    }

    // Shows "2 of 4" next to the status while in an online lobby
    private bool AddLobby(Status status)
    {
        StartNetworkedLobbyForNumPlayers lobby = StartNetworkedLobbyForNumPlayers.Instance;
        if (!NetworkSession.IsOnline || lobby == null || !lobby.IsSpawned || lobby.Players == null) return false;

        int players = 0;
        foreach (LobbyPlayer player in lobby.Players)
        {
            if (!player.isAI) players++;
        }

        status.partyId = partyId;
        status.partySize = players;
        status.partyMax = Mathf.Max(players, onlineMaxPlayers);
        return true;
    }

    private static string BirdName(BirdType type)
    {
        BirdData data = BirdDatabase.Get(type);
        if (data != null && !string.IsNullOrEmpty(data.birdName)) return data.birdName;

        string name = type.ToString().ToLowerInvariant();
        return char.ToUpperInvariant(name[0]) + name.Substring(1);
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private class Status
    {
        public string details;
        public string state;
        public long start;
        public string largeImage;
        public string largeText;
        public string partyId;
        public int partySize;
        public int partyMax;

        public string ToJson()
        {
            string assets = JsonObject(Text("large_image", largeImage), Text("large_text", largeText));
            string party = partyMax > 0
                ? $"\"party\":{JsonObject(Text("id", partyId), $"\"size\":[{partySize},{partyMax}]")}"
                : null;

            return JsonObject(Text("details", details), Text("state", state), $"\"timestamps\":{{\"start\":{start}}}",
                $"\"assets\":{assets}", party);
        }

        private static string JsonObject(params string[] fields) => "{" + string.Join(",", fields.Where(field => field != null)) + "}";

        private static string Text(string key, string value) => value == null ? null : $"\"{key}\":\"{Escape(value)}\"";

        private static string Escape(string value)
        {
            StringBuilder escaped = new(value.Length);
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') escaped.Append('\\').Append(c);
                else if (c < ' ') escaped.Append("\\u").Append(((int)c).ToString("x4"));
                else escaped.Append(c);
            }
            return escaped.ToString();
        }
    }
}
