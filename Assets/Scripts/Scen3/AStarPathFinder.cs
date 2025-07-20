using System.Collections.Generic;
using UnityEngine;

public static class AStarPathfinder
{

    public static List<PathNode> FindPath(PathNode start, PathNode goal)
    {
        var openSet = new PriorityQueue<PathNode>();
        var cameFrom = new Dictionary<PathNode, PathNode>();
        var gScore = new Dictionary<PathNode, float>();
        var fScore = new Dictionary<PathNode, float>();

        openSet.Enqueue(start, 0);
        gScore[start] = 0;
        fScore[start] = Heuristic(start, goal);

        while (openSet.Count > 0)
        {
            PathNode current = openSet.Dequeue();

            if (current == goal)
                return ReconstructPath(cameFrom, current);

            foreach (PathNode neighbor in current.neighbors)
            {
                if (neighbor.isBlocked)
                    continue;

                float tentativeG = gScore[current] + current.GetCostTo(neighbor);

                if (!gScore.ContainsKey(neighbor) || tentativeG < gScore[neighbor])
                {
                    cameFrom[neighbor] = current;
                    gScore[neighbor] = tentativeG;
                    fScore[neighbor] = tentativeG + Heuristic(neighbor, goal);

                    if (!openSet.Contains(neighbor))
                        openSet.Enqueue(neighbor, fScore[neighbor]);
                }
            }
        }

        return null; // No path found
    }


    private static float Heuristic(PathNode a, PathNode b)
    {
        return Vector3.Distance(a.transform.position, b.transform.position);
    }

    private static List<PathNode> ReconstructPath(Dictionary<PathNode, PathNode> cameFrom, PathNode current)
    {
        List<PathNode> path = new List<PathNode> { current };
        while (cameFrom.ContainsKey(current))
        {
            current = cameFrom[current];
            path.Insert(0, current);
        }
        return path;
    }
}
