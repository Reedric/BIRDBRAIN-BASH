using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The training court's banner and player cards. The layout is the Resources/TrainingCourtUI prefab. Parts are found
// by name, so keep their names. "Player Card" is a template that gets copied for each player.
// Shows whatever CourtView it's given, so it works the same on the host and on clients.
public class TrainingCourtUI : MonoBehaviour
{
    public const string ResourcePath = "TrainingCourtUI";

    private const string bannerName = "Banner";
    private const string fillName = "Fill";
    private const string titleName = "Title";
    private const string instructionsName = "Instructions";
    private const string cardRowName = "Player Cards";
    private const string cardTemplateName = "Player Card";
    private const string playerName = "Player";
    private const string buttonName = "Button";
    private const string buttonLabelName = "Label";
    private const string countName = "Count";
    private const string doneName = "Done";
    private const string tipName = "Tip";
    private const string tipTextName = "Text";

    [Header("Cards")]
    [Tooltip("How see-through a player's card is until they've finished the drill (1 is solid)")]
    [SerializeField] private float unfinishedCardAlpha = 0.75f;

    [Tooltip("How long a card's pop lasts when a player finishes a drill, in seconds")]
    [SerializeField] private float celebrateSeconds = 0.35f;

    [Header("Tips under the cards")]
    [Tooltip("How long feedback like \"BLOCKED!\" is shown for, in seconds")]
    [SerializeField] private float feedbackSeconds = 3f;

    [Tooltip("How long any tip stays up at least, once it's shown, in seconds")]
    [SerializeField] private float tipMinimumSeconds = 2.5f;

    [Tooltip("How long a tip takes to fade out, in seconds")]
    [SerializeField] private float tipFadeSeconds = 0.25f;

    [Tooltip("How long a tip's bounce takes when it pops in, in seconds")]
    [SerializeField] private float tipBounceSeconds = 0.35f;

    [Tooltip("How small a tip starts when it pops in (1 is full size). Smaller makes a bigger bounce.")]
    [SerializeField] private float tipBounceStartScale = 0.6f;

    public float FeedbackSeconds => feedbackSeconds;

    private class PlayerCard
    {
        public RectTransform Rect;
        public Vector3 Scale; // As set in the prefab
        public Image Background;
        public TMP_Text Player;
        public Image Chip;
        public TMP_Text Button;
        public TMP_Text Count;
        public TMP_Text Done;
        public Image TipBox;
        public Vector3 TipScale; // As set in the prefab
        public TMP_Text Tip;
        public CanvasGroup TipGroup;
        public string TipMessage;
        public float TipShownTime;
        public float TipBounceTime = -10f;
        public bool WasDone;
        public Coroutine Pop;
    }

    private TMP_Text title;
    private TMP_Text instructions;
    private RectTransform cardRow;
    private GameObject cardTemplate;
    private SeeThroughOverBall seeThrough;
    private readonly Dictionary<int, PlayerCard> cards = new();

    // The tip's width and text padding come from the template, and its height fits the text
    private float tipWidth;
    private float tipPaddingX;
    private float tipPaddingY;

    // Puts the prefab on the HUD under the pause menu. Returns null (and logs why) if the prefab or the pause menu is missing.
    public static TrainingCourtUI Create()
    {
        GameObject prefab = Resources.Load<GameObject>(ResourcePath);
        TrainingCourtUI prefabUI = prefab != null ? prefab.GetComponent<TrainingCourtUI>() : null;
        if (prefabUI == null)
        {
            Debug.LogError($"TrainingCourtUI: there's no Resources/{ResourcePath} prefab with a TrainingCourtUI on it.");
            return null;
        }

        PauseMenu pauseMenu = PauseMenu.Instance != null ? PauseMenu.Instance : FindFirstObjectByType<PauseMenu>();
        Transform pauseTransform = pauseMenu != null && pauseMenu.pauseMenuUI != null ? pauseMenu.pauseMenuUI.transform : null;
        if (pauseTransform == null || pauseTransform.parent == null)
        {
            Debug.LogError("TrainingCourtUI: this map has no pause menu to put the training court's UI next to.");
            return null;
        }

        TrainingCourtUI ui = Instantiate(prefabUI, pauseTransform.parent, false);
        ui.name = prefab.name;
        ui.transform.SetSiblingIndex(pauseTransform.GetSiblingIndex());

        RectTransform root = (RectTransform)ui.transform;
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;

        ui.Bind();
        return ui;
    }

