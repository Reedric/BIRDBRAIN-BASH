using UnityEngine;

/// <summary>
/// Helps players judge where the ball is in depth during a rally: a thin, see-through line from the bottom of the ball straight down
/// to the floor, and a slowly spinning ring on the floor under it (with the ball's shadow, GroundBallFollow).
/// The ring takes on the colour of whichever bird is closest, and pulses. Looks are set in Resources/BallVisibilitySettings. BallManager adds this to the ball. It's only visuals, so it runs
/// on every machine online too.
/// </summary>
public class BallVisibilityAids : MonoBehaviour
{
    private const float minimumLineLength = 0.05f;
    private const string spriteShaderName = "Sprites/Default"; // Always included in builds (Graphics settings)

    private BallVisibilitySettings settings;
    private Renderer ballRenderer;
    private GameObject aidsRoot;
    private LineRenderer line;
    private SpriteRenderer ring;
    private float ringAngle;
    private Color ringTint; // Fades towards the closest bird's colour
    private bool ringWasShowing;
    private readonly GameObject[] birds = new GameObject[4];
    private PracticeBall practiceBall; // Null on the match ball

    private void Awake()
    {
        settings = BallVisibilitySettings.Instance;
        ballRenderer = GetComponentInChildren<MeshRenderer>();
        practiceBall = GetComponent<PracticeBall>();

        // Not a child of the ball, since the ball spins as it flies and would spin these with it
        aidsRoot = new GameObject("Ball Visibility Aids");
        Material spriteMaterial = new Material(Shader.Find(spriteShaderName));

        line = new GameObject("Drop Line").AddComponent<LineRenderer>();
        line.transform.SetParent(aidsRoot.transform, false);
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.sharedMaterial = spriteMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 2;
        line.alignment = LineAlignment.View;

        ring = new GameObject("Floor Ring").AddComponent<SpriteRenderer>();
        ring.transform.SetParent(aidsRoot.transform, false);
        ring.sharedMaterial = spriteMaterial;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ring.sprite = RingSprite;

        SetVisible(false);
    }

    private void OnEnable() => SetVisible(true);

    // The ball is switched off while a pelican holds it, so these go with it
    private void OnDisable() => SetVisible(false);

    private void OnDestroy()
    {
        if (aidsRoot != null) Destroy(aidsRoot);
    }

    private void LateUpdate()
    {
        if (aidsRoot == null) return;

        // Only during a rally, from the serve until the point is over. (Scenes without a match, like a tutorial,
        // have no GameManager, so they always show.) Practice balls show them while they're in play.
        bool live = practiceBall != null
            ? practiceBall.InPlay
            : GameManager.Instance == null || GameManager.PointInProgress();
        if (!live)
        {
            line.enabled = false;
            ring.enabled = false;
            ringWasShowing = false;
            return;
        }

        Vector3 ballPosition = transform.position;
        float floorY = FindFloorHeight(ballPosition);
        float ballBottom = ballRenderer != null ? ballRenderer.bounds.min.y : ballPosition.y;

        // Drop line, from the bottom of the ball so it doesn't poke through it
        bool showLine = settings.showLine && ballBottom - floorY > minimumLineLength;
        line.enabled = showLine;
        if (showLine)
        {
            line.startWidth = line.endWidth = settings.lineWidth;
            line.startColor = line.endColor = settings.lineColor;
            line.SetPosition(0, new Vector3(ballPosition.x, ballBottom, ballPosition.z));
            line.SetPosition(1, new Vector3(ballPosition.x, floorY, ballPosition.z));
        }

        // Ring lying flat on the floor, turning slowly
        ring.enabled = settings.showRing;
        if (settings.showRing)
        {
            if (settings.ringSprite != null && ring.sprite != settings.ringSprite)
                ring.sprite = settings.ringSprite;

            ringAngle = Mathf.Repeat(ringAngle + settings.ringSpinSpeed * Time.deltaTime, 360f);
            ring.transform.SetPositionAndRotation(
                new Vector3(ballPosition.x, floorY + settings.ringHeightOffset, ballPosition.z),
                Quaternion.Euler(90f, ringAngle, 0f));

            // Scaled so the sprite is ringSize across, whatever its resolution
            float spriteWidth = Mathf.Max(0.0001f, ring.sprite.bounds.size.x);
            ring.transform.localScale = Vector3.one * (settings.ringSize / spriteWidth);
            ring.color = GetRingColor(ballPosition);
        }
        ringWasShowing = settings.showRing;
    }

