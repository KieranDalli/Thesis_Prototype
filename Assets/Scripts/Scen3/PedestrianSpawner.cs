using UnityEngine;
using System.Collections.Generic;

public class PedestrianSpawner : MonoBehaviour
{
    [Tooltip("List of pedestrian prefabs to spawn randomly.")]
    public List<GameObject> pedestrianPrefabs;

    public PedestrianWaypoint startingWaypoint;
    public float spawnInterval = 5f;
    public int maxPedestrians = 15;

    private float timer = 0f;
    private int spawnedCount = 0;

    void Update()
    {
        timer += Time.deltaTime;

        if (timer >= spawnInterval && spawnedCount < maxPedestrians)
        {
            SpawnPedestrian();
            timer = 0f;
        }
    }

    void SpawnPedestrian()
    {
        if (pedestrianPrefabs.Count == 0) return;

        // Choose a random prefab
        GameObject chosenPrefab = pedestrianPrefabs[Random.Range(0, pedestrianPrefabs.Count)];

        GameObject newPedestrian = Instantiate(chosenPrefab, startingWaypoint.transform.position, Quaternion.identity);
        PedestrianAI ai = newPedestrian.GetComponent<PedestrianAI>();
        if (ai != null)
        {
            ai.currentWaypoint = startingWaypoint;
        }

        spawnedCount++;
    }
}
