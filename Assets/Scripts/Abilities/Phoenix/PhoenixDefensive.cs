using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(BallInteract))]
[RequireComponent(typeof(PlayerInput))]
public class PhoenixDefensive : BirdAbility
{
    [Header("Revive Settings")]
    public float reviveHeightOffset = 0.4f; // How far above the contact point the ball is placed before relaunch, so it doesn't immediately re-trigger the ground collision
    public float reviveUpwardForce = 6.0f; // Upward speed given to the ball when it's popped back into play
    public Vector3 reviveHorizontalNudge = Vector3.zero; // Optional small horizontal push (e.g. toward teammates) - leave at zero for a straight pop-up

    [Header("Revive Effects")]
    public GameObject ashesEffect; // "rising from the ashes" VFX prefab played at the revive spot

    // Read each time, in case the side is set after Start
    private bool _onLeft => GetComponent<BallInteract>().onLeft;

    // (No Update ticking the cooldown here. BirdAbilityController already ticks every ability, so ticking it here too
    // would take it off cooldown twice as fast as the HUD shows.)

    void OnEnable()
    {
        // Subscribe to ScoreManager's pre-score hook so we get a shot at saving the point
        ScoreManager.InterceptPoint += TryRevive;
    }

    void OnDisable()
    {
        ScoreManager.InterceptPoint -= TryRevive;
    }

    // Phoenix's revive is fully passive - it isn't triggered by the ability button, so this is
    // never called by BirdAbility's input handling. Left as a required no-op override.
    override protected bool Activate()
    {
        return false;
    }

    // Called by ScoreManager right before it registers a ground-touch point against this bird's side.
    // Returning true consumes/saves the point; ScoreManager then skips the score increment entirely.
    private bool TryRevive(bool leftConceding, Rigidbody ballRb, Vector3 contactPoint, bool isOut)
    {
        Debug.Log(
            $"PHOENIX INTERCEPT: leftConceding={leftConceding}, " +
            $"phoenixOnLeft={_onLeft}, isOut={isOut}, cooldown={_cooldownRemaining}");

        // Only step in when the miss is against my side, not the opponent's
        if (leftConceding != _onLeft)
            return false;

        // Phoenix cannot revive a ball that has gone out.
        // The ScoreManager tells us directly when this intercept came from
        // an "Out" collision rather than a valid court-side collision.
        if (isOut)
        {
            Debug.Log("PHOENIX INTERCEPT: Ball is out. Revive cancelled.");
            return false;
        }

        // Still cooling down from the last revive, or silenced (e.g. by Crow)
        if (!IsReady)
            return false;

        Rigidbody actualBallRb = ballRb;
        if (actualBallRb == null && BallManager.Instance != null)
            actualBallRb = BallManager.Instance.gameObject.GetComponent<Rigidbody>();

        if (actualBallRb == null)
        {
            Debug.LogWarning("PhoenixDefensive: could not find the ball Rigidbody to revive.");
            return false;
        }

        BallInteract myBallInteract = GetComponent<BallInteract>();
        int playerID = myBallInteract.playerID;

        // Play defensive sound and animation
        AudioManager.PlayBirdSound(BirdType.PHOENIX, SoundType.DEFENSIVE, 1.0f);

        if (myBallInteract.animator != null)
            myBallInteract.animator.SetTriggerSynced("DefensiveAbility");

        // Rise-from-the-ashes VFX at the spot the ball landed
        if (ashesEffect != null)
        {
            GameObject ashesInstance = NetworkFx.Instantiate(ashesEffect, contactPoint, Quaternion.identity);
            ParticleSystem ashes = ashesInstance.GetComponent<ParticleSystem>();

            if (ashes != null)
            {
                ashes.Play();
                Destroy(ashesInstance, ashes.main.duration + ashes.main.startLifetime.constantMax);
            }
            else
            {
                Destroy(ashesInstance, 5f);
            }
        }

        // Put the ball straight up from where it landed, not sideways. Much of a horizontal
        // push could carry the ball over the net onto the opponent's court, which would count as a
        // point for Phoenix's own team once it lands over there.
        Vector3 revivePosition = contactPoint + Vector3.up * reviveHeightOffset;

        actualBallRb.position = revivePosition;
        actualBallRb.linearVelocity = Vector3.zero;
        actualBallRb.angularVelocity = Vector3.zero;
        actualBallRb.useGravity = true;

        Vector3 bounceDirection = Vector3.up * reviveUpwardForce + reviveHorizontalNudge;
        actualBallRb.AddForce(bounceDirection, ForceMode.VelocityChange);

        // The revive counts as a dig for Phoenix's team. Before, the ball stayed "spiked" or "served" by the other
        // team, so it had to be bumped first and pressing spike did nothing. Now either bird can set or spike it.
        GameManager gameManager = GameManager.Instance;
        if (gameManager != null)
        {
            gameManager.gameState = GameManager.GameState.Bumped;
            gameManager.leftAttack = _onLeft;
            gameManager.lastHit = null;
        }
        if (BallManager.Instance != null)
        {
            BallManager.Instance.goingTo = revivePosition;
            BallManager.Instance.offCourse = false;
            BallManager.Instance.unblockableOwner = null;
        }
        // If it goes out from here, it's on Phoenix's team
        if (ScoreManager.Instance != null) ScoreManager.Instance.lastPhysicalTouch = gameObject;

        StartCooldown(_cooldownTime);
        HUDManager.Instance.TriggerDefensiveCooldown(playerID, _cooldownTime);

        Debug.Log("PHOENIX REVIVE: Point saved. No score awarded.");

        return true;
    }
}