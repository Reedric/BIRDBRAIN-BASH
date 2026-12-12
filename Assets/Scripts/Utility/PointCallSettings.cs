using TMPro;
using UnityEngine;

/// <summary>
/// How the IN / OUT / TOUCH marker that drops over where the ball landed looks (see PointCallIndicator).
/// Lives in Resources, so every game scene uses the same one.
/// </summary>
[CreateAssetMenu(fileName = "PointCallSettings", menuName = "Birds/Point Call Settings")]
public class PointCallSettings : ScriptableObject
{
    private const string resourcePath = "PointCallSettings";

    [Header("Marker")]
    [Tooltip("The pin drop image. Its point should be at the bottom middle.")]
    public Sprite markerSprite;
    [Tooltip("Tints the marker. The game's yellow, from the yellow menu buttons.")]
    public Color markerColor = new Color(0.922f, 0.886f, 0.271f, 1f);
    [Tooltip("Width of the marker in world units (the ball is about 1 across).")]
    [Min(0.1f)] public float markerWidth = 1.8f;

    [Header("Text")]
    public TMP_FontAsset font;
    [Tooltip("Optional. A material preset of the font, for an outline. Has to be made for the font above.")]
    public Material fontMaterial;
    public Color textColor = Color.white;
    [Tooltip("The biggest the text gets. Longer words shrink to fit the bubble.")]
    [Min(0.1f)] public float fontSize = 7f;
    [Tooltip("Where the middle of the text sits, from the bottom of the marker (0) to the top (1). The bubble part of the pin is the top two thirds.")]
    [Range(0f, 1f)] public float textHeight = 0.66f;
    public string inText = "IN";
    public string outText = "OUT";
    public string touchText = "TOUCH";

    [Header("Landing Dot")]
    [Tooltip("A small circle on the floor where the ball landed, the same shape and colour as the ball's ground follower in that scene.")]
    public bool showLandingDot = true;
    [Tooltip("Width of the dot in world units. The ball's ground follower is about 3 across.")]
    [Min(0.01f)] public float landingDotSize = 0.4f;

    [Header("Movement")]
    [Tooltip("How high above where the ball landed the bottom of the marker floats.")]
    public float floatHeight = 0.6f;
    [Tooltip("How far above its floating spot the marker starts its drop.")]
    public float dropHeight = 3f;
    [Min(0.01f)] public float dropTime = 0.45f;
    [Min(0.01f)] public float fadeInTime = 0.3f;
    [Min(0.01f)] public float fadeOutTime = 0.35f;
    [Tooltip("How far the marker drifts up and down while it floats.")]
    public float bobAmount = 0.12f;
    [Tooltip("Full up-and-down drifts per second.")]
    public float bobSpeed = 0.6f;

    private static PointCallSettings instance;

    public static PointCallSettings Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<PointCallSettings>(resourcePath);
                if (instance == null)
                    instance = CreateInstance<PointCallSettings>(); // Defaults, so the marker still shows
            }
            return instance;
        }
    }
}
