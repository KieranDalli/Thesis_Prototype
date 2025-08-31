using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class CityCarAgent : Agent
{
    [Header("Route")]
    public List<Transform> waypoints = new List<Transform>();
    public float waypointRadius = 2.5f; // used only if not using trigger waypoints

    [Header("Waypoints (Trigger Mode)")]
    [Tooltip("If true, uses trigger colliders tagged with waypointTag to detect reaching a waypoint.")]
    public bool useTriggerWaypoints = true;
    [Tooltip("Tag applied to waypoint trigger objects (must match transforms in 'waypoints').")]
    public string waypointTag = "Node";

    [Header("Movement (steer only)")]
    public float moveSpeed = 7f;          // m/s (constant forward)
    public float turnSpeedDeg = 200f;     // deg/sec
    public bool usePhysics = true;        // dynamic rigidbody movement
    private Rigidbody rb;

    [Header("Rewards")]
    public float stepPenalty = -0.0005f;
    public float reachBonus = +0.5f;
    public float finishBonus = +2.0f;
    public float collisionPenalty = -1.0f;
    public float wallTouchPenaltyPerStep = -0.001f;
    public float progressScale = 0.05f;
    public float angleAlignScale = 0.001f;

    [Header("Start")]
    public bool deterministicStart = true;
    public Transform fallbackSpawn;

    [Header("Debug")]
    [Tooltip("End the episode as soon as the agent reaches the first target waypoint (waypoints[1]).")]
    public bool endEpisodeOnFirstWaypoint = true;

    // internals
    private int wpIndex;          // current target waypoint index
    private float prevDist;
    private float lastSteer;

    private static int _epCount = 0;

    [SerializeField] private int noProgressLimit = 240; // ~4s @ 60Hz
    [SerializeField] private float progressEps = 0.05f; // 5 cm
    private float bestDist; private int noProg;
    public override void Initialize()
    {
        if (waypoints == null || waypoints.Count < 2)
            Debug.LogError($"[{name}] Need at least 2 waypoints.");

        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = false; // dynamic
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
    }

    public override void OnEpisodeBegin()
    {
        // Spawn at waypoint[0], face waypoint[1], target waypoint[1]
        Vector3 pos, fwd;
        if (deterministicStart && waypoints.Count >= 2)
        {
            pos = waypoints[0].position;
            fwd = waypoints[1].position - waypoints[0].position; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
            wpIndex = 1;
        }
        else if (fallbackSpawn)
        {
            pos = fallbackSpawn.position;
            fwd = fallbackSpawn.forward;
            wpIndex = Mathf.Min(1, Mathf.Max(0, waypoints.Count - 1));
        }
        else
        {
            pos = waypoints[0].position;
            fwd = transform.forward;
            wpIndex = Mathf.Min(1, Mathf.Max(0, waypoints.Count - 1));
        }

        // reset physics state (Unity 6: linearVelocity)
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.position = pos;
        rb.rotation = Quaternion.LookRotation(new Vector3(fwd.x, 0f, fwd.z), Vector3.up);

        prevDist = DistanceToCurrentWP();
        lastSteer = 0f;

        bestDist = prevDist = DistanceToCurrentWP();
        noProg = 0;
    }

    // ---- Observations (4 floats) ----
    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 toWP = waypoints[wpIndex].position - transform.position; toWP.y = 0f;

        Vector3 dirLocal = transform.InverseTransformDirection(toWP.normalized);
        sensor.AddObservation(dirLocal.x);
        sensor.AddObservation(dirLocal.z);

        float signedAngle = Vector3.SignedAngle(transform.forward, toWP, Vector3.up);
        sensor.AddObservation(Mathf.Clamp(signedAngle / 180f, -1f, 1f));

        float distNorm = Mathf.Clamp01(toWP.magnitude / 30f);
        sensor.AddObservation(distNorm);

        // RayPerceptionSensor3D adds its own observations automatically (Use Child Sensors ✓).
    }

    // ---- Actions: store steer + give rewards once per decision ----
    public override void OnActionReceived(ActionBuffers actions)
    {
        lastSteer = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);

        // progress & shaping
        float dist = DistanceToCurrentWP();
        AddReward((prevDist - dist) * progressScale);

        Vector3 toWP = waypoints[wpIndex].position - transform.position; toWP.y = 0f;
        float align01 = 0.5f * (Vector3.Dot(transform.forward, toWP.normalized) + 1f);
        AddReward(align01 * angleAlignScale);

        AddReward(stepPenalty);

        prevDist = dist;

        // Distance-based fallback if not using triggers
        if (!useTriggerWaypoints && dist <= waypointRadius)
        {
            HandleReachedCurrentWaypoint();
        }

        if (dist < bestDist - progressEps) { bestDist = dist; noProg = 0; }
        else if (++noProg > noProgressLimit) { AddReward(-0.1f); EndAndReport("no_progress"); return; }
    }

    // ---- Physics step: rotate + drive forward ----
    private void FixedUpdate()
    {
        // turn
        float yaw = lastSteer * turnSpeedDeg * Time.fixedDeltaTime;
        Quaternion dRot = Quaternion.Euler(0f, yaw, 0f);
        rb.MoveRotation(rb.rotation * dRot);

        // constant forward speed (dynamic RB) — Unity 6 uses linearVelocity
        rb.linearVelocity = transform.forward * moveSpeed;
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var a = actionsOut.ContinuousActions;
        a[0] = Input.GetAxisRaw("Horizontal");
    }

    private void EndAndReport(string reason, float extraReward = 0f)
    {
        if (extraReward != 0f) AddReward(extraReward);
        Academy.Instance.StatsRecorder.Add("debug/ended_episodes", 1);
        Academy.Instance.StatsRecorder.Add($"debug/end_by/{reason}", 1);
        Debug.Log($"[CityCar] EndEpisode #{++_epCount} reason={reason}, cumR={GetCumulativeReward():F3}");
        EndEpisode();
    }

    // ---- Collisions / Triggers ----
    private void OnCollisionEnter(Collision other)
    {
        if (other.collider.CompareTag("Car") || other.collider.CompareTag("Pedestrian") ||
            other.collider.CompareTag("Obstacle"))
        {
            AddReward(collisionPenalty);
            EndAndReport("collision");
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        // Waypoint trigger mode
        if (useTriggerWaypoints && other.CompareTag(waypointTag))
        {
            // Only accept the trigger if it's the current target
            if (wpIndex < waypoints.Count && other.transform == waypoints[wpIndex])
            {
                HandleReachedCurrentWaypoint();
                return;
            }
        }

        // Wall trigger
        if (other.CompareTag("Wall"))
        {
            AddReward(collisionPenalty);
            EndAndReport("wall");
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("Wall"))
        {
            AddReward(wallTouchPenaltyPerStep);
        }
    }

    // ---- Waypoint handling (shared by distance + trigger modes) ----
    private void HandleReachedCurrentWaypoint()
    {
        AddReward(reachBonus);

        if (endEpisodeOnFirstWaypoint && wpIndex == 1)
        {
            EndAndReport("hit_wp1");
            return;
        }

        wpIndex++;
        if (wpIndex >= waypoints.Count)
        {
            AddReward(finishBonus);
            EndAndReport("finish");
            return;
        }

        prevDist = DistanceToCurrentWP();
    }

    private float DistanceToCurrentWP()
    {
        Vector3 d = waypoints[Mathf.Clamp(wpIndex, 0, waypoints.Count - 1)].position - transform.position;
        d.y = 0f;
        return d.magnitude;
    }
}