    private Color GetRingColor(Vector3 ballPosition)
    {
        Color target = settings.ringColor;
        if (practiceBall != null)
            target = MenuStyle.GetPlayerColor(practiceBall.OwnerPlayerID);
        else if (settings.tintWithClosestPlayer && TryGetClosestPlayer(ballPosition, out int playerID))
            target = MenuStyle.GetPlayerColor(playerID);

        // Fade to a new colour rather than switching straight to it. Coming back for a new rally starts on the right one.
        if (!ringWasShowing || settings.colorFadeTime <= 0f)
            ringTint = target;
        else
            ringTint = Color.Lerp(ringTint, target, 1f - Mathf.Exp(-3f * Time.deltaTime / settings.colorFadeTime));

        // Pulse between the two opacities
        float pulse = settings.pulsesPerSecond > 0f
            ? 0.5f - 0.5f * Mathf.Cos(Time.time * settings.pulsesPerSecond * 2f * Mathf.PI)
            : 1f;
        Color color = ringTint;
        color.a = Mathf.Lerp(settings.pulseMinOpacity, settings.pulseMaxOpacity, pulse);
        return color;
    }

    // The bird nearest the ball across the floor whose turn it is to hit, with its player number (0 to 3)
    private bool TryGetClosestPlayer(Vector3 ballPosition, out int playerID)
    {
        playerID = -1;
        GameManager gameManager = GameManager.Instance;
        if (gameManager == null) return false;

        birds[0] = gameManager.leftPlayer1;
        birds[1] = gameManager.leftPlayer2;
        birds[2] = gameManager.rightPlayer1;
        birds[3] = gameManager.rightPlayer2;

        float closest = float.MaxValue;
        for (int i = 0; i < birds.Length; i++)
        {
            GameObject bird = birds[i];
            if (bird == null || !bird.activeInHierarchy) continue;

            // Whoever should hit it next, so after a bump the ring shows the teammate's colour, not the bumper's
            if (!BallTurn.IsBirdsTurn(bird)) continue;

            int id;
            if (bird.TryGetComponent(out BallInteract player)) id = player.playerID;
            else if (bird.TryGetComponent(out AIBehavior ai)) id = ai.playerID;
            else continue;
            if (id < 0) id = i;

            Vector3 offset = bird.transform.position - ballPosition;
            float distance = offset.x * offset.x + offset.z * offset.z;
            if (distance < closest)
            {
                closest = distance;
                playerID = id;
            }
        }

        return playerID >= 0;
    }

    private float FindFloorHeight(Vector3 ballPosition) => FloorHeightBelow(ballPosition);

    public static float FloorHeightBelow(Vector3 position)
    {
        BallVisibilitySettings settings = BallVisibilitySettings.Instance;

        // From well above the point, in case it has dipped just under the floor
        Vector3 rayStart = new Vector3(position.x, position.y + 1f, position.z);
        if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 200f, settings.floorLayers, QueryTriggerInteraction.Ignore))
            return hit.point.y;

        return settings.fallbackFloorHeight;
    }

    public static Sprite RingSprite
    {
        get
        {
            Sprite setSprite = BallVisibilitySettings.Instance.ringSprite;
            if (setSprite != null) return setSprite;
            if (plainRingSprite == null) plainRingSprite = CreatePlainRingSprite();
            return plainRingSprite;
        }
    }

    private static Sprite plainRingSprite;

    private void SetVisible(bool visible)
    {
        if (aidsRoot != null) aidsRoot.SetActive(visible);
    }

    // Stand-in until a sprite is set in BallVisibilitySettings: a plain white ring with soft edges
    private static Sprite CreatePlainRingSprite()
    {
        const int size = 128;
        const float outerRadius = size * 0.5f - 1f;
        const float innerRadius = outerRadius * 0.78f;

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "Plain Ball Ring"
        };

        Color[] pixels = new Color[size * size];
        Vector2 centre = new Vector2(size * 0.5f - 0.5f, size * 0.5f - 0.5f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), centre);
                float alpha = Mathf.Clamp01(outerRadius - distance) * Mathf.Clamp01(distance - innerRadius);

                // A notch, so the spin can be seen on a plain ring
                float angle = Mathf.Atan2(y - centre.y, x - centre.x) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(angle, 0f)) < 12f || Mathf.Abs(Mathf.DeltaAngle(angle, 180f)) < 12f)
                    alpha *= 0.25f;

                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }
}
