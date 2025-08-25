using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class ForestAgent : Agent
{
    [Header("Scene")]
    [SerializeField] private Transform goal;                  // Tag your goal "Goal"
    [SerializeField] private ObjectSpawner spawner;           // optional

    [Header("Center Spawn")]
    [SerializeField] private Transform centerSpawn;           // <- drag an Empty here (arena center)
    [SerializeField] private float spawnJitterRadius = 0.20f; // tiny offset so agents don’t overlap
    [SerializeField] private bool faceGoalOnReset = true;     // face goal at episode start

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 3.5f;          // constant forward m/s
    [SerializeField] private float turnSpeedDeg = 220f;       // yaw degrees/sec
    [SerializeField] private bool usePhysics = true;

    [Header("Goal-Only Ray Sensor (runtime)")]
    [SerializeField] private float goalRayLength = 25f;
    [SerializeField] private int goalRaysPerDirection = 3;    // total rays = 2*RPD + 1
    [SerializeField] private float goalRayMaxDegrees = 55f;
    [SerializeField] private float goalRaySphereRadius = 0.05f;

    [Tooltip("If on, forces ALL RayPerceptionSensorComponent3D on this agent to hit Default layer only.")]
    [SerializeField] private bool forceDefaultMaskOnAllRaySensors = true;

    [Header("Episode/Rewards")]
    [SerializeField] private int maxStepsForPenalty = 2000;
    [SerializeField] private float collidePenalty = -0.25f;
    [SerializeField] private float successReward = +1.0f;

    private Rigidbody rb;
    private float prevGoalDist;
    private RayPerceptionSensorComponent3D goalOnlySensor;
    private float bestDistThisEp;
    private int noProgressSteps;
    private float lastSteer;

    // Build sensors BEFORE ML-Agents gathers them
    private void Awake()
    {
        EnsureGoalOnlySensor();
        if (forceDefaultMaskOnAllRaySensors) ForceAllRaySensorsToDefaultLayer();
    }

    private void EnsureGoalOnlySensor()
    {
        // Reuse if already present (avoids duplicates)
        foreach (var r in GetComponents<RayPerceptionSensorComponent3D>())
        {
            if (r.SensorName == "GoalOnlyRays") { goalOnlySensor = r; break; }
        }
        if (goalOnlySensor == null)
            goalOnlySensor = gameObject.AddComponent<RayPerceptionSensorComponent3D>();

        goalOnlySensor.SensorName = "GoalOnlyRays";
        goalOnlySensor.RaysPerDirection = Mathf.Max(0, goalRaysPerDirection);
        goalOnlySensor.MaxRayDegrees = Mathf.Max(0f, goalRayMaxDegrees);
        goalOnlySensor.RayLength = Mathf.Max(0.01f, goalRayLength);
        goalOnlySensor.SphereCastRadius = Mathf.Max(0f, goalRaySphereRadius);
        goalOnlySensor.ObservationStacks = 1;

        // Hit Default layer only
        goalOnlySensor.RayLayerMask = LayerMask.GetMask("Default");

        // Detect only the Goal tag
        if (goalOnlySensor.DetectableTags == null) goalOnlySensor.DetectableTags = new List<string>();
        if (!goalOnlySensor.DetectableTags.Contains("Goal")) goalOnlySensor.DetectableTags.Add("Goal");

        goalOnlySensor.enabled = true;
    }

    private void ForceAllRaySensorsToDefaultLayer()
    {
        var sensors = GetComponentsInChildren<RayPerceptionSensorComponent3D>(true);
        int defaultMask = LayerMask.GetMask("Default");
        foreach (var s in sensors)
        {
            if (s == null) continue;
            s.RayLayerMask = defaultMask;
            if (s.DetectableTags == null) s.DetectableTags = new List<string> { "Untagged" }; // avoid NREs
        }
    }

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
    }

    public override void OnEpisodeBegin()
    {
        // Reset environment (spawns obstacles/goal etc.)
        if (spawner != null) spawner.HandleEpisodeBegin();

        // Reset physics
        if (usePhysics)
        {
            rb.linearVelocity = Vector3.zero;          // FIX: linearVelocity -> velocity
            rb.angularVelocity = Vector3.zero;
        }

        // Teleport the agent to the center
        ResetToCenter();

        // Start-of-episode bookkeeping
        prevGoalDist = DistanceToGoal();
        bestDistThisEp = prevGoalDist;
        noProgressSteps = 0;
        lastSteer = 0f;

        // Auto-find goal by tag if missing
        if (!goal)
        {
            var g = GameObject.FindGameObjectWithTag("Goal");
            if (g) goal = g.transform;
        }
    }

    private void ResetToCenter()
    {
        // Choose a center: centerSpawn → spawner.transform → world origin
        Vector3 center = centerSpawn ? centerSpawn.position
                        : spawner ? spawner.transform.position
                        : Vector3.zero;

        // Small jitter to prevent overlap
        Vector3 jitter = Vector3.zero;
        if (spawnJitterRadius > 0f)
        {
            var dir = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
            if (dir.sqrMagnitude > 1e-4f) dir.Normalize();
            jitter = dir * spawnJitterRadius;
        }

        Vector3 target = center + jitter;

        // Teleport (don’t use MovePosition for teleports)
        if (usePhysics) rb.position = target;
        else transform.position = target;

        // Face goal (or random yaw if no goal yet)
        if (faceGoalOnReset && goal != null)
        {
            Vector3 toGoal = goal.position - target; toGoal.y = 0f;
            if (toGoal.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.LookRotation(toGoal.normalized, Vector3.up);
        }
        else
        {
            transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 toGoalWorld = (goal.position - transform.position);
        toGoalWorld.y = 0f;
        Vector3 toGoalLocal = transform.InverseTransformDirection(toGoalWorld.normalized);
        sensor.AddObservation(toGoalLocal.x); // [-1,1]
        sensor.AddObservation(toGoalLocal.z); // [0..1]
        sensor.AddObservation(Mathf.Clamp01(toGoalWorld.magnitude / 30f));
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        lastSteer = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        StepRewards(); // once per decision
    }

    private void FixedUpdate()
    {
        float yaw = lastSteer * turnSpeedDeg * Time.fixedDeltaTime;
        transform.Rotate(0f, yaw, 0f);

        Vector3 delta = transform.forward * moveSpeed * Time.fixedDeltaTime;
        if (usePhysics) rb.MovePosition(rb.position + delta);
        else transform.position += delta;
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var a = actionsOut.ContinuousActions;
        a[0] = Mathf.Clamp(Input.GetAxisRaw("Horizontal"), -1f, 1f);
    }

    private void StepRewards()
    {
        float d = DistanceToGoal();

        AddReward((prevGoalDist - d) * 0.02f); // progress
        Vector3 toGoal = goal.position - transform.position; toGoal.y = 0f;
        AddReward(Vector3.Dot(transform.forward, toGoal.normalized) * 0.001f); // alignment
        AddReward(-1f / Mathf.Max(1, maxStepsForPenalty)); // tiny time penalty

        if (d < bestDistThisEp - 0.02f) { bestDistThisEp = d; noProgressSteps = 0; }
        else if (++noProgressSteps > 200) { AddReward(-0.05f); EndEpisode(); return; }

        prevGoalDist = d;
    }

    private float DistanceToGoal()
    {
        Vector3 a = transform.position;
        Vector3 b = goal.position;
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void OnCollisionEnter(Collision other)
    {
        if (other.collider.CompareTag("Obstacle") || other.collider.CompareTag("Wall"))
        {
            AddReward(collidePenalty);
            EndEpisode();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Goal"))
        {
            AddReward(successReward);
            if (spawner != null) spawner.ReportAgentArrived(transform);
            EndEpisode();
        }
    }
}
