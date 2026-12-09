using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// A short message across the top of the screen, like "Sam left. An AI is playing for them." It stays up across scene
// changes, so it shows on any screen of an online game. The layout is the Resources/OnlineNotice prefab.
public class OnlineNotice : MonoBehaviour
{
    private const string resourcePath = "OnlineNotice";

    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text message;
    [SerializeField] private float showSeconds = 4f;
    [SerializeField] private float fadeSeconds = 0.3f;

    private static OnlineNotice instance;
    private readonly Queue<string> queued = new();
    private Coroutine showing;

    public static void Show(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        if (instance == null)
        {
            OnlineNotice prefab = Resources.Load<OnlineNotice>(resourcePath);
            if (prefab == null)
            {
                Debug.LogWarning($"OnlineNotice: no Resources/{resourcePath} prefab, so this wasn't shown: {text}");
                return;
            }

            instance = Instantiate(prefab);
            instance.name = prefab.name;
            DontDestroyOnLoad(instance.gameObject);
        }

        instance.queued.Enqueue(text);
        if (instance.showing == null) instance.showing = instance.StartCoroutine(instance.ShowQueued());
    }

    private void Awake()
    {
        if (group != null) group.alpha = 0f;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // Real time, since a local pause stops the game's clock
    private IEnumerator ShowQueued()
    {
        while (queued.Count > 0)
        {
            message.text = queued.Dequeue();
            yield return Fade(0f, 1f);
            yield return new WaitForSecondsRealtime(showSeconds);
            yield return Fade(1f, 0f);
        }

        showing = null;
    }

    private IEnumerator Fade(float from, float to)
    {
        for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, t / fadeSeconds);
            yield return null;
        }

        group.alpha = to;
    }
}