    private void Bind()
    {
        RectTransform bannerFrame = Part(transform, bannerName);
        title = Part(transform, $"{bannerName}/{fillName}/{titleName}").GetComponent<TMP_Text>();
        instructions = Part(transform, $"{bannerName}/{fillName}/{instructionsName}").GetComponent<TMP_Text>();
        cardRow = Part(transform, cardRowName);

        cardTemplate = Part(cardRow, cardTemplateName).gameObject;
        cardTemplate.SetActive(false);

        RectTransform templateTip = Part(cardTemplate.transform, $"{fillName}/{tipName}");
        RectTransform templateTipText = Part(templateTip, tipTextName);
        tipWidth = templateTip.sizeDelta.x;
        tipPaddingX = (templateTip.sizeDelta.x - templateTipText.sizeDelta.x) / 2f;
        tipPaddingY = (templateTip.sizeDelta.y - templateTipText.sizeDelta.y) / 2f;

        seeThrough = GetComponent<SeeThroughOverBall>();
        if (seeThrough == null) seeThrough = gameObject.AddComponent<SeeThroughOverBall>();
        seeThrough.AddArea(bannerFrame);
    }

    // Each player's card is copied from the template the first time they show up
    private PlayerCard CardFor(int playerID)
    {
        if (cards.TryGetValue(playerID, out PlayerCard existing)) return existing;

        GameObject cardObject = Instantiate(cardTemplate, cardRow);
        cardObject.name = $"P{playerID + 1} Card";
        cardObject.SetActive(true);

        // Keep the cards in player order
        int index = 0;
        foreach (int other in cards.Keys)
        {
            if (other < playerID) index++;
        }
        cardObject.transform.SetSiblingIndex(cardTemplate.transform.GetSiblingIndex() + 1 + index);

        Transform cardTransform = cardObject.transform;
        RectTransform fill = Part(cardTransform, fillName);
        RectTransform chip = Part(fill, buttonName);
        RectTransform tipBox = Part(fill, tipName);

        PlayerCard card = new()
        {
            Rect = (RectTransform)cardTransform,
            Scale = cardTransform.localScale,
            Background = fill.GetComponent<Image>(),
            Player = Part(fill, playerName).GetComponent<TMP_Text>(),
            Chip = chip.GetComponent<Image>(),
            Button = Part(chip, buttonLabelName).GetComponent<TMP_Text>(),
            Count = Part(fill, countName).GetComponent<TMP_Text>(),
            Done = Part(fill, doneName).GetComponent<TMP_Text>(),
            TipBox = tipBox.GetComponent<Image>(),
            TipScale = tipBox.localScale,
            Tip = Part(tipBox, tipTextName).GetComponent<TMP_Text>(),
            TipGroup = tipBox.GetComponent<CanvasGroup>(),
        };

        if (card.TipGroup == null) card.TipGroup = tipBox.gameObject.AddComponent<CanvasGroup>();
        card.TipGroup.alpha = 0f;
        tipBox.gameObject.SetActive(false);
        card.Done.gameObject.SetActive(false);

        card.Player.text = $"P{playerID + 1}";
        card.Background.color = MenuStyle.GetPlayerColor(playerID);

        seeThrough.AddArea(card.Rect);
        seeThrough.AddArea(tipBox);

        cards[playerID] = card;
        return card;
    }

    private static RectTransform Part(Transform parent, string path)
    {
        Transform part = parent.Find(path);
        if (part == null) Debug.LogError($"TrainingCourtUI: the layout has no \"{path}\" under \"{parent.name}\". The parts need to keep their names.");
        return (RectTransform)part;
    }

