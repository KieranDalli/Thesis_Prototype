using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ObjectSpawner : MonoBehaviour
{
    [SerializeField] private Transform _agentTransform;
    [SerializeField] private Transform _goalTransform;
    [SerializeField] private GameObject[] obstacles;
    [SerializeField] private float _spawnRadius = 4f;
    [SerializeField] private float _safeZoneRadius = 2f;
    [SerializeField] private float _spawnDelay = 10f;
    [SerializeField] private int _minObstaclesToSpawn = 2;
    [SerializeField] private int _maxObstaclesToSpawn = 6;
    [SerializeField] private Transform _envLocation;
    private List<GameObject> spawnedObstacles = new List<GameObject>();

    private void Start()
    {
        StartCoroutine(SpawnObstacles());
    }

    IEnumerator SpawnObstacles()
    {
        while (true)
        {
            DestroySpawnedObstacles();
            yield return new WaitForSeconds(0.1f); // Wait to ensure all obstacles are destroyed before spawning new ones

            int numberOfObstaclesToSpawn = Random.Range(_minObstaclesToSpawn, _maxObstaclesToSpawn + 1);
            for (int i = 0; i < numberOfObstaclesToSpawn; i++)
            {
                GameObject obstacleToSpawn = obstacles[Random.Range(0, obstacles.Length)];
                Vector3 spawnPosition = GenerateSpawnPosition();

                if (spawnPosition != Vector3.zero)
                {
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
            if ((randomPosition - _agentTransform.position).magnitude > _safeZoneRadius &&
                (randomPosition - _goalTransform.position).magnitude > _safeZoneRadius)
            {
                return randomPosition;
            }
        }
        return Vector3.zero; // Return zero if no valid position is found
    }

    private void DestroySpawnedObstacles()
    {
        foreach (GameObject obj in spawnedObstacles)
        {
            if (obj != null)
            {
                Destroy(obj);
                Debug.Log("Destroyed an obstacle.");
            }
        }
        spawnedObstacles.Clear();
        Debug.Log("Cleared all obstacles.");
    }
}
