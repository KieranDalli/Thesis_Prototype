using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;
using System.Diagnostics;

[RequireComponent(typeof(Rigidbody))]
public class CarDrive : Agent
{
    Stopwatch epTimer = new Stopwatch();
    bool episodeActive = false;
    bool ending = false;

    [Header("Refs")]
    public CheckpointManager checkpointManager;

    [Header("Movement")]
    public float constantSpeed = 8f;
    public float turnSpeedDeg = 120f;

    [Header("Episode")]
    public Transform spawnPoint;
    public int noProgressStepLimit = 200;

    public bool selfRequestDecisions = true;
    public int decisionInterval = 5;

    [Header("Assist (optional)")]
    [Range(0f, 1f)] public float steerAssist = 0.4f;
    public float maxAssistAngle = 45f;
    public float lookAhead = 2f;

    [Header("Shaping")]
    public float progressRewardScale = 0.05f;
    public float alignRewardScale = 0.001f;
    public float stepPenalty = -1f / 2000f;

    [Header("Anti-circle")]
    public float velTowardScale = 0.02f;
    public float turnPenaltyScale = 0.0005f;
    public float progressEps = 0.01f;
    public int stagnationSteps = 150;

    [Header("Obstacle avoidance")]
    public LayerMask obstacleLayerMask;
    public string[] obstacleTags = new[] { "Car", "Pedestrian", "Obstacle" };
    public float obstacleProximityRadius = 3.0f;
    public float obstacleProximityPenalty = 0.004f;
    public float escapeBonusScale = 0.002f;

    [Header("Collisions & logging")]
    [Tooltip("If true, end episode on obstacle (Car/Ped/Obstacle) collision. Turn OFF in eval/recovery phase.")]
    public bool terminateOnObstacleCollision = true;
    public int maxCollisionsPerEpisode = 10;
    public float collisionPenalty = -1.0f;
    public float collisionPenaltyScalePerCount = 0.25f;
    public int collisionCooldownSteps = 20;
    public float collisionCooldownPenaltyPerStep = 0.002f;

    [Tooltip("Print Debug.Log lines for total/collision summaries.")]
    public bool verboseLogging = true;

    // ---- internals ----
    Rigidbody rb;
    int nextCheckpointIdx;
    int stepsSinceLastReward;
    int physicsStepCount;
    float lastSteer = 0f;
    float prevDistToCP = 0f;
    int noProg = 0;

    // obstacle shaping helpers
    Collider[] proxBuf = new Collider[32];
    float prevMinObsDist = float.PositiveInfinity;

    // collisions
    int collisionsThisEpisode = 0;
    int cooldownCounter = 0;

    // timing + collision breakdown
    double episodeStartTime = 0.0;
    int carHits = 0;
    int pedestrianHits = 0;
    int otherObstacleHits = 0;

    Vector3 startPos;
    Quaternion startRot;

