using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

public class CharacterMovement : NetworkBehaviour
{
    // In a match these are replaced by the bird's BirdData (Characters/CharacterData), so change them there.
    // BIRDBRAIN > Sync Bird Data To Prefabs copies them here too
    [Header("Character Attributes")]
    public float maxGroundSpeed = 1.0f; // Max speed that the character can move on the ground
    public float maxAirSpeed = 1.0f; // Max speed that the character can move in the air
    public float jumpForce = 1.0f; // Force the character uses to jump
    public float rotationSpeed = 10.0f; // How fast the character rotates to face movement direction
    [Tooltip("The movement speed the walk animation is drawn for. Set from the BirdData in a match.")]
    public float walkAnimationSpeed = 5f;

    [Tooltip("Euler offset applied to facing rotation. Use this if the model's forward axis isn't aligned with world +Z.")]
    public Vector3 rotationOffsetEuler = Vector3.zero; // local rotation adjustment for the prefab

    [Header("Animation")]
    public Animator animator; // optional animator for player character
    private bool isWalking = false; // computed each frame for animation

    // The times below are in seconds rather than raw accelerations, so every bird feels the same no matter its speed
    // (a hummingbird and a dodo both take groundAccelTime to get going, they just end up at different speeds).
    [Header("Movement Feel")]
    [Tooltip("Seconds to go from standing still to full speed on the ground. Lower is snappier, higher is floatier.")]
    [SerializeField] private float groundAccelTime = 0.15f;
    [Tooltip("Seconds to go from full speed to a stop on the ground after letting go. Lower means less sliding. A little slide keeps stops from feeling like hitting a wall.")]
    [SerializeField] private float groundStopTime = 0.2f;
    [Tooltip("Seconds to reach full speed in the air.")]
    [SerializeField] private float airAccelTime = 0.3f;
    [Tooltip("Seconds to stop in the air after letting go. Kept long so jumps carry their momentum.")]
    [SerializeField] private float airStopTime = 0.5f;
    [Tooltip("How fast the direction of travel can curve towards the stick on the ground (degrees/s). Makes turns arc instead of snapping.")]
    [SerializeField] private float groundTurnSpeed = 720f;
    [Tooltip("How fast the direction of travel can curve towards the stick in the air (degrees/s).")]
    [SerializeField] private float airTurnSpeed = 360f;
    [Tooltip("Turns sharper than this many degrees brake and pivot on the spot instead of arcing round.")]
    [SerializeField] private float pivotAngle = 120f;
    [Tooltip("Slowest the body turns to face where it's going (degrees/s). Big turns go faster than this, eased by rotationSpeed.")]
    [SerializeField] private float facingTurnSpeed = 900f;
    [Tooltip("How quickly a push from an ability (going faster than max speed) wears off (units/s squared). Kept low so knockbacks still carry.")]
    [SerializeField] private float overspeedDeceleration = 20f;
    [Tooltip("Acceleration and braking while standing on a slippery surface like ice (units/s squared).")]
    [SerializeField] private float slipperyTraction = 15f;

    private float lastSlipperyTime = float.NegativeInfinity; // Last physics step this character was on a slippery surface
    private float lastWalkingTime = float.NegativeInfinity; // Last physics step the character looked like it was walking
    private Coroutine buffCoroutine; // Reference to the currently active buff coroutine

    private PlayerInput playerInput; // Input of the player for local multiplayer functionality
    private bool networkedJumpHeld; // If the player is holding jump, set by the input RPC for online multiplayer
    private bool waitForJumpRelease; // Set when a local match resumes, until jump is let go of
    private bool inputInverted; // If this player's online movement input is flipped
    private Rigidbody rb; // Rigid body of the character
    public bool grounded = false; // If the character is touching the ground

    private bool canJump = true; // christofort: defaulted to false, ability scripts must set this to true
    private bool canMove = true; // christofort: defaulted to false, ability scripts must set this to true
    private ParticleSystem dustParticles; // Reference to particle system for ground dust
    private Vector2 movementInput; // Input from networked object

    [HideInInspector] public bool overrideRotation = false; // Allow other scripts to override rotation
    [HideInInspector] public Quaternion targetRotation; // Target rotation when overridden

    [Header("Net Boundary")]
    [Tooltip("Prevents this character from crossing the center net.")]
    [SerializeField] private bool enforceNetBoundary = false;

    [Tooltip("X position of the center of the net.")]
    [SerializeField] private float netXPosition = 0f;

    [Tooltip("Extra space kept between the character collider and the net.")]
    [SerializeField] private float netBuffer = 0.05f;

    // Which side of the net this character started on.
    // -1 = left side, +1 = right side.
    private float netSide;

