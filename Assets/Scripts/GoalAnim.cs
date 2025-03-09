using UnityEngine;

public class GoalAnim : MonoBehaviour
{
    public float degreesPerSecond = 15.0f;

    // Update is called once per frame
    void Update()
    {
        // Spin object around Y-Axis
        transform.Rotate(new Vector3(0f, Time.deltaTime * degreesPerSecond, 0f), Space.World);
    }
}
