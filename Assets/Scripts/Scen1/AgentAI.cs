using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using Pathfinding; // Aron Granberg's A* namespace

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

    [Header("Dynamic Layout")]
    [SerializeField] private bool _reshuffleMidEpisode = false;

    [Header("A* (for demo recording)")]
    [SerializeField] private AIPath _aiPath;                  // optional
    [SerializeField] private AIDestinationSetter _destSetter; // optional
    [SerializeField] private float _astarMaxSpeed = 2f;

    private Rigidbody rb;
    private readonly List<GameObject> spawnedObstacles = new();

    // smoothness helper
    private float _prevTurn;

    // shaping helpers (LOCAL space)
    private float prevGoalDistLocal;
    private Vector3 lastPosLocal;
    private int stillSteps;

    private Coroutine reshuffleCo;

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();

        // A* auto-wiring (safe if missing)
        if (_aiPath == null) _aiPath = GetComponent<AIPath>();
        if (_destSetter == null) _destSetter = GetComponent<AIDestinationSetter>();
        if (_destSetter != null) _destSetter.target = _goal;

        if (_aiPath != null)
        {
            // ML-Agents moves the body; A* only provides guidance for demos
            _aiPath.canMove = false;
            _aiPath.enableRotation = false;
            if (_astarMaxSpeed <= 0f) _astarMaxSpeed = _aiPath.maxSpeed;
        }
    }

    private void OnDisable()
    {
        if (reshuffleCo != null)
        {
            StopCoroutine(reshuffleCo);
            reshuffleCo = null;
        }
    }

    public override void OnEpisodeBegin()
    {
        if (reshuffleCo != null)
        {
            StopCoroutine(reshuffleCo);
            reshuffleCo = null;
        }

        int difficulty = (int)Academy.Instance.EnvironmentParameters.GetWithDefault("difficulty", 2);

        // Clear any old obstacles first
        DestroySpawnedObstacles();

        switch (difficulty)
        {
            case 0: // only goal
                _reshuffleMidEpisode = false;
                break;

            case 1: // static obstacles
                SpawnObstaclesOnce();
                _reshuffleMidEpisode = false;
                break;

            case 2: // reshuffling obstacles
                SpawnObstaclesOnce();
                _reshuffleMidEpisode = true;
                break;
        }

        // Reset agent pose (LOCAL)
        transform.localPosition = new Vector3(0f, 1.5f, 0f);
        transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        // Randomize goal (LOCAL) not too close to agent
        Vector3 goalLocal;
        do
        {
            goalLocal = RandomPointInSquare(_arenaHalfSize * 0.8f);
        }
        while ((goalLocal - transform.localPosition).magnitude < _safeZoneRadius * 2f);

        _goal.localPosition = new Vector3(goalLocal.x, 1.5f, goalLocal.z);

        // If dynamic difficulty, start reshuffling coroutine
        if (_reshuffleMidEpisode)
            reshuffleCo = StartCoroutine(ReshuffleRoutine());

        // Initialize shaping (LOCAL)
        prevGoalDistLocal = Vector3.Distance(transform.localPosition, _goal.localPosition);
        lastPosLocal = transform.localPosition;
        stillSteps = 0;
        _prevTurn = 0f;
    }


    // ---------- Heuristic (A* expert) for demo recording ----------
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var ca = actionsOut.ContinuousActions;

        if (_aiPath == null || _goal == null)
        {
            ca[0] = 0f; ca[1] = 0f; return;
        }

        // A* gives world-space desired velocity
        Vector3 desired = _aiPath.desiredVelocity;
        desired.y = 0f;

        if (desired.sqrMagnitude < 1e-6f)
        {
            Vector3 to = _aiPath.steeringTarget - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 1e-6f)
                desired = to.normalized * Mathf.Min(_astarMaxSpeed, _aiPath.maxSpeed);
        }

        if (desired.sqrMagnitude < 1e-6f)
        {
            ca[0] = 0f; ca[1] = 0f; return;
        }

        // Map to agent-local move/turn
        Vector3 local = transform.InverseTransformDirection(desired);
        float move = Mathf.Clamp(local.z / Mathf.Max(0.001f, _astarMaxSpeed), -1f, 1f);

        Vector3 fwd = transform.forward; fwd.y = 0f;
        Vector3 dir = desired.normalized;
        float signedAngle = Vector3.SignedAngle(fwd, dir, Vector3.up); // degrees
        float maxTurnPerStep = _rotationSpeed * Time.fixedDeltaTime;
        float turn = Mathf.Clamp(signedAngle / Mathf.Max(1e-3f, maxTurnPerStep), -1f, 1f);

        // Mild speed reduction when turning hard
        move *= Mathf.Clamp01(1f - 0.5f * Mathf.Abs(turn));

        ca[0] = move;   // [-1,1]
        ca[1] = turn;   // [-1,1]
    }
    // ----------------------------------------------------------------

    public override void CollectObservations(VectorSensor sensor)
    {
        // Agent & Goal in ENV-LOCAL coordinates
        Vector3 agentL = transform.localPosition;
        Vector3 goalL = _goal.localPosition;

        // Normalized agent position in arena
        sensor.AddObservation(agentL.x / _arenaHalfSize);
        sensor.AddObservation(agentL.z / _arenaHalfSize);

        // Orientation (yaw) — agent-local
        float yaw = transform.localEulerAngles.y * Mathf.Deg2Rad;
        sensor.AddObservation(Mathf.Sin(yaw));
        sensor.AddObservation(Mathf.Cos(yaw));

        // Relative goal in ENV-LOCAL (normalized)
        Vector3 relEnvLocal = (goalL - agentL) / (_arenaHalfSize * 2f);
        sensor.AddObservation(relEnvLocal.x);
        sensor.AddObservation(relEnvLocal.z);

        // Distance to goal (normalized)
        float distNorm = Vector2.Distance(new Vector2(agentL.x, agentL.z),
                                          new Vector2(goalL.x, goalL.z)) / (_arenaHalfSize * 2f);
        sensor.AddObservation(distNorm);

        // Velocity in AGENT-LOCAL space (so copies are invariant)
        if (rb != null)
        {
            Vector3 vLocal = transform.InverseTransformDirection(rb.linearVelocity);
            sensor.AddObservation(vLocal.x / _moveSpeed);
            sensor.AddObservation(vLocal.z / _moveSpeed);
        }
        else
        {
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        // Bearing to goal in AGENT-LOCAL: cos/sin for fast turning
        Vector3 toGoalWorld = (_goal.position - transform.position);
        toGoalWorld.y = 0f;
        Vector3 dirLocal = transform.InverseTransformDirection(toGoalWorld.normalized);
        float cosB = Mathf.Clamp(dirLocal.z, -1f, 1f); // facing forward component
        float sinB = Mathf.Clamp(dirLocal.x, -1f, 1f); // left/right component
        sensor.AddObservation(cosB);
        sensor.AddObservation(sinB);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        float dt = Time.fixedDeltaTime;
        float move = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float turn = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);

        // Apply movement (physics in WORLD; ok)
        Vector3 fwdStep = transform.forward * (move * _moveSpeed * dt);
        if (rb != null) rb.MovePosition(rb.position + fwdStep);
        else transform.position += fwdStep;

        Quaternion rotStep = Quaternion.Euler(0f, turn * _rotationSpeed * dt, 0f);
        if (rb != null) rb.MoveRotation(rb.rotation * rotStep);
        else transform.rotation = rotStep * transform.rotation;

        // --- Rewards / Shaping (LOCAL & agent-local where needed) ---

        // Geometry to goal in ENV-LOCAL
        Vector3 toGoalLocal = _goal.localPosition - transform.localPosition;
        toGoalLocal.y = 0f;
        float distLocal = toGoalLocal.magnitude;
        Vector3 dirToGoalEnvLocal = distLocal > 1e-5f ? toGoalLocal / distLocal : Vector3.zero;

        // 1) Progress (Δdistance in LOCAL)
        AddReward(0.05f * (prevGoalDistLocal - distLocal));
        prevGoalDistLocal = distLocal;

        // 2) Velocity toward goal (AGENT-LOCAL)
        Vector3 vLocal = (rb != null)
            ? transform.InverseTransformDirection(rb.linearVelocity)
            : transform.InverseTransformDirection((transform.position - _envLocation.TransformPoint(lastPosLocal)) / Mathf.Max(1e-5f, dt));

        // Convert dirToGoal to AGENT-LOCAL to align spaces
        Vector3 dirToGoalAgentLocal = transform.InverseTransformDirection((_goal.position - transform.position).normalized);
        float velToward = Vector3.Dot(vLocal, dirToGoalAgentLocal); // >0 if moving toward
        AddReward(0.002f * velToward);

        // 3) Facing reward (use agent-local bearing: forward is +Z)
        float facing = Mathf.Clamp(dirToGoalAgentLocal.z, -1f, 1f);
        AddReward(0.01f * facing);

        // 4) Small forward commitment
        AddReward(0.0015f * Mathf.Max(0f, move));

        // 5) Time penalty
        AddReward(-0.02f * dt);

        // 6) Smoothness on turn changes
        float dTurn = turn - _prevTurn;
        AddReward(-0.002f * dTurn * dTurn);
        _prevTurn = turn;

        // 7) Anti-spin when not moving
        if (Mathf.Abs(move) < 0.05f && Mathf.Abs(turn) > 0.2f)
            AddReward(-0.002f * Mathf.Abs(turn));

        // 8) Very small step penalty (guard MaxStep)
        if (MaxStep > 0) AddReward(-0.5f / MaxStep);
        else AddReward(-0.0001f);

        // 9) Stuck detector (LOCAL)
        float moved = Vector3.Distance(transform.localPosition, lastPosLocal);
        stillSteps = (moved < 0.01f) ? (stillSteps + 1) : 0;
        if (stillSteps > 60) { AddReward(-0.5f); EndEpisode(); }
        lastPosLocal = transform.localPosition;

        // 10) Early nudge to get going
        if (StepCount < 200) AddReward(0.001f * Mathf.Abs(move));
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Goal"))
        {
            float speedBonus = 2.0f * (1f - (float)StepCount / Mathf.Max(1, MaxStep));
            AddReward(5f + speedBonus);
            EndEpisode();
        }
        else if (other.CompareTag("Wall"))
        {
            AddReward(-0.5f);
            EndEpisode();
        }
        else if (other.CompareTag("Obstacle"))
        {
            AddReward(-0.1f);
        }
    }

    // --- Reshuffle loop (mid-episode) ---
    private IEnumerator ReshuffleRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(_spawnDelay);
            DestroySpawnedObstacles();
            SpawnObstaclesOnce();
        }
    }

    // --- Spawning helpers (LOCAL) ---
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
