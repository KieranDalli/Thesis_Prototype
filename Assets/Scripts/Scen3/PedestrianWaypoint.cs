using UnityEngine;
using System.Collections.Generic;

public class PedestrianWaypoint : MonoBehaviour
{
    [Tooltip("List of possible next waypoints.")]
    public List<PedestrianWaypoint> nextWaypoints;

    private void OnDrawGizmos()
    {
        // Set gizmo color
        Gizmos.color = Color.green;

        // Draw a sphere at the waypoint's position
        Gizmos.DrawSphere(transform.position, 0.5f);

        // Draw lines to next waypoints
        if (nextWaypoints != null)
        {
            foreach (var next in nextWaypoints)
            {
                if (next != null)
                {
                    Gizmos.DrawLine(transform.position, next.transform.position);
                }
            }
        }
    }
}