    public void Render(CourtView view)
    {
        title.text = view.Title;
        instructions.text = view.Instructions;
        cardRow.gameObject.SetActive(view.ShowCards);

        foreach (CourtView.Card cardView in view.Cards)
        {
            PlayerCard card = CardFor(cardView.PlayerID);
            card.Rect.gameObject.SetActive(cardView.Shown);
            if (!cardView.Shown) continue;

            bool done = cardView.Done;
            card.Player.gameObject.SetActive(!done);
            card.Chip.gameObject.SetActive(!done);
            card.Count.gameObject.SetActive(!done);
            card.Done.gameObject.SetActive(done);

            if (done)
            {
                card.Done.text = cardView.DoneLabel;
            }
            else
            {
                card.Button.text = cardView.Button;
                card.Count.text = cardView.Progress;
            }

            SetTip(card, cardView.Tip);

            Color color = MenuStyle.GetPlayerColor(cardView.PlayerID);
            color.a = done ? 1f : unfinishedCardAlpha;
            card.Background.color = color;

            // A little pop when they finish
            if (done && !card.WasDone)
            {
                if (card.Pop != null) StopCoroutine(card.Pop);
                card.Pop = StartCoroutine(Pop(card));
            }
            card.WasDone = done;
        }
    }

    // Shows or hides (for null) the tip under a card. Tips bounce in, fade out, and stay up for at least
    // tipMinimumSeconds so they can be read.
    private void SetTip(PlayerCard card, string message)
    {
        float now = Time.unscaledTime;
        bool show = message != null;
        bool bounce = false;

        if (show && message != card.TipMessage)
        {
            card.TipMessage = message;
            card.TipShownTime = now;
            card.Tip.text = message;

            float width = tipWidth - 2f * tipPaddingX;
            float height = card.Tip.GetPreferredValues(message, width, 0f).y;
            card.Tip.rectTransform.sizeDelta = new Vector2(width, height);
            card.TipBox.rectTransform.sizeDelta = new Vector2(tipWidth, height + 2f * tipPaddingY);
            bounce = true;
        }
        else if (!show && card.TipMessage != null && now - card.TipShownTime < tipMinimumSeconds)
        {
            show = true;
        }

        if (show)
        {
            // Counts as popping in again if it was fading out
            if (!card.TipBox.gameObject.activeSelf || card.TipGroup.alpha < 1f) bounce = true;
            card.TipBox.gameObject.SetActive(true);
            card.TipGroup.alpha = 1f;
            if (bounce) card.TipBounceTime = now;
        }
        else
        {
            card.TipGroup.alpha = Mathf.MoveTowards(card.TipGroup.alpha, 0f, Time.unscaledDeltaTime / Mathf.Max(tipFadeSeconds, 0.01f));

            if (card.TipGroup.alpha <= 0f)
            {
                card.TipBox.gameObject.SetActive(false);
                card.TipMessage = null;
            }
        }

        // Ease out back: grows past full size a little, then settles
        float t = Mathf.Clamp01((now - card.TipBounceTime) / Mathf.Max(tipBounceSeconds, 0.01f));
        const float overshoot = 1.70158f;
        float eased = 1f + (overshoot + 1f) * Mathf.Pow(t - 1f, 3f) + overshoot * Mathf.Pow(t - 1f, 2f);
        card.TipBox.rectTransform.localScale = card.TipScale * Mathf.LerpUnclamped(tipBounceStartScale, 1f, eased);
    }

    private IEnumerator Pop(PlayerCard card)
    {
        for (float elapsed = 0f; elapsed < celebrateSeconds; elapsed += Time.unscaledDeltaTime)
        {
            float t = elapsed / celebrateSeconds;
            card.Rect.localScale = card.Scale * (1f + 0.25f * Mathf.Sin(t * Mathf.PI));
            yield return null;
        }

        card.Rect.localScale = card.Scale;
        card.Pop = null;
    }

    // The key or button for an action on the keyboard or a controller, like "J / LMB" or "LT"
    public static string ButtonFor(TrainingCourt.Trainee trainee, string actionName, bool keyboard)
    {
        InputAction action = trainee.Input != null ? trainee.Input.actions.FindAction(actionName) : null;
        if (action == null) return "?";

        List<string> shown = new();
        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding binding = action.bindings[i];
            if (binding.isComposite || binding.isPartOfComposite) continue;

            string path = binding.effectivePath;
            bool onDevice = keyboard
                ? path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>")
                : path.StartsWith("<Gamepad>");
            if (!onDevice) continue;

            string display = action.GetBindingDisplayString(i);
            if (display.Length > 0 && !shown.Contains(display)) shown.Add(display);

            // A controller only shows its first button
            if (!keyboard) break;
        }

        return shown.Count > 0 ? string.Join(" / ", shown) : action.GetBindingDisplayString();
    }
}
