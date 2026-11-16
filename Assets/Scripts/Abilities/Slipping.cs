using UnityEngine;

public class Slipping : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
    // used to ensure that the player is slipping on the slippery surface and not just walking on it
    void OnTriggerStay(Collider other)
    {
        if (other.gameObject.tag == "Player" || other.gameObject.tag == "AI")
        {
            other.gameObject.GetComponent<Rigidbody>().AddForce(transform.forward * 10f, ForceMode.Acceleration);

            // Player movement brakes hard to stay snappy, so let it know to keep the slide going on the ice
            if (other.TryGetComponent(out CharacterMovement movement))
                movement.MarkSlippery();
        }
    }
}
