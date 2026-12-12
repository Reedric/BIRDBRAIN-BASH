using UnityEngine;
public class CameraBallTrack : MonoBehaviour
{
    [Header("Training court")]
    [Tooltip("How much closer to the court the camera starts in the training court. It moves back once the bird cards come in.")]
    [SerializeField] private float trainingCloserBy = 1.5f;

    [Tooltip("How long the camera takes to move back, in seconds")]
    [SerializeField] private float trainingMoveBackSeconds = 2f;

    // The intro animation keeps writing the camera's position every frame, even after it's done playing,
    // which would overwrite the tracking. So wait for it to finish, then switch the Animator off.
    private Animator introAnimator;

    private bool movesForTraining;
    private Vector3 matchPosition;
    private float closeness; // 1 is all the way in, 0 is the match position

    void Awake()
    {
        introAnimator = GetComponent<Animator>();
    }

    void Start()
    {
        // No intro in the training court. Start at the end of it, a bit closer in.
        if (TrainingCourt.IsActive)
        {
            SkipIntro();
            movesForTraining = true;
            matchPosition = transform.position;
            closeness = 1f;
            transform.position = matchPosition + CloserOffset();
        }
    }

    private void SkipIntro()
    {
        if (introAnimator == null || !introAnimator.enabled || introAnimator.runtimeAnimatorController == null) return;

        AnimatorStateInfo state = introAnimator.GetCurrentAnimatorStateInfo(0);
        introAnimator.Play(state.fullPathHash, 0, 1f);
        introAnimator.Update(0f);
        introAnimator.enabled = false;
    }

    void Update()
    {
        if (introAnimator != null && introAnimator.enabled)
        {
            AnimatorStateInfo state = introAnimator.GetCurrentAnimatorStateInfo(0);
            if (introAnimator.IsInTransition(0) || state.normalizedTime < 1f)
                return;

            introAnimator.enabled = false;
        }

        if (BallManager.Instance == null)
            return;

        // The match ball is hidden during the drills, so stay centered
        float targetX = TrainingCourt.PracticeBallsInUse
            ? 0f
            : Mathf.Clamp(BallManager.Instance.gameObject.transform.position.x + BallManager.Instance.goingTo.x, -1f, 1f);

        Vector3 newPosition = transform.position;
        newPosition.x = targetX;
        newPosition = Vector3.Lerp(transform.position, newPosition, Time.deltaTime * 1f);

        if (movesForTraining)
        {
            // Back out once the countdown finishes, when the bird cards come in
            bool birdCardsShowing = GameManager.Instance != null && GameManager.IsCountdownComplete();
            float target = TrainingCourt.IsActive && !birdCardsShowing ? 1f : 0f;
            closeness = Mathf.MoveTowards(closeness, target, Time.deltaTime / Mathf.Max(trainingMoveBackSeconds, 0.01f));

            Vector3 offset = CloserOffset();
            newPosition.y = matchPosition.y + offset.y;
            newPosition.z = matchPosition.z + offset.z;
        }

        transform.position = newPosition;
    }

    private Vector3 CloserOffset()
    {
        return transform.forward * (trainingCloserBy * Mathf.SmoothStep(0f, 1f, closeness));
    }
}
