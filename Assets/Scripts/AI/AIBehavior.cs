using UnityEngine;
using System;
using System.Collections;

public class AIBehavior : MonoBehaviour

{
    [Header("Bird Selection")]
    [SerializeField] private BirdType birdType = BirdType.PENGUIN; // Type of the bird for audio noises; default to penguin

    // Change the birdType from other managers
    public void SetBirdType(BirdType type) { birdType = type; }
    public void SetIdentity(bool leftSide, int id)
    {
        onLeft = leftSide;
        playerID = id;
    }
    public BirdType GetBirdType() => birdType;
    [Header("Game Manager")]
    public bool onLeft; // Whether this AI is on the left side of the net or not
    public int playerID = -1; // Slot index for fresnel/material mapping

    [Header("Ball Interaction")]
    public float interactionRadius = 2f; // How far the character can interact with the ball

    [Header("Animation")]
    public Animator animator; // Animator component for controlling animations

    [Header("Movement Attributes")]
    public float maxGroundSpeed = 1.0f; // Max speed that the character can move on the ground
    public float maxAirSpeed = 1.0f; // Max speed that the character can move in the air
    public float jumpForce = 1.0f; // Force the character uses to jump 
    public float rotationSpeed = 10.0f; // How fast the AI rotates to movement direction
    [Tooltip("The movement speed the walk animation is drawn for. Set from the BirdData in a match.")]
    public float walkAnimationSpeed = 5f;
    private float directionChangeWeight = 15f; // How quickly the character can change direction
    [Tooltip("Seconds to go from full speed to a stop once the AI reaches where it's going. Matches the players' slight slide.")]
    [SerializeField] private float groundStopTime = 0.2f;
    private bool grounded = false; // If the character is touching the ground
    private Transform contactPoint; // Reference for interact radius
    private Rigidbody ballRb; // The rigidbody of the ball
    private Vector3 bumpToLocation; // Where the ball will go after bumping
    private Vector3 setToLocation; // Where the ball will go after setting
    private Vector3 spikeToLocation; // Where the ball will go after spiking
    private Vector3 serveToLocation; // Where the ball will go after serving
    private float spikeSpeed; // Speed of the ball when spiked
    private float timeTilServe; // Time remaining until AI can serve
    private ParticleSystem dustParticles; // Particle system for ground dust
    [HideInInspector] public bool overrideRotation = false; // Allow external override of rotation
    [HideInInspector] public Quaternion targetRotation; // Target rotation when not overridden
    [Tooltip("Euler offset applied to facing rotation. Use this if the model's forward axis isn't aligned with world +Z.")]
    public Vector3 rotationOffsetEuler = Vector3.zero; // local rotation adjustment for the prefab
    private bool isWalking = false; // Whether the AI is currently walking
    private float lastWalkingTime = float.NegativeInfinity; // Last physics step the AI was moving

    private bool movementDisabled = false;
    private bool abilitiesDisabled = false;

    // Silence is separate from CanAct(), so a silenced AI can still move and hit the ball
    private bool abilitiesSilenced = false;

    public enum AIDifficulty
    {
        Easy,
        Medium,
        Hard
    }

    [Header("AI Difficulty")]
    [SerializeField] private AIDifficulty aiDifficulty = AIDifficulty.Medium;

    [Header("Easy Difficulty Chances")]
    [Range(0f, 1f)] public float easyBumpChance = 0.5f;
    [Range(0f, 1f)] public float easySetChance = 0.5f;
    [Range(0f, 1f)] public float easySpikeChance = 0.5f;

    [Header("Medium Difficulty Chances")]
    [Range(0f, 1f)] public float mediumBumpChance = 0.75f;
    [Range(0f, 1f)] public float mediumSetChance = 0.75f;
    [Range(0f, 1f)] public float mediumSpikeChance = 0.75f;

    [Header("Hard Difficulty Chances")]
    [Range(0f, 1f)] public float hardBumpChance = 0.90f;
    [Range(0f, 1f)] public float hardSetChance = 0.90f;
    [Range(0f, 1f)] public float hardSpikeChance = 0.90f;

    private bool attemptedHitThisVolley = false;
    private bool willAttemptHit = false;

    private bool movementEnamored = false;

    public void SetEnamored(bool enamored)
    {
        movementEnamored = enamored;
    }

