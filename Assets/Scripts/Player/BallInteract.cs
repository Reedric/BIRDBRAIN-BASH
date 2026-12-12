using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class BallInteract : NetworkBehaviour
{
    [Header("Game Manager")]
    public bool onLeft; // Whether the player is on the left court

    [Header("Ball Interaction")]
    public float interactionRadius = 5f; // How far the ball can be from the player to interact with it

    [Header("Animation")]
    public Animator animator; // animator for player

    [Header("Spike Stat")]
    public float spikeStat; //Spiking power for the bird. In a match this is the BirdData's strength, so change it there (BIRDBRAIN > Sync Bird Data To Prefabs copies it here)
    
    [Header("Bird Selection")]
    [SerializeField] private BirdType birdType = BirdType.SEAGULL; // Type of the bird for audio noises; default to penguin
    public int playerID;

    // Change the birdType from other managers
    public void SetBirdType(BirdType type) { birdType = type; }

    // EJ: need read-only access to the current bird type for other scripts
    public BirdType GetBirdType() => birdType;
    private Transform contactPoint; // Reference for interaction radius

    // More places the ball can be reached from besides the contact point, like the dodos in Dodo's tower.
    // A hit from any of them still counts as this player's.
    public readonly List<Transform> extraContactPoints = new();
    private Rigidbody ballRb; // Rigid body for the ball
    private Vector3 bumpToLocation; // Where the ball will go after bumping
    private Vector3 setToLocation; // Where the ball will go after setting
    private Vector3 spikeToLocation; // Where the ball will go after spiking
    private Vector3 serveToLocation; // Where the ball will go after spiking
    private Vector3 blockToLocation; // Where the ball will go after blocking
    private CharacterMovement serverMovement; //Christofort: Track the server's movement from character movement script
    private float baseSpikeSpeed; // Speed of the ball when spiked
    private float baseHeight = 0f; // How high off the ground the player is for bumping check
    private PlayerInput playerInput; // Input for this specific player
    private bool blockTouch = false; // If the player block touched the ball already
    private bool defActionPressed = false; // Variable set from ServerRPC if the player pressed the defensive action button
    private bool offActionPressed = false; // Variable set from ServerRPC if the player pressed the offensive action button
    private bool blockPressed = false; // Variable set from ServerRPC if the player pressed the block button
    private Vector2 interactionDirection = Vector2.zero; // Variable set from ServerRPC for the direction to set, spike, serve, or block the ball

    // Set by the training court. Null in a match.
    [HideInInspector] public PracticeBall practiceBall;

    // The match's ball and rally, or the practice ball (which keeps its own rally) in the training court
    private IRallyBall Ball => practiceBall != null ? practiceBall : BallManager.Instance;
    private IRally Rally => practiceBall != null ? practiceBall : GameManager.Instance;
    private Rigidbody BallRb => practiceBall != null ? practiceBall.Rb : ballRb;
    private bool HasBall => practiceBall != null || BallManager.Instance != null;

    // Raised after every touch. The training court uses it to count reps.
    public enum TouchType { Bump, BumpOver, Set, Spike, Serve, Block, BlockTouch }
    public static event Action<BallInteract, TouchType> BallTouched;

    // Practice balls never go through a point start, which is what normally resets these
    public void ResetForNewBall()
    {
        blockTouch = false;
        earlyBlockTime = -1f;
    }

    // Same checks as pressing the block button
    private bool CanBlock()
    {
        if (GameManager.Instance == null || !HasBall) return false;

        GameManager.GameState state = Rally.gameState;
        return (state == GameManager.GameState.Spiked || state == GameManager.GameState.Blocked)
            && CanHit() && !blockTouch && IsPlayerNearBall() && IsPlayerNearNet();
    }

    private bool TryBlock()
    {
        if (!CanBlock()) return false;

        BlockBall();
        return true;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    IEnumerator Start()
    {
        serverMovement = GetComponent<CharacterMovement>(); // christofort: gets the character movement script
        baseSpikeSpeed = 10.0f;

        while (BallManager.Instance == null) yield return null;
        ballRb = BallManager.Instance?.gameObject?.GetComponent<Rigidbody>();
        if (ballRb == null)
        {
            Debug.LogError("Rigidbody for the ball was not found in BallInteract!");
        }

        if (GameManager.Instance.isLocal) playerInput = GetComponent<PlayerInput>();

        // Error handling
        if (GameManager.Instance.isLocal && playerInput == null)
        {
            Debug.LogError("Could not find player input on a local multiplayer instance for " + transform.name);
        } 

        // locate contact point child safely
        var cpTransform = transform.Find("ContactPoint");
        if (cpTransform != null)
        {
            contactPoint = cpTransform;
        }
        else
        {
            Debug.LogErrorFormat("Could not find contact point for {0}. Using root transform instead.", transform.name);
            contactPoint = transform; // fallback to avoid null reference
        }

        // animator fallback (same pattern as AIBehavior)
        if (animator == null)
        {
            animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            if (animator == null)
            {
                animator = GetComponentInParent<Animator>();
            }
        }
    }

    // If the player is near the ball
    public bool IsPlayerNearBall()
    {
        if (contactPoint == null)
        {
            Debug.LogWarning("ContactPoint missing in BallInteract");
            return false;
        }
        
        Vector3 ballPosition = Ball.transform.position;
        float distance = Vector3.Distance(GetClosestContactPoint(ballPosition).position, ballPosition);
        return distance <= interactionRadius;
    }

    // The contact point, or whichever extra contact point is closer to the given position
    private Transform GetClosestContactPoint(Vector3 position)
    {
        Transform closest = contactPoint;
        float closestDistance = (contactPoint.position - position).sqrMagnitude;

        foreach (Transform point in extraContactPoints)
        {
            if (point == null) continue;

            float distance = (point.position - position).sqrMagnitude;
            if (distance < closestDistance)
            {
                closest = point;
                closestDistance = distance;
            }
        }

        return closest;
    }

    private bool IsPlayerNearNet()
    {
        return Mathf.Abs(transform.position.x) < 1.5f;
    }

    // Update is called once per frame
    void Update()
    {
        // Network: wait until the start stuff has happened
        if (GameManager.Instance == null) return;

        // Get the height of bird whilst standing on the ground
        if (baseHeight == 0f && serverMovement != null && serverMovement.grounded)
        {
            baseHeight = transform.position.y;
        }

        // Keep ball completely still before serve
        Rigidbody rallyBallRb = BallRb;
        if (Rally.gameState == GameManager.GameState.PointStart && rallyBallRb != null)
        {
            rallyBallRb.linearVelocity = Vector3.zero;
            rallyBallRb.useGravity = false;
        }

        CheckState(false);

        // Button presses only count for one frame, the same as WasPressedThisFrame in a local match
        defActionPressed = false;
        offActionPressed = false;
        blockPressed = false;
    }

    // A spike can only be blocked once it's over the net, which makes it easy to press too early (especially when
    // jumping). An early press is remembered for this long and blocks as soon as it can.
    private const float earlyBlockSeconds = 0.35f;
    private float earlyBlockTime = -1f;

    private void HandleEarlyBlock()
    {
        bool pressed = GameManager.Instance.isLocal ? playerInput.actions["Block"].WasPressedThisFrame() : blockPressed;

        if (pressed)
        {
            // CheckState handles presses that can block already
            earlyBlockTime = CanBlock() ? -1f : Time.time;
            return;
        }

        if (earlyBlockTime < 0f) return;

        if (Time.time - earlyBlockTime > earlyBlockSeconds)
            earlyBlockTime = -1f;
        else if (Rally.gameState == GameManager.GameState.Spiked && TryBlock())
            earlyBlockTime = -1f;
    }

    // Check the game state in relation to the player
    private void CheckState(bool collisionWithBall)
    {
        // Some birds that hit the ball have no PlayerInput of their own, like 31RD's mini 31RD (it's an AI).
        // Treat them as never pressing anything.
        bool hasLocalInput = !GameManager.Instance.isLocal || playerInput != null;

        // Pausing a local match freezes time, but Update still runs, so a stray trigger press while using
        // the menu could otherwise serve or hit the ball. Online, pausing only stops that player's own input.
        bool localPaused = GameManager.Instance.isLocal && PauseMenu.Instance != null && PauseMenu.Instance.GameIsPaused;

        if (hasLocalInput && !localPaused) HandleEarlyBlock();

        // If the player can hit the ball
        if (hasLocalInput && !localPaused && CanHit())
        {
            // Get the inputs based on local or online multiplayer
            bool defPressed = GameManager.Instance.isLocal ? playerInput.actions["Defensive Action"].WasPressedThisFrame() : defActionPressed;
            bool offPressed = GameManager.Instance.isLocal ? playerInput.actions["Offensive Action"].WasPressedThisFrame() : offActionPressed;
            bool bloPressed = GameManager.Instance.isLocal ? playerInput.actions["Block"].WasPressedThisFrame() : blockPressed;

            // A collision with the ball acts as if an input was pressed
            if (!defPressed && collisionWithBall) defPressed = true;
            if (!offPressed && collisionWithBall) offPressed = true;
            if (!bloPressed && collisionWithBall) bloPressed = true;

            // Check the game state
            switch (Rally.gameState)
            {
                // Ball has just been spiked or blocked
                case GameManager.GameState.Spiked: case GameManager.GameState.Blocked:
                    // EJ: Since ball can't be blocked on the serve this check can't be related to "Served"
                    // EJ: Moved "Served" to a check by itself and check to bump twice
                    if (bloPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) blockPressed = false;
                        if (!blockTouch && IsPlayerNearBall() && IsPlayerNearNet())
                        {
                            BlockBall();
                        }
                    }                
                    
                    // If the player is close enough to the ball and is pressing the bump button, bump the ball
                    else if (defPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) defActionPressed = false;

                        if (IsPlayerNearBall())
                        {
                            BumpBall();
                        }
                    }
                    break;

                case GameManager.GameState.Served:
                    // If the player is close enough to the ball and is pressing the bump button, bump the ball
                    if (defPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) defActionPressed = false;

                        if (IsPlayerNearBall())
                        {
                            BumpBall();
                        }
                    }
                    break;

                // Ball has just been bumped
                case GameManager.GameState.Bumped:
                    // If the player is close enough to the ball and is pressing the set button, set the ball
                    if (defPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) defActionPressed = false;

                        if (IsPlayerNearBall())
                        {
                            SetBall();
                        }
                    }
                    // Allow spiking directly after a bump (2-hit sequence: bump -> spike)
                    else if (offPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) offActionPressed = false;

                        if (IsPlayerNearBall())
                        {
                            SpikeBall();
                        }
                    }
                    break;

                // Ball has just been set
                case GameManager.GameState.Set:
                    // If the player is close enough to the ball and is pressing the spike button, spike the ball
                    if (offPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) offActionPressed = false;

                        if (IsPlayerNearBall())
                        {
                            SpikeBall();
                        }
                    }
                    // Bumping the third touch sends it over instead, as a slow, high ball that's easy to return
                    else if (defPressed)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) defActionPressed = false;

                        if (IsPlayerNearBall())
                        {
                            BumpBallOver();
                        }
                    }
                    break;

                // Ball is ready to be served
                case GameManager.GameState.PointStart:
                    // Reset block touch
                    if (blockTouch) blockTouch = false;
                    
                    // Christofort: checks if the player is the server then stops them from moving
                    if (Rally.server == gameObject)
                    {
                        serverMovement.controlMovement(false,true);
                        // Force player to face forward toward the net, accounting for rotation offset
                        serverMovement.overrideRotation = true;
                        Vector3 forwardDir = onLeft ? Vector3.right : Vector3.left;
                        Quaternion baseRotation = Quaternion.LookRotation(forwardDir);
                        if (serverMovement.rotationOffsetEuler != Vector3.zero)
                        {
                            baseRotation *= Quaternion.Euler(serverMovement.rotationOffsetEuler);
                        }
                        serverMovement.targetRotation = baseRotation;
                    }
                    else
                    {
                        serverMovement.controlMovement(true, true);
                    }
                    // If this player is the one serving and they press the serve button, serve the ball
                    // Only allow serve if countdown has finished showing "GO"
                    if (offPressed && !collisionWithBall)
                    {
                        // Consume input from server rpc
                        if (!GameManager.Instance.isLocal) offActionPressed = false;

                        // No countdown in the training court
                        if (Rally.server == gameObject && (practiceBall != null || GameManager.IsCountdownComplete()))
                        {
                            ServeBall();
                        }
                    }
                    break;
            }
        }

        // Check if the player is trying to pause or resume the game
        if (GameManager.Instance.isLocal && playerInput != null && PauseMenu.Instance != null)
        {
            if (!PauseMenu.Instance.GameIsPaused && playerInput.actions.FindAction("Pause").WasPressedThisFrame())
            {
                PauseMenu.Instance.pausedPlayerID = playerID;
                PauseMenu.Instance.inputModule.actionsAsset = playerInput.actions;
                PauseMenu.Instance.Pause();
            }
            else if (PauseMenu.Instance.GameIsPaused && PauseMenu.Instance.pausedPlayerID == playerID
                && playerInput.actions.FindAction("Pause").WasPressedThisFrame())
            {
                PauseMenu.Instance.Resume();
            }
        }
    }

    // Check if the player can hit the ball
    public bool CanHit()
    {
        // If either of the two managers used in this method are not instantiated, return false
        if (GameManager.Instance == null || !HasBall) return false;

        // The ball is switched off while a pelican has it in its mouth. Other birds shouldn't be able to "hit" it then,
        // since that would change whose turn it is without the ball going anywhere.
        if (!Ball.gameObject.activeInHierarchy) return false;

        // During a serve, the server and ball are intentionally on the same side.
        if (Rally.gameState == GameManager.GameState.PointStart
            && Rally.server == gameObject)
            return true;

        // If the ball is on the OTHER side of the court, can't hit the ball
        if (Ball.transform.position.x * transform.position.x < 0)
            return false;

        IRally rally = Rally;
        // If the point has ended, they cannot hit the ball
        if (rally.gameState.Equals(GameManager.GameState.PointEnd)) return false;
        
        // If this player just hit the ball, they cannot hit it again
        if (gameObject.Equals(rally.lastHit)) return false;

        // If the ball has been served by the other team, they can hit
        if (!rally.leftAttack.Equals(onLeft) && rally.gameState.Equals(GameManager.GameState.Served)) return true;

        // If it's the player's turn to serve, they can hit
        if (rally.leftAttack.Equals(onLeft) && rally.gameState.Equals(GameManager.GameState.PointStart)
            && rally.server == gameObject) return true;

        // If the ball has been served by a teammate, they cannot hit it
        if (rally.leftAttack.Equals(onLeft) && rally.gameState.Equals(GameManager.GameState.Served)) return false;

        // If the ball is on this side of the court and it has not been spiked yet, they can hit it
        if (rally.leftAttack.Equals(onLeft) && !rally.gameState.Equals(GameManager.GameState.Spiked)) return true;

        // If the ball is on the other side of the court and has been spiked, they can hit, else they cannot
        return !rally.leftAttack.Equals(onLeft)
            && (rally.gameState.Equals(GameManager.GameState.Spiked)
            || rally.gameState.Equals(GameManager.GameState.Blocked));
    }

    // Bump the ball
    public void BumpBall()
    {
        // Check if the player is too far off the ground to bump it -> adjusted to be more lenient
        // Extra contact points (like Dodo's tower) reach down to the ground, so they're never too high to bump
        float groundDist = transform.position.y - baseHeight;
        if (groundDist > 5.0f && extraContactPoints.Count == 0) return;

        // Set bump to location to front middle of whatever side of the court is bumping
        bumpToLocation = new Vector3(2f, 0f, 0f);
        if (onLeft)
        {
            bumpToLocation *= -1;
        }
        blockTouch = false;

        // The ball will be bumped a minimum of five units
        float height = MathF.Max(5.0f, BallRb.transform.position.y + 3.0f);
        
        // Set the ball's intial velocity and destination and null out the unblockable owner
        SetBallInitVelocity(BallRb, bumpToLocation, height);
        Ball.goingTo = bumpToLocation;
        Ball.offCourse = false;
        if (Ball.unblockableOwner != null) Ball.unblockableOwner = null;

        // Play the bump sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.BUMP, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, playerID, Ball.transform.position);

        // Update game manager fields
        Rally.gameState = GameManager.GameState.Bumped;
        Rally.lastHit = gameObject;
        Rally.leftAttack = onLeft;
        // trigger animation
        if (animator != null)
        {
            animator.SetTriggerSynced("Bump");
        }

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Bump);
        BallTouched?.Invoke(this, TouchType.Bump);
    }

    // Bump the third touch over the net. It goes high and slow to the middle of the other court, so it's much easier
    // to play than a spike. It counts like a serve: the other team receives it (no blocking it) and the bumper's team
    // can't touch it again on its way over.
    public void BumpBallOver()
    {
        // The middle of the other team's court, steered up or down the court with the stick like a set
        Vector3 overToLocation = new Vector3(onLeft ? 4.5f : -4.5f, 0f, 0f);

        Vector2 dir = GameManager.Instance.isLocal ? playerInput.actions["Direction"].ReadValue<Vector2>() : interactionDirection;
        if (dir.y < -0.64f) overToLocation.z -= 2.5f;
        else if (dir.y > 0.64f) overToLocation.z += 2.5f;
        blockTouch = false;

        // A tall, floaty arc, well over the net
        float height = MathF.Max(7.0f, BallRb.transform.position.y + 3.0f);
        SetBallInitVelocity(BallRb, overToLocation, height);
        Ball.goingTo = overToLocation;
        Ball.offCourse = false;
        if (Ball.unblockableOwner != null) Ball.unblockableOwner = null;

        AudioManager.PlayBirdSound(birdType, SoundType.BUMP, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, playerID, Ball.transform.position);

        Rally.gameState = GameManager.GameState.Served;
        Rally.lastHit = gameObject;
        Rally.leftAttack = onLeft;
        if (animator != null)
        {
            animator.SetTriggerSynced("Bump");
        }

        BallTouched?.Invoke(this, TouchType.BumpOver);
    }

    // Set the ball
    public void SetBall()
    {
        // If the ball's velocity is not coming down, then you can't set the ball
        if (BallRb.linearVelocity.y >= 0) return;
        
        // Set the setting location to middle of court as default
        setToLocation = new Vector3(2f, 0f, 0f);
        if (onLeft)
        {
            setToLocation *= -1;
        }
        blockTouch = false;

        // Get the direction vector
        Vector2 dir = GameManager.Instance.isLocal ? playerInput.actions["Direction"].ReadValue<Vector2>() : interactionDirection;

        // If player wants to set towards top or bottom, update set to location
        if (dir.y < -0.64f)
        {
            setToLocation -= new Vector3(0, 0, 4); // Lower side of the court
        }
        else if (dir.y > 0.64f)
        {
            setToLocation += new Vector3(0, 0, 4); // Upper side of the court
        }
        // Debug.LogFormat("ServeToLocation after checking direction: {0}", setToLocation);

        // The ball will be set a minimum of five units
        float height = MathF.Max(5.0f, BallRb.transform.position.y + 3.0f);

        // Set the ball's initial velocity and destination
        SetBallInitVelocity(BallRb, setToLocation, height);
        Ball.goingTo = setToLocation;
        Ball.offCourse = false;

        // Play the set sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.SET, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, playerID, Ball.transform.position);

        // Update game manager fields
        Rally.gameState = GameManager.GameState.Set;
        Rally.lastHit = gameObject;
        if (animator != null)
        {
            animator.SetTriggerSynced("Set");
        }

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Set);
        BallTouched?.Invoke(this, TouchType.Set);
    }

    // Spike the ball
    public bool CanSpikeBall()
    {
        if (GameManager.Instance == null
            || (Rally.gameState != GameManager.GameState.Bumped
                && Rally.gameState != GameManager.GameState.Set))
            return false;

        return CanHit() && IsPlayerNearBall();
    }

    public void SpikeBall()
    {
        // Set the spiking location to middle-back of court on the rightside as default
        spikeToLocation = new Vector3(8, 0, 0);

        // If rightside is spiking, switch to spike towards leftside
        if (!onLeft)
        {
            spikeToLocation *= -1;
        }
        blockTouch = false;

        // Get the direction vector
        Vector2 dir = GameManager.Instance.isLocal ? playerInput.actions["Direction"].ReadValue<Vector2>() : interactionDirection;

        // If player wants to spike towards top or bottom, update set to location
        if (dir.y < -0.64f)
        {
            spikeToLocation.z -= 4; // Lower side of the court
        }
        else if (dir.y > 0.64f)
        {
            spikeToLocation.z += 4; // Upper side of the court
        }

        // Set the ball's initial velocity and destination
        SetBallInitVelocity(BallRb, spikeToLocation, -1.0f);
        Ball.addSpikeSpeed(); // ducky: Add additional spike speed to ball velocity
        Ball.incSpikeSpeed(); // ducky: Increment additional spike speed after ball velocity has been increased
        Ball.goingTo = spikeToLocation;
        Ball.offCourse = false;

        // Play the spike sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.SPIKE, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.Spike, playerID, Ball.transform.position);

        // Update game manager fields
        Rally.gameState = GameManager.GameState.Spiked;
        Rally.lastHit = gameObject;
        if (animator != null)
        {
            animator.SetTriggerSynced("Spike");
        }

        // Fire any offensive ability that was armed before this spike (e.g. Penguin, Phoenix).
        GetComponent<BirdAbilityController>()?.TryTriggerArmedAbility(AbilitySlot.Offensive);

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Spike);
        BallTouched?.Invoke(this, TouchType.Spike);
    }

    public void ServeBall()
    {
        // Set the serving location to middle-back of court on the rightside as default
        serveToLocation = new Vector3(8, 0, 0);

        // If rightside is spiking, switch to serve towards leftside
        if (!onLeft)
        {
            serveToLocation *= -1;
        }
        blockTouch = false;

        // Get the direction vector
        Vector2 dir = GameManager.Instance.isLocal ? playerInput.actions["Direction"].ReadValue<Vector2>() : interactionDirection;

        // If player wants to set towards top or bottom, update set to location
        if (dir.y < -0.64f)
        {
            serveToLocation -= new Vector3(0, 0, 4); // Lower side of the court
        }
        else if (dir.y > 0.64f)
        {
            serveToLocation += new Vector3(0, 0, 4); // Upper side of the court
        }

        // Set the ball's initial velocity and destination
        SetBallInitVelocity(BallRb, serveToLocation, 6.0f);
        Ball.goingTo = serveToLocation;
        Ball.offCourse = false;

        // Play serve sound
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, playerID, Ball.transform.position);

        // Update game manager fields
        Rally.gameState = GameManager.GameState.Served;
        Rally.lastHit = gameObject;
        Rally.leftAttack = onLeft;
        serverMovement.controlMovement(true,true); // christofort: let the server move after gameState updates
        serverMovement.overrideRotation = false; // allow normal rotation after serve
        if (animator != null)
        {
            animator.SetTriggerSynced("Spike");
        }

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Serve);

        // Ensure that the scoreboard closes upon serving
        if (StatManager.Instance.scoreboard.activeInHierarchy) StatManager.Instance.ToggleScoreboard();
        BallTouched?.Invoke(this, TouchType.Serve);
    }

    public void BlockBall()
    {
        // Play the block sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.BLOCK, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        if (animator != null)
        {
            animator.SetTriggerSynced("Block");
        }

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.Block, playerID, Ball.transform.position);
        
        // If the incoming spike is marked unblockable, only allow block
        // when the spike was NOT from the unblockable owner.
        if (Ball.unblockableOwner != null)
        {
            // If the last spiker matches the unblockable owner, prevent blocking
            if (Rally.lastHit == Ball.unblockableOwner)
            {
                Debug.Log("Block attempted but spike is unblockable.");
                return;
            }
            // Otherwise fall through and allow the block
        }

        // Determine where the blocked ball will go depending on whether it was a good block or not
        bool blocked = GetBlockToLocation();

        // Detereming height of ball depending on whether or not the ball was blocked
        float height = blocked ? -1.0f  : 8.0f;

        // Set ball stuff
        SetBallInitVelocity(BallRb, blockToLocation, height);
        Ball.goingTo = blockToLocation;
        Ball.offCourse = false;

        // Update game state if full block
        if (blocked) 
        {
            // Update the StatManager
            StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Block);
            
            Rally.gameState = GameManager.GameState.Blocked;
            Rally.lastHit = gameObject;
            Rally.leftAttack = onLeft;
        }
        else
        {
            // Update the StatManager
            StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.BlockTouch);
        }
        
        if (animator != null)
        {
            animator.SetTriggerSynced("Block");
        }

        BallTouched?.Invoke(this, blocked ? TouchType.Block : TouchType.BlockTouch);
    }

    private bool GetBlockToLocation()
    {
        // If the ball is close to the player when they try to block, do a successful block
        Vector3 ballPosition = Ball.transform.position;
        float blockDist = Vector3.Distance(GetClosestContactPoint(ballPosition).position + transform.forward, ballPosition);
        if (blockDist < interactionRadius / 2)
        {
            // sends ball back to attacker's side near the net
            blockToLocation = new Vector3(-6f, 0f, 0f);

            if (onLeft) blockToLocation *= -1;

            // Get the direction vector
            Vector2 dir = GameManager.Instance.isLocal ? playerInput.actions["Direction"].ReadValue<Vector2>() : interactionDirection;

            if (dir.y < -0.64f) blockToLocation.z -= 3f;
            else if (dir.y > 0.64f) blockToLocation.z += 3f;

            // Return a successful block
            blockTouch = false;
            return true;
        }
        else // Else, blocked far from player, will be a block touch
        {
            // Set block to location to some fraction of a distance to where it was supposed to be spiked
            blockToLocation = Ball.goingTo * 0.5f;

            // Return a block touch
            blockTouch = true;

            // It counts as this team touching the ball, so if it goes out from here, this team loses the point
            // (a "TOUCH"). A full block or the next bump/set/spike is a newer touch, which replaces this one.
            // Practice balls don't score
            if (practiceBall == null && ScoreManager.Instance != null) ScoreManager.Instance.lastPhysicalTouch = gameObject;
            return false;
        }
    }

    // Setting the ball's velocity when interacting with it
    private void SetBallInitVelocity(Rigidbody ballRb, Vector3 endLocation, float maxHeight)
    {
        // Bumping, setting, serving, or block touch
        if (maxHeight > ballRb.transform.position.y)
        {
            // If gravity is disabled, enable it
            if (!ballRb.useGravity)
            {
                ballRb.useGravity = true;
            }

            // Calculate the velocity in the y direction for the ball to reach a height of 5 given its current y component
            float gravity = MathF.Abs(Physics.gravity.y);
            float vyInit = MathF.Sqrt(2 * gravity * (maxHeight - ballRb.transform.position.y));

            // Calculate time the ball will be in the air
            float vyFinal = MathF.Sqrt(10 * gravity);
            float t1 = vyInit / gravity;
            float t2 = vyFinal / gravity;
            float t = t1 + t2; 

            // Calculate the x and z velocities of the ball
            float vx = (endLocation.x - ballRb.transform.position.x) / t;
            float vz = (endLocation.z - ballRb.transform.position.z) / t;

            // Set the ball's initial velocity
            ballRb.linearVelocity = new Vector3(vx, vyInit, vz);
        }
        else // Spiking or full blocking
        {
            // If gravity is enabled, disable it
            if (ballRb.useGravity)
            {
                ballRb.useGravity = false;
            }

            // Calculate the direction the ball will go in
            Vector3 initVel = endLocation - ballRb.transform.position;

            // Set speed of initial velocity
            initVel.Normalize();

            // If blocking, want half of the spike speed stuff (game state has not changed yet)
            if (Rally.gameState.Equals(GameManager.GameState.Spiked))
            {
                // Reduce block force
                initVel *= baseSpikeSpeed * (1.0f + spikeStat * 0.1f) * 0.5f;
            }
            else
            {
                initVel *= baseSpikeSpeed * (1.0f + spikeStat * 0.1f);
            }

            // Set the ball's initial velocity
            ballRb.linearVelocity = initVel;
        }
    }

    /// <summary>
    /// Setter for defensive action, called by server rpc in PlayerNetworkController.
    /// </summary>
    public void DefActionPressed()
    {
        defActionPressed = true;
    }

    /// <summary>
    /// Setter for offensive action, called by server rpc in PlayerNetworkController.
    /// </summary>
    public void OffActionPressed()
    {
        offActionPressed = true;
    }

    /// <summary>
    /// Setter for block, called by server rpc in PlayerNetworkController.
    /// </summary>
    public void BlockPressed()
    {
        blockPressed = true;
    }

    /// <summary>
    /// Direction for volleyball interactions, called by server rpc in PlayerNetworkController.
    /// </summary>
    /// <param name="dir"></param>
    public void SetDirection(Vector2 dir)
    {
        interactionDirection = dir;
    }

    /// <summary>
    /// Coroutine that just waits for the ball manager to be instantiated
    /// </summary>
    /// <returns></returns>
    IEnumerator WaitForBallManager()
    {
        while (BallManager.Instance == null) yield return null;
        Debug.Log(BallManager.Instance.gameObject.GetComponent<Rigidbody>());
    }

    void OnCollisionEnter(Collision collision)
    {
        // Check if the player just collided with the ball
        if (collision.gameObject.Equals(BallManager.Instance.gameObject))
        {
            // Call check state to see if the collision will trigger a hit
            CheckState(true);
        }
    }

    public void OnShowScoreboard()
    {
        // If it is the beginning or end of a point and the match countdown is not happening, toggle the scoreboard
        if ((GameManager.Instance.gameState == GameManager.GameState.PointStart || GameManager.Instance.gameState == GameManager.GameState.PointEnd)
            && GameManager.IsCountdownComplete())
        {
            StatManager.Instance.ToggleScoreboard();
        }
    }
}