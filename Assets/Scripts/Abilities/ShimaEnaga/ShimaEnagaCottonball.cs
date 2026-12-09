using System.Collections;
using UnityEngine;

/// <summary>
/// Handles the physical behavior of a Shima Enaga cottonball.
///
/// The Rigidbody remains disabled while the cottonball is being thrown.
/// Once it reaches the opponent's side, the Rigidbody is enabled and
/// the cottonball becomes a physical bounce obstacle.
/// </summary>
public class ShimaEnagaCottonball : MonoBehaviour
{
    [Header("Bounce")]
    [Tooltip("Upward speed for a bird that lands on top of the cottonball")]
    [SerializeField] private float bounceForce = 7f;
    [Tooltip("How much faster than its top speed a bird that runs into the side gets pushed away. Has to be over its top speed or its own movement cancels the push straight away.")]
    [SerializeField] private float sideBounceSpeed = 8f;
    [Tooltip("Small hop on a side bounce, so the bird slides off instead of dragging along the floor")]
    [SerializeField] private float sideBounceHop = 2f;

    [Header("Squash & Stretch")]
    [SerializeField] private float squashAmount = 0.75f;
    [SerializeField] private float stretchAmount = 1.25f;
    [SerializeField] private float squashDuration = 0.12f;

    [Header("Sound")]
    [SerializeField] private SoundType touchSound = SoundType.DEFENSIVE;

    [Header("Destruction VFX")]
    [SerializeField] private GameObject poofVFXPrefab;
    [SerializeField] private float poofVFXLifetime = 2f;

    private ShimaEnagaOffensive owner;
    private GameObject spawnedCottonball;
    private Rigidbody rb;

    private float lifetime;
    private Vector3 landingPosition;

    private Vector3 originalScale;

    private bool hasLanded;
    private bool hasBeenTouched;

    // Tracks the in-progress squash/stretch animation so a rapid
    // re-touch doesn't start a second coroutine on top of it.
    private Coroutine squashStretchRoutine;

    public void Initialize(
        ShimaEnagaOffensive abilityOwner,
        GameObject spawnedObject,
        float lifetimeSeconds,
        Vector3 targetPosition
    )
    {
        owner = abilityOwner;
        spawnedCottonball = spawnedObject;
        lifetime = lifetimeSeconds;
        landingPosition = targetPosition;

        rb = GetComponent<Rigidbody>();

        if (rb == null)
            rb = gameObject.AddComponent<Rigidbody>();

        // Rigidbody is disabled during the throw.
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        rb.detectCollisions = false;

        originalScale = transform.localScale;

        hasLanded = false;
        hasBeenTouched = false;
    }

    public void Land()
    {
        if (hasLanded)
            return;

        hasLanded = true;

        transform.position = landingPosition;

        if (rb == null)
            return;

        // Keep the cottonball kinematic even after landing so it acts
        // as a fixed obstacle. Birds can still collide with it (and
        // get bounced via AddForce in BounceBird), but can't
        // shove it out of position.
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.detectCollisions = true;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // Snap it exactly onto its landing spot.
        rb.position = landingPosition;
        transform.position = landingPosition;

        StartCoroutine(LifetimeRoutine());
    }

