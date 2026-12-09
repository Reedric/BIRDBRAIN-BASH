using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class HUDManager : MonoBehaviour
{
    // Ability Icon UI, replaces the plain RawImage references for abilities

    [System.Serializable]
    public class AbilityIconUI
    {
        public RawImage baseIcon;
        public Image cooldownOverlay;
        public TMP_Text cooldownText;

        public void ResetImmediately()
        {
            if (cooldownOverlay != null)
            {
                cooldownOverlay.fillAmount = 0f;
                cooldownOverlay.gameObject.SetActive(false);
            }
            if (cooldownText != null)
            {
                cooldownText.gameObject.SetActive(false);
                cooldownText.text = "";
            }
        }

        // Call this to kick off the cooldown animation
        public IEnumerator RunCooldown(float duration)
        {
            yield return RunCooldown(duration, duration);
        }

        public IEnumerator RunCooldown(float remainingDuration, float totalDuration)
        {
            totalDuration = Mathf.Max(totalDuration, 0.0001f);
            remainingDuration = Mathf.Clamp(remainingDuration, 0f, totalDuration);
            SetOnCooldown(true, remainingDuration / totalDuration);

            float elapsed = 0f;
            while (elapsed < remainingDuration)
            {
                // Only elapse time if the point is in progress
                if (GameManager.PointInProgress())
                {
                    elapsed += Time.deltaTime;
                    float remaining = Mathf.Max(0f, remainingDuration - elapsed);

                    // fillAmount 1 = fully covered, 0 = fully revealed
                    if (cooldownOverlay != null)
                        cooldownOverlay.fillAmount = remaining / totalDuration;

                    if (cooldownText != null)
                        cooldownText.text = Mathf.CeilToInt(remaining).ToString();
                }

                yield return null;
            }

            SetOnCooldown(false);
        }

        private void SetOnCooldown(bool onCooldown, float fillAmount = 1f)
        {
            if (cooldownOverlay != null)
            {
                cooldownOverlay.fillAmount = onCooldown ? fillAmount : 0f;
                cooldownOverlay.gameObject.SetActive(onCooldown);
            }
            if (cooldownText != null)
            {
                cooldownText.gameObject.SetActive(onCooldown);
                cooldownText.text = "";
            }
        }
    }

    // Player Card UI

    [System.Serializable]
    public class PlayerCardUI
    {
        public GameObject cardRoot;
        public TMP_Text playerNameText;
        public RawImage playerIcon;

        [Header("Team Background")]
        public RawImage teamBackground;

        public AbilityIconUI offensiveAbility;
        public AbilityIconUI defensiveAbility;
        public RawImage offensiveArmedIcon;
    }

    [Header("Player Cards (Player 1 → 4)")]
    public PlayerCardUI player1Card;
    public PlayerCardUI player2Card;
    public PlayerCardUI player3Card;
    public PlayerCardUI player4Card;

    [Header("Team Card Sprites")]
    [SerializeField] private Texture blueTeamCardTexture;
    [SerializeField] private Texture pinkTeamCardTexture;

    // Bird names and icons come from each bird's BirdData (see BirdDatabase)


    private static HUDManager instance;
    public static HUDManager Instance => instance;

    [Header("Offensive Armed Indicator")]
    [SerializeField] private Color offensiveArmedColor = Color.yellow;
    [SerializeField] private Color offensiveUnarmedColor = Color.gray;
    [SerializeField] private float armedFlourishDuration = 0.2f;
    [SerializeField] private float armedFlourishScale = 1.4f;

    // Tracks running cooldown coroutines so we can cancel them if needed
    private Coroutine[] offensiveCooldowns = new Coroutine[4];
    private Coroutine[] defensiveCooldowns = new Coroutine[4];
    private Coroutine[] armedFlourishCoroutines = new Coroutine[4];

    // Prevents the armed indicator from being toggled again while its animation is playing.
    private bool[] armedIndicatorAnimating = new bool[4];

    private class BirdHUDData
    {
        public string displayName;
        public Texture playerIcon;
        public Texture offensiveIcon;
        public Texture defensiveIcon;
        public bool showOffensiveArmedIcon;
    }


    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
    }
    
    private void Start()
    {
        ResetAllCooldownIcons();
        PopulatePlayerCards();
        UpdateTeamCardBackgrounds();
    }

    private void ResetAllCooldownIcons()
    {
        foreach (PlayerCardUI card in GetOrderedCards())
        {
            if (card == null) continue;
            card.offensiveAbility?.ResetImmediately();
            card.defensiveAbility?.ResetImmediately();
        }
    }

    public void RegisterAICard(int playerIndex, BirdType birdType)
    {
        PlayerCardUI[] cards = GetOrderedCards();
        if (playerIndex < 0 || playerIndex >= cards.Length || cards[playerIndex] == null) return;

        BirdHUDData data = GetBirdHUDData(birdType);
        // if (data != null)
            // data.displayName = "CPU " + data.displayName;

        if (cards[playerIndex].cardRoot != null)
            cards[playerIndex].cardRoot.SetActive(true);

        ApplyBirdDataToCard(cards[playerIndex], data);
    }

    // Online, players' cards show their own names instead of their birds'. Kept so a refreshed card keeps it too.
    private readonly string[] playerNames = new string[4];

    public void SetPlayerName(int playerIndex, string playerName)
    {
        if (playerIndex < 0 || playerIndex >= playerNames.Length) return;

        playerNames[playerIndex] = PlayerNames.Shorten(playerName);
        ApplyPlayerName(playerIndex);
    }

    private void ApplyPlayerName(int playerIndex)
    {
        PlayerCardUI[] cards = GetOrderedCards();
        if (playerIndex >= cards.Length || cards[playerIndex]?.playerNameText == null) return;

        if (!string.IsNullOrEmpty(playerNames[playerIndex]))
            cards[playerIndex].playerNameText.text = playerNames[playerIndex];
    }

    private void PopulatePlayerCards()
    {
        List<BirdType> selectedBirds = DataTransferManager.selectedBirds;

        if (selectedBirds == null || selectedBirds.Count == 0)
        {
            Debug.LogWarning("[HUDManager] DataTransferManager.selectedBirds is empty.");
            return;
        }

        PlayerCardUI[] cards = GetOrderedCards();

        // Only loop through human player slots. AI slots are handled
        // by RegisterAICard() which runs in MultiplayerManager.Awake(). Looping
        // through all 4 cards here would call SetActive(false) on AI cards after
        // RegisterAICard() has already set them up.
        for (int i = 0; i < selectedBirds.Count; i++)
        {
            PlayerCardUI card = cards[i];
            if (card == null) continue;

            if (card.cardRoot != null)
                card.cardRoot.SetActive(true);

            BirdHUDData data = GetBirdHUDData(selectedBirds[i]);
            ApplyBirdDataToCard(card, data);
        }
    }

    private void ApplyBirdDataToCard(PlayerCardUI card, BirdHUDData data)
    {
        if (data == null) { Debug.LogWarning("[HUDManager] Missing bird HUD data."); return; }

        if (card.playerNameText != null) card.playerNameText.text = data.displayName;
        if (card.playerIcon != null) card.playerIcon.texture = data.playerIcon;
        if (card.offensiveAbility?.baseIcon != null) card.offensiveAbility.baseIcon.texture = data.offensiveIcon;
        if (card.defensiveAbility?.baseIcon != null) card.defensiveAbility.baseIcon.texture = data.defensiveIcon;

        if (card.offensiveArmedIcon != null)
        {
            card.offensiveArmedIcon.gameObject.SetActive(data.showOffensiveArmedIcon);
            card.offensiveArmedIcon.color = offensiveUnarmedColor;
        }
    }

    public void UpdateTeamCardBackgrounds()
    {
        MultiplayerManager multiplayerManager =
            FindFirstObjectByType<MultiplayerManager>();

        if (multiplayerManager == null)
        {
            Debug.LogWarning(
                "[HUDManager] Could not find MultiplayerManager when updating team card backgrounds."
            );
            return;
        }

        PlayerCardUI[] cards = GetOrderedCards();

        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] == null || cards[i].teamBackground == null)
                continue;

            bool onLeft = multiplayerManager.IsPlayerOnLeft(i);

            cards[i].teamBackground.texture =
                onLeft
                    ? blueTeamCardTexture
                    : pinkTeamCardTexture;
        }
    }

    // Cooldown functions, call these from bird ability scripts

    /// <summary>
    /// Triggers the offensive ability cooldown animation for a given player.
    /// Call this right when the player uses their offensive ability.
    /// Example: HUDManager.Instance.TriggerOffensiveCooldown(playerIndex, 8f);
    /// </summary>
    public void TriggerOffensiveCooldown(int playerIndex, float duration)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.TriggerOffensiveCooldown, playerIndex, duration);

        AbilityIconUI icon = GetOffensiveIcon(playerIndex);
        if (icon == null) return;

        if (offensiveCooldowns[playerIndex] != null)
            StopCoroutine(offensiveCooldowns[playerIndex]);

        offensiveCooldowns[playerIndex] = StartCoroutine(RunOffensiveCooldownWithSFX(icon, playerIndex, duration));
    }

    /// Triggers the defensive ability cooldown animation for a given player.
    /// Call this right when the player uses their defensive ability.
    /// Example: HUDManager.Instance.TriggerDefensiveCooldown(playerIndex, 5f);
    public void TriggerDefensiveCooldown(int playerIndex, float duration)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.TriggerDefensiveCooldown, playerIndex, duration);

        AbilityIconUI icon = GetDefensiveIcon(playerIndex);
        if (icon == null) return;

        if (defensiveCooldowns[playerIndex] != null)
            StopCoroutine(defensiveCooldowns[playerIndex]);

        defensiveCooldowns[playerIndex] = StartCoroutine(RunDefensiveCooldownWithSFX(icon, playerIndex, duration));
    }

    public void UpdateOffensiveCooldown(int playerIndex, float remainingDuration, float totalDuration)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.UpdateOffensiveCooldown, playerIndex, remainingDuration, totalDuration);

        AbilityIconUI icon = GetOffensiveIcon(playerIndex);
        if (icon == null) return;

        if (offensiveCooldowns[playerIndex] != null)
            StopCoroutine(offensiveCooldowns[playerIndex]);

        offensiveCooldowns[playerIndex] = StartCoroutine(
            RunOffensiveCooldownWithSFX(icon, playerIndex, remainingDuration, totalDuration)
        );
    }

    public void UpdateDefensiveCooldown(int playerIndex, float remainingDuration, float totalDuration)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.UpdateDefensiveCooldown, playerIndex, remainingDuration, totalDuration);

        AbilityIconUI icon = GetDefensiveIcon(playerIndex);
        if (icon == null) return;

        if (defensiveCooldowns[playerIndex] != null)
            StopCoroutine(defensiveCooldowns[playerIndex]);

        defensiveCooldowns[playerIndex] = StartCoroutine(
            RunDefensiveCooldownWithSFX(icon, playerIndex, remainingDuration, totalDuration)
        );
    }

    // Runs the offensive cooldown animation then fires the ability-ready SFX.
    private IEnumerator RunOffensiveCooldownWithSFX(AbilityIconUI icon, int playerIndex, float duration)
    {
        yield return StartCoroutine(icon.RunCooldown(duration));

        if (playerIndex <= 1)
            AudioManager.PlayTeam1OffensiveReadySound();
        else
            AudioManager.PlayTeam2OffensiveReadySound();
    }

    // Runs the defensive cooldown animation then fires the ability-ready SFX.
    private IEnumerator RunDefensiveCooldownWithSFX(AbilityIconUI icon, int playerIndex, float duration)
    {
        yield return StartCoroutine(icon.RunCooldown(duration));

        if (playerIndex <= 1)
            AudioManager.PlayTeam1DefensiveReadySound();
        else
            AudioManager.PlayTeam2DefensiveReadySound();
    }

    private IEnumerator RunOffensiveCooldownWithSFX(AbilityIconUI icon, int playerIndex, float remainingDuration, float totalDuration)
    {
        yield return StartCoroutine(icon.RunCooldown(remainingDuration, totalDuration));

        if (playerIndex <= 1)
            AudioManager.PlayTeam1OffensiveReadySound();
        else
            AudioManager.PlayTeam2OffensiveReadySound();
    }

    private IEnumerator RunDefensiveCooldownWithSFX(AbilityIconUI icon, int playerIndex, float remainingDuration, float totalDuration)
    {
        yield return StartCoroutine(icon.RunCooldown(remainingDuration, totalDuration));

        if (playerIndex <= 1)
            AudioManager.PlayTeam1DefensiveReadySound();
        else
            AudioManager.PlayTeam2DefensiveReadySound();
    }

    /// Cancels any running cooldown and resets the icon immediately.
    /// Useful if a cooldown reduction effect fires mid-cooldown.
    public void ResetOffensiveCooldown(int playerIndex)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.ResetOffensiveCooldown, playerIndex);

        if (offensiveCooldowns[playerIndex] != null)
            StopCoroutine(offensiveCooldowns[playerIndex]);

        AbilityIconUI icon = GetOffensiveIcon(playerIndex);
        icon?.ResetImmediately();
    }

    public void ResetDefensiveCooldown(int playerIndex)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.ResetDefensiveCooldown, playerIndex);

        if (defensiveCooldowns[playerIndex] != null)
            StopCoroutine(defensiveCooldowns[playerIndex]);

        AbilityIconUI icon = GetDefensiveIcon(playerIndex);
        icon?.ResetImmediately();
    }

    /// Updates the "offensive armed" indicator for abilities that arm on button press and fire on the next spike
    /// (Penguin, Phoenix). Pass playFeedback = false to revert the indicator silently, e.g. once the ability fires.
    public void SetOffensiveArmed(int playerIndex, bool armed, bool playFeedback = true)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.SetOffensiveArmed, playerIndex, 0f, playFeedback ? 1f : 0f, armed);

        PlayerCardUI[] cards = GetOrderedCards();
        if (playerIndex < 0 || playerIndex >= cards.Length || cards[playerIndex] == null) return;

        RawImage indicator = cards[playerIndex].offensiveArmedIcon;
        if (indicator == null) return;

        // Ignore additional arm/unarm requests until the current flourish finishes.
        if (armedIndicatorAnimating[playerIndex])
            return;

        indicator.color = armed ? offensiveArmedColor : offensiveUnarmedColor;

        if (!playFeedback) return;

        if (armed)
            AudioManager.PlayAbilityArmedSound();
        else
            AudioManager.PlayAbilityUnarmedSound();

        if (armedFlourishCoroutines[playerIndex] != null)
            StopCoroutine(armedFlourishCoroutines[playerIndex]);

        armedFlourishCoroutines[playerIndex] = StartCoroutine(
            PunchScale(indicator.rectTransform, playerIndex)
        );
    }

    private IEnumerator PunchScale(RectTransform rectTransform, int playerIndex)
    {
        if (rectTransform == null)
            yield break;

        Vector3 originalScale = rectTransform.localScale;
        float elapsed = 0f;

        armedIndicatorAnimating[playerIndex] = true;

        while (elapsed < armedFlourishDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / armedFlourishDuration;
            float bounce = Mathf.Sin(t * Mathf.PI);
            float scale = 1f + (armedFlourishScale - 1f) * bounce;

            // Always scale from the original size, never the current animated size.
            rectTransform.localScale = originalScale * scale;

            yield return null;
        }

        rectTransform.localScale = originalScale;
        armedIndicatorAnimating[playerIndex] = false;
        armedFlourishCoroutines[playerIndex] = null;
    }

    // Helpers

    private AbilityIconUI GetOffensiveIcon(int playerIndex)
    {
        PlayerCardUI[] cards = GetOrderedCards();
        if (playerIndex < 0 || playerIndex >= cards.Length || cards[playerIndex] == null) return null;
        return cards[playerIndex].offensiveAbility;
    }

    private AbilityIconUI GetDefensiveIcon(int playerIndex)
    {
        PlayerCardUI[] cards = GetOrderedCards();
        if (playerIndex < 0 || playerIndex >= cards.Length || cards[playerIndex] == null) return null;
        return cards[playerIndex].defensiveAbility;
    }

    private PlayerCardUI[] GetOrderedCards() =>
        new[] { player1Card, player2Card, player3Card, player4Card };

    /// Returns the defensive ability icon texture for a given bird type (used by abilities
    /// that temporarily borrow another bird's icon, e.g. Macaw's Repeat After You).
    public Texture GetDefensiveIconForBird(BirdType bird) => GetBirdHUDData(bird)?.defensiveIcon;

    /// Overrides the defensive ability icon shown for a player without touching cooldown state.
    public void SetDefensiveIcon(int playerIndex, Texture icon)
    {
        AbilityIconUI ability = GetDefensiveIcon(playerIndex);
        if (ability?.baseIcon != null) ability.baseIcon.texture = icon;
    }

    // Same as SetDefensiveIcon using another bird's icon. Unlike a texture, a bird type can be sent to online clients.
    public void SetDefensiveIconForBird(int playerIndex, BirdType bird)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.SetDefensiveIconForBird, playerIndex, (int)bird);
        SetDefensiveIcon(playerIndex, GetDefensiveIconForBird(bird));
    }

    public void RefreshPlayerCard(int playerIndex)
    {
        NetworkFx.ForwardHud(NetworkFx.HudEvent.RefreshPlayerCard, playerIndex);

        if (DataTransferManager.selectedBirds == null ||
            playerIndex < 0 ||
            playerIndex >= DataTransferManager.selectedBirds.Count) return;

        PlayerCardUI[] cards = GetOrderedCards();
        if (playerIndex >= cards.Length || cards[playerIndex] == null) return;

        ApplyBirdDataToCard(cards[playerIndex], GetBirdHUDData(DataTransferManager.selectedBirds[playerIndex]));
        ApplyPlayerName(playerIndex);
    }

    private BirdHUDData GetBirdHUDData(BirdType bird)
    {
        BirdData data = BirdDatabase.Get(bird);
        if (data == null) return null;

        return new BirdHUDData
        {
            displayName = data.birdName,
            playerIcon = data.icon,
            offensiveIcon = data.offensive.icon,
            defensiveIcon = data.defensive.icon,
            // These offensives arm first and go off on the next spike
            showOffensiveArmedIcon = bird == BirdType.PENGUIN || bird == BirdType.TOUCAN || bird == BirdType.PHOENIX
        };
    }
}