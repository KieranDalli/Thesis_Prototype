using UnityEngine;

[RequireComponent(typeof(Collider))]
public class CarCheckpoint : MonoBehaviour
{
    [HideInInspector] public int index;

    private void OnTriggerEnter(Collider other)
    {
        var agent = other.GetComponentInParent<CarDrive>();
        if (agent != null)
        {
            agent.OnCheckpointTriggered(this);
        }
    }
}
