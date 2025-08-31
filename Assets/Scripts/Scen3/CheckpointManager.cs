using System.Collections.Generic;
using UnityEngine;

public class CheckpointManager : MonoBehaviour
{
    [Tooltip("Ordered list of checkpoint triggers (first -> last)")]
    public List<CarCheckpoint> checkpoints = new List<CarCheckpoint>();

    public int Count => checkpoints.Count;

    public CarCheckpoint Get(int index)
    {
        if (checkpoints.Count == 0) return null;
        index = Mathf.Clamp(index, 0, checkpoints.Count - 1);
        return checkpoints[index];
    }

    private void OnValidate()
    {
        for (int i = 0; i < checkpoints.Count; i++)
        {
            if (checkpoints[i] != null) checkpoints[i].index = i;
        }
    }
}
