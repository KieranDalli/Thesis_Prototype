using System.Collections.Generic;
using UnityEngine;

public class PedestrianAI : MonoBehaviour
{
    [Header("Movement")]
    public float minSpeed = 1.0f;
    public float maxSpeed = 2.0f;
    private float speed;

    public PedestrianWaypoint currentWaypoint;

    void Start()
    {
        // Assign random speed when spawned
        speed = Random.Range(minSpeed, maxSpeed);
    }

    void Update()
    {
        if (currentWaypoint == null) return;

        Vector3 target = currentWaypoint.transform.position;
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);

        // Rotate to face movement direction
        Vector3 direction = target - transform.position;
        if (direction != Vector3.zero)
            transform.forward = Vector3.Lerp(transform.forward, direction.normalized, Time.deltaTime * 5f);

        if (Vector3.Distance(transform.position, target) < 0.1f)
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
