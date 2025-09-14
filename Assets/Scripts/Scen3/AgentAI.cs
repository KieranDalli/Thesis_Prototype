using UnityEngine;
using UnityEngine.AI;

public class AgentAI : MonoBehaviour
{
    public Transform[] waypoints;

    [Header("Arrival / Waypoint Settings")]
    [Tooltip("How close the agent needs to get to consider a waypoint reached (if the waypoint has no WaypointRadius component).")]
    public float arrivalRadius = 2f;
    [Tooltip("Draw arrival radii in the Scene view.")]
    public bool drawRadiiGizmos = true;

    [Header("Agent / Collision")]
    public float detectionRange = 10f;
    public float stopTime = 1.5f;
    public LayerMask obstacleMask;
    public string carTag = "Car";
    public string pedestrianTag = "Pedestrian";

    private NavMeshAgent agent;
    private int currentWaypointIndex = 0;
    private bool hasFinished = false;

    private float segmentStartTime;
    private float totalStartTime;
    private float totalTravelTime;

    private int carHits = 0;
    private int pedestrianHits = 0;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();

        // smoother pass-through so it doesn't try to hit each point dead-on
        agent.autoBraking = false;
        agent.stoppingDistance = Mathf.Max(0.0f, arrivalRadius); // helps it not insist on the exact point

        if (waypoints.Length > 0)
        {
            agent.SetDestination(waypoints[currentWaypointIndex].position);
            segmentStartTime = Time.time;
            totalStartTime = Time.time;
        }
    }

    void Update()
    {
        if (waypoints.Length == 0 || hasFinished) return;

        var target = waypoints[currentWaypointIndex];

        // Use straight-line distance to a configurable radius (or per-waypoint radius if present)
        float requiredRadius = GetRadiusFor(target);
        float sqrDist = (agent.transform.position - target.position).sqrMagnitude;

        if (sqrDist <= requiredRadius * requiredRadius)
        {

            GoToNextWaypoint();
            return;
        }

        // Make sure the agent is always heading to the current target (useful if something stopped/changed it)
        if (!agent.pathPending && agent.remainingDistance == Mathf.Infinity)
        {
            agent.SetDestination(target.position);
        }
    }

    void GoToNextWaypoint()
    {
        currentWaypointIndex++;

        if (currentWaypointIndex >= waypoints.Length)
        {
            if (!hasFinished)
            {
                agent.isStopped = true;
                totalTravelTime = Time.time - totalStartTime;
                Debug.Log($"Final destination reached. Total travel time: {totalTravelTime:F2} seconds.");
                Debug.Log($"Collisions - Cars: {carHits}, Pedestrians: {pedestrianHits}");
                hasFinished = true;
            }
        }
        else
        {
            agent.SetDestination(waypoints[currentWaypointIndex].position);
        }
    }

    float GetRadiusFor(Transform waypoint)
    {
        var wp = waypoint.GetComponent<WaypointRadius>();
        return wp != null ? Mathf.Max(0.01f, wp.radius) : Mathf.Max(0.01f, arrivalRadius);
    }

    void OnDrawGizmosSelected()
    {
        if (!drawRadiiGizmos || waypoints == null) return;

        Gizmos.color = new Color(0f, 1f, 0f, 0.25f);
        foreach (var w in waypoints)
        {
            if (w == null) continue;
            float r = arrivalRadius;
            var wp = w.GetComponent<WaypointRadius>();
            if (wp != null) r = wp.radius;

            Gizmos.DrawWireSphere(w.position, r);
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag(carTag))
        {
            carHits++;
            Debug.Log("Hit by a car! Total: " + carHits);
        }
        else if (collision.gameObject.CompareTag(pedestrianTag))
        {
            pedestrianHits++;
            Debug.Log("Hit by a pedestrian! Total: " + pedestrianHits);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag(pedestrianTag))
        {
            pedestrianHits++;
            Debug.Log("Hit by a pedestrian! Total: " + pedestrianHits);
        }
    }
}

/// <summary>
/// Optional helper: add this to any waypoint Transform to give it its own arrival radius.
/// </summary>
public class WaypointRadius : MonoBehaviour
{
    public float radius = 2f;
}
