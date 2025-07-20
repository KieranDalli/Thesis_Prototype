using UnityEngine;
using UnityEngine.AI;

public class AgentAI : MonoBehaviour
{
    public Transform[] waypoints;
    public float threshold = 0.5f;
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

        if (waypoints.Length > 0)
        {
            agent.SetDestination(waypoints[currentWaypointIndex].position);
            segmentStartTime = Time.time;
            totalStartTime = Time.time;
        }
    }

    void Update()
    {
        if (waypoints.Length == 0) return;

        if (!agent.pathPending && agent.remainingDistance < threshold)
        {
            float segmentTime = Time.time - segmentStartTime;
            Debug.Log($"Segment {currentWaypointIndex} -> {((currentWaypointIndex + 1) % waypoints.Length)} took {segmentTime:F2} seconds.");
            segmentStartTime = Time.time;

            GoToNextWaypoint();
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