    private void Start()
    {
        // Start once at runtime so the first quick episode isn't 0
        epTimer.Reset();
        epTimer.Start();
        episodeActive = true;
        ending = false;
    }

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        rb.useGravity = false;
        rb.angularDamping = 2f;
        rb.linearDamping = 0.5f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        if (spawnPoint == null) { startPos = transform.position; startRot = transform.rotation; }
        else { startPos = spawnPoint.position; startRot = spawnPoint.rotation; }
    }

    public override void OnEpisodeBegin()
    {
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        transform.SetPositionAndRotation(startPos, startRot);

        nextCheckpointIdx = 0;
        stepsSinceLastReward = 0;
        physicsStepCount = 0;
        lastSteer = 0f;
        noProg = 0;

        var nextCP = checkpointManager != null ? checkpointManager.Get(nextCheckpointIdx) : null;
        prevDistToCP = nextCP ? HorizontalDistance(transform.position, nextCP.transform.position) : 0f;

        prevMinObsDist = float.PositiveInfinity;

        // reset logging state
        collisionsThisEpisode = 0;
        cooldownCounter = 0;
        carHits = 0;
        pedestrianHits = 0;
        otherObstacleHits = 0;

        // start timer at episode start (high precision)
        episodeStartTime = Time.timeAsDouble;

        epTimer.Restart();
        episodeActive = true;
        ending = false;

        if (!selfRequestDecisions) RequestDecision();
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 aim = GetAimPoint();
        Vector3 toAim = aim - transform.position; toAim.y = 0f;

        Vector3 dirLocal = transform.InverseTransformDirection(toAim.normalized);
        sensor.AddObservation(dirLocal.x);
        sensor.AddObservation(dirLocal.z);

        float signedAngle = Vector3.SignedAngle(transform.forward, toAim, Vector3.up);
        sensor.AddObservation(Mathf.Clamp(signedAngle / 180f, -1f, 1f));

        float distNorm = Mathf.Clamp01(toAim.magnitude / 30f);
        sensor.AddObservation(distNorm);

        float horizSpeed = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude;
        sensor.AddObservation(Mathf.Clamp(horizSpeed / Mathf.Max(0.01f, constantSpeed), 0f, 1f));

        float yawRateNorm = Mathf.Clamp(rb.angularVelocity.y / (turnSpeedDeg * Mathf.Deg2Rad), -1f, 1f);
        sensor.AddObservation(yawRateNorm);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        float agentSteer = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);

        Vector3 toAim = GetAimPoint() - transform.position; toAim.y = 0f;
        float signed = Vector3.SignedAngle(transform.forward, toAim, Vector3.up);
        float assistSteer = Mathf.Clamp(signed / Mathf.Max(1f, maxAssistAngle), -1f, 1f);
        lastSteer = Mathf.Clamp(Mathf.Lerp(agentSteer, assistSteer, steerAssist), -1f, 1f);

        var nextCP = checkpointManager != null ? checkpointManager.Get(nextCheckpointIdx) : null;
        if (nextCP != null)
        {
            float distNow = HorizontalDistance(transform.position, nextCP.transform.position);
            float d = prevDistToCP - distNow;
            AddReward(d * progressRewardScale);

            Vector3 dirTo = (nextCP.transform.position - transform.position); dirTo.y = 0f;
            Vector3 v = rb.linearVelocity; v.y = 0f;
            float vToward = Vector3.Dot(v, dirTo.normalized);
            AddReward(Mathf.Max(0f, vToward / Mathf.Max(0.01f, constantSpeed)) * velTowardScale);

            float align01 = 0.5f * (Vector3.Dot(transform.forward, dirTo.normalized) + 1f);
            AddReward(alignRewardScale * align01);

            AddReward(-Mathf.Abs(lastSteer) * turnPenaltyScale);

            if (d > progressEps) noProg = 0;
            else if (++noProg >= stagnationSteps) { AddReward(-0.2f); EndNow("stagnation"); return; }

            prevDistToCP = distNow;
        }

        // Obstacle proximity shaping
        float minObsDist;
        float proxPenalty = ComputeObstacleProximityPenalty(out minObsDist);
        if (proxPenalty > 0f) AddReward(-proxPenalty);
        if (minObsDist < obstacleProximityRadius && prevMinObsDist < float.PositiveInfinity)
        {
            float delta = minObsDist - prevMinObsDist; // >0 if moving away
            if (delta > 0f) AddReward(delta * escapeBonusScale);
        }
        prevMinObsDist = minObsDist;

        // Post-collision cooldown penalty
        if (cooldownCounter > 0)
        {
            AddReward(-collisionCooldownPenaltyPerStep);
            cooldownCounter--;
        }

        AddReward(stepPenalty);

        stepsSinceLastReward++;
        if (stepsSinceLastReward >= noProgressStepLimit) { AddReward(-0.2f); EndNow("no_progress_limit"); }
    }

    private void FixedUpdate()
    {
        float yaw = lastSteer * turnSpeedDeg * Time.fixedDeltaTime;
        rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, yaw, 0f));

        Vector3 targetVel = transform.forward * constantSpeed;
        rb.linearVelocity = new Vector3(targetVel.x, rb.linearVelocity.y, targetVel.z);

        if (selfRequestDecisions)
        {
            physicsStepCount++;
            if (physicsStepCount % Mathf.Max(1, decisionInterval) == 0) RequestDecision();
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var ca = actionsOut.ContinuousActions;
        ca[0] = Input.GetAxis("Horizontal");
    }

    public void OnCheckpointTriggered(CarCheckpoint cp)
    {
        if (cp.index == nextCheckpointIdx)
        {
            stepsSinceLastReward = 0;
            noProg = 0;
            AddReward(1f / Mathf.Max(1, checkpointManager.Count));
            nextCheckpointIdx++;

            if (nextCheckpointIdx >= checkpointManager.Count) { AddReward(1.0f); EndNow("finish"); }
            else
            {
                var nextTarget = checkpointManager.Get(nextCheckpointIdx);
                prevDistToCP = HorizontalDistance(transform.position, nextTarget.transform.position);
            }
        }
        else AddReward(-0.05f);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag("Wall"))
        {
            AddReward(-1f);
            //EndNow("wall");
            return;
        }

        if (IsObstacle(collision.collider))
        {
            HandleObstacleCollision(collision.collider);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Wall")) { AddReward(-1f); return; }
        if (IsObstacle(other)) { HandleObstacleCollision(other); }
    }

    // ---------- helpers ----------
    private void HandleObstacleCollision(Collider c)
    {
        collisionsThisEpisode++;

        if (c != null)
        {
            if (c.CompareTag("Car")) carHits++;
            else if (c.CompareTag("Pedestrian")) pedestrianHits++;
            else otherObstacleHits++;
        }
        else
        {
            otherObstacleHits++;
        }

        Academy.Instance.StatsRecorder.Add("car/collision_events", 1);

        float scaled = collisionPenalty * (1f + collisionPenaltyScalePerCount * Mathf.Max(0, collisionsThisEpisode - 1));
        AddReward(scaled);

        cooldownCounter = Mathf.Max(cooldownCounter, collisionCooldownSteps);

        // if (terminateOnObstacleCollision || collisionsThisEpisode >= maxCollisionsPerEpisode)
        //     EndNow("obstacle_collision");
    }

    private void EndNow(string reason)
    {
        if (ending) return; // guard against multiple calls in same frame
        ending = true;

        double totalTime = episodeActive ? epTimer.Elapsed.TotalSeconds : 0.0;
        episodeActive = false;

        Academy.Instance.StatsRecorder.Add("car/total_time_sec", (float)totalTime);
        Academy.Instance.StatsRecorder.Add("car/collisions_per_ep", collisionsThisEpisode);
        Academy.Instance.StatsRecorder.Add("car/collisions_car", carHits);
        Academy.Instance.StatsRecorder.Add("car/collisions_pedestrian", pedestrianHits);
        Academy.Instance.StatsRecorder.Add("car/collisions_other", otherObstacleHits);
        Academy.Instance.StatsRecorder.Add($"car/end_by/{reason}", 1);

        if (verboseLogging)
        {
            UnityEngine.Debug.Log($"[Car] Episode ended by '{reason}'. Total time: {totalTime:F3}s");
            UnityEngine.Debug.Log($"[Car] Collisions — Cars: {carHits}, Pedestrians: {pedestrianHits}, Other: {otherObstacleHits} (total {collisionsThisEpisode}).");
        }

        EndEpisode();
    }


    private Vector3 GetAimPoint()
    {
        var curr = checkpointManager != null ? checkpointManager.Get(nextCheckpointIdx) : null;
        if (curr == null) return transform.position + transform.forward * 2f;

        Transform a = curr.transform;
        Transform b = (nextCheckpointIdx + 1 < checkpointManager.Count)
            ? checkpointManager.Get(nextCheckpointIdx + 1).transform
            : a;

        Vector3 A = a.position; A.y = 0f;
        Vector3 B = b.position; B.y = 0f;
        Vector3 dir = (B - A);
        if (dir.sqrMagnitude < 1e-4f) dir = a.forward.sqrMagnitude > 0f ? a.forward : Vector3.forward;

        return A + dir.normalized * Mathf.Max(0f, lookAhead);
    }

    private float HorizontalDistance(Vector3 p, Vector3 q)
    {
        p.y = 0f; q.y = 0f;
        return (p - q).magnitude;
    }

    private bool IsObstacle(Collider c)
    {
        for (int i = 0; i < obstacleTags.Length; i++)
            if (c.CompareTag(obstacleTags[i])) return true;
        if (obstacleLayerMask != 0)
            return (obstacleLayerMask.value & (1 << c.gameObject.layer)) != 0;
        return false;
    }

    private float ComputeObstacleProximityPenalty(out float minObsDist)
    {
        minObsDist = float.PositiveInfinity;
        int count = Physics.OverlapSphereNonAlloc(
            transform.position, obstacleProximityRadius, proxBuf,
            obstacleLayerMask == 0 ? ~0 : obstacleLayerMask.value,
            QueryTriggerInteraction.Collide
        );

        float penalty = 0f;
        for (int i = 0; i < count; i++)
        {
            var col = proxBuf[i];
            if (col == null || col.attachedRigidbody == rb) continue;
            if (!IsObstacle(col)) continue;

            Vector3 cp = col.ClosestPoint(transform.position);
            float d = Vector3.Distance(transform.position, cp);
            if (d < minObsDist) minObsDist = d;

            float norm = Mathf.Clamp01(1f - (d / Mathf.Max(0.001f, obstacleProximityRadius)));
            penalty += norm;
        }
        if (float.IsPositiveInfinity(minObsDist)) minObsDist = obstacleProximityRadius;
        return penalty * obstacleProximityPenalty;
    }
}
