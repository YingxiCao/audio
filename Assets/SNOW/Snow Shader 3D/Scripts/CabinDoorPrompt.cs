using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(BoxCollider))]
public sealed class CabinDoorPrompt : MonoBehaviour
{
    [SerializeField] private Transform playerEyes;
    [SerializeField] private TextMeshPro prompt;
    [SerializeField] private Transform outsideLanding;
    [SerializeField] private CabinWallMovement movement;
    [SerializeField] private string targetSceneName = "exhibit2sum_Guided";
    private BoxCollider doorway;
    private bool dismissed;
    private bool leaveRequested;

    private void Awake() => doorway = GetComponent<BoxCollider>();

    private void LateUpdate()
    {
        // Test the tracked player directly so a hand entering the trigger cannot show the prompt.
        if (!prompt || !playerEyes) return;
        Vector3 offset = transform.InverseTransformPoint(playerEyes.position) - doorway.center;
        Vector3 half = doorway.size * .5f;
        bool inside = doorway.enabled && Mathf.Abs(offset.x) <= half.x &&
            Mathf.Abs(offset.y) <= half.y && Mathf.Abs(offset.z) <= half.z;
        if (leaveRequested)
        {
            leaveRequested = false;
            if (!string.IsNullOrEmpty(targetSceneName))
                SceneManager.LoadScene(targetSceneName);
            else if (movement && outsideLanding)
                movement.TeleportTo(outsideLanding.position);
        }
        if (!inside) dismissed = false;
        bool visible = inside && !dismissed;
        if (prompt.gameObject.activeSelf != visible) prompt.gameObject.SetActive(visible);
    }

    public void Choose(bool leave)
    {
        if (dismissed || !prompt.gameObject.activeInHierarchy) return;
        dismissed = true;
        leaveRequested = leave;
    }

    private void OnDisable()
    {
        dismissed = false;
        leaveRequested = false;
        if (prompt) prompt.gameObject.SetActive(false);
    }
}