    // The stats this bird spawned with, so they can be put back at the start of each point
    private float baseMaxGroundSpeed;
    private float baseMaxAirSpeed;
    private float baseJumpForce;

    void Awake()
    {
        baseMaxGroundSpeed = maxGroundSpeed;
        baseMaxAirSpeed = maxAirSpeed;
        baseJumpForce = jumpForce;
    }

    // Abilities put back the speeds they change when they wear off, but when two overlap (a buff ending during a stun,
    // or a bird turned into a chicken mid-boost) one can put back the wrong value and leave the bird stuck that way.
    public void ResetStats()
    {
        statModifiers.Clear();
        ApplyStatModifiers();
    }

    // Stat changes from abilities (see BirdStats). The stats are always worked out from the ones the bird spawned with.
    private readonly StatModifierStack statModifiers = new StatModifierStack();

    // The bird's own stats, from its BirdData when it spawns (see BirdData.ApplyTo)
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
    IEnumerator Start()
    {
        // Get the Rigidbody of the character
        rb = GetComponent<Rigidbody>();
        dustParticles = GetComponent<ParticleSystem>();

        // The prefabs only freeze X and Z rotation, so a ball or another bird clipping the capsule off-centre sets it
        // spinning on Y. Angular drag is tiny, so that spin lasts for ages and keeps twisting the bird away from where
        // it's facing, which is what made birds walk sideways. Facing is handled entirely by this script anyway.
        rb.constraints |= RigidbodyConstraints.FreezeRotationY;
        rb.angularVelocity = Vector3.zero;

        // Start facing the way the prefab spawned (otherwise this is an all-zero quaternion until the first input)
        targetRotation = transform.rotation;

        yield return new WaitUntil(() => GameManager.Instance != null);
        if (GameManager.Instance.isLocal) playerInput = GetComponent<PlayerInput>();

        // Error handling
        if (GameManager.Instance.isLocal && playerInput == null)
        {
            Debug.LogError("Could not find player input on a local multiplayer instance for " + transform.name);
        } 

        // grab animator if not assigned in inspector (mirrors AIBehavior logic)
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

        // Determine which side of the net this character belongs to. (Always, since every bird gets the basic guard)
        netSide = Mathf.Sign(transform.position.x);

        // Safety fallback if the character starts directly on the net.
        if (Mathf.Approximately(netSide, 0f))
        {
            netSide = 1f;
        }
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        // Network: wait until the start stuff has happened
        if (GameManager.Instance == null) return;

        Move();

        if (waitForJumpRelease && !RawJumpHeld) waitForJumpRelease = false;

        // Check if jump is being held, from this machine's input or from the input RPC
        if (JumpHeld)
            Jump();
    }

