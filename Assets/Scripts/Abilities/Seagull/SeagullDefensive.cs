using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BallInteract))]
public class SeagullDefensive : BirdAbility
{
    [Header("Mine Mine Mine Ability")]
    public float dashSpeed = 100f; //how fast the dash is
    public float shoveForce = 18f; //how much the seagull pushes others out of the way
    public float shoveRadius = 1.5f; //radius to shove objects around
    private Rigidbody rb;
    private BallInteract ballInteraction;
    private RigidbodyConstraints constraintsBeforeDash;
    private bool isDashing;
    private CharacterMovement characterMovement;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        rb = GetComponent<Rigidbody>();
        ballInteraction = GetComponent<BallInteract>();
        characterMovement = GetComponent<CharacterMovement>();
    }

    private bool CanDashToBall()
    {
        if (ballInteraction == null || BallManager.Instance == null || !GameManager.PointInProgress())
            return false;

        Vector3 ballPosition = BallManager.Instance.transform.position;
        bool ballIsOnOwnSide = (ballPosition.x < 0f) == ballInteraction.onLeft;
        return ballIsOnOwnSide && ballInteraction.CanHit();
    }
    
    private IEnumerator DashToBall()
    {
        // Play defensive sound
        AudioManager.PlayBirdSound(BirdType.SEAGULL, SoundType.DEFENSIVE, 1.0f);

        // Trigger defensive ability animation if animator exists
        var myBallInteract = GetComponent<BallInteract>();
        if (myBallInteract.animator != null)
            myBallInteract.animator.SetTriggerSynced("DefensiveAbility");

        // The height the seagull stands at. This was a fixed 0.5, which isn't where the seagull stands, so it got
        // pinned into or above the court for the dash and popped back when it ended.
        float fixedY = GetStandingHeight();

        //Freeze Y so the dash stays level
        if (!isDashing) constraintsBeforeDash = rb.constraints;
        isDashing = true;
        rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;

        // The dash moves the seagull itself. Left on, normal movement kept pushing it around at the same time and
        // turned it to face the stick, so it slid along sideways or backwards
        if (characterMovement != null)
        {
            characterMovement.controlMovement(false, false);
            characterMovement.overrideRotation = true;
        }
        rb.linearVelocity = Vector3.zero;

        // Save current game state to check if it touched the ground or if teammate got it
        GameManager.GameState dashState = GameManager.Instance.gameState;

        //Always Dash to Ball until break
        while (true)
        {
            if (!CanDashToBall())
                break;

            // Chase the ball's current position rather than its destination.
            Vector3 landingPos = BallManager.Instance.transform.position;
            landingPos.y = fixedY;

            //Direction toward the ball
            Vector3 direction = (landingPos - transform.position).normalized;
            FaceDirection(direction);

            //Step distance based on dashSpeed and deltaTime
            float step = dashSpeed * Time.deltaTime;

            //Distance to target
            float distance = Vector3.Distance(transform.position, landingPos);

            //Once we reached the ball
            Debug.Log(distance - step);
            if (distance <= step)
            {
                //Snap to landing position with a slight offset for realistic contact
                float offset = 0.1f;
                rb.MovePosition(landingPos - direction * offset);
                break; //reached the ball
            }
            // If the game state changed, stop dashing
            else if (dashState != GameManager.Instance.gameState)
            {
                break;
            }
            else
            {
                rb.MovePosition(transform.position + direction * step);
            }

            //Push nearby objects
            ShoveNearbyObjects();

            yield return null;
        }

        // If the game state did not change, then successfully dashed to ball
        if (dashState == GameManager.Instance.gameState && CanDashToBall())
        {
            // Ensure Seagull is exactly on the ball's current position.
            Vector3 ballPosition = BallManager.Instance.transform.position;
            rb.MovePosition(new Vector3(ballPosition.x, fixedY, ballPosition.z));

            while (Vector3.Distance(BallManager.Instance.transform.position, transform.position) > myBallInteract.interactionRadius && dashState == GameManager.Instance.gameState)
            {
                if (!CanDashToBall())
                    break;
                yield return null;
            }

            if (dashState == GameManager.Instance.gameState
                && CanDashToBall()
                && Vector3.Distance(BallManager.Instance.transform.position, transform.position) <= myBallInteract.interactionRadius)
            {
                if (GameManager.Instance.gameState == GameManager.GameState.Bumped) myBallInteract.SetBall();
                else myBallInteract.BumpBall();

                int playerID = GetComponent<BallInteract>().playerID;
                HUDManager.Instance.TriggerDefensiveCooldown(playerID, _cooldownTime);
            }
        }

        //Unfreeze Y movments
        EndDash();
    }

    // Puts back whatever constraints the seagull had before the dash, and hands movement back to the player
    private void EndDash()
    {
        if (!isDashing) return;
        isDashing = false;

        if (rb != null) rb.constraints = constraintsBeforeDash;

        if (characterMovement != null)
        {
            characterMovement.overrideRotation = false;
            characterMovement.controlMovement(true, true);
        }
    }

    private void FaceDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (characterMovement == null || direction.sqrMagnitude < 0.0001f) return;

        Quaternion facing = Quaternion.LookRotation(direction);
        if (characterMovement.rotationOffsetEuler != Vector3.zero)
            facing *= Quaternion.Euler(characterMovement.rotationOffsetEuler);
        characterMovement.targetRotation = facing;
    }

    // Where the seagull's root sits when it's standing on the court
    private float GetStandingHeight()
    {
        Collider body = GetComponent<Collider>();
        float rootAboveFeet = body != null ? transform.position.y - body.bounds.min.y : 0f;

        // Layer 6 is the court
        if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 50f, 1 << 6, QueryTriggerInteraction.Ignore))
            return hit.point.y + rootAboveFeet;

        return transform.position.y;
    }

    // If the dash is cut short (e.g. Phoenix turns the seagull into a chicken), the coroutine never gets to unfreeze
    // its height, which would leave it unable to jump or fall for the rest of the match
    private void OnDisable()
    {
        EndDash();
    }

    private void ShoveNearbyObjects()
    {
        Collider[] hits = Physics.OverlapSphere(transform.position, shoveRadius);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i];

            // Won't shove itself, or the ball it's dashing to
            if (hit.gameObject != gameObject && hit.GetComponentInParent<BallManager>() == null)
            {
                Rigidbody otherRb = hit.GetComponent<Rigidbody>();
                //pushes shoveable objects only (things with rigidbodies)
                if (otherRb != null && !otherRb.isKinematic)
                {
                    //gets the direction
                    Vector3 pushDirection = hit.transform.position - transform.position;
                    pushDirection.y = 0; // ignore vertical
                    pushDirection.Normalize();

                    otherRb.AddForce(pushDirection * shoveForce * 0.1f, ForceMode.VelocityChange);
                }
            }
        }
    }

    override protected bool Activate()
    {
        if (!CanDashToBall())
            return false;

        StartCoroutine(DashToBall());
        return true;
    }
}
