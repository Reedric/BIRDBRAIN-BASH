using System.Collections.Generic;
using UnityEngine;

// Fades a piece of UI while a ball is behind it on screen, so the UI never hides the ball. Checks the areas given to
// AddArea, or the whole object if there are none. Works with the match ball and the training court's practice balls.
[RequireComponent(typeof(CanvasGroup))]
public class SeeThroughOverBall : MonoBehaviour
{
    [Tooltip("How see-through the UI gets while a ball is behind it (0 is invisible, 1 is solid)")]
    [SerializeField] private float seeThroughAlpha = 0.3f;

    [Tooltip("How long it takes to fade either way, in seconds")]
    [SerializeField] private float fadeSeconds = 0.15f;

    [Tooltip("How close to the UI a ball can get on screen, in pixels, before it fades")]
    [SerializeField] private float marginPixels = 40f;

    private readonly List<RectTransform> areas = new();
    private readonly List<(Vector3 position, float radius)> balls = new();
    private readonly Vector3[] corners = new Vector3[4];
    private CanvasGroup group;
    private Canvas canvas;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
    }

    // Inactive areas are skipped
    public void AddArea(RectTransform area)
    {
        if (area != null && !areas.Contains(area)) areas.Add(area);
    }

    private void LateUpdate()
    {
        float target = IsBallBehind() ? seeThroughAlpha : 1f;
        float step = fadeSeconds > 0f ? Time.unscaledDeltaTime * (1f - seeThroughAlpha) / fadeSeconds : 1f;
        group.alpha = Mathf.MoveTowards(group.alpha, target, step);
    }

    private bool IsBallBehind()
    {
        Camera camera = Camera.main;
        if (camera == null) return false;

        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return false;
        Camera canvasCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        CollectBalls();
        foreach ((Vector3 position, float radius) in balls)
        {
            Vector3 screen = camera.WorldToScreenPoint(position);
            if (screen.z <= 0f) continue;

            // The ball's size on screen, so its edge counts and not just its center
            Vector3 edge = camera.WorldToScreenPoint(position + camera.transform.right * radius);
            float reach = Vector2.Distance(screen, edge) + marginPixels;

            if (areas.Count == 0)
            {
                if (Overlaps((RectTransform)transform, canvasCamera, screen, reach)) return true;
                continue;
            }

            foreach (RectTransform area in areas)
            {
                if (area != null && area.gameObject.activeInHierarchy && Overlaps(area, canvasCamera, screen, reach)) return true;
            }
        }

        return false;
    }

    private bool Overlaps(RectTransform area, Camera canvasCamera, Vector2 point, float radius)
    {
        area.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(canvasCamera, corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(canvasCamera, corners[2]);

        float closestX = Mathf.Clamp(point.x, min.x, max.x);
        float closestY = Mathf.Clamp(point.y, min.y, max.y);
        return (new Vector2(closestX, closestY) - point).sqrMagnitude <= radius * radius;
    }

    private void CollectBalls()
    {
        balls.Clear();

        // The match ball is hidden during the training court's drills
        BallManager matchBall = BallManager.Instance;
        if (matchBall != null && matchBall.gameObject.activeInHierarchy
            && matchBall.TryGetComponent(out Renderer matchRenderer) && matchRenderer.enabled)
        {
            balls.Add((matchBall.transform.position, matchRenderer.bounds.extents.x));
        }

        foreach (PracticeBall practiceBall in PracticeBall.All)
        {
            if (practiceBall == null || !practiceBall.InPlay) continue;

            float radius = practiceBall.TryGetComponent(out Renderer practiceRenderer) ? practiceRenderer.bounds.extents.x : 0.5f;
            balls.Add((practiceBall.transform.position, radius));
        }
    }
}
