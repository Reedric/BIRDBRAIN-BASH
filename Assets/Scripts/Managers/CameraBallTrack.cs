using UnityEngine;
public class CameraBallTrack : MonoBehaviour
{
    // The intro animation keeps writing the camera's position every frame, even after it's done playing,
    // which would overwrite the tracking. So wait for it to finish, then switch the Animator off.
    private Animator introAnimator;

    void Awake()
    {
        introAnimator = GetComponent<Animator>();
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

        Vector3 newPosition = transform.position;
        newPosition.x = Mathf.Clamp(BallManager.Instance.gameObject.transform.position.x + BallManager.Instance.goingTo.x, -1f, 1f);
        transform.position = Vector3.Lerp(transform.position, newPosition, Time.deltaTime * 1f);
    }
}
