using TMPro;
using UnityEngine;

/// <summary>What the ball did to end the point</summary>
public enum PointCall : byte
{
    In,    // Landed on the court
    Out,   // Hit out by the team that played it
    Touch  // Went out after the other team touched it, so that team loses the point
}

/// <summary>
/// The IN / OUT / TOUCH marker. It drops in over where the ball landed, floats gently up and down, and fades away when
/// the next point starts. ScoreManager shows it on every machine. Looks are set in Resources/PointCallSettings.
/// </summary>
public class PointCallIndicator : MonoBehaviour
{
    private const string spriteShaderName = "Sprites/Default"; // Always included in builds (Graphics settings)

    private static PointCallIndicator current;

    private PointCallSettings settings;
    private SpriteRenderer marker;
    private TextMeshPro label;
    private Transform landingDot;
    private Material landingDotMaterial;
    private Color landingDotColor;
    private Vector3 landingDotScale;
    private Vector3 restPosition;
    private float shownTime;
    private float fadeOutStart = -1f;

    /// <summary>Drops a marker over landingPoint, replacing any that's still showing</summary>
    public static void Show(PointCall call, Vector3 landingPoint)
    {
        if (current != null) Destroy(current.gameObject);

        GameObject root = new GameObject("Point Call Marker");
        current = root.AddComponent<PointCallIndicator>();
        current.Build(call, landingPoint);
    }

    private void Build(PointCall call, Vector3 landingPoint)
    {
        settings = PointCallSettings.Instance;
        restPosition = landingPoint + Vector3.up * settings.floatHeight;
        shownTime = Time.time;

        // The marker, placed so the tip of the pin sits on this object's position
        marker = new GameObject("Marker").AddComponent<SpriteRenderer>();
        marker.transform.SetParent(transform, false);
        marker.sharedMaterial = new Material(Shader.Find(spriteShaderName));
        marker.sprite = settings.markerSprite;
        marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        marker.receiveShadows = false;
        marker.sortingOrder = 0;

        float markerHeight = settings.markerWidth;
        if (marker.sprite != null)
        {
            Bounds bounds = marker.sprite.bounds;
            float scale = settings.markerWidth / Mathf.Max(0.0001f, bounds.size.x);
            marker.transform.localScale = Vector3.one * scale;
            marker.transform.localPosition = new Vector3(-bounds.center.x * scale, -bounds.min.y * scale, 0f);
            markerHeight = bounds.size.y * scale;
        }

        // The word, inside the bubble part of the pin, sized to fit it
        label = new GameObject("Label").AddComponent<TextMeshPro>();
        label.transform.SetParent(transform, false);
        label.transform.localPosition = new Vector3(0f, markerHeight * settings.textHeight, -0.01f);
        if (settings.font != null) label.font = settings.font;
        if (settings.fontMaterial != null) label.fontSharedMaterial = settings.fontMaterial;
        label.text = call switch
        {
            PointCall.In => settings.inText,
            PointCall.Touch => settings.touchText,
            _ => settings.outText
        };
        label.color = settings.textColor;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = new Vector2(settings.markerWidth * 0.8f, markerHeight * 0.55f);
        label.enableAutoSizing = true;
        label.fontSizeMin = 0.5f;
        label.fontSizeMax = settings.fontSize;
        label.sortingOrder = 1;

        if (settings.showLandingDot) BuildLandingDot(landingPoint);

        Animate();
    }

