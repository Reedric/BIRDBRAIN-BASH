using UnityEngine;
using System.Collections.Generic;

public class FresnelManager : MonoBehaviour
{
    [Header("Fresnel Materials Per Player")]
    public List<Material> playerFresnelMaterials; // Assign unique fresnel materials for each player in Inspector
    public Material defaultBallMaterial; // Assign the default ball material in Inspector

    private Renderer[] ballRenderers;
    private int currentHighlightPlayer = -1;
    private Rigidbody ballRb;
    private bool fresnelActive = false;
    private readonly GameObject[] birds = new GameObject[4];

    // The birds are looked up every frame from GameManager, rather than once in Start. Start could run before
    // MultiplayerManager had spawned them (the order isn't fixed, and differs between scenes), which left this with
    // no birds and the ball never lit up for the whole match.
    void Update()
    {
        if (!FindBall()) return;

        GameManager gameManager = GameManager.Instance;
        if (gameManager == null) return;

        birds[0] = gameManager.leftPlayer1;
        birds[1] = gameManager.leftPlayer2;
        birds[2] = gameManager.rightPlayer1;
        birds[3] = gameManager.rightPlayer2;

        int matIndex = -1;
        float closestDist = float.MaxValue;

        for (int i = 0; i < birds.Length; i++)
        {
            GameObject bird = birds[i];
            if (bird == null || !bird.activeInHierarchy) continue;

            // Only whoever should hit it next. The bird that just touched the ball isn't allowed to again
            if (!BallTurn.IsBirdsTurn(bird)) continue;

            bool near;
            int playerID;
            if (bird.TryGetComponent(out BallInteract player) && player.enabled)
            {
                near = player.IsPlayerNearBall();
                playerID = player.playerID;
            }
            else if (bird.TryGetComponent(out AIBehavior ai))
            {
                near = IsAINearBall(ai);
                playerID = ai.playerID;
            }
            else continue;

            if (!near) continue;

            float dist = Vector3.Distance(bird.transform.position, ballRb.transform.position);
            if (dist < closestDist)
            {
                closestDist = dist;
                matIndex = playerID >= 0 ? playerID : i;
            }
        }

        // Ball is in someone's radius
        if (matIndex != -1)
        {
            if (!fresnelActive || matIndex != currentHighlightPlayer)
                ApplyFresnelMaterial(matIndex);
        }
        else if (fresnelActive)
        {
            RestoreDefaultMaterial();
        }

        // Remove fresnel if ball is hit or touches ground
        if (fresnelActive && BallIsInactive())
            RestoreDefaultMaterial();
    }

    private bool FindBall()
    {
        if (ballRb != null && ballRenderers != null && ballRenderers.Length > 0) return true;
        if (BallManager.Instance == null) return false;

        GameObject ballObj = BallManager.Instance.gameObject;
        ballRenderers = ballObj.GetComponentsInChildren<Renderer>();
        ballRb = ballObj.GetComponent<Rigidbody>();
        return ballRb != null && ballRenderers.Length > 0;
    }

    private void ApplyFresnelMaterial(int matIndex)
    {
        if (matIndex < 0 || matIndex >= playerFresnelMaterials.Count) return;
        Material fresnelMat = playerFresnelMaterials[matIndex];
        foreach (var rend in ballRenderers)
        {
            if (rend != null && fresnelMat != null)
                rend.material = fresnelMat;
        }
        fresnelActive = true;
        currentHighlightPlayer = matIndex;
    }

    // Helper for AI proximity
    private bool IsAINearBall(AIBehavior ai)
    {
        if (ai == null) return false;
        var contactPointField = ai.GetType().GetField("contactPoint", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var interactionRadiusField = ai.GetType().GetField("interactionRadius", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        Transform contactPoint = contactPointField != null ? (Transform)contactPointField.GetValue(ai) : ai.transform;
        float radius = interactionRadiusField != null ? (float)interactionRadiusField.GetValue(ai) : 2f;
        if (contactPoint == null) return false;
        float distance = Vector3.Distance(contactPoint.position, ballRb.transform.position);
        return distance <= radius;
    }

    private void RestoreDefaultMaterial()
    {
        foreach (var rend in ballRenderers)
        {
            if (rend != null && defaultBallMaterial != null)
                rend.material = defaultBallMaterial;
        }
        fresnelActive = false;
        currentHighlightPlayer = -1;
    }

    // Ball is hit or touches ground (expand as needed)
    private bool BallIsInactive()
    {
        var gm = GameManager.Instance;
        // Not in play if point ended or ball is at/under ground
        return gm.gameState == GameManager.GameState.PointEnd || ballRb.transform.position.y <= 0.1f;
    }
}