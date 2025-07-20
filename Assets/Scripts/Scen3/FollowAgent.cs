using UnityEngine;

public class FollowAgent : MonoBehaviour
{
    public Transform target;            // The agent to follow
    public Vector3 offset = new Vector3(0f, 10f, -10f);  // Camera offset from the agent
    public float smoothSpeed = 0.125f;  // Damping for smooth movement
    public bool lookAtTarget = true;    // Whether to rotate the camera to look at the agent

    void LateUpdate()
    {
        if (target == null) return;

        Vector3 desiredPosition = target.position + offset;
        Vector3 smoothedPosition = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed);
        transform.position = smoothedPosition;

        if (lookAtTarget)
        {
            transform.LookAt(target);
        }
    }
}
