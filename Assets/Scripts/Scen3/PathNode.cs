using System.Collections.Generic;
using UnityEngine;

public class PathNode : MonoBehaviour
{
    public List<PathNode> neighbors = new List<PathNode>();
    public bool isBlocked = false;

    private int blockCount = 0; // Tracks multiple agents

    private void OnTriggerEnter(Collider other)
    {
        // Check if the object should block the node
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
        Gizmos.color = isBlocked ? Color.red : Color.cyan;
        Gizmos.DrawSphere(transform.position, 2f);

        Gizmos.color = Color.yellow;
        foreach (var neighbor in neighbors)
        {
            if (neighbor != null)
                Gizmos.DrawLine(transform.position, neighbor.transform.position);
        }
    }
}
