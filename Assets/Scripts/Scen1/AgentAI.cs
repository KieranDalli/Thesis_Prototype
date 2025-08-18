using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

public class AgentAndObstacleSpawner : Agent
{
    [SerializeField] private Transform _goal;
    [SerializeField] private GameObject[] obstacles;
    [SerializeField] private Transform _envLocation;

    [SerializeField] private float _arenaHalfSize = 12f;
    [SerializeField] private float _moveSpeed = 1.5f;
    [SerializeField] private float _rotationSpeed = 180f;

    [Header("Obstacle Spawning")]
    [SerializeField] private float _spawnRadius = 4f;
    [SerializeField] private float _safeZoneRadius = 2f;
    [SerializeField] private float _spawnDelay = 10f;
    [SerializeField] private int _minObstaclesToSpawn = 2;
    [SerializeField] private int _maxObstaclesToSpawn = 6;

    private Rigidbody rb;
    private readonly System.Collections.Generic.List<GameObject> spawnedObstacles = new();

    // --- shaping helpers ---
    private float prevGoalDist;
    private Vector3 lastPos;
    private int stillSteps;

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>(); // If you keep Rigidbody, prefer MovePosition/MoveRotation as below.
    }

    public override void OnEpisodeBegin()
    {
        // Spawn agent at center, but randomize yaw so it doesn’t learn to sit still facing one way.
        transform.localPosition = new Vector3(0f, 1.5f, 0f);
        transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        // Randomize goal pose, not too close to agent
        Vector3 goalLocal;
        do
        {
            goalLocal = RandomPointInSquare(_arenaHalfSize * 0.8f);
        } while ((goalLocal - transform.localPosition).magnitude < _safeZoneRadius * 2f);
        _goal.localPosition = new Vector3(goalLocal.x, 1.5f, goalLocal.z);

        // Spawn obstacles once per episode (early curriculum)
        DestroySpawnedObstacles();
        SpawnObstaclesOnce();

        // Reset shaping state
        prevGoalDist = Vector3.Distance(transform.localPosition, _goal.localPosition);
        lastPos = transform.position;
        stillSteps = 0;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 agent = transform.localPosition;
        Vector3 goal = _goal.localPosition;

        // Normalize by arena size
        sensor.AddObservation(agent.x / _arenaHalfSize);
        sensor.AddObservation(agent.z / _arenaHalfSize);

        // Heading (sin/cos of yaw)
        float yaw = transform.localEulerAngles.y * Mathf.Deg2Rad;
        sensor.AddObservation(Mathf.Sin(yaw));
        sensor.AddObservation(Mathf.Cos(yaw));

        // Relative goal (normalized)
        Vector3 rel = (goal - agent) / _arenaHalfSize;
        sensor.AddObservation(rel.x);
        sensor.AddObservation(rel.z);

        // Distance (normalized)
        sensor.AddObservation(Vector2.Distance(new Vector2(agent.x, agent.z),
                                               new Vector2(goal.x, goal.z)) / (_arenaHalfSize * 2f));

        // Velocity (planar) — use Rigidbody if present
        if (rb != null)
        {
            Vector3 v = rb.linearVelocity; // fixed: Rigidbody.velocity (not linearVelocity)
            sensor.AddObservation(v.x / _moveSpeed);
            sensor.AddObservation(v.z / _moveSpeed);
        }
        else
        {
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        float move = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float turn = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);

        // Physics-friendly movement (uses fixedDeltaTime so set Decision Period = 1)
        Vector3 forward = transform.forward * (move * _moveSpeed * Time.fixedDeltaTime);
        if (rb != null)
            rb.MovePosition(rb.position + forward);
        else
            transform.position += forward;

        Quaternion rot = Quaternion.Euler(0f, turn * _rotationSpeed * Time.fixedDeltaTime, 0f);
        if (rb != null)
            rb.MoveRotation(rb.rotation * rot);
        else
            transform.rotation = rot * transform.rotation;

        // -------- Rewards / Shaping --------

        // 1) Progress toward goal
        float dist = Vector3.Distance(transform.localPosition, _goal.localPosition);
        float progress = prevGoalDist - dist;                 // > 0 when we get closer
        AddReward(0.03f * progress);                          // tune 0.02–0.05
        prevGoalDist = dist;
        // Time penalty ~0.02 per second (encourages speed)
        AddReward(-0.02f * Time.fixedDeltaTime);


        // 2) Encourage facing the goal (helps it decide to turn then move)
        Vector3 toGoal = (_goal.position - transform.position);
        toGoal.y = 0f;
        float facing = Vector3.Dot(transform.forward, toGoal.normalized); // [-1..1]
        AddReward(0.001f * facing);

        // 3) Small step penalty scaled to MaxStep (prevents camping)
        AddReward(-1f / MaxStep);

        // 4) Optional tiny spin penalty
        AddReward(-0.0005f * Mathf.Abs(turn));

        // 5) Stuck detector: if essentially stationary for ~1s, penalize and reset
        float moved = Vector3.Distance(transform.position, lastPos);
        stillSteps = (moved < 0.01f) ? (stillSteps + 1) : 0;
        if (stillSteps > 60) { AddReward(-0.5f); EndEpisode(); } // adjust threshold as needed
        lastPos = transform.position;

        // 6) Early-episode nudge to move (helps break "do nothing" habit). You can remove later.
        if (StepCount < 200) AddReward(0.0005f * Mathf.Abs(move));
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Goal"))
        {
            float speedBonus = 2.0f * (1f - (float)StepCount / MaxStep); // 0..2
            AddReward(+5f);
            EndEpisode();
        }
        else if (other.CompareTag("Wall"))
        {
            AddReward(-0.5f); // stronger penalty
            EndEpisode();     // hitting walls ends run
        }
        else if (other.CompareTag("Obstacle"))
        {
            AddReward(-0.1f); // small deterrent
                              // no episode end
        }
    }

    // --- Spawning helpers ---

    private Vector3 RandomPointInSquare(float half)
        => new Vector3(Random.Range(-half, half), 0f, Random.Range(-half, half));

    private void SpawnObstaclesOnce()
    {
        int n = Random.Range(_minObstaclesToSpawn, _maxObstaclesToSpawn + 1);
        for (int i = 0; i < n; i++)
        {
            GameObject prefab = obstacles[Random.Range(0, obstacles.Length)];
            Vector3 local = GenerateSpawnPosition();
            if (local == Vector3.zero) continue;

            Vector3 world = _envLocation.TransformPoint(new Vector3(local.x, 0.5f, local.z));
            GameObject spawned = Instantiate(prefab, world, Quaternion.identity, _envLocation);
            spawned.transform.localScale *= Random.Range(0.5f, 1.5f);
            spawnedObstacles.Add(spawned);
        }
    }

    private Vector3 GenerateSpawnPosition()
    {
        for (int attempts = 0; attempts < 12; attempts++)
        {
            Vector3 p = RandomPointInSquare(_spawnRadius);
            if ((p - transform.localPosition).magnitude > _safeZoneRadius &&
                (p - _goal.localPosition).magnitude > _safeZoneRadius)
                return p;
        }
        return Vector3.zero;
    }

    private void DestroySpawnedObstacles()
    {
        foreach (var obj in spawnedObstacles) if (obj) Destroy(obj);
        spawnedObstacles.Clear();
    }
}
