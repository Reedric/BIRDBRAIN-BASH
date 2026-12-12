using System;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Base class for bird abilities. Handles cooldown management and activation logic.
/// </summary>
public abstract class BirdAbility : MonoBehaviour 
{
    public AbilitySlot AbilitySlot;

    [SerializeField] protected float _cooldownTime;
    
    protected float _cooldownRemaining;
    private bool _abilitiesDisabled;
    private bool _silenced; // Kept apart from _abilitiesDisabled, so a silence wearing off can't undo an ability's own lockout
    protected bool _delayCooldownStart;
    private float _nextCooldownReduction;

    public bool IsReady => _cooldownRemaining <= 0 && !_abilitiesDisabled && !_silenced;

    /// True for abilities that arm on button press and only fire on the player's next normal spike.
    public virtual bool RequiresSpikeToActivate => false;

    public bool IsArmed { get; private set; }

    public void TickCooldown(float deltaTime)
    {
        if (_cooldownRemaining > 0 && GameManager.PointInProgress()) _cooldownRemaining -= deltaTime;
    }

    protected void StartCooldown(float seconds)
    {
        _cooldownRemaining = seconds;
    }

    public bool TryActivate(AbilitySlot slot)
    {
        if (!IsReady)
        {
            Debug.Log($"[BirdAbility] {GetType().Name} not ready for activation ({_cooldownRemaining:F1}s remaining).");
            return false;
        }

        if (!BirdAbilityRuleService.Instance.CanUseAbility(gameObject, slot))
        {
            Debug.Log($"[BirdAbility] {GetType().Name} denied by rules for slot {slot}.");
            return false;
        }

        return ActivateAndStartCooldown();
    }

    /// Arms the ability without activating it; used by abilities that only fire on the player's next spike.
    public bool TryArm()
    {
        if (IsArmed) return true;

        if (!IsReady)
        {
            Debug.Log($"[BirdAbility] {GetType().Name} not ready to arm ({_cooldownRemaining:F1}s remaining).");
            return false;
        }

        if (!BirdAbilityRuleService.Instance.CanUseAbility(gameObject, AbilitySlot))
        {
            Debug.Log($"[BirdAbility] {GetType().Name} denied by rules for slot {AbilitySlot}.");
            return false;
        }

        IsArmed = true;
        Debug.Log($"[BirdAbility] {GetType().Name} armed.");
        UpdateArmedUI(true, true);
        return true;
    }

    public void Disarm()
    {
        if (!IsArmed) return;

        IsArmed = false;
        UpdateArmedUI(false, true);
    }

    /// Called when the player performs a normal spike while this ability is armed.
    public bool TriggerArmed()
    {
        if (!IsArmed) return false;

        IsArmed = false;
        UpdateArmedUI(false, false);

        // Armed before being silenced (e.g. by Crow), so the spike goes off as a normal one
        if (_abilitiesDisabled || _silenced) return false;

        return ActivateAndStartCooldown();
    }

    private bool ActivateAndStartCooldown()
    {
        if (Activate())
        {
            if (!_delayCooldownStart)
                BeginCooldown();

            Debug.Log($"[BirdAbility] {GetType().Name} activated successfully.");

            // Update the StatManager
            int playerID = GetComponent<BallInteract>().playerID; // Can do this bc AI's don't use abilities, but when that happens change this line to account for that
            StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.AbilityUse);
            
            return true;
        }

        Debug.Log($"[BirdAbility] {GetType().Name} activation failed inside Activate().");
        return false;
    }

    /// Starts the normal cooldown, including any pending reduction (e.g. Shima Enaga's Helping Hand).
    /// For abilities that finish on their own (a timer running out) rather than through a button press.
    protected void BeginCooldown()
    {
        _cooldownRemaining = _cooldownTime * (1f - _nextCooldownReduction);
        bool usedCooldownReduction = _nextCooldownReduction > 0f;
        _nextCooldownReduction = 0f;

        if (usedCooldownReduction)
            UpdateCooldownUI();
    }

    // Client side of NetworkFx.AbilityEvent, for abilities with visuals NetworkFx can't show on its own.
    // Abilities are disabled on clients, so this is the only part of one that runs there.
    public virtual void OnNetworkEvent(int eventId, Vector3 argument) { }

    // TODO: make this return bool, true means the cooldown will start, false means it won't (for abilities with multiple activations)
    protected abstract bool Activate();

    public void ApplyCooldownReduction(float reduction)
    {
        reduction = Mathf.Clamp01(reduction);

        if (_cooldownRemaining > 0f)
        {
            _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - _cooldownTime * reduction);
            UpdateCooldownUI();
            return;
        }

        _nextCooldownReduction = reduction;
    }

    private void UpdateArmedUI(bool armed, bool playFeedback)
    {
        if (AbilitySlot != AbilitySlot.Offensive || HUDManager.Instance == null) return;

        int playerID = GetPlayerID();
        if (playerID < 0) return;

        HUDManager.Instance.SetOffensiveArmed(playerID, armed, playFeedback);
    }

    private void UpdateCooldownUI()
    {
        if (HUDManager.Instance == null) return;

        int playerID = GetPlayerID();
        if (playerID < 0) return;

        if (_cooldownRemaining <= 0f)
        {
            if (AbilitySlot == AbilitySlot.Offensive)
                HUDManager.Instance.ResetOffensiveCooldown(playerID);
            else if (AbilitySlot == AbilitySlot.Defensive)
                HUDManager.Instance.ResetDefensiveCooldown(playerID);
        }
        else if (AbilitySlot == AbilitySlot.Offensive)
        {
            HUDManager.Instance.UpdateOffensiveCooldown(playerID, _cooldownRemaining, _cooldownTime);
        }
        else if (AbilitySlot == AbilitySlot.Defensive)
        {
            HUDManager.Instance.UpdateDefensiveCooldown(playerID, _cooldownRemaining, _cooldownTime);
        }
    }

    private int GetPlayerID()
    {
        BallInteract ballInteract = GetComponent<BallInteract>();
        if (ballInteract != null) return ballInteract.playerID;

        AIBehavior aiBehavior = GetComponent<AIBehavior>();
        return aiBehavior != null ? aiBehavior.playerID : -1;
    }

    // Set from the bird's BirdData when it spawns (see BirdData.ApplyTo), so the menus show the same cooldown as the game
    public void SetCooldownTime(float seconds) { _cooldownTime = Mathf.Max(0f, seconds); }

    public float CooldownTime => _cooldownTime;

    /// Sets one of this ability's number fields by name, for the values in the bird's BirdData (durations, counts...),
    /// so the numbers shown in the menus are the ones used in game. Returns false if there's no such float or int field.
    public bool TrySetValue(string fieldName, float value)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        for (Type type = GetType(); type != null && type != typeof(BirdAbility); type = type.BaseType)
        {
            FieldInfo field = type.GetField(fieldName, flags);
            if (field == null) continue;

            if (field.FieldType == typeof(float)) field.SetValue(this, value);
            else if (field.FieldType == typeof(int)) field.SetValue(this, Mathf.RoundToInt(value));
            else return false;

            return true;
        }

        return false;
    }

    public void SetAbilitiesDisabled(bool disabled) { _abilitiesDisabled = disabled; }

    public void SetSilenced(bool silenced) { _silenced = silenced; }
}