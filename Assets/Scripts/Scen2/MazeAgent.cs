using System;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

[RequireComponent(typeof(Rigidbody))]
public class MazeAgent : Agent
{
    [Header("Scene References")]
    [SerializeField] private MazeGenerator maze;
    [SerializeField] private Transform goalTransform;

    [Header("Movement (continuous)")]
    [SerializeField, Min(0.1f)] private float moveSpeed = 3f;
    [SerializeField] private bool faceVelocity = true;
    [SerializeField, Range(0f, 0.95f)] private float actionSmoothing = 0.7f; // 0=no smoothing, 0.7=reliable
    [SerializeField] private float minMoveThreshold = 0.01f;                 // meters per step before we �count� as moving

    [Header("Rewards")]
    [SerializeField] private float goalReward = 2.0f;
    [SerializeField] private float wallBumpPenalty = -0.02f;
    [SerializeField] private float wallDragPenalty = -0.0015f;
    [SerializeField] private float stepPenalty = -0.0005f;
    [SerializeField] private float progressRewardScale = 0.02f;
    [SerializeField] private float autoSucceedDistance = 0.25f;

    [Header("Anti-stall")]
    [SerializeField] private int noProgressSteps = 120;       // ~2s @ 60Hz / period 2
    [SerializeField] private float progressEpsilon = 0.01f;   // must improve by 1cm
    [SerializeField] private float spinPenaltyScale = 0.001f; // penalty per rad of yaw when not moving

    [Header("Ray Sensor (auto-added if missing)")]
    [SerializeField] private float rayLength = 3.0f;
    [SerializeField, Range(1, 12)] private int raysPerDirection = 6;
    [SerializeField, Range(0f, 180f)] private float maxRayDegrees = 70f;
    [SerializeField] private bool addVerticalRays = true;
    [SerializeField] private string wallTag = "Obstacle"; // make sure your walls use this tag
    [SerializeField] private string goalTag = "Goal";

    private Rigidbody _rb;
    private Vector3 _spawnYLock;
    private (int w, int d) _mazeSize;
    private float _prevDistToGoal = float.MaxValue;
    private bool _touchingWall = false;

    // anti-stall state
    private Vector3 _smoothedDir = Vector3.zero;
    private Vector3 _lastPos;
    private float _lastYawRad;
    private int _stepsSinceImprove = 0;

    public override void Initialize()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.useGravity = false;
        _rb.constraints = RigidbodyConstraints.FreezeRotation;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;

        _spawnYLock = new Vector3(0f, transform.position.y, 0f);

        if (maze == null) maze = GetComponentInParent<MazeGenerator>();
        if (maze != null) _mazeSize = maze.GetMazeSize();

