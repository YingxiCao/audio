using UnityEngine;

// Only the guided scenes place the hand-operated bell at the tower.
[DefaultExecutionOrder(200)]
public sealed class GuidedBellPlacement : MonoBehaviour
{
    public Transform towerSteps;
    void Start()
    {
        var frame = transform.Find("Riverside trail bell");
        if (frame && towerSteps)
            frame.SetPositionAndRotation(towerSteps.position, towerSteps.rotation);
    }
}