    // Helper method to get the player index (0-3) for HitEffects
    // 0 = Blue (Team 1, player 1), 1 = Green (Team 1, player 2)
    // 2 = Pink (Team 2, player 1), 3 = Yellow (Team 2, player 2)
    private int GetPlayerIndex()
    {
        if (playerID >= 0 && playerID <= 3)
            return playerID;

        if (onLeft)
        {
            return GameManager.Instance.leftPlayer1.Equals(gameObject) ? 0 : 1;
        }
        else
        {
            return GameManager.Instance.rightPlayer1.Equals(gameObject) ? 2 : 3;
        }
    }

    // The stats this AI spawned with, so they can be put back at the start of each point (see CharacterMovement.ResetStats)
    private float baseMaxGroundSpeed;
    private float baseMaxAirSpeed;
    private float baseJumpForce;

    void Awake()
    {
        baseMaxGroundSpeed = maxGroundSpeed;
        baseMaxAirSpeed = maxAirSpeed;
        baseJumpForce = jumpForce;
    }

    public void ResetStats()
    {
        statModifiers.Clear();
        ApplyStatModifiers();
    }

    // Stat changes from abilities (see BirdStats). The stats are always worked out from the base ones.
    private readonly StatModifierStack statModifiers = new StatModifierStack();

    // For birds that are given their stats after spawning, like 31RD's mini 31RD
    public void SetBaseStats(float groundSpeed, float airSpeed, float jump)
    {
        baseMaxGroundSpeed = groundSpeed;
        baseMaxAirSpeed = airSpeed;
        baseJumpForce = jump;
        ApplyStatModifiers();
    }

    public void SetStatModifier(object key, StatModifier modifier)
    {
        statModifiers.Set(key, modifier);
        ApplyStatModifiers();
    }

    public void RemoveStatModifier(object key)
    {
        if (statModifiers.Remove(key)) ApplyStatModifiers();
    }

    private void ApplyStatModifiers()
    {
        statModifiers.Evaluate(baseMaxGroundSpeed, baseMaxAirSpeed, baseJumpForce,
            out maxGroundSpeed, out maxAirSpeed, out jumpForce);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // Get the ball's rigidbody
        ballRb = BallManager.Instance.gameObject.GetComponent<Rigidbody>();

        // If the rigidbody is null, log an error
        if (ballRb == null)
        {
            Debug.LogError("Ball rigidbody was not found for AIBehavior!");
        }

        // Set the spike speed and the amount of time AI takes to serve
        spikeSpeed = 10f;
        timeTilServe = 2f;

        // Initialize target rotation to current rotation
        targetRotation = transform.rotation;

        // Same as CharacterMovement: only X and Z are frozen on the prefabs, so knocks from the ball or other birds
        // left the AI spinning on Y and walking sideways. Facing is handled by this script.
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.constraints |= RigidbodyConstraints.FreezeRotationY;
            body.angularVelocity = Vector3.zero;
        }

        // Get particle system for ground dust
        dustParticles = GetComponent<ParticleSystem>();

        // locate contact point child safely
        var cpTrans = transform.Find("ContactPoint");
        if (cpTrans != null)
        {
            contactPoint = cpTrans;
        }
        else
        {
            Debug.LogErrorFormat("Could not find contact point for {0}. Using root as fallback.", transform.name);
            contactPoint = transform;
        }
        
