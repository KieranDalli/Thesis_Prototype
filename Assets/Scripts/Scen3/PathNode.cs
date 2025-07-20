using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI; // Required for NavMesh

public class PathNode : MonoBehaviour
{
    [Header("Pathfinding Settings")]
    public List<PathNode> neighbors = new List<PathNode>();
    public bool isBlocked = false;
    public bool isWalkable = true; // Set via NavMesh check

    private int blockCount = 0;

    void Awake()
    {
        // Automatically determine if this node is placed on a walkable NavMesh area
        NavMeshHit hit;
        if (!NavMesh.SamplePosition(transform.position, out hit, 1.0f, NavMesh.AllAreas))
        {
            isWalkable = false;
        }
        else
        {
            isWalkable = true;
        }
    }

    public float GetCostTo(PathNode other)
    {
        return Vector3.Distance(transform.position, other.transform.position);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Car") || other.CompareTag("Pedestrian"))
        {
            blockCount++;
            isBlocked = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Car") || other.CompareTag("Pedestrian"))
        {
            blockCount = Mathf.Max(0, blockCount - 1);
            if (blockCount == 0)
                isBlocked = false;
        }
    }

    private void OnDrawGizmos()
    {
        // Color node based on walkability and blockage
        if (isBlocked)
            Gizmos.color = Color.red;
        else if (!isWalkable)
            Gizmos.color = Color.gray;
        else
            Gizmos.color = Color.cyan;

        Gizmos.DrawSphere(transform.position, 0.3f);

        // Draw lines to neighbors
        Gizmos.color = Color.yellow;
        foreach (var neighbor in neighbors)
        {
            if (neighbor != null)
                Gizmos.DrawLine(transform.position, neighbor.transform.position);
        }
    }
}
