using UnityEngine;

/// <summary>
/// How the ball's depth helpers look (see BallVisibilityAids): a thin line from the ball down to the floor, and a
/// slowly spinning ring on the floor under it. Lives in Resources, so every game scene uses the same one.
/// </summary>
[CreateAssetMenu(fileName = "BallVisibilitySettings", menuName = "Birds/Ball Visibility Settings")]
public class BallVisibilitySettings : ScriptableObject
{
    private const string resourcePath = "BallVisibilitySettings";

    [Header("Drop Line (ball to floor)")]
    public bool showLine = true;
    [Min(0.001f)] public float lineWidth = 0.03f;
    public Color lineColor = new Color(1f, 1f, 1f, 0.35f);

    [Header("Floor Ring (under the ball)")]
    public bool showRing = true;
    [Tooltip("The ring image. Import it with Texture Type set to Sprite (2D and UI). Left empty, a plain ring is drawn instead.")]
    public Sprite ringSprite;
    [Tooltip("Tints the sprite when it isn't taking a player's colour (no bird nearby, or tinting turned off). White keeps the sprite's own colours. Its opacity is replaced by the pulse below.")]
    public Color ringColor = new Color(1f, 1f, 1f, 0.8f);
    [Tooltip("Tint the ring with the colour of the closest bird whose turn it is to hit (never the one that just touched it, so after a bump it shows the teammate): player 1 blue, 2 green, 3 pink, 4 yellow. Works best with a white sprite, since the colour multiplies with the image.")]
    public bool tintWithClosestPlayer = true;
    [Tooltip("Roughly how many seconds the ring takes to fade to a new player's colour.")]
    [Min(0f)] public float colorFadeTime = 0.3f;
    [Tooltip("The ring pulses between these opacities.")]
    [Range(0f, 1f)] public float pulseMinOpacity = 0.8f;
    [Range(0f, 1f)] public float pulseMaxOpacity = 1f;
    [Tooltip("Full pulses (dim, bright, dim) per second. 0 keeps it at the max opacity.")]
    [Min(0f)] public float pulsesPerSecond = 1f;
    [Tooltip("Width of the ring on the floor, in world units (the ball is about 1 across).")]
    [Min(0.01f)] public float ringSize = 1.4f;
    [Tooltip("Degrees per second.")]
    public float ringSpinSpeed = 30f;
    [Tooltip("How far above the floor the ring floats, so it doesn't flicker into the court or the ball's shadow.")]
    public float ringHeightOffset = 0.03f;

    [Header("Floor")]
    [Tooltip("The layers the line and ring look for the floor on. Layer 6 is the court.")]
    public LayerMask floorLayers = 1 << 6;
    [Tooltip("Floor height to use when there's no court under the ball (out of bounds).")]
    public float fallbackFloorHeight = 0f;

    private static BallVisibilitySettings instance;

    public static BallVisibilitySettings Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<BallVisibilitySettings>(resourcePath);
                if (instance == null)
                    instance = CreateInstance<BallVisibilitySettings>(); // Defaults, so the helpers still show
            }
            return instance;
        }
    }
}
