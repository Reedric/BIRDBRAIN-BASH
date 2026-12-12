using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// One number an ability uses, like how long a stun lasts. It is written into the ability script's field of the
/// same name when the bird spawns, and {field} in the ability's description shows it.
/// </summary>
[Serializable]
public class AbilityValue
{
    [Tooltip("The name of the field in the ability script, e.g. stunDuration. Write it in {braces} in the description to show it.")]
    public string field;
    public float value;
}

/// <summary>
/// Everything about one ability that more than one place needs: its name, description, icon and numbers.
/// The ability uses the cooldown and values in game, so the description can't disagree with it.
/// </summary>
[Serializable]
public class AbilityInfo
{
    public string name;

    [TextArea(3, 8)]
    [Tooltip("Write {cooldown}, or a value's field in braces like {stunDuration}, to show that number.")]
    public string description;

    public Texture icon;

    [Min(0f)]
    [Tooltip("Seconds. The ability uses this in game. 0 for passive abilities.")]
    public float cooldown;

    [Tooltip("Numbers the ability uses (durations, counts...). Each one sets the ability script's field with that name when the bird spawns.")]
    public List<AbilityValue> values = new();

    public bool IsPassive => cooldown <= 0f;

    /// The description with {cooldown} and every {value} filled in.
    public string FormattedDescription
    {
        get
        {
            string text = (description ?? "").Replace("{cooldown}", FormatNumber(cooldown));
            if (values != null)
            {
                foreach (AbilityValue abilityValue in values)
                {
                    if (abilityValue != null && !string.IsNullOrEmpty(abilityValue.field))
                        text = text.Replace("{" + abilityValue.field + "}", FormatNumber(abilityValue.value));
                }
            }
            return text;
        }
    }

    /// "Name - description", how the aviary shows it.
    public string FullText => string.IsNullOrEmpty(name) ? FormattedDescription : $"{name} - {FormattedDescription}";

    private static string FormatNumber(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// The one place a bird's stats and abilities are set. The match applies these to the bird when it spawns
/// (see ApplyTo), and the aviary, character select and HUD all show them, so changing a number here changes it everywhere.
/// </summary>
[CreateAssetMenu(fileName = "New Bird", menuName = "Birds/Bird Data")]
public class BirdData : ScriptableObject
{
    public const int MaxStatBars = 10;

    public BirdType birdType = BirdType.OTHER;
    public string birdName;
    public Texture icon;
    [TextArea]
    public string description;

    [Header("Prefabs")]
    [Tooltip("The bird players control, with keyboard or controller.")]
    public GameObject playerPrefab;
    [Tooltip("Optional. Without one, local matches make an AI out of the player prefab, but online matches can't use this bird as an AI.")]
    public GameObject aiPrefab;

    [Header("Stats (used in game, shown as bars out of 10)")]
    [Min(0f)] public float groundSpeed;
    [Min(0f)] [Tooltip("Speed while in the air. Not shown in the menus.")]
    public float airSpeed;
    [Min(0f)] public float jumpForce;
    [Min(0f)] [Tooltip("Spike power")]
    public float strength;

    [Header("Animation")]
    [Min(0.1f)]
    [Tooltip("The movement speed the walk animation is drawn for. Moving at this speed plays the walk at its normal rate; faster or slower speeds it up or slows it down to match. Raise it if the bird's legs move too fast, lower it if the bird looks like it's skating.")]
    public float walkAnimationSpeed = 5f;

    [Header("Abilities")]
    public AbilityInfo offensive = new();
    public AbilityInfo defensive = new();

    public AbilityInfo GetAbility(AbilitySlot slot) => slot == AbilitySlot.Defensive ? defensive : offensive;

    /// How many of the 10 bars to fill for a stat
    public static int ToBars(float stat) => Mathf.Clamp(Mathf.RoundToInt(stat), 0, MaxStatBars);

    /// Gives a freshly spawned bird these stats and ability numbers. The values on the prefab are overwritten.
    public void ApplyTo(GameObject bird)
    {
        if (bird == null) return;

        if (bird.TryGetComponent(out CharacterMovement movement))
        {
            movement.SetBaseStats(groundSpeed, airSpeed, jumpForce);
            movement.walkAnimationSpeed = walkAnimationSpeed;
        }

        if (bird.TryGetComponent(out AIBehavior ai))
        {
            ai.SetBaseStats(groundSpeed, airSpeed, jumpForce);
            ai.walkAnimationSpeed = walkAnimationSpeed;
        }

        if (bird.TryGetComponent(out BallInteract ballInteract))
            ballInteract.spikeStat = strength;

        foreach (BirdAbility ability in bird.GetComponentsInChildren<BirdAbility>(true))
            ApplyAbility(ability, GetAbility(ability.AbilitySlot));
    }

    private void ApplyAbility(BirdAbility ability, AbilityInfo info)
    {
        ability.SetCooldownTime(info.cooldown);
        if (info.values == null) return;

        foreach (AbilityValue abilityValue in info.values)
        {
            if (abilityValue == null || string.IsNullOrEmpty(abilityValue.field)) continue;

            if (!ability.TrySetValue(abilityValue.field, abilityValue.value))
                Debug.LogWarning($"{name}: {ability.GetType().Name} has no number field called \"{abilityValue.field}\", " +
                    "so that value in the BirdData does nothing. Check the spelling against the ability script.");
        }
    }
}