    private IEnumerator LifetimeRoutine()
    {
        float elapsed = 0f;

        while (elapsed < lifetime)
        {
            if (!GameManager.PointInProgress())
            {
                DestroyCottonball();
                yield break;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        DestroyCottonball();
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!hasLanded)
            return;

        HandleTouch(collision.gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!hasLanded)
            return;

        HandleTouch(other.gameObject);
    }

    private void HandleTouch(GameObject touchedObject)
    {
        if (touchedObject == null)
            return;

        GameObject bird = FindBirdFromObject(touchedObject);

        if (bird == null)
            return;

        if (!IsEnemyBird(bird))
            return;

        // Prevent a single physics collision from triggering
        // the bounce repeatedly.
        if (hasBeenTouched)
            return;

        hasBeenTouched = true;

        AudioManager.PlayBirdSound(
            BirdType.SHIMAENAGA,
            touchSound,
            1.0f
        );

        Vector3 pushDirection = BounceBird(bird);

        // Stop any squash/stretch still in progress so back-to-back
        // touches don't leave two coroutines fighting over the
        // cottonball's scale.
        if (squashStretchRoutine != null)
        {
            StopCoroutine(squashStretchRoutine);
            squashStretchRoutine = null;
        }

        transform.localScale = originalScale;
        squashStretchRoutine = StartCoroutine(SquashAndStretch(pushDirection));

        // Allow another bird collision after the animation has
        // started. This means the cottonball remains usable.
        StartCoroutine(ResetTouchLock());
    }

    private GameObject FindBirdFromObject(GameObject objectHit)
    {
        // Match against the GameManager's four player slots instead of
        // requiring a specific component. This makes bird detection
        // work for both player-controlled birds (BallInteract) and
        // AI-controlled birds (AIBehavior), since both are registered
        // in these slots regardless of which script they carry.
        GameManager gameManager = GameManager.Instance;

        if (gameManager == null)
            return null;

        Transform current = objectHit.transform;

        while (current != null)
        {
            GameObject candidate = current.gameObject;

            if (candidate == gameManager.leftPlayer1 ||
                candidate == gameManager.leftPlayer2 ||
                candidate == gameManager.rightPlayer1 ||
                candidate == gameManager.rightPlayer2)
            {
                return candidate;
            }

            current = current.parent;
        }

        return null;
    }

    private bool IsEnemyBird(GameObject bird)
    {
        if (owner == null || bird == null)
            return false;

        GameManager gameManager = GameManager.Instance;

        bool ownerIsLeft =
            owner.gameObject == gameManager.leftPlayer1 ||
            owner.gameObject == gameManager.leftPlayer2;

        bool ownerIsRight =
            owner.gameObject == gameManager.rightPlayer1 ||
            owner.gameObject == gameManager.rightPlayer2;

        if (!ownerIsLeft && !ownerIsRight)
            return false;

        bool birdIsLeft =
            bird == gameManager.leftPlayer1 ||
            bird == gameManager.leftPlayer2;

        bool birdIsRight =
            bird == gameManager.rightPlayer1 ||
            bird == gameManager.rightPlayer2;

        if (ownerIsLeft)
            return birdIsRight;

        return birdIsLeft;
    }

    // Birds that land on top bounce up. Birds that run into the side get pushed away along the floor.
    // Returns the way the bird was pushed, for the squash.
    private Vector3 BounceBird(GameObject bird)
    {
        Rigidbody birdRb = bird.GetComponent<Rigidbody>();

        if (birdRb == null)
            return Vector3.up;

        if (LandedOnTop(bird, birdRb))
        {
            Vector3 velocity = birdRb.linearVelocity;
            birdRb.linearVelocity = new Vector3(velocity.x, bounceForce, velocity.z);
            return Vector3.up;
        }

        // Away from the cottonball. If the bird is right on top of its middle, back the way it came.
        Vector3 awayFromBall = bird.transform.position - transform.position;
        Vector2 away = new Vector2(awayFromBall.x, awayFromBall.z);
        Vector2 currentHorizontal = new Vector2(birdRb.linearVelocity.x, birdRb.linearVelocity.z);

        Vector2 horizontalDirection;
        if (away.sqrMagnitude > 0.01f) horizontalDirection = away.normalized;
        else if (currentHorizontal.sqrMagnitude > 0.01f) horizontalDirection = -currentHorizontal.normalized;
        else horizontalDirection = Random.insideUnitCircle.normalized;

        float pushSpeed = TopSpeed(bird) + sideBounceSpeed;
        birdRb.linearVelocity = new Vector3(
            horizontalDirection.x * pushSpeed,
            sideBounceHop,
            horizontalDirection.y * pushSpeed
        );

        return new Vector3(horizontalDirection.x, 0f, horizontalDirection.y);
    }

    // The bird is over the cottonball (not beside it), above its middle, and not going up. Heights alone aren't
    // enough, since some birds' bodies start above their feet, so they'd count as on top while standing next to it.
    private bool LandedOnTop(GameObject bird, Rigidbody birdRb)
    {
        Collider ownCollider = GetComponent<Collider>();
        Collider birdCollider = bird.GetComponent<Collider>();
        if (ownCollider == null || birdCollider == null)
            return false;

        Bounds own = ownCollider.bounds;
        Bounds body = birdCollider.bounds;
        Vector2 across = new Vector2(body.center.x - own.center.x, body.center.z - own.center.z);

        return across.magnitude < own.extents.x
            && body.min.y > own.center.y
            && birdRb.linearVelocity.y <= 0.5f;
    }

    private static float TopSpeed(GameObject bird)
    {
        if (bird.TryGetComponent(out CharacterMovement movement))
            return Mathf.Max(movement.maxGroundSpeed, movement.maxAirSpeed);

        if (bird.TryGetComponent(out AIBehavior ai))
            return Mathf.Max(ai.maxGroundSpeed, ai.maxAirSpeed);

        return 0f;
    }

    // Squashes along the way the bird was pushed: flat for a bird bouncing off the top, sideways for one
    // running into it
    private IEnumerator SquashAndStretch(Vector3 pushDirection)
    {
        transform.localScale = originalScale;

        Vector3 squashAxis;
        if (pushDirection.y > 0.5f) squashAxis = Vector3.up;
        else if (Mathf.Abs(pushDirection.x) >= Mathf.Abs(pushDirection.z)) squashAxis = Vector3.right;
        else squashAxis = Vector3.forward;

        Vector3 squashScale = ScaleAlong(squashAxis, squashAmount, stretchAmount);
        Vector3 stretchScale = ScaleAlong(squashAxis, stretchAmount, squashAmount);

        // Animate through each pose instead of snapping to it, so the
        // squash/stretch looks like motion.
        yield return LerpScale(originalScale, squashScale, squashDuration);
        yield return LerpScale(squashScale, stretchScale, squashDuration);
        yield return LerpScale(stretchScale, originalScale, squashDuration);

        squashStretchRoutine = null;
    }

    // The resting scale, times alongAxis on the axis and acrossAxis on the other two
    private Vector3 ScaleAlong(Vector3 axis, float alongAxis, float acrossAxis)
    {
        return new Vector3(
            originalScale.x * (axis.x > 0f ? alongAxis : acrossAxis),
            originalScale.y * (axis.y > 0f ? alongAxis : acrossAxis),
            originalScale.z * (axis.z > 0f ? alongAxis : acrossAxis)
        );
    }

    private IEnumerator LerpScale(Vector3 from, Vector3 to, float duration)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / duration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            transform.localScale = Vector3.LerpUnclamped(from, to, smoothT);

            yield return null;
        }

        transform.localScale = to;
    }

    private IEnumerator ResetTouchLock()
    {
        yield return new WaitForSeconds(0.15f);

        hasBeenTouched = false;
    }

    private void DestroyCottonball()
    {
        if (owner != null)
            owner.RemoveCottonball(gameObject);

        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        StopAllCoroutines();

        if (owner != null)
            owner.RemoveCottonball(gameObject);

        SpawnPoofVFX();
    }

    private void SpawnPoofVFX()
    {
        if (poofVFXPrefab == null)
            return;

        // Guard against instantiating during app quit/scene teardown.
        if (!Application.isPlaying)
            return;

        GameObject poof = NetworkFx.Instantiate(
            poofVFXPrefab,
            transform.position,
            Quaternion.identity
        );

        Destroy(poof, poofVFXLifetime);
    }
}