using System.Collections.Generic;
using UnityEngine;

public class CarAgent : MonoBehaviour
{
    public float moveSpeed = 5f;

    private List<PathNode> path;
    private int currentIndex = 0;
    private float nodeArrivalTime = 0f;

    private int nodesVisited = 0;
    private int carsHit = 0;
    private int pedestriansHit = 0;

    void Start()
    {
        PathNode[] all = Object.FindObjectsByType<PathNode>(FindObjectsSortMode.None);
        path = new List<PathNode>();
        foreach (var node in all)
        {
            if (node.isWalkable)
                path.Add(node);
        }


        ShuffleList(path);

        if (path.Count > 0)
        {
            currentIndex = 0;
            transform.position = path[currentIndex].transform.position;
            nodeArrivalTime = Time.time;
        }
    }

    void Update()
    {
        if (path == null || path.Count == 0) return;

        Vector3 targetPos = path[currentIndex].transform.position;
        transform.position = Vector3.MoveTowards(transform.position, targetPos, moveSpeed * Time.deltaTime);

        Vector3 dir = targetPos - transform.position;
        if (dir != Vector3.zero)
            transform.forward = Vector3.Lerp(transform.forward, dir.normalized, Time.deltaTime * 5f);

        if (Vector3.Distance(transform.position, targetPos) < 0.1f)
        {
            float travelTime = Time.time - nodeArrivalTime;
            Debug.Log($"Node {currentIndex} reached in {travelTime:F2}s — Total nodes visited: {++nodesVisited}");

            nodeArrivalTime = Time.time;

            // Move to next node in path, loop back if at the end
            currentIndex = (currentIndex + 1) % path.Count;
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag("Car"))
        {
            carsHit++;
            Debug.Log($"Hit another car! Total cars hit: {carsHit}");
        }
        else if (collision.collider.CompareTag("Pedestrian"))
        {
            pedestriansHit++;
            Debug.Log($"Hit a pedestrian! Total pedestrians hit: {pedestriansHit}");
        }
    }

    void ShuffleList(List<PathNode> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