    /// <summary>
    /// Prevents the character from crossing the center net.
    /// Uses the character's collider bounds so the entire body stays
    /// on its assigned side of the net.
    /// </summary>
    private void EnforceNetBoundary()
    {
        if (rb == null || netSide == 0f)
            return;

        // The end screen lines every bird up on one side
        if (GameManager.Instance == null || GameManager.Instance.gameState == GameManager.GameState.GameOver)
            return;

        Vector3 position = rb.position;
        Vector3 velocity = rb.linearVelocity;

        // Every bird is kept from getting its middle over the net, even without enforceNetBoundary. Fast dashes
        // (Hummingbird's is 30 units a second) could otherwise go straight through the net's collider in a single
        // physics step and leave the bird on the other team's court. enforceNetBoundary keeps the whole body back.
        float halfWidth = 0f;

        Collider col = enforceNetBoundary ? GetComponent<Collider>() : null;
        if (col != null)
        {
            halfWidth = col.bounds.extents.x;
        }

        // Keep the collider completely on its assigned side.
        float boundary = netXPosition + netSide * (halfWidth + netBuffer);

        bool crossedNet =
            (netSide < 0f && position.x > boundary) ||
            (netSide > 0f && position.x < boundary);

        if (!crossedNet)
            return;

        // Place the character directly against its boundary.
        position.x = boundary;

        // Stop only velocity that is pushing the character through the net.
        if (netSide < 0f && velocity.x > 0f)
        {
            velocity.x = 0f;
        }
        else if (netSide > 0f && velocity.x < 0f)
        {
            velocity.x = 0f;
        }

        rb.position = position;
        rb.linearVelocity = velocity;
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

    // christofort: encapsulated variables to control player movement from other scripts
    public void controlMovement(bool movementEnabled, bool jumpEnabled)
    {
        canJump = jumpEnabled;
        canMove = movementEnabled;
    }

    public void BuffStats(int increase, int time)
    {
        buffCoroutine = StartCoroutine(BuffTimer(increase, time));
    }

    public void CancelBuffs()
    {
        if (buffCoroutine != null)
        {
            StopCoroutine(buffCoroutine);
            buffCoroutine = null;
        }

        RemoveStatModifier(buffStatsKey);
    }

    private readonly object buffStatsKey = new object();

    public IEnumerator BuffTimer(int increase, int time)
    {
        BuffsDebuffs.Instance.ApplyEffect(
            BuffsDebuffs.EffectType.Buff,
            gameObject,
            5f,
            true
        );

        SetStatModifier(buffStatsKey, StatModifier.Speed(increase));

        yield return new WaitForSeconds(time);

        RemoveStatModifier(buffStatsKey);
    }

    /// <summary>
    /// Moves the player depending on the input from the networked object.
    /// </summary>
    public void Move()
    {
        if (!NetworkSession.HasAuthority) return;

        // Get the input for local if necessary
        if (GameManager.Instance.isLocal && playerInput != null)
        {
            movementInput = playerInput.actions["Move"].ReadValue<Vector2>();
            if (inputInverted) movementInput = -movementInput; // Macaw's Flip Flap
        }

        Vector2 input = Vector2.ClampMagnitude(movementInput, 1f);
        bool hasInput = input.sqrMagnitude > 0.01f; // past a 0.1 stick deadzone
        bool slippery = Time.fixedTime - lastSlipperyTime < 0.1f;
        bool overspeed = false;

        // christofort: added check for canMove to be true (abilities like dashes take over the velocity while it's false)
        if (canMove)
        {
            Vector2 currentVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z);
            float currentSpeed = currentVelocity.magnitude;
            float maxSpeed = grounded ? maxGroundSpeed : maxAirSpeed;
            Vector2 targetVelocity = input * maxSpeed;

            // Rates come from the bird's normal top speed, so a stun that drops max speed to 0 still stops it quickly
            float baseSpeed = Mathf.Max(grounded ? baseMaxGroundSpeed : baseMaxAirSpeed, maxSpeed, 1f);
            float accelRate = baseSpeed / Mathf.Max(grounded ? groundAccelTime : airAccelTime, 0.01f);
            float stopRate = baseSpeed / Mathf.Max(grounded ? groundStopTime : airStopTime, 0.01f);
            float turnRate = (grounded ? groundTurnSpeed : airTurnSpeed) * Mathf.Deg2Rad;
            overspeed = currentSpeed > Mathf.Max(maxSpeed, baseSpeed) + 0.5f;

            Vector2 newVelocity;
            if (slippery)
            {
                // On ice, keep the slide
                newVelocity = Vector2.MoveTowards(currentVelocity, targetVelocity, slipperyTraction * Time.fixedDeltaTime);
            }
            else if (overspeed)
            {
                // Knocked back or boosted by an ability, let it carry for a bit
                newVelocity = Vector2.MoveTowards(currentVelocity, targetVelocity, overspeedDeceleration * Time.fixedDeltaTime);
            }
            else if (!hasInput || currentSpeed < 0.15f * baseSpeed
                || Vector2.Angle(currentVelocity, targetVelocity) > pivotAngle)
            {
                // Starting from a stand, letting go, or turning right around: head straight for the new velocity.
                // Turning around brakes through zero rather than looping, so quick back-and-forth stays snappy.
                float rate = targetVelocity.sqrMagnitude > currentVelocity.sqrMagnitude ? accelRate : stopRate;
                newVelocity = Vector2.MoveTowards(currentVelocity, targetVelocity, rate * Time.fixedDeltaTime);
            }
            else
            {
                // Already moving and changing direction: curve the velocity round instead of cutting across the
                // corner. Turns become a quick arc the body can follow, rather than an instant change of direction.
                float rate = targetVelocity.sqrMagnitude > currentVelocity.sqrMagnitude ? accelRate : stopRate;
                Vector3 curved = Vector3.RotateTowards(
                    new Vector3(currentVelocity.x, 0f, currentVelocity.y),
                    new Vector3(targetVelocity.x, 0f, targetVelocity.y),
                    turnRate * Time.fixedDeltaTime,
                    rate * Time.fixedDeltaTime);
                newVelocity = new Vector2(curved.x, curved.z);
            }

            rb.linearVelocity = new Vector3(newVelocity.x, rb.linearVelocity.y, newVelocity.y);
        }

        // Pick the way to face (unless overridden by another script)
        if (canMove && !overrideRotation && hasInput)
        {
            Vector2 planarVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z);
            bool movingWithInput = !slippery && !overspeed && planarVelocity.magnitude > 0.5f;
            Vector2? faceDirection = input;

            if (movingWithInput && Vector2.Dot(planarVelocity, input) > 0f)
            {
                // Face where the bird is actually going, so the body always lines up with its feet. Facing the stick
                // made the body snap round while the bird was still travelling the old way.
                faceDirection = planarVelocity;
            }
            else if (movingWithInput && input.magnitude < 0.5f)
            {
                // A small push against the way we're going is the stick springing back to the middle after letting
                // go, not a real turn. Facing it left the bird pointing sideways or backwards as it stopped.
                faceDirection = null;
            }

            if (faceDirection.HasValue)
            {
                Quaternion baseRotation = Quaternion.LookRotation(new Vector3(faceDirection.Value.x, 0f, faceDirection.Value.y));

                if (rotationOffsetEuler != Vector3.zero)
                {
                    baseRotation *= Quaternion.Euler(rotationOffsetEuler);
                }

                targetRotation = baseRotation;
            }
        }

