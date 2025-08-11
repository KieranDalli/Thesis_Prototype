using UnityEngine;
using System.Linq;

[RequireComponent(typeof(Collider))]
public class GoalTrigger : MonoBehaviour
{
    [SerializeField] private ObjectSpawner _spawner;

    [Header("Identify agents")]
    [SerializeField] private bool _useTag = true;
    [SerializeField] private string _agentTag = "Agent";
    [SerializeField] private Transform[] _agents; // used if _useTag == false

    private void Awake()
    {
        var col = GetComponent<Collider>();
        col.isTrigger = true;

        // sanity: if using explicit list, ensure it’s not empty
        if (!_useTag && (_agents == null || _agents.Length == 0))
            Debug.LogWarning("GoalTrigger: using explicit agents but none assigned.");
    }

    private bool IsTrackedAgent(Transform root)
    {
        if (_useTag) return root.CompareTag(_agentTag);
        if (_agents == null) return false;
        return _agents.Any(a => a != null && (root == a || root.IsChildOf(a)));
    }

    private void OnTriggerEnter(Collider other)
    {
        var root = other.attachedRigidbody ? other.attachedRigidbody.transform : other.transform;
        if (!IsTrackedAgent(root)) return;

        _spawner?.ReportAgentArrived(root);
    }
}
