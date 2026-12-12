using System.Collections.Generic;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// Shared animator helpers for the birds.
/// </summary>
public static class BirdAnimation
{
    // The one-shot actions. Only the newest one should ever be waiting to play (see SetTriggerSynced)
    public static readonly string[] ActionTriggers = { "Bump", "Set", "Spike", "Block", "OffensiveAbility", "DefensiveAbility", "Dash" };

    private const string walkSpeedParameter = "walkSpeed";
    private const float minimumWalkSpeed = 0.5f; // So the legs still move while the bird is getting going
    private const float maximumWalkSpeed = 2.5f;

    private static readonly Dictionary<RuntimeAnimatorController, HashSet<string>> parameterNames = new();

    public static bool HasParameter(Animator animator, string parameter)
    {
        RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
        if (controller == null) return false;

        if (!parameterNames.TryGetValue(controller, out HashSet<string> names))
        {
            names = new HashSet<string>();
            foreach (AnimatorControllerParameter p in animator.parameters) names.Add(p.name);
            parameterNames[controller] = names;
        }

        return names.Contains(parameter);
    }

    /// <summary>
    /// Plays the walk cycle at a speed that matches how fast the bird is moving, so it doesn't look like it's
    /// skating (walking slower than it moves) or running on the spot. referenceSpeed is the movement speed the walk
    /// cycle is drawn for (BirdData.walkAnimationSpeed).
    /// </summary>
    public static void SetWalkSpeed(Animator animator, float planarSpeed, float referenceSpeed)
    {
        if (!HasParameter(animator, walkSpeedParameter)) return;

        float multiplier = Mathf.Clamp(planarSpeed / Mathf.Max(0.1f, referenceSpeed), minimumWalkSpeed, maximumWalkSpeed);

        // Rounded so it only changes (and gets sent to the other players online) every so often
        multiplier = Mathf.Round(multiplier * 20f) / 20f;
        if (!Mathf.Approximately(animator.GetFloat(walkSpeedParameter), multiplier))
            animator.SetFloat(walkSpeedParameter, multiplier);
    }

    /// <summary>
    /// Clears the other action triggers, so an action that couldn't play yet (a Bump that came in mid-Spike, say)
    /// doesn't go off later at a random moment, and starts a timer that clears this one if it hasn't played soon.
    /// </summary>
    public static void PrepareActionTrigger(Animator animator, NetworkAnimator networkAnimator, string trigger)
    {
        foreach (string other in ActionTriggers)
        {
            if (other == trigger || !HasParameter(animator, other)) continue;

            if (networkAnimator != null) networkAnimator.ResetTrigger(other);
            else animator.ResetTrigger(other);
        }

        StaleTriggerCleaner.Watch(animator, networkAnimator, trigger);
    }
}

/// <summary>
/// Clears an action trigger that is still waiting after a moment. A trigger stays set until a transition uses it,
/// so one fired while the bird was in a state that can't take it would otherwise play much later.
/// </summary>
public class StaleTriggerCleaner : MonoBehaviour
{
    private const float lifetime = 0.5f;

    private readonly Dictionary<string, float> setTimes = new();
    private readonly List<string> expired = new();
    private Animator animator;
    private NetworkAnimator networkAnimator;

    public static void Watch(Animator animator, NetworkAnimator networkAnimator, string trigger)
    {
        if (animator == null) return;

        if (!animator.TryGetComponent(out StaleTriggerCleaner cleaner))
            cleaner = animator.gameObject.AddComponent<StaleTriggerCleaner>();

        cleaner.animator = animator;
        cleaner.networkAnimator = networkAnimator;
        cleaner.setTimes[trigger] = Time.time;
    }

    private void Update()
    {
        if (setTimes.Count == 0 || animator == null) return;

        expired.Clear();
        foreach (KeyValuePair<string, float> entry in setTimes)
        {
            if (Time.time - entry.Value >= lifetime) expired.Add(entry.Key);
        }

        foreach (string trigger in expired)
        {
            setTimes.Remove(trigger);

            // Still set means no transition ever used it
            if (!animator.GetBool(trigger)) continue;

            if (networkAnimator != null && networkAnimator.IsSpawned) networkAnimator.ResetTrigger(trigger);
            else animator.ResetTrigger(trigger);
        }
    }
}
