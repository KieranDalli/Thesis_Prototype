using System.Collections.Generic;
using UnityEngine;

public class PedestrianAI : MonoBehaviour
{
    [Header("Movement")]
    public float minSpeed = 1.0f;
    public float maxSpeed = 2.0f;
    private float arriveSqrdThreshold;
    private float speed;
    [SerializeField] float turnSpeed = 5f;
    [SerializeField] float arriveThreshold = 0.1f;

    public PedestrianWaypoint currentWaypoint;

    Rigidbody rb;
    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    void Start()
    {
        arriveSqrdThreshold = arriveThreshold * arriveThreshold;
        // Assign random speed when spawned
        speed = Random.Range(minSpeed, maxSpeed);
    }

    void FixedUpdate()
    {
        
        if (currentWaypoint == null) return;

        Vector3 pos = rb.position;
        Vector3 target = currentWaypoint.transform.position;

        // Planar direction (ignore height)
        Vector3 toTarget = new Vector3(target.x - pos.x, 0f, target.z - pos.z);

        // Move with Rigidbody (keep current Y)
        Vector3 flatTarget = new Vector3(target.x, pos.y, target.z);
        Vector3 nextPos = Vector3.MoveTowards(pos, flatTarget, speed * Time.fixedDeltaTime);
        rb.MovePosition(nextPos);

        // Rotate toward movement direction with Rigidbody
        if (toTarget.sqrMagnitude > 1e-6f)
        {
            Quaternion desiredRot = Quaternion.LookRotation(toTarget, Vector3.up);
            Quaternion newRot = Quaternion.Slerp(rb.rotation, desiredRot, turnSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(newRot);
        }

        // Arrival check using planar distance
        if (toTarget.sqrMagnitude <= arriveSqrdThreshold)
        {
            MoveToNextWaypoint();
        }
    }
    private PedestrianWaypoint previousWaypoint = null;

    void MoveToNextWaypoint()
    {
        if (currentWaypoint.nextWaypoints.Count == 0) return;

        // 20% chance to go back where we came from
        bool goBack = previousWaypoint != null && Random.value < 0.2f;

        PedestrianWaypoint next;

        if (goBack)
        {
            next = previousWaypoint;
        }
        else
        {
            // Pick a random next waypoint (but not the previous if possible to avoid ping-ponging)
            List<PedestrianWaypoint> options = new List<PedestrianWaypoint>(currentWaypoint.nextWaypoints);
            if (options.Count > 1 && previousWaypoint != null)
            {
                options.Remove(previousWaypoint);
            }

            next = options[Random.Range(0, options.Count)];
        }

        previousWaypoint = currentWaypoint;
        currentWaypoint = next;
    }


}
