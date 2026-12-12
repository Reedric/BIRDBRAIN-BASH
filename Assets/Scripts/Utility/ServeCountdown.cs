using TMPro;
using UnityEngine;

// The last few seconds before a held serve gets served for the player (GameManager.ServeSecondsLeft), as a number
// over their head in their colour. The layout is the Resources/ServeCountdown prefab. GameManager makes it for a match.
public class ServeCountdown : MonoBehaviour
{
    private const string resourcePath = "ServeCountdown";

    [SerializeField] private TMP_Text number;
    [Tooltip("Shows up when this many seconds are left")]
    [SerializeField] private float showSeconds = 5f;
    [Tooltip("How far above the top of the server the number sits, in world units")]
    [SerializeField] private float heightAboveBird = 0.8f;
    [Tooltip("How big each new number starts before it settles")]
    [SerializeField] private float popScale = 1.5f;
    [SerializeField] private float popSeconds = 0.25f;

    private RectTransform canvasRect;
    private Vector3 baseScale;
    private int shownNumber = -1;
    private float popTime;

    // The server's height, worked out once per server
    private GameObject measuredServer;
    private float serverTop;

    public static void Create()
    {
        ServeCountdown prefab = Resources.Load<ServeCountdown>(resourcePath);
        if (prefab == null)
        {
            Debug.LogWarning($"ServeCountdown: no Resources/{resourcePath} prefab, so the serve countdown won't show.");
            return;
        }

        Instantiate(prefab).name = prefab.name;
    }

    private void Awake()
    {
        canvasRect = transform as RectTransform;
        baseScale = number.rectTransform.localScale;
        number.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        GameManager gameManager = GameManager.Instance;
        GameObject server = gameManager != null ? gameManager.server : null;
        float secondsLeft = gameManager != null ? gameManager.ServeSecondsLeft : -1f;
        bool paused = PauseMenu.Instance != null && PauseMenu.Instance.GameIsPaused;
        Camera view = Camera.main;

        if (server == null || view == null || paused || secondsLeft < 0f || secondsLeft > showSeconds)
        {
            Hide();
            return;
        }

        if (server != measuredServer) Measure(server);

        Vector3 screenPoint = view.WorldToScreenPoint(server.transform.position + Vector3.up * (serverTop + heightAboveBird));
        if (screenPoint.z < 0f)
        {
            Hide();
            return;
        }

        // The host serves right at 0, so a client could catch a frame of it
        int value = Mathf.Max(1, Mathf.CeilToInt(secondsLeft));
        if (value != shownNumber)
        {
            shownNumber = value;
            number.text = value.ToString();
            popTime = Time.unscaledTime;
            number.gameObject.SetActive(true);
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, null, out Vector2 position);
        number.rectTransform.anchoredPosition = position;

        float popped = Mathf.Clamp01((Time.unscaledTime - popTime) / popSeconds);
        number.rectTransform.localScale = baseScale * Mathf.Lerp(popScale, 1f, 1f - (1f - popped) * (1f - popped));
    }

    private void Hide()
    {
        if (shownNumber < 0) return;

        shownNumber = -1;
        number.gameObject.SetActive(false);
    }

    // How far the top of the server's body is above its position, and its player colour
    private void Measure(GameObject server)
    {
        measuredServer = server;
        serverTop = 1f;

        bool found = false;
        Bounds body = default;
        foreach (Collider part in server.GetComponentsInChildren<Collider>())
        {
            if (part.isTrigger || !part.enabled) continue;

            if (found) body.Encapsulate(part.bounds);
            else body = part.bounds;
            found = true;
        }
        if (found) serverTop = body.max.y - server.transform.position.y;

        number.color = server.TryGetComponent(out BallInteract player) && player.playerID >= 0
            ? MenuStyle.GetPlayerColor(player.playerID)
            : Color.white;
    }
}
