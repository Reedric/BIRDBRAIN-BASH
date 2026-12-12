using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class StatManager : MonoBehaviour
{
    // Enum type for figuring how to update the score correctly
    public enum InteractionType
    {
        Bump, // Player bumps the ball
        Set, // Player sets the ball
        Spike, // Player spikes the ball
        BlockTouch, // Player gets a block touch
        Block, // Player full blocks the ball
        Serve, // Player serves the ball
        AbilityUse, // Player uses either of their abilities
        Scored // Player scored the last point
    }

    public int[] playerScores; // Scores for each player
    public int[] numSpikes; // Number of spikes that resulted in points for each player
    public int[] numBlocks; // Number of full blocks (not block touches) for each player
    public int[] numPoints; // Number of points scored by each player
    public GameObject scoreboard; // The UI asset for the scoreboard

    [SerializeField] private BirdDatabase birds; // The database ScriptableObject that holds all the bird information
    private RawImage[] uiPlayerIcons; // The UI player icons for the scoreboard
    private TextMeshProUGUI[] uiPlayerScores; // The UI text elements corresponding to each player's score
    private TextMeshProUGUI[] uiNumSpikes; // The UI text elements corresponding to each player's number of spikes
    private TextMeshProUGUI[] uiNumBlocks; // The UI text elements corresponding to each player's number of blocks
    private TextMeshProUGUI[] uiNumPoints; // The UI text elements corresponding to each player's number of points scored

    private static StatManager instance;
    public static StatManager Instance => instance;

    void Awake()
    {
        // Initialize singleton to this script
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    IEnumerator Start()
    {
        // Initialize non-UI variables
        playerScores = new int[4];
        numSpikes = new int[4];
        numBlocks = new int[4];
        numPoints = new int[4];

        // Initialize UI variables
        uiPlayerIcons = new RawImage[4];
        uiPlayerIcons[0] = scoreboard.transform.Find("LP1").GetComponent<RawImage>();
        uiPlayerIcons[1] = scoreboard.transform.Find("LP2").GetComponent<RawImage>();
        uiPlayerIcons[2] = scoreboard.transform.Find("RP1").GetComponent<RawImage>();
        uiPlayerIcons[3] = scoreboard.transform.Find("RP2").GetComponent<RawImage>();

        while (GameManager.Instance.leftPlayer1 == null) yield return null;

        BallInteract lp1bInteract = GameManager.Instance.leftPlayer1.GetComponent<BallInteract>();
        BallInteract lp2bInteract = GameManager.Instance.leftPlayer2.GetComponent<BallInteract>();
        BallInteract rp1bInteract = GameManager.Instance.rightPlayer1.GetComponent<BallInteract>();
        BallInteract rp2bInteract = GameManager.Instance.rightPlayer2.GetComponent<BallInteract>();

        if (lp1bInteract == null)
        {
            uiPlayerIcons[0].texture = GetBirdIcon(GameManager.Instance.leftPlayer1.GetComponent<AIBehavior>().GetBirdType());
        }
        else
        {
            uiPlayerIcons[0].texture = GetBirdIcon(lp1bInteract.GetBirdType());
        }

        if (lp2bInteract == null)
        {
            uiPlayerIcons[1].texture = GetBirdIcon(GameManager.Instance.leftPlayer2.GetComponent<AIBehavior>().GetBirdType());
        }
        else
        {
            uiPlayerIcons[1].texture = GetBirdIcon(lp2bInteract.GetBirdType());
        }

        if (rp1bInteract == null)
        {
            uiPlayerIcons[2].texture = GetBirdIcon(GameManager.Instance.rightPlayer1.GetComponent<AIBehavior>().GetBirdType());
        }
        else
        {
            uiPlayerIcons[2].texture = GetBirdIcon(rp1bInteract.GetBirdType());
        }

        if (rp2bInteract == null)
        {
            uiPlayerIcons[3].texture = GetBirdIcon(GameManager.Instance.rightPlayer2.GetComponent<AIBehavior>().GetBirdType());
        }
        else
        {
            uiPlayerIcons[3].texture = GetBirdIcon(rp2bInteract.GetBirdType());
        }

        uiPlayerScores = new TextMeshProUGUI[4];
        uiNumSpikes = new TextMeshProUGUI[4];
        uiNumBlocks = new TextMeshProUGUI[4];
        uiNumPoints = new TextMeshProUGUI[4];

        for (int i = 0; i < 4; ++i)
        {
            uiPlayerScores[i] = uiPlayerIcons[i].transform.Find("Score").GetComponent<TextMeshProUGUI>();
            uiNumSpikes[i] = uiPlayerIcons[i].transform.Find("Spikes").GetComponent<TextMeshProUGUI>();
            uiNumBlocks[i] = uiPlayerIcons[i].transform.Find("Blocks").GetComponent<TextMeshProUGUI>();
            uiNumPoints[i] = uiPlayerIcons[i].transform.Find("PointsWon").GetComponent<TextMeshProUGUI>();

            uiPlayerScores[i].text = "0";
            uiNumSpikes[i].text = "0";
            uiNumBlocks[i].text = "0";
            uiNumPoints[i].text = "0";
        }

        if (GameSettings.Instance != null)
        {
            if (GameSettings.Instance.CurrentTeamArrangement == GameSettings.TeamArrangement.P1P2_vs_P3P4)
            {
                uiPlayerIcons[0].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P1";
                uiPlayerIcons[1].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P2";
                uiPlayerIcons[2].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P3";
                uiPlayerIcons[3].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P4";
            }
            else if (GameSettings.Instance.CurrentTeamArrangement == GameSettings.TeamArrangement.P1P3_vs_P2P4)
            {
                uiPlayerIcons[0].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P1";
                uiPlayerIcons[1].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P3";
                uiPlayerIcons[2].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P2";
                uiPlayerIcons[3].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P4";
            }
            else if (GameSettings.Instance.CurrentTeamArrangement == GameSettings.TeamArrangement.P1P4_vs_P2P3)
            {
                uiPlayerIcons[0].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P1";
                uiPlayerIcons[1].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P4";
                uiPlayerIcons[2].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P2";
                uiPlayerIcons[3].transform.Find("PNum").GetComponent<TextMeshProUGUI>().text = "P3";
            }
        }

        // Hide the scoreboard
        scoreboard.SetActive(false);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    /// <summary>
    /// Updates the stats for the given player with the interaction they just had
    /// </summary>
    /// <param name="playerIndex">index of the player for the arrays</param>
    /// <param name="interaction">interaction the player just had</param>
    public void UpdateStats(int playerIndex, InteractionType interaction)
    {
        // If the player index out of bound, return
        if (playerIndex < 0 || playerIndex > 3) return;

        // Figure out how many points to update the score with
        int pointsToAdd = GetScore(interaction);

        // Convert the player index
        playerIndex = ConvertPlayerIndex(playerIndex);

        // Update the score for the given player
        playerScores[playerIndex] += pointsToAdd;
        uiPlayerScores[playerIndex].text = playerScores[playerIndex].ToString();

        // If the player spiked or blocked the ball, update those arrays as well
        if (interaction == InteractionType.Spike)
        {
            numSpikes[playerIndex]++;
            uiNumSpikes[playerIndex].text = numSpikes[playerIndex].ToString();
        }
        else if (interaction == InteractionType.Block)
        {
            numBlocks[playerIndex]++;
            uiNumBlocks[playerIndex].text = numBlocks[playerIndex].ToString();
        }

        if (interaction == InteractionType.Scored)
        {
            numPoints[playerIndex]++;
            uiNumPoints[playerIndex].text = numPoints[playerIndex].ToString();
        }
    }

    /// <summary>
    /// Gets the score value associated with a specific interaction
    /// </summary>
    /// <param name="interaction">the interaction to get the score value of</param>
    /// <returns>The score amount associated with that interaction</returns>
    private int GetScore(InteractionType interaction)
    {
        // Depending on the interaction, the player gets a certain amount of points
        switch (interaction)
        {
            case InteractionType.Bump: case InteractionType.Set: case InteractionType.BlockTouch: case InteractionType.Serve:
                return 5;
            case InteractionType.Spike: case InteractionType.Block: case InteractionType.AbilityUse:
                return 10;
            case InteractionType.Scored:
                return 25;
            default:
                return 0;
        }
    }

    /// <summary>
    /// Gets the icon for the given bird type using the BirdDatabase Scriptable object
    /// </summary>
    /// <param name="birdType">The bird to get the icon for</param>
    /// <returns>The texture of the icon for the given bird type</returns>
    private Texture GetBirdIcon(BirdType birdType)
    {
        // Get the icon for the given bird type using the scriptable object data
        switch (birdType)
        {
            case BirdType.CHICKEN:
                return birds.GetBirdData("Chicken").icon;
            case BirdType.CROW:
                return birds.GetBirdData("Crow").icon;
            case BirdType.DODO:
                return birds.GetBirdData("Dodo").icon;
            case BirdType.EAGLE:
                return birds.GetBirdData("Eagle").icon;
            case BirdType.HUMMINGBIRD:
                return birds.GetBirdData("Hummingbird").icon;
            case BirdType.KIWI:
                return birds.GetBirdData("Kiwi").icon;
            case BirdType.LOVEBIRD:
                return birds.GetBirdData("Lovebird").icon;
            case BirdType.MACAW:
                return birds.GetBirdData("Macaw").icon;
            case BirdType.OSTRICH:
                return birds.GetBirdData("Ostrich").icon;
            case BirdType.OWL:
                return birds.GetBirdData("Owl").icon;
            case BirdType.PELICAN:
                return birds.GetBirdData("Pelican").icon;
            case BirdType.PENGUIN:
                return birds.GetBirdData("Penguin").icon;
            case BirdType.PHOENIX:
                return birds.GetBirdData("Phoenix").icon;
            case BirdType.PUKEKO:
                return birds.GetBirdData("Pukeko").icon;
            case BirdType.ROBOPIGEON:
                return birds.GetBirdData("31rd").icon;
            case BirdType.SCISSORTAIL:
                return birds.GetBirdData("Scissortail").icon;
            case BirdType.SEAGULL:
                return birds.GetBirdData("Seagull").icon;
            case BirdType.SHIMAENAGA:
                return birds.GetBirdData("Shima Enaga").icon;
            case BirdType.TOUCAN:
                return birds.GetBirdData("Toucan").icon;
            default:
                return birds.GetBirdData("Penguin").icon;
        }
    }

    /// <summary>
    /// Convert the player index if necessary based off of the team arrangement
    /// </summary>
    /// <param name="pIndex">the index of the player based off of the character select screen</param>
    /// <returns>the converted player index for the scoreboard</returns>
    private int ConvertPlayerIndex(int pIndex)
    {
        // If the settings don't exist, the index should just stay as is
        if (GameSettings.Instance == null) return pIndex;

        // Get the team configuration
        GameSettings.TeamArrangement arr = GameSettings.Instance.CurrentTeamArrangement;

        // Compare the team arrangement, and convert the index accordingly
        if (arr == GameSettings.TeamArrangement.P1P3_vs_P2P4)
        {
            if (pIndex == 1) return 2; // P3 on scoreboard is P2 on the character select screen
            else if (pIndex == 2) return 1; // P2 on scoreboard is P3 on the character select screen
            else return pIndex; // Player 1 is still index 0 and player 4 is still index 3
        }
        else if (arr == GameSettings.TeamArrangement.P1P4_vs_P2P3)
        {
            if (pIndex == 1) return 2; // P3 on scoreboard is P2 on the character select screen
            else if (pIndex == 2) return 3; // P4 on scoreboard is P3 on the character select screen
            else if (pIndex == 3) return 1; // P2 on scoreboard is P4 on the characater select screen
            else return pIndex; // P1 on scoreboard is P1 on character select screen
        }
        else
        {
            return pIndex; // With the P1P2_vs_P3P4 configuration, all indices match correctly
        }
    }

    /// <summary>
    /// Toggles the visibility of the stat scoreboard
    /// </summary>
    public void ToggleScoreboard()
    {
        // If visible, make the scoreboard invisible, and vice versa
        scoreboard.SetActive(!scoreboard.activeInHierarchy);
    }
}
