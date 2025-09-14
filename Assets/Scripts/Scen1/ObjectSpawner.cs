using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Pathfinding;
using UnityEngine;
using System;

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

    // === CSV LOGGING ===
    [Header("CSV Logging")]
    [SerializeField] private bool _enableCsvLogging = true;
    [Tooltip("File name only; saved under Application.persistentDataPath.")]
    [SerializeField] private string _csvFileName = "agent_times.csv";
    [Tooltip("Append to file if it exists (recommended).")]
    [SerializeField] private bool _appendToExistingFile = true;

    private string _csvPath;
    private int _cycleIndex = 1; // Start at 1 for readability

    private void Start()
    {
        if (_enableCsvLogging)
        {
            _csvPath = System.IO.Path.Combine(Application.persistentDataPath, _csvFileName);
            EnsureCsvHeader();
            Debug.Log($"[ObjectSpawner] CSV path: {_csvPath}");
        }

        StartCoroutine(StartNewCycleRoutine());
        if (_autoSpawn) StartCoroutine(SpawnLoop());
    }
    private Transform GetCanonicalAgentRoot(Transform t)
    {
        if (t == null) return null;
        if (_agentsToReset == null || _agentsToReset.Length == 0) return t;

        // If 't' is one of the agent roots, great; otherwise find the root it belongs to.
        foreach (var root in _agentsToReset)
        {
            if (root == null) continue;
            if (t == root || t.IsChildOf(root)) return root;
        }
        return t; // fallback
    }


    public void ReportAgentArrived(Transform agentRoot)
    {
        var canonical = GetCanonicalAgentRoot(agentRoot);
        if (canonical == null || _arrived.Contains(canonical)) return;

        _arrived.Add(canonical);
        float t = Time.time - _cycleStartTime;
        _times[canonical] = t;
        Debug.Log($"Agent '{canonical.name}' reached goal in {t:0.000}s");

        if (_arrived.Count >= Mathf.Max(1, _requiredAgents))
        {
            LogCycleResultsIfReady();            // log BEFORE starting the next cycle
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

            // jitter
            var jitter = (i == 0)
                ? Vector3.zero
                : new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f)).normalized * _spawnJitterRadius;

            var targetPos = centerWorld + jitter;

            // 1) A* agents
            var ai = root.GetComponent<Pathfinding.AIBase>();
            if (ai != null)
            {
                ai.Teleport(targetPos, clearPath: true);
                ai.SearchPath();
            }
            else
            {
                // 2) CharacterController-based agents
                var cc = root.GetComponent<CharacterController>();
                if (cc != null)
                {
                    bool wasEnabled = cc.enabled;
                    if (wasEnabled) cc.enabled = false;
                    root.position = targetPos;
                    if (wasEnabled) cc.enabled = true;
                }
                else
                {
                    // 3) Rigidbody-based agents
                    var rb = root.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        bool wasKinematic = rb.isKinematic;
                        rb.isKinematic = true;
                        rb.position = targetPos;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                        rb.isKinematic = wasKinematic;
                    }
                    else
                    {
                        // 4) Plain transform
                        root.position = targetPos;
                    }
                }
            }

            // Optional: face the goal
            if (_goalTransform != null)
            {
                Vector3 toGoal = _goalTransform.position - root.position; toGoal.y = 0f;
                if (toGoal.sqrMagnitude > 1e-4f)
                    root.rotation = Quaternion.LookRotation(toGoal.normalized, Vector3.up);
                else
                    root.rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            }
        }
        Physics.SyncTransforms();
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
        int count = UnityEngine.Random.Range(_minObstaclesToSpawn, _maxObstaclesToSpawn + 1);
        for (int i = 0; i < count; i++)
        {
            if (_obstacles == null || _obstacles.Length == 0) break;

            GameObject prefab = _obstacles[UnityEngine.Random.Range(0, _obstacles.Length)];
            Vector3 spawnLocal = GenerateLocalSpawnPosition();
            if (spawnLocal == Vector3.zero) continue;

            Vector3 worldPos = (_envLocation != null)
                ? _envLocation.TransformPoint(spawnLocal)
                : spawnLocal;

            worldPos.y = 0.5f;

            GameObject spawned = Instantiate(prefab, worldPos, Quaternion.identity, _envLocation);
            spawned.transform.localScale *= UnityEngine.Random.Range(0.5f, 1.5f);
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
            UnityEngine.Random.Range(-_goalRange, _goalRange),
            _goalHeight,
            UnityEngine.Random.Range(-_goalRange, _goalRange)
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
                UnityEngine.Random.Range(-_spawnRadius, _spawnRadius), 0f,
                UnityEngine.Random.Range(-_spawnRadius, _spawnRadius)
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

    // =======================
    // ===== CSV HELPERS =====
    // =======================

    private void EnsureCsvHeader()
    {
        try
        {
            if (_appendToExistingFile && File.Exists(_csvPath)) return;

            var sb = new StringBuilder();
            sb.Append("Cycle"); // first column

            if (_agentsToReset != null && _agentsToReset.Length > 0)
            {
                foreach (var t in _agentsToReset)
                {
                    string name = (t != null ? t.name : "Agent").Replace("\"", "\"\"");
                    sb.Append($",Time_{name}_s");
                }
            }
            else
            {
                // Fallback if no agents specified
                sb.Append(",Time_Agent1_s,Time_Agent2_s");
            }

            sb.AppendLine();
            File.WriteAllText(_csvPath, sb.ToString());
        }
        catch (Exception e)
        {
            Debug.LogError($"[ObjectSpawner] Failed to write CSV header: {e.Message}");
        }
    }

    private void LogCycleResultsIfReady()
    {
        if (!_enableCsvLogging) return;

        // Only log when both (or _requiredAgents) have arrived
        if (_arrived.Count < Mathf.Max(1, _requiredAgents)) return;

        try
        {
            Vector3 goalPos = _goalTransform ? _goalTransform.position : Vector3.zero;

            var sb = new StringBuilder();

            // Cycle number
            sb.Append(_cycleIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(',');

            // ISO time (UTC)
            sb.Append(DateTime.UtcNow.ToString("o"));
            sb.Append(',');

            // Goal position
            sb.Append(goalPos.x.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(goalPos.y.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(goalPos.z.ToString(CultureInfo.InvariantCulture));

            // Per-agent times in column order matching header
            if (_agentsToReset != null && _agentsToReset.Length > 0)
            {
                foreach (var t in _agentsToReset)
                {
                    sb.Append(',');
                    if (t != null && _times.TryGetValue(t, out float timeSec))
                    {
                        sb.Append(timeSec.ToString("0.###", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        // blank if this agent wasn't part of the required arrivals
                        // (keeps columns aligned)
                        sb.Append("");
                    }
                }
            }
            else
            {
                // Fallback: write first two entries we have (or blanks)
                float[] vals = new float[2];
                int idx = 0;
                foreach (var kv in _times)
                {
                    if (idx >= 2) break;
                    vals[idx++] = kv.Value;
                }
                for (int i = 0; i < 2; i++)
                {
                    sb.Append(',');
                    if (i < idx) sb.Append(vals[i].ToString("0.###", CultureInfo.InvariantCulture));
                }
            }

            sb.AppendLine();
            File.AppendAllText(_csvPath, sb.ToString());
            Debug.Log($"[ObjectSpawner] Logged cycle {_cycleIndex} to CSV");

            _cycleIndex++; // next cycle
        }
        catch (Exception e)
        {
            Debug.LogError($"[ObjectSpawner] Failed to append CSV row: {e.Message}");
        }
    }
}
