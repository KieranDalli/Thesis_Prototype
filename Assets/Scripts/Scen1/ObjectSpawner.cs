using System.Collections;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

public class ObjectSpawner : MonoBehaviour
{
    [Header("Scene References")]
    [SerializeField] private Transform _agentTransform;
    [SerializeField] private Transform _goalTransform;
    [SerializeField] private Transform _envLocation;
    [SerializeField] private GameObject[] _obstacles;

    [Header("Spawning Area")]
    [SerializeField] private float _spawnRadius = 4f;

    [Header("Safe Zones")]
    [Tooltip("Min distance from the goal for obstacle spawns.")]
    [SerializeField] private float _goalSafeRadius = 2f;
    [Tooltip("Min distance from any agent (including _agentTransform and _agentsToReset).")]
    [SerializeField] private float _agentSafeRadius = 2f;
    [Tooltip("Min distance from the arena center/circle spawn.")]
    [SerializeField] private float _centerSafeRadius = 1.5f;
    [Tooltip("Extra spacing so obstacles don't spawn on top of each other.")]
    [SerializeField] private float _minObstacleSpacing = 0.75f;

    [Header("Count")]
    [SerializeField] private int _minObstaclesToSpawn = 2;
    [SerializeField] private int _maxObstaclesToSpawn = 6;

    [Header("Timing")]
    [SerializeField] private float _spawnDelay = 10f;
    [SerializeField] private bool _autoSpawn = true;

    [Header("Goal Placement")]
    [SerializeField] private float _goalRange = 12f;
    [SerializeField] private float _goalHeight = 1.0f;

    private readonly List<GameObject> _spawned = new List<GameObject>();

    // arrival tracking
    [Header("Agent Arrival Tracking")]
    [SerializeField] private int _requiredAgents = 2;
    private readonly HashSet<Transform> _arrived = new HashSet<Transform>();
    private readonly Dictionary<Transform, float> _times = new Dictionary<Transform, float>();
    private float _cycleStartTime;

    [Header("Agent Reset")]
    [SerializeField] private Transform[] _agentsToReset;    // drag both agent roots here
    [SerializeField] private Transform _centerSpawn;         // empty object at arena center
    [SerializeField] private float _spawnJitterRadius = 0.20f; // tiny offset so colliders don't overlap


    private void Start()
    {
        StartCoroutine(StartNewCycleRoutine());
        if (_autoSpawn) StartCoroutine(SpawnLoop());
    }

    // Called by GoalTrigger
    public void ReportAgentArrived(Transform agentRoot)
    {
        if (agentRoot == null || _arrived.Contains(agentRoot)) return;

        _arrived.Add(agentRoot);
        float t = Time.time - _cycleStartTime;
        _times[agentRoot] = t;
        Debug.Log($"Agent '{agentRoot.name}' reached goal in {t:0.000}s");

        if (_arrived.Count >= Mathf.Max(1, _requiredAgents))
        {
            StartCoroutine(StartNewCycleRoutine());
        }
    }

    private IEnumerator StartNewCycleRoutine()
    {
        RandomizeGoalPosition();
        DestroySpawnedObstacles();
        yield return null;
        SpawnOnce();
        yield return new WaitForSeconds(0.05f);
        ForceAstarRescan();

        ResetAgentsToCenter();

        _arrived.Clear();
        _times.Clear();
        _cycleStartTime = Time.time;
        Debug.Log("=== New cycle ready ===");
    }

    public void HandleEpisodeBegin()
    {
        StartCoroutine(StartNewCycleRoutine());
    }

