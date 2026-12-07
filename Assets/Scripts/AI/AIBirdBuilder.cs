using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

/// <summary>
/// Makes an AI bird out of a bird's player prefab, so every bird can be an AI without keeping a second copy of its
/// model in sync by hand. The player-only parts (input, ball interaction, movement, abilities) are taken off, and an
/// AIBehavior is added with the same settings as an existing AI bird, so it plays like the others.
///
/// Local matches use this for a bird whose BirdData has no AI prefab. Online matches can't, since the other players
/// would spawn the full player prefab, which no longer lines up with the host's copy, so online AI only comes from
/// birds that have an AI prefab.
/// </summary>
public static class AIBirdBuilder
{
    // Taken off in this order, since some of these need others to be there (an ability needing BallInteract, etc.)
    private static readonly Type[] playerOnlyTypes =
    {
        typeof(BirdAbility),
        typeof(PassiveAbility),
        typeof(PukekoScript),
        typeof(BirdAbilityInput),
        typeof(BirdAbilityController),
        typeof(PlayerNetworkController),
        typeof(EndScreen),
        typeof(BallInteract),
        typeof(CharacterMovement),
        typeof(PlayerInput),
    };

    /// <summary>
    /// A new AI bird made from playerPrefab during a match, or null if it couldn't be made. aiTemplate is an
    /// existing AI bird whose AIBehavior settings (hit chances, reach and so on) are copied.
    /// </summary>
    public static GameObject CreateFromPlayerPrefab(GameObject playerPrefab, GameObject aiTemplate)
    {
        if (playerPrefab == null) return null;

        // Made under a switched-off parent so none of it starts up (PlayerInput would grab a controller as soon
        // as it was enabled) until the player-only parts are gone
        GameObject holder = new GameObject("AI Bird Builder");
        holder.SetActive(false);

        GameObject bird = Object.Instantiate(playerPrefab, holder.transform);

        try
        {
            ConvertToAI(bird, aiTemplate);
            bird.transform.SetParent(null, false);
            return bird;
        }
        catch (Exception exception)
        {
            Debug.LogError($"AIBirdBuilder: could not make an AI out of {playerPrefab.name}: {exception}");
            Object.Destroy(bird);
            return null;
        }
        finally
        {
            Object.Destroy(holder);
        }
    }

    /// <summary>
    /// Turns a copy of a player bird into an AI bird. The copy must not have started up yet (switched off, or in
    /// the editor outside of play mode).
    /// </summary>
    public static AIBehavior ConvertToAI(GameObject bird, GameObject aiTemplate)
    {
        // What the AI needs to know, read before those components are taken off
        BallInteract ballInteract = bird.GetComponent<BallInteract>();
        CharacterMovement movement = bird.GetComponent<CharacterMovement>();
        BirdType birdType = ballInteract != null ? ballInteract.GetBirdType() : BirdType.OTHER;
        Animator animator = ballInteract != null && ballInteract.animator != null
            ? ballInteract.animator
            : bird.GetComponentInChildren<Animator>(true);
        bool hasMovement = movement != null;
        Vector3 rotationOffset = hasMovement ? movement.rotationOffsetEuler : Vector3.zero;
        float rotationSpeed = hasMovement ? movement.rotationSpeed : 0f;
        float groundSpeed = hasMovement ? movement.maxGroundSpeed : 0f;
        float airSpeed = hasMovement ? movement.maxAirSpeed : 0f;
        float jumpForce = hasMovement ? movement.jumpForce : 0f;

        foreach (Type type in playerOnlyTypes)
        {
            foreach (Component component in bird.GetComponentsInChildren(type, true))
                Object.DestroyImmediate(component);
        }

        AIBehavior ai = bird.AddComponent<AIBehavior>();
        AIBehavior template = aiTemplate != null ? aiTemplate.GetComponent<AIBehavior>() : null;
        if (template != null)
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(template), ai);

        // The template's own bird, animator and facing don't apply to this one
        ai.SetBirdType(birdType);
        ai.animator = animator;
        // (In a match, the BirdData's stats replace these anyway)
        if (hasMovement)
        {
            ai.rotationOffsetEuler = rotationOffset;
            ai.rotationSpeed = rotationSpeed;
            ai.maxGroundSpeed = groundSpeed;
            ai.maxAirSpeed = airSpeed;
            ai.jumpForce = jumpForce;
        }
        ai.playerID = -1;

        return ai;
    }
}