        EnsureRaySensor();
    }

    public override void OnEpisodeBegin()
    {
        if (maze != null)
        {
            maze.RegenerateOnceForTraining();
            goalTransform = maze.GetGoalTransform();
            _mazeSize = maze.GetMazeSize();
        }

        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;

        transform.position = new Vector3(transform.position.x, _spawnYLock.y, transform.position.z);

        _prevDistToGoal = DistanceXZ(transform.position, GetGoalPos());
        _touchingWall = false;

        _smoothedDir = Vector3.zero;
        _lastPos = transform.position;
        _lastYawRad = YawRad(transform.forward);
        _stepsSinceImprove = 0;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        // Use LOCAL coords so parallel areas are independent
        Vector3 posL = transform.localPosition;
        Vector3 goalL = (goalTransform != null) ? goalTransform.localPosition : Vector3.zero;

        float w = Mathf.Max(1, _mazeSize.w - 1);
        float d = Mathf.Max(1, _mazeSize.d - 1);

        // 4 floats: normalized positions
        sensor.AddObservation(posL.x / w);
        sensor.AddObservation(posL.z / d);
        sensor.AddObservation(goalL.x / w);
        sensor.AddObservation(goalL.z / d);

        // 2 floats: direction to goal (normalized)
        Vector2 toGoal = new Vector2(goalL.x - posL.x, goalL.z - posL.z).normalized;
        sensor.AddObservation(toGoal);

        // +2 floats: heading (forward xz). Helps prevent spin.
        Vector2 fwd = new Vector2(transform.forward.x, transform.forward.z).normalized;
        sensor.AddObservation(fwd);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        // raw continuous actions in [-1, 1]
        float ax = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float az = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);
        Vector3 rawDir = new Vector3(ax, 0f, az);

        // Smooth actions (reduces oscillatory spins)
        _smoothedDir = Vector3.Lerp(_smoothedDir, rawDir, 1f - actionSmoothing);

        // Clamp magnitude to 1, but DO NOT normalize (preserve speed control)
        if (_smoothedDir.sqrMagnitude > 1f) _smoothedDir = _smoothedDir.normalized;

        // Move in world space, clamp to this area's bounds
        Vector3 delta = _smoothedDir * moveSpeed * Time.fixedDeltaTime;
        Vector3 target = ClampToMazeWorld(transform.position + delta);
        _rb.MovePosition(target);

        // Face velocity when we actually have a direction
        if (faceVelocity && _smoothedDir.sqrMagnitude > 1e-4f)
        {
            Quaternion look = Quaternion.LookRotation(_smoothedDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 0.25f);
        }

        // Step penalty
        AddReward(stepPenalty);

        // Progress shaping
        float dist = DistanceXZ(transform.position, GetGoalPos());
        float deltaProgress = _prevDistToGoal - dist; // >0 when closer
        AddReward(deltaProgress * progressRewardScale);
        _prevDistToGoal = dist;

        // Track �no progress�
        if (deltaProgress > progressEpsilon) _stepsSinceImprove = 0;
        else _stepsSinceImprove++;

        if (_stepsSinceImprove > noProgressSteps)
        {
            AddReward(-0.05f); // light penalty for stalling
            EndEpisode();
            return;
        }

        // Anti-spin: penalize yaw changes when not translating
        float moved = (transform.position - _lastPos).magnitude;
        float yawNow = YawRad(transform.forward);
        float yawDelta = Mathf.Abs(Mathf.DeltaAngle(_lastYawRad * Mathf.Rad2Deg, yawNow * Mathf.Rad2Deg)) * Mathf.Deg2Rad;

        if (moved < minMoveThreshold && yawDelta > 0.01f)
            AddReward(-spinPenaltyScale * yawDelta);

        _lastPos = transform.position;
        _lastYawRad = yawNow;

        // Proximity success (in case the trigger is tiny)
        if (dist <= autoSucceedDistance)
        {
            AddReward(goalReward);
            EndEpisode();
        }

        if (_touchingWall) AddReward(wallDragPenalty);
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var cont = actionsOut.ContinuousActions;
        cont[0] = Input.GetAxisRaw("Horizontal");
        cont[1] = Input.GetAxisRaw("Vertical");
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(goalTag))
        {
            AddReward(goalReward);
            Debug.Log("reached goal");
            EndEpisode();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag(wallTag))
        {
            AddReward(wallBumpPenalty);
            _touchingWall = true;
        }
        else if (collision.collider.CompareTag(goalTag))
        {
            AddReward(goalReward);
            Debug.Log("reached goal");
            EndEpisode();
        }
    }

    private void OnCollisionStay(Collision collision)
    {
        if (collision.collider.CompareTag(wallTag))
            _touchingWall = true;
    }

    private void OnCollisionExit(Collision collision)
    {
        if (collision.collider.CompareTag(wallTag))
            _touchingWall = false;
    }

    // --- Helpers ---
    private Vector3 GetGoalPos()
        => goalTransform != null ? goalTransform.position : Vector3.zero;

    private Vector3 ClampToMazeWorld(Vector3 worldPos)
    {
        Vector3 origin = (maze != null) ? maze.transform.position : Vector3.zero;
        float minX = origin.x;
        float maxX = origin.x + Mathf.Max(0, _mazeSize.w - 1);
        float minZ = origin.z;
        float maxZ = origin.z + Mathf.Max(0, _mazeSize.d - 1);

        float x = Mathf.Clamp(worldPos.x, minX, maxX);
        float z = Mathf.Clamp(worldPos.z, minZ, maxZ);
        return new Vector3(x, _spawnYLock.y, z);
    }

    private static float DistanceXZ(Vector3 a, Vector3 b)
        => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    private static float YawRad(Vector3 fwd)
        => Mathf.Atan2(fwd.x, fwd.z); // yaw around Y in radians

    private void EnsureRaySensor()
    {
        var sensor = GetComponent<RayPerceptionSensorComponent3D>();
        if (sensor == null) sensor = gameObject.AddComponent<RayPerceptionSensorComponent3D>();

        sensor.SensorName = "MazeRays";
        sensor.RayLength = rayLength;
        sensor.DetectableTags = new System.Collections.Generic.List<string> { wallTag, goalTag };
        sensor.RaysPerDirection = raysPerDirection;
        sensor.MaxRayDegrees = maxRayDegrees;
        sensor.SphereCastRadius = 0.05f;
        sensor.StartVerticalOffset = 0.1f;
        sensor.EndVerticalOffset = addVerticalRays ? 0.1f : 0.0f;
    }
}