    private void ResetAgentsToCenter()
    {
        if (_agentsToReset == null || _agentsToReset.Length == 0) return;

        // Where is "center"?
        Vector3 centerWorld;
        if (_centerSpawn != null) centerWorld = _centerSpawn.position;
        else if (_envLocation != null) centerWorld = _envLocation.position;
        else centerWorld = Vector3.zero;

        for (int i = 0; i < _agentsToReset.Length; i++)
        {
            var root = _agentsToReset[i];
            if (root == null) continue;

            // tiny radial jitter to avoid overlap/physics explosion
            var jitter = (i == 0) ? Vector3.zero :
                new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized * _spawnJitterRadius;

            var targetPos = centerWorld + jitter;

            var ai = root.GetComponent<Pathfinding.AIBase>();
            if (ai != null)
            {
                ai.Teleport(targetPos, clearPath: true);
                ai.SearchPath();
            }
            else
            {
                root.position = targetPos;
            }

            var rb = root.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;          // FIX: linearVelocity -> velocity
                rb.angularVelocity = Vector3.zero;
            }
        }
    }

    private IEnumerator SpawnLoop()
    {
        while (true)
        {
            DestroySpawnedObstacles();
            yield return null;
            SpawnOnce();
            yield return new WaitForSeconds(0.05f);
            ForceAstarRescan();
            yield return new WaitForSeconds(_spawnDelay);
        }
    }

    private void SpawnOnce()
    {
        int count = Random.Range(_minObstaclesToSpawn, _maxObstaclesToSpawn + 1);
        for (int i = 0; i < count; i++)
        {
            if (_obstacles == null || _obstacles.Length == 0) break;

            GameObject prefab = _obstacles[Random.Range(0, _obstacles.Length)];
            Vector3 spawnLocal = GenerateLocalSpawnPosition();
            if (spawnLocal == Vector3.zero) continue;

            Vector3 worldPos = (_envLocation != null)
                ? _envLocation.TransformPoint(spawnLocal)
                : spawnLocal;

            worldPos.y = 0.5f;

            GameObject spawned = Instantiate(prefab, worldPos, Quaternion.identity, _envLocation);
            spawned.transform.localScale *= Random.Range(0.5f, 1.5f);
            _spawned.Add(spawned);
        }
    }

    private void ForceAstarRescan()
    {
        Physics.SyncTransforms();
        if (AstarPath.active != null) AstarPath.active.Scan();
    }

    private void RandomizeGoalPosition()
    {
        if (_goalTransform == null) return;

        Vector3 local = new Vector3(
            Random.Range(-_goalRange, _goalRange),
            _goalHeight,
            Random.Range(-_goalRange, _goalRange)
        );

        if (_envLocation != null && _goalTransform.IsChildOf(_envLocation))
            _goalTransform.localPosition = local;
        else if (_envLocation != null)
            _goalTransform.position = _envLocation.TransformPoint(local);
        else
            _goalTransform.localPosition = local;
    }

    /// <summary>
    /// Try to find a local position that is inside the spawn area and outside all safe zones.
    /// Returns Vector3.zero on failure.
    /// </summary>
    private Vector3 GenerateLocalSpawnPosition()
    {
        const int MaxAttempts = 32;

        // Pre-compute exclusion centers (in env-local space)
        var exclusionCenters = new List<(Vector3 pos, float radius)>();

        // Center safe zone
        {
            Vector3 centerLocal = GetCenterLocal();
            exclusionCenters.Add((centerLocal, Mathf.Max(0f, _centerSafeRadius)));
        }

        // Goal safe zone
        if (_goalTransform != null)
        {
            Vector3 goalLocal = WorldToEnvLocal(_goalTransform.position);
            exclusionCenters.Add((goalLocal, Mathf.Max(0f, _goalSafeRadius)));
        }

        // Single agent transform
        if (_agentTransform != null)
        {
            Vector3 aLocal = WorldToEnvLocal(_agentTransform.position);
            exclusionCenters.Add((aLocal, Mathf.Max(0f, _agentSafeRadius)));
        }

        // All agents to reset
        if (_agentsToReset != null)
        {
            foreach (var t in _agentsToReset)
            {
                if (t == null) continue;
                Vector3 aLocal = WorldToEnvLocal(t.position);
                exclusionCenters.Add((aLocal, Mathf.Max(0f, _agentSafeRadius)));
            }
        }

        // Already spawned obstacles (to avoid overlap/stacking)
        if (_minObstacleSpacing > 0f && _spawned.Count > 0)
        {
            foreach (var s in _spawned)
            {
                if (!s) continue;
                Vector3 sLocal = WorldToEnvLocal(s.transform.position);
                exclusionCenters.Add((sLocal, _minObstacleSpacing));
            }
        }

        for (int attempts = 0; attempts < MaxAttempts; attempts++)
        {
            Vector3 local = new Vector3(
                Random.Range(-_spawnRadius, _spawnRadius), 0f,
                Random.Range(-_spawnRadius, _spawnRadius)
            );

            // Must be within a circle of _spawnRadius (optional nicety)
            if (local.sqrMagnitude > _spawnRadius * _spawnRadius) continue;

            bool blocked = false;
            for (int i = 0; i < exclusionCenters.Count; i++)
            {
                var (pos, radius) = exclusionCenters[i];
                if ((local - pos).sqrMagnitude <= radius * radius)
                {
                    blocked = true;
                    break;
                }
            }

            if (!blocked) return local;
        }

        // Could not find a valid point
        return Vector3.zero;
    }

    private Vector3 GetCenterLocal()
    {
        if (_centerSpawn != null)
        {
            // If the center object is under env, use its local; otherwise transform
            if (_envLocation != null && _centerSpawn.IsChildOf(_envLocation))
                return _centerSpawn.localPosition;
            return WorldToEnvLocal(_centerSpawn.position);
        }

        // Fallback: env origin (or world origin if _envLocation is null)
        return Vector3.zero;
    }

    private Vector3 WorldToEnvLocal(Vector3 world)
    {
        return (_envLocation != null) ? _envLocation.InverseTransformPoint(world) : world;
    }

    private void DestroySpawnedObstacles()
    {
        foreach (var obj in _spawned) if (obj) Destroy(obj);
        _spawned.Clear();
    }
}