        // Apply rotation (either from movement or override)
        if (overrideRotation)
        {
            if (Vector3.Distance(transform.eulerAngles, targetRotation.eulerAngles) > 0.1f)
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);
        }
        else
        {
            // Eased like before (big turns start fast and settle), but never slower than facingTurnSpeed, so the
            // body keeps up with the velocity curving round and doesn't lag behind sideways
            float angle = Quaternion.Angle(transform.rotation, targetRotation);
            float step = Mathf.Max(facingTurnSpeed * Time.fixedDeltaTime, angle * rotationSpeed * Time.fixedDeltaTime);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, step);
        }

        // update walking flag for animator. Holding the stick counts as walking, and it takes a moment of standing
        // still to stop, so turning around (which passes through zero speed) doesn't flick the legs to idle. Those
        // flickers kicked off the idle blend, and the bird would skate along in its idle pose until it finished.
        float planarSpeed = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        if (planarSpeed > 0.2f || (canMove && hasInput))
            lastWalkingTime = Time.fixedTime;
        isWalking = Time.fixedTime - lastWalkingTime < 0.08f;
        if (animator != null)
        {
            animator.SetBool("isWalking", isWalking);
            BirdAnimation.SetWalkSpeed(animator, planarSpeed, walkAnimationSpeed);
        }

        // Make sure the character cannot cross the net.
        // This runs even when normal movement is disabled,
        // so abilities such as Hummingbird's dash are also contained.
        EnforceNetBoundary();

        // Debug.Log($"[SERVER] Movement applied on Object {NetworkObjectId}: {transform.position}");
    }

    public void Jump()
    {
        // If character touching ground and not disabled from jumping, character jumps
        // The actual check for pressing jump button is not handled in PlayerNetworkController
        if (canJump && grounded)
        {
            float jumpAmount = 5 + 0.3f * jumpForce;
            // Assign Y velocity directly rather than += - prevents leftover fall velocity
            // (which isn't always fully zeroed by the physics solver on landing) from
            // stacking with the jump impulse and producing inconsistent jump heights
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpAmount, rb.linearVelocity.z);
            grounded = false;
        }
    }

    // Whether jump is being held. Abilities should use this instead of reading PlayerInput,
    // since online input arrives through PlayerNetworkController.
    public bool JumpHeld => !waitForJumpRelease && RawJumpHeld;

    private bool RawJumpHeld => GameManager.Instance.isLocal
        ? playerInput != null && playerInput.actions["Jump"].IsPressed()
        : networkedJumpHeld;

    // For when the game resumes from the pause menu. The press of A or Space that picked Resume would otherwise also
    // make the bird jump, so jump is ignored until it's let go of.
    public void WaitForJumpRelease() => waitForJumpRelease = true;

    // Setter for holding jump from the PlayerNetworkController component.
    public void SetJumpHeld(bool held)
    {
        networkedJumpHeld = held;
    }

    // Called every physics step by slippery surfaces (see Slipping), so the character keeps sliding on them.
    public void MarkSlippery()
    {
        lastSlipperyTime = Time.fixedTime;
    }

    // Flips this player's online movement input (Macaw's Flip Flap).
    public void SetInputInverted(bool inverted)
    {
        if (inputInverted != inverted) movementInput = -movementInput;
        inputInverted = inverted;
    }

    /// <summary>
    /// Setter for the input from the PlayerNetworkController component.
    /// </summary>
    /// <param name="input">2D input movement vector.</param>
    public void SetInput(Vector2 input)
    {
        movementInput = inputInverted ? -input : input;
        // Debug.Log($"Updated input for Player{NetworkObjectId}: {networkedInput}");
    }
}