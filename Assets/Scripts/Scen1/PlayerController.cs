using UnityEngine;

public class PlayerController : MonoBehaviour
{
    public float speed = 5f; // Speed at which the player moves
    private Rigidbody rb; // Reference to the Rigidbody component

    void Start()
    {
        rb = GetComponent<Rigidbody>(); // Get the Rigidbody component attached to the player
    }

    void FixedUpdate()
    {
        // Get input from the horizontal and vertical axis (default is arrow keys and WASD)
        float moveHorizontal = Input.GetAxis("Horizontal");
        float moveVertical = Input.GetAxis("Vertical");

        // Calculate the movement direction
        Vector3 movement = new Vector3(moveHorizontal, 0.0f, moveVertical);

        // Apply the movement to the Rigidbody component
        rb.MovePosition(transform.position + movement * speed * Time.deltaTime);
    }
}
