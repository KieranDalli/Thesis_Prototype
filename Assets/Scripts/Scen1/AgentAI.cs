using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

public class AgentAndObstacleSpawner : Agent
{
    [SerializeField] private Transform _goal; // Transform component of the goal object
    [SerializeField] private GameObject[] obstacles; // Array of obstacle prefabs
    [SerializeField] private Transform _envLocation; // Environment container to manage spawned obstacles
    [SerializeField] private float _moveSpeed = 1.5f; // Speed at which the agent moves
    [SerializeField] private float _rotationSpeed = 180f; // Rotation speed of the agent
    [SerializeField] private float _spawnRadius = 4f;
    [SerializeField] private float _safeZoneRadius = 2f;
    [SerializeField] private float _spawnDelay = 10f;
    [SerializeField] private int _minObstaclesToSpawn = 2; // Minimum number of obstacles to spawn
    [SerializeField] private int _maxObstaclesToSpawn = 6; // Maximum number of obstacles to spawn

    private Rigidbody rb;
    private List<GameObject> spawnedObstacles = new List<GameObject>();

    private void Start()
    {
        StartCoroutine(SpawnObstacles());
        StartCoroutine(RescanGrid());
    }
    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
    }

    public override void OnEpisodeBegin()
    {
        ResetAgent();
        AstarPath.active.Scan();
    }

    private void ResetAgent()
    {
        // Ensure position is reset relative to the environment
        transform.localPosition = new Vector3(0f, 1.5f, 0f);
        transform.localRotation = Quaternion.identity;
        RandomizeGoalPosition();

    }

    private void RandomizeGoalPosition()
    {
        Vector3 goalPosition = new Vector3(Random.Range(-12f, 12f), 1.5f, Random.Range(-12f, 12f));
        _goal.localPosition = goalPosition;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        sensor.AddObservation(transform.localPosition);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        var continuousActions = actions.ContinuousActions;
        float moveAmount = continuousActions[0]; // Movement amount along forward vector
        float turnAmount = continuousActions[1]; // Turning amount

        // Move the agent
        transform.position += transform.forward * moveAmount * _moveSpeed * Time.deltaTime;
        // Rotate the agent
        transform.Rotate(Vector3.up, turnAmount * _rotationSpeed * Time.deltaTime);



        AddReward(-0.01f);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Goal"))
        {
            AddReward(5f);
            EndEpisode();
        }
        else if (other.gameObject.CompareTag("Wall") || other.gameObject.CompareTag("Obstacle"))
        {
            AddReward(-1f);
            EndEpisode();
        }
    }

    private IEnumerator RescanGrid() {

        while (true) {
           
            Physics.SyncTransforms();
            AstarPath.active.Scan();
             yield return new WaitForSeconds(_spawnDelay + 0.05f);
        }
    }

    IEnumerator SpawnObstacles()
    {
        while (true)
        {
            DestroySpawnedObstacles();
            int numberOfObstaclesToSpawn = Random.Range(_minObstaclesToSpawn, _maxObstaclesToSpawn + 1);
            for (int i = 0; i < numberOfObstaclesToSpawn; i++)
            {
                GameObject obstacleToSpawn = obstacles[Random.Range(0, obstacles.Length)];
                Vector3 spawnPosition = GenerateSpawnPosition();

                if (spawnPosition != Vector3.zero)
                {
                    // Positioning relative to the environment location
                    spawnPosition += _envLocation.position;
                    spawnPosition.y = 0.5f;
                    GameObject spawned = Instantiate(obstacleToSpawn, spawnPosition, Quaternion.identity, _envLocation);
                    spawned.transform.localScale *= Random.Range(0.5f, 1.5f);
                    spawnedObstacles.Add(spawned);
                    
                }
            }
            yield return new WaitForSeconds(_spawnDelay);
        }
    }

    private Vector3 GenerateSpawnPosition()
    {
        for (int attempts = 0; attempts < 10; attempts++)
        {
            Vector3 randomPosition = new Vector3(Random.Range(-_spawnRadius, _spawnRadius), 0, Random.Range(-_spawnRadius, _spawnRadius));
            if ((randomPosition - transform.localPosition).magnitude > _safeZoneRadius &&
                (randomPosition - _goal.localPosition).magnitude > _safeZoneRadius)
            {
                return randomPosition;
            }
        }
        return Vector3.zero;
    }

    private void DestroySpawnedObstacles()
    {
        foreach (GameObject obj in spawnedObstacles)
        {
            Destroy(obj);
        }
        spawnedObstacles.Clear();
    }
}