    // A small disc on the floor where the ball landed, the same shape and colour as the ball's ground follower in this
    // scene. It sits on top of the follower, since the ball (and so the much bigger follower) often ends up right there.
    private void BuildLandingDot(Vector3 landingPoint)
    {
        Renderer follower = FindBallFollower();
        Mesh mesh = follower != null && follower.TryGetComponent(out MeshFilter followerMesh) ? followerMesh.sharedMesh : null;
        if (mesh == null) mesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

        GameObject dot = new GameObject("Landing Dot");
        dot.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer dotRenderer = dot.AddComponent<MeshRenderer>();
        landingDotColor = GetFollowerColor(follower);
        landingDotMaterial = new Material(Shader.Find(spriteShaderName)) { color = landingDotColor };
        dotRenderer.sharedMaterial = landingDotMaterial;
        dotRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dotRenderer.receiveShadows = false;

        // A thin disc, settings.landingDotSize across
        float meshWidth = Mathf.Max(0.0001f, mesh.bounds.size.x);
        float meshHeight = Mathf.Max(0.0001f, mesh.bounds.size.y);
        float width = settings.landingDotSize / meshWidth;
        landingDotScale = new Vector3(width, 0.004f / meshHeight, width);

        // On top of the floor and of the ball's follower (wherever that is), so neither hides it
        float floorY = landingPoint.y;
        if (Physics.Raycast(landingPoint + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, 1 << 6, QueryTriggerInteraction.Ignore))
            floorY = hit.point.y;
        if (follower != null) floorY = Mathf.Max(floorY, follower.bounds.max.y);

        landingDot = dot.transform;
        landingDot.SetPositionAndRotation(new Vector3(landingPoint.x, floorY + 0.01f, landingPoint.z), Quaternion.identity);
        landingDot.localScale = Vector3.zero;
    }

    // The colour the follower is drawn in. The game scenes' followers use the toon shader, which takes it from _Color.
    private Color GetFollowerColor(Renderer follower)
    {
        Material material = follower != null ? follower.sharedMaterial : null;
        if (material != null)
        {
            if (material.HasProperty("_Color")) return material.GetColor("_Color");
            if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
        }
        return settings.markerColor;
    }

    private static Renderer FindBallFollower()
    {
        Transform ball = BallManager.Instance != null ? BallManager.Instance.transform : null;
        if (ball == null) return null;

        foreach (FollowObject follower in FindObjectsByType<FollowObject>(FindObjectsSortMode.None))
        {
            if (follower.target == ball && follower.TryGetComponent(out Renderer renderer))
                return renderer;
        }
        return null;
    }

    private void LateUpdate()
    {
        GameManager gameManager = GameManager.Instance;

        // Fades out when the next point starts (or the match is over)
        if (fadeOutStart < 0f && gameManager != null
            && (gameManager.gameState == GameManager.GameState.PointStart || gameManager.gameState == GameManager.GameState.GameOver))
        {
            fadeOutStart = Time.time;
        }

        Animate();
    }

    private void Animate()
    {
        float age = Time.time - shownTime;

        // Falls into place, settling with a small bounce
        float drop = Mathf.Clamp01(age / settings.dropTime);
        float height = settings.dropHeight * (1f - EaseOutBack(drop));

        // Then drifts gently up and down
        float bob = Mathf.Sin(age * settings.bobSpeed * 2f * Mathf.PI) * settings.bobAmount * drop;

        transform.position = restPosition + Vector3.up * (height + bob);

        // Faces the camera, turning around the tip of the pin so it stays over the landing spot
        Camera camera = Camera.main;
        if (camera != null) transform.rotation = camera.transform.rotation;

        float alpha = Mathf.Clamp01(age / settings.fadeInTime);
        if (fadeOutStart >= 0f)
        {
            float fade = Mathf.Clamp01((Time.time - fadeOutStart) / settings.fadeOutTime);
            alpha *= 1f - fade;
            if (fade >= 1f)
            {
                Destroy(gameObject);
                return;
            }
        }

        // The dot fades with the marker, and pops in from a little smaller
        if (landingDot != null)
        {
            landingDot.localScale = landingDotScale * Mathf.Lerp(0.5f, 1f, Mathf.SmoothStep(0f, 1f, alpha));
            Color dotColor = landingDotColor;
            dotColor.a = alpha;
            landingDotMaterial.color = dotColor;
        }

        Color markerColor = settings.markerColor;
        markerColor.a *= alpha;
        marker.color = markerColor;
        label.alpha = alpha;
    }

    private static float EaseOutBack(float t)
    {
        const float overshoot = 1.4f;
        float u = t - 1f;
        return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
    }

    private void OnDestroy()
    {
        if (landingDot != null) Destroy(landingDot.gameObject);
        if (landingDotMaterial != null) Destroy(landingDotMaterial);
        if (current == this) current = null;
    }
}