        // Check animator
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
        Debug.Log("Animator initialized: " + (animator != null ? "SUCCESS" : "FAILED - NULL"));
    }

    // Update is called once per frame
    void Update()
    {
        // If the ball and its rigidbody exist, check the AI's state
        if (ballRb != null)
        {
            CheckState();
        }
    }

    // Apply rotation smoothly
    void FixedUpdate()
    {
        if (!overrideRotation || Vector3.Distance(transform.eulerAngles, targetRotation.eulerAngles) > 0.1f)
        // Apply rotation (either from movement or override)
        {
            Quaternion baseRotation = targetRotation;
            if (rotationOffsetEuler != Vector3.zero)
            {
                baseRotation *= Quaternion.Euler(rotationOffsetEuler);
            }
            transform.rotation = Quaternion.Slerp(transform.rotation, baseRotation, rotationSpeed * Time.fixedDeltaTime);
        }

        // Check if AI is moving
        Rigidbody rb = GetComponent<Rigidbody>();
        // Takes a moment of standing still to count as stopped. The AI stops dead whenever it gets near its target, so
        // while chasing a moving ball it flicked between moving and stopped, and each flick started the idle blend
        // (long on some birds, like the crow), leaving it skating along in its idle pose.
        float planarSpeed = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        if (planarSpeed >= 0.1f)
            lastWalkingTime = Time.fixedTime;
        isWalking = Time.fixedTime - lastWalkingTime < 0.1f;

        // Ensure animator is assigned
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
        
        // Update animator
        if (animator != null)
        {
            animator.SetBool("isWalking", isWalking);
            BirdAnimation.SetWalkSpeed(animator, planarSpeed, walkAnimationSpeed);
        }
    }

    // Check the current state of the AI
    private void CheckState()
    {
        if (!CanAct())
        {
            return;
        }

        // Reset hit attempt when the ball is no longer nearby
        if (!IsAINearBall())
        {
            attemptedHitThisVolley = false;
        }

        // Check if they AI can hit the ball
        if (CanHit())
        {
            // Check the game state
            switch (GameManager.Instance.gameState)
            {
                // If the ball was just spiked, served, or blocked
                case GameManager.GameState.Spiked:
                case GameManager.GameState.Served:
                case GameManager.GameState.Blocked:

                    // If the AI is near the ball and the ball is on its way down, bump the ball
                    if (IsAINearBall() && ballRb.linearVelocity.y < 0)
                    {
                        // Only roll once per hit opportunity
                        if (!attemptedHitThisVolley)
                        {
                            attemptedHitThisVolley = true;
                            willAttemptHit = CanPerformBump();
                        }

                        // If the AI succeeded its roll, bump the ball
                        if (willAttemptHit)
                        {
                            BumpBall();

                            // Reset after successful hit
                            attemptedHitThisVolley = false;
                        }
                    }
                    else // Just move the AI to get into a position to hit the ball
                    {
                        MoveAI(true);
                    }
                    break;

                // If the ball was just bumped
                case GameManager.GameState.Bumped:

                    // If the AI is near the ball and the ball is on its way down, set the ball
                    if (IsAINearBall() && ballRb.linearVelocity.y < 0)
                    {
                        // Only roll once per hit opportunity
                        if (!attemptedHitThisVolley)
                        {
                            attemptedHitThisVolley = true;
                            willAttemptHit = CanPerformSet();
                        }

                        // If the AI succeeded its roll, set the ball
                        if (willAttemptHit)
                        {
                            SetBall();

                            // Reset after successful hit
                            attemptedHitThisVolley = false;
                        }
                    }
                    else // Just move the AI to get into a position to hit the ball
                    {
                        MoveAI(true);
                    }
                    break;

                // If the ball was just set
                case GameManager.GameState.Set:

                    // Get the position of the AI and the ball
                    Vector2 aiPos = new Vector2(transform.position.x, transform.position.z);
                    Vector2 ballPos = new Vector2(ballRb.transform.position.x, ballRb.transform.position.z);

                    // If the ball is on its way down
                    if (ballRb.linearVelocity.y < 0)
                    {
                        // If the AI not under the ball, move them to a better position
                        if (Vector2.Distance(aiPos, ballPos) > interactionRadius)
                        {
                            MoveAI(true);
                        }
                        else if (grounded) // Else if the AI is under the ball and grounded, jump
                        {
                            float jumpAmount = 5 + 0.3f * jumpForce;
                            GetComponent<Rigidbody>().linearVelocity += new Vector3(0, jumpAmount, 0);
                            grounded = false;
                        }
                        else if (IsAINearBall()) // Else if the AI is under the ball, not grounded, and is close to the ball, spike it
                        {
                            // Only roll once per spike opportunity
                            if (!attemptedHitThisVolley)
                            {
                                attemptedHitThisVolley = true;
                                willAttemptHit = CanPerformSpike();
                            }

                            // If the AI succeeded its roll, spike the ball
                            if (willAttemptHit)
                            {
                                SpikeBall();

                                // Reset after successful hit
                                attemptedHitThisVolley = false;
                            }
                        }
                    }
                    else // Else, the ball is not on its way down
                    {
                        // If the AI is not under the ball, move them to a better position
                        if (Vector2.Distance(aiPos, ballPos) > 1f)
                        {
                            MoveAI(true);
                        }
                    }
                    break;

                // If the point is about to start (ball needs to be served)
                case GameManager.GameState.PointStart:

                    // If this AI is the one serving
                    if (GameManager.Instance.server == gameObject)
                    {
                        // Only serve if countdown has finished showing "GO"
                        if (!GameManager.IsCountdownComplete())
                        {
                            // Wait for countdown to finish
                            break;
                        }
                        
                        // If the AI can serve ball, do so. Otherwise, wait.
                        if (timeTilServe < 0f)
                        {
                            ServeBall();
                        }
                        else
                        {
                            timeTilServe -= Time.deltaTime;
                        }
                    }
                    break;
            }
        }

        // Reposition for defense if the ball isn't about to be served and the AI can't hit it
        else if (!GameManager.Instance.gameState.Equals(GameManager.GameState.PointStart))
        {
            MoveAI(false);
        }
    }

    // Check if the AI is legally able to hit the ball
    private bool CanHit()
    {
        // During a serve, the server and ball are on the same side on purpose,
        // so skip the court-side check or the AI could never serve.
        if (GameManager.Instance.gameState == GameManager.GameState.PointStart
            && GameManager.Instance.server == gameObject)
            return true;

        // If the ball is on the OTHER side of the court, can't hit the ball
        if (BallManager.Instance.transform.position.x * transform.position.x < 0)
            return false;
            
        GameManager gameManager = GameManager.Instance;
        // If the point has ended, they cannot hit the ball
        if (gameManager.gameState.Equals(GameManager.GameState.PointEnd)) return false;

        // If this AI just hit the ball, they cannot hit it again
        if (gameObject.Equals(gameManager.lastHit)) return false;

        // If the AI is in the air and the ball has just been blocked, they cannot bump it
        if (gameManager.gameState.Equals(GameManager.GameState.Blocked) && !grounded) return false;

        // If the ball has been served by the other team, they can hit
        if (!gameManager.leftAttack.Equals(onLeft) && gameManager.gameState.Equals(GameManager.GameState.Served)) return true;

        // If it's the AI's turn to serve, they can hit
        if (gameManager.leftAttack.Equals(onLeft) && gameManager.gameState.Equals(GameManager.GameState.PointStart)
            && gameManager.server == gameObject) return true;

        // If the ball has been served by a teammate, they cannot hit it
        if (gameManager.leftAttack.Equals(onLeft) && gameManager.gameState.Equals(GameManager.GameState.Served)) return false;

        // If the ball is on this side of the court and it has not been spiked yet, they can hit it
        if (gameManager.leftAttack.Equals(onLeft) && !gameManager.gameState.Equals(GameManager.GameState.Spiked)) return true;

        // If the ball is on the other side of the court and has been spiked, they can hit, else they cannot
        return !gameManager.leftAttack.Equals(onLeft)
            && (gameManager.gameState.Equals(GameManager.GameState.Spiked) || gameManager.gameState.Equals(GameManager.GameState.Blocked));
    }

    // Check if the AI is near the ball
    private bool IsAINearBall()
    {
        // guard against missing references
        if (contactPoint == null)
        {
            Debug.LogWarning("AIBehavior contactPoint missing");
            return false;
        }
        // Get the distance the AI is from the ball, return whether it is less than or equal that interaction radius
        float distance = Vector3.Distance(contactPoint.position, BallManager.Instance.gameObject.transform.position);
        return distance <= interactionRadius;
    }

    // Returns true if the AI succeeds its skill check
    private bool RollHitChance(float easy, float medium, float hard)
    {
        float chance = medium;

        switch (aiDifficulty)
        {
            case AIDifficulty.Easy:
                chance = easy;
                break;

            case AIDifficulty.Medium:
                chance = medium;
                break;

            case AIDifficulty.Hard:
                chance = hard;
                break;
        }

        return UnityEngine.Random.value <= chance;
    }

    private bool CanPerformBump()
    {
        return RollHitChance(easyBumpChance, mediumBumpChance, hardBumpChance);
    }

    private bool CanPerformSet()
    {
        return RollHitChance(easySetChance, mediumSetChance, hardSetChance);
    }

    private bool CanPerformSpike()
    {
        return RollHitChance(easySpikeChance, mediumSpikeChance, hardSpikeChance);
    }
    
    // Move the AI towards the ball or not
    private void MoveAI(bool towardsBall)
    {
        if (movementDisabled || movementEnamored) return;
        
        // Initialize target for AI
        Vector3 target = new Vector3(5, 0, 0);

        // If the AI is on the left side of the court
        if (onLeft)
        {
            // Change target to left side of the court
            target *= -1;
            
            // If the AI is the first player on the left side, push them to the top of the screen
            if (playerID == 0)
            {
                target += new Vector3(0, 0, 2);
            }
            else // Push them to the bottom of the screen
            {
                target -= new Vector3(0, 0, 2);
            }
        }
        else
        {
            // If the AI is the first player on the right side of the court
            if (playerID == 2)
            {
                target += new Vector3(0, 0, 2);
            }
            else // Push them to the bottom of the screen
            {
                target -= new Vector3(0, 0, 2);
            }
        }


        // If the AI should move to hit the ball, move them to where the ball is supposed to go
        if (towardsBall)
        {
            // If the ball is off its course, move towards the ball
            if (BallManager.Instance.offCourse)
            {
                target = ballRb.transform.position;
            }
            // Else, move towards where the ball is going to
            else
            {
                target = BallManager.Instance.goingTo;
            }  
        }

        // If the AI is close enough below the ball or near where the ball would land, don't do anything
        Vector2 targetGroundLocation = new Vector2(target.x, target.z);
        Vector2 aiGroundLocation = new Vector2(transform.position.x, transform.position.z);
        if (Vector2.Distance(targetGroundLocation, aiGroundLocation) < 1.0f)
        {
            return;
        }

        // Get the AI's rigidbody
        Rigidbody rb = GetComponent<Rigidbody>();

        // Get the direction the AI needs to move in
        float dx = target.x - transform.position.x;
        float dz = target.z - transform.position.z;
        Vector2 dir = new Vector2(dx, dz);

        // If the AI is not already at the target (use magnitude instead of Equals for floating-point safety)
        if (dir.magnitude > 1.0f)
        {
            // Normalize direction for consistent acceleration
            dir.Normalize();
            
            // Calculate new velocity
            Vector2 newVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z) + dir * Time.fixedDeltaTime * directionChangeWeight;

            // If the AI is grounded and the new velocity exceeds the max ground speed, cap the speed
            if (grounded && newVelocity.magnitude > maxGroundSpeed)
            {
                newVelocity.Normalize();
                newVelocity *= maxGroundSpeed;
            }
            // Else if the AI is in the air and the new velocity exceeds the max air speed, cap the speed
            else if (!grounded && newVelocity.magnitude > maxAirSpeed)
            {
                newVelocity.Normalize();
                newVelocity *= maxAirSpeed;
            }

            // Debug.LogFormat("{0} is moving at a speed of {1}.", gameObject.name, newVelocity.magnitude);

            // Update target rotation to face the movement direction
            if (!overrideRotation)
            {
                Vector3 movementDirection = new Vector3(newVelocity.x, 0, newVelocity.y);
                if (movementDirection.magnitude > 0.1f)
                {
                    targetRotation = Quaternion.LookRotation(movementDirection);
                }
            }

            // Assign the AI's velocity to the new velocity
            rb.linearVelocity = new Vector3(newVelocity.x, rb.linearVelocity.y, newVelocity.y);
        }
        else
        {
            // Ease to a stop at the target, with the same slight slide the players have, rather than stopping dead
            Vector2 planarVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z);
            float stopRate = Mathf.Max(maxGroundSpeed, 1f) / Mathf.Max(groundStopTime, 0.01f);
            planarVelocity = Vector2.MoveTowards(planarVelocity, Vector2.zero, stopRate * Time.fixedDeltaTime);
            rb.linearVelocity = new Vector3(planarVelocity.x, rb.linearVelocity.y, planarVelocity.y);
        }
    }

    // Bumping the ball
    private void BumpBall()
    {
        // Debug.Log(grounded);
        // Ensure animator is assigned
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
            Debug.Log("Had to reassign animator in BumpBall: " + (animator != null ? "SUCCESS" : "FAILED"));
        }
        
        // Debug.Log("BumpBall called! Animator is: " + (animator != null ? "assigned" : "NULL"));
        
        // Set bump to location to front middle of whatever side of the court is bumping
        bumpToLocation = new Vector3(2f, 0f, 0f);
        if (onLeft)
        {
            bumpToLocation *= -1;
        }

        // The ball will be bumped a minimum of five units
        float height = MathF.Max(5.0f, ballRb.transform.position.y + 3.0f);
        
        // Set the ball's intial velocity and destination
        SetBallInitVelocity(ballRb, bumpToLocation, height);
        BallManager.Instance.goingTo = bumpToLocation;
        BallManager.Instance.offCourse = false;

        // Play the bump sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.BUMP, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, GetPlayerIndex());

        // Update game manager fields
        GameManager.Instance.gameState = GameManager.GameState.Bumped;
        GameManager.Instance.lastHit = gameObject;
        GameManager.Instance.leftAttack = onLeft;

        // Trigger bump animation
        if (animator != null)
        {
            // Debug.Log("Setting Bump trigger!");
            animator.SetTriggerSynced("Bump");
        }

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Bump);
    }

    // Setting the ball
    private void SetBall()
    {        
        // Ensure animator is assigned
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
        
        // Set the setting location to middle of court as default
        setToLocation = new Vector3(2f, 0f, 0f);
        if (onLeft)
        {
            setToLocation *= -1;
        }

        // Randomly decide to set it elsewhere
        float rand = UnityEngine.Random.Range(0f, 1f);
        if (rand < 0.33f)
        {
            setToLocation += new Vector3(0, 0, 4); // Sets to the upper side of the court
        }
        else if (rand < 0.66f)
        {
            setToLocation -= new Vector3(0, 0, 4); // Sets to the lower side of the court
        }

        // The ball will be set a minimum of five units
        float height = MathF.Max(5.0f, ballRb.transform.position.y + 3.0f);

        // Set the ball's initial velocity and destination
        SetBallInitVelocity(ballRb, setToLocation, height);
        BallManager.Instance.goingTo = setToLocation;
        BallManager.Instance.offCourse = false;

        // Play the set sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.SET, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, GetPlayerIndex());

        // Update game manager fields
        GameManager.Instance.gameState = GameManager.GameState.Set;
        GameManager.Instance.lastHit = gameObject;

        // Trigger set animation
        if (animator != null)
        {
            animator.SetTriggerSynced("Set");
        }

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Set);
    }

    // Spiking the ball
    private void SpikeBall()
    {
        // Ensure animator is assigned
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
        
        // Set the spiking location to middle-back of court on the rightside as default
        spikeToLocation = new Vector3(8, 0, 0);

        // If rightside is spiking, switch to spike towards leftside
        if (!onLeft)
        {
            spikeToLocation *= -1;
        }

        // Randomly decide to set it elsewhere
        float rand = UnityEngine.Random.Range(0f, 1f);
        if (rand < 0.33f)
        {
            spikeToLocation += new Vector3(0, 0, 4); // Spikes to the upper side of the court
        }
        else if (rand < 0.66f)
        {
            spikeToLocation -= new Vector3(0, 0, 4); // Spikes to the lower side of the court
        }

        // Set the ball's initial velocity and destination
        SetBallInitVelocity(ballRb, spikeToLocation, -1.0f);
        BallManager.Instance.addSpikeSpeed(); // ducky: Add additional spike speed to ball velocity
        BallManager.Instance.incSpikeSpeed(); // ducky: Increment additional spike speed after ball velocity has been increased
        BallManager.Instance.goingTo = spikeToLocation;
        BallManager.Instance.offCourse = false;

        // Play the spike sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.SPIKE, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.Spike, GetPlayerIndex());

        // Update game manager fields
        GameManager.Instance.gameState = GameManager.GameState.Spiked;
        GameManager.Instance.lastHit = gameObject;

        // Trigger spike animation
        if (animator != null)
        {
            animator.SetTriggerSynced("Spike");
        }

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Spike);
    }

    // Serving the ball
    private void ServeBall()
    {
        // Ensure animator is assigned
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
        
        // Set the serving location to middle-back of court on the rightside as default
        serveToLocation = new Vector3(8, 0, 0);

        // If rightside is spiking, switch to serve towards leftside
        if (!onLeft)
        {
            serveToLocation *= -1;
        }

        // Randomly decide to set it elsewhere
        float rand = UnityEngine.Random.Range(0f, 1f);
        if (rand < 0.33f)
        {
            serveToLocation += new Vector3(0, 0, 4); // Serves to the upper side of the court
        }
        else if (rand < 0.66f)
        {
            serveToLocation -= new Vector3(0, 0, 4); // Serves to the lower side of the court
        }

        // Set the ball's initial velocity and destination
        SetBallInitVelocity(ballRb, serveToLocation, 5.0f);
        BallManager.Instance.goingTo = serveToLocation;
        BallManager.Instance.offCourse = false;

        // Update game manager fields
        GameManager.Instance.gameState = GameManager.GameState.Served;
        GameManager.Instance.lastHit = gameObject;
        GameManager.Instance.leftAttack = onLeft;

        // Play the block sound for the bird
        AudioManager.PlayBirdSound(birdType, SoundType.BLOCK, 1.0f);
        AudioManager.PlayBallPlayerInteractionSound();

        // handle vfx
        HitEffects.Instance.PlayEffect(HitEffects.HitType.BumpSetServe, GetPlayerIndex());

        // Trigger serve animation
        if (animator != null)
        {
            animator.SetTriggerSynced("Spike");
        }
        
        // Reset timer for serve
        timeTilServe = 2.0f;

        // Update the StatManager
        StatManager.Instance.UpdateStats(playerID, StatManager.InteractionType.Serve);

        // Ensure that the scoreboard closes upon serving
        if (StatManager.Instance.scoreboard.activeInHierarchy) StatManager.Instance.ToggleScoreboard();
    }

    // Setting the ball's velocity after interacting with it
    private void SetBallInitVelocity(Rigidbody ballRb, Vector3 endLocation, float maxHeight)
    {
        // Bumping, setting, or serving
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

            // Set the ball's intial velocity
            ballRb.linearVelocity = new Vector3(vx, vyInit, vz);
        }
        else // Spiking or blocking
        {
            // If gravity is enabled, disable it
            if (ballRb.useGravity)
            {
                ballRb.useGravity = false;
            }

            // Calculate the direction the ball will go in
            Vector3 initVel = endLocation - ballRb.transform.position;

            // Set speed of inital velocity
            initVel.Normalize();
            initVel *= spikeSpeed;

            // Set the ball's intial velocity
            ballRb.linearVelocity = initVel;
        }
    }

    public void BuffStats(int increase, int time)
    {
        StartCoroutine(BuffTimer(increase, time));
    }

    public IEnumerator BuffTimer(int increase, int time)
    {
        object key = new object();
        SetStatModifier(key, StatModifier.Speed(increase));

        yield return new WaitForSeconds(time);

        RemoveStatModifier(key);
    }

    // Calls whenever the character collides with another collider or rigidbody
    void OnCollisionEnter(Collision other)
    {
        // If the character collides with the court, it is now grounded
        if (other.gameObject.layer == 6)
        {
            grounded = true;
            // Resume particle emission when landing
            if (dustParticles != null)
            {
                dustParticles.Play();
            }
        }
    }

    // Calls whenever the character stops colliding with another collider or rigidbody
    void OnCollisionExit(Collision other)
    {
        // If the character stops colliding with the court, it is no longer grounded
        if (other.gameObject.layer == 6)
        {
            grounded = false;
            // Stop particle emission when airborne
            if (dustParticles != null)
            {
                dustParticles.Stop();
            }
        }
    }

    // Stun: disables both movement AND ball interaction via CanAct()
    public void DisableMovement(bool disabled)
    {
        movementDisabled = disabled;

        if (disabled)
        {
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
                rb.linearVelocity = new Vector3(0, rb.linearVelocity.y, 0);
        }
    }

    // Stun: disables ball interaction and special abilities via CanAct()
    public void DisableAbilities(bool disabled)
    {
        abilitiesDisabled = disabled;
    }

    // Silence: only prevents special abilities, movement and ball hitting still work
    public void SilenceAbilities(bool silenced)
    {
        abilitiesSilenced = silenced;
    }

    // CanAct gates movement and ball interaction (used for stun)
    public bool CanAct()
    {
        return !movementDisabled && !abilitiesDisabled;
    }

    // CanUseAbilities gates special abilities only (used for silence)
    public bool CanUseAbilities()
    {
        return !abilitiesSilenced;
    }

    // Setter for the difficulty field
    public void SetAIDifficulty(AIDifficulty difficulty)
    {
        aiDifficulty = difficulty;
    }
}