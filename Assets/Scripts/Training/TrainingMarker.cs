using UnityEngine;

// A spot on the floor for a player to go to: a pulsing ring in their color with a faint beam above it
public class TrainingMarker : MonoBehaviour
{
    private const string spriteShaderName = "Sprites/Default";
    private const float ringSize = 1.8f;
    private const float beamHeight = 4f;
    private const float spinSpeed = 60f;
    private const float pulsesPerSecond = 1.5f;

    // How close a bird has to be to count as standing on it
    public const float ReachRadius = 1.1f;

    private SpriteRenderer ring;
    private LineRenderer beam;
    private Color color;
    private float angle;

    public static TrainingMarker Create(int playerID)
    {
        TrainingMarker marker = new GameObject($"Training Marker (P{playerID + 1})").AddComponent<TrainingMarker>();
        marker.color = MenuStyle.GetPlayerColor(playerID);

        Material spriteMaterial = new Material(Shader.Find(spriteShaderName));

        marker.ring = new GameObject("Ring").AddComponent<SpriteRenderer>();
        marker.ring.transform.SetParent(marker.transform, false);
        marker.ring.sprite = BallVisibilityAids.RingSprite;
        marker.ring.sharedMaterial = spriteMaterial;
        marker.ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        marker.ring.receiveShadows = false;
        float spriteWidth = Mathf.Max(0.0001f, marker.ring.sprite.bounds.size.x);
        marker.ring.transform.localScale = Vector3.one * (ringSize / spriteWidth);

        marker.beam = new GameObject("Beam").AddComponent<LineRenderer>();
        marker.beam.transform.SetParent(marker.transform, false);
        marker.beam.useWorldSpace = false;
        marker.beam.positionCount = 2;
        marker.beam.SetPosition(0, Vector3.zero);
        marker.beam.SetPosition(1, Vector3.up * beamHeight);
        marker.beam.startWidth = 0.5f;
        marker.beam.endWidth = 0.1f;
        marker.beam.sharedMaterial = spriteMaterial;
        marker.beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        marker.beam.receiveShadows = false;
        marker.beam.alignment = LineAlignment.View;

        marker.Hide();
        return marker;
    }

    public void Show(Vector3 position)
    {
        // Slightly above the floor so it doesn't flicker
        position.y = BallVisibilityAids.FloorHeightBelow(position) + 0.03f;
        transform.position = position;
        gameObject.SetActive(true);
    }

    public void Hide() => gameObject.SetActive(false);

    public bool IsShowing => gameObject.activeSelf;

    // Whether a bird at this point is standing on the marker (ignores height)
    public bool Contains(Vector3 point)
    {
        Vector3 offset = point - transform.position;
        offset.y = 0f;
        return IsShowing && offset.sqrMagnitude <= ReachRadius * ReachRadius;
    }

    private void Update()
    {
        angle = Mathf.Repeat(angle + spinSpeed * Time.deltaTime, 360f);
        ring.transform.localRotation = Quaternion.Euler(90f, angle, 0f);

        float pulse = 0.5f - 0.5f * Mathf.Cos(Time.time * pulsesPerSecond * 2f * Mathf.PI);
        Color ringColor = color;
        ringColor.a = Mathf.Lerp(0.55f, 1f, pulse);
        ring.color = ringColor;

        Color bottom = color;
        bottom.a = Mathf.Lerp(0.25f, 0.45f, pulse);
        Color top = color;
        top.a = 0f;
        beam.startColor = bottom;
        beam.endColor = top;
    }
}
