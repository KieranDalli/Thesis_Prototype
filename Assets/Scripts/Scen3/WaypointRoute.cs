using System.Collections.Generic;
using UnityEngine;

public class WaypointRoute : MonoBehaviour
{
    public List<Transform> waypoints = new List<Transform>();
    public bool loop = false;

    public int Count => waypoints?.Count ?? 0;
    public Transform this[int i] => waypoints[i];

    public (Vector3 a, Vector3 b) GetSegment(int index)
    {
        if (Count < 2) return (Vector3.zero, Vector3.zero);
        int i0 = Mathf.Clamp(index, 0, Count - 1);
        int i1 = (i0 == Count - 1) ? (loop ? 0 : i0) : i0 + 1;
        return (waypoints[i0].position, waypoints[i1].position);
    }

    /// Project a world point onto current segment and return:
    /// - along-track scalar s in [0, segmentLength],
    /// - lateral (signed) offset from segment centerline (world XZ plane).
    public void SegmentMetrics(int seg, Vector3 worldPos, out float s, out float segLen, out float lateralSigned, out Vector3 segDir)
    {
        var (A, B) = GetSegment(seg);
        A.y = B.y = worldPos.y;
        Vector3 AB = B - A;
        segLen = Mathf.Max(0.001f, AB.magnitude);
        segDir = AB / segLen;

        Vector3 AP = worldPos - A;
        s = Mathf.Clamp(Vector3.Dot(AP, segDir), 0f, segLen);

        // signed lateral using perp dot (XZ)
        Vector3 right = new Vector3(segDir.z, 0f, -segDir.x); // 90° right
        lateralSigned = Vector3.Dot(AP - segDir * s, right);
    }
}
