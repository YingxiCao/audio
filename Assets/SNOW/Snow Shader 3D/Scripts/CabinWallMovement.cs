using Oculus.Interaction.Locomotion;
using UnityEngine;
using MetaCharacter = Oculus.Interaction.Locomotion.CharacterController;

// Validate the displacement of the tracked player as well as the SDK's moving capsule.
[DefaultExecutionOrder(10000)]
public sealed class CabinWallMovement : MonoBehaviour
{
    [SerializeField] private Transform rig;
    [SerializeField] private Transform eyes;
    [SerializeField] private Transform wallGroup;
    [SerializeField] private BoxCollider[] stationBodies = new BoxCollider[0];
    private BoxCollider[] walls;

    private FirstPersonLocomotor locomotor;
    private MetaCharacter character;
    private Vector3 previous;
    private bool positioned;
    private bool waitingForSpawn = true;
    private Vector3? requestedLanding;
    private const float Skin = .005f;

    private void OnEnable()
    {
        locomotor = rig ? rig.GetComponentInChildren<FirstPersonLocomotor>(true) : null;
        if (!wallGroup || !eyes || !locomotor || !locomotor.TryGetComponent(out character))
        {
            Debug.LogError("Cabin wall movement requires the tracked eyes and Meta player controller.", this);
            enabled = false;
            return;
        }
        previous = eyes.position;
        positioned = true;
        walls = wallGroup.GetComponentsInChildren<BoxCollider>(true);
        int wallCount = walls.Length;
        System.Array.Resize(ref walls, wallCount + stationBodies.Length);
        stationBodies.CopyTo(walls, wallCount);
        locomotor.WhenLocomotionEventHandled += OnLocomotion;
        Application.onBeforeRender += ConstrainMovement;
    }

    private void OnDisable()
    {
        if (locomotor) locomotor.WhenLocomotionEventHandled -= OnLocomotion;
        Application.onBeforeRender -= ConstrainMovement;
    }

    private void OnLocomotion(LocomotionEvent movement, Pose delta)
    {
        if (movement.Translation != LocomotionEvent.TranslationType.Absolute) return;
        Vector3 target = movement.Pose.position;
        if (requestedLanding.HasValue && (target - requestedLanding.Value).sqrMagnitude < .000001f)
            requestedLanding = null;
        else if (waitingForSpawn && (target - transform.position).sqrMagnitude < .000001f)
            waitingForSpawn = false;
        else return;
        positioned = false;
    }

    public void TeleportTo(Vector3 feetPosition)
    {
        requestedLanding = feetPosition;
        locomotor.HandleLocomotionEvent(new LocomotionEvent(0, new Pose(feetPosition, Quaternion.identity),
            LocomotionEvent.TranslationType.Absolute, LocomotionEvent.RotationType.None));
    }

    private void LateUpdate()
    {
        ConstrainMovement();
    }

    private void Update()
    {
        if (positioned) return;
        previous = eyes.position;
        positioned = true;
    }

    private void ConstrainMovement()
    {
        if (!positioned) return;
        Vector3 goal = eyes.position;
        Vector3 allowed = new Vector3(previous.x, goal.y, previous.z);
        Vector3 remaining = goal - allowed;
        float radius = character.Radius;
        for (int i = 0; i < 4 && remaining.sqrMagnitude > 1e-10f; i++)
        {
            float first = 1f;
            float push = 0f;
            Vector3 normal = Vector3.zero;
            foreach (var wall in walls)
            {
                if (!wall || !wall.enabled || !wall.gameObject.activeInHierarchy) continue;
                Bounds bounds = wall.bounds;
                if (goal.y + radius < bounds.min.y || goal.y - character.Height > bounds.max.y) continue;
                var t = wall.transform;
                Vector3 offset = allowed - t.TransformPoint(wall.center);
                Vector3 size = Vector3.Scale(wall.size, t.lossyScale);
                // The mixer is tilted. Project the entire box onto the floor so a
                // collision along its sloping sides never moves the rig vertically.
                Vector3 forward = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude < .5f) forward = Vector3.ProjectOnPlane(t.up, Vector3.up).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                float WidthAlong(Vector3 axis) => Mathf.Abs(Vector3.Dot(axis, t.right) * size.x)
                    + Mathf.Abs(Vector3.Dot(axis, t.up) * size.y) + Mathf.Abs(Vector3.Dot(axis, t.forward) * size.z);
                Vector2 half = new Vector2(WidthAlong(right), WidthAlong(forward)) * .5f
                    + Vector2.one * (radius + Skin);
                Vector2 start = new Vector2(Vector3.Dot(offset, right), Vector3.Dot(offset, forward));
                Vector2 delta = new Vector2(Vector3.Dot(remaining, right), Vector3.Dot(remaining, forward));
                if (!SweepWall(start, delta, half, out float time, out var localNormal, out float depth)
                    || time > first) continue;
                first = time;
                normal = right * localNormal.x + forward * localNormal.y;
                push = depth;
            }
            allowed += remaining * first;
            if (normal == Vector3.zero) break;
            allowed += normal * (push + .0001f);
            remaining = Vector3.ProjectOnPlane(remaining * (1f - first), normal);
        }
        previous = allowed;
        Vector3 correction = allowed - goal;
        if (correction.sqrMagnitude < 1e-10f) return;

        Vector3 body = character.Pose.position;
        rig.position += correction;
        // The rig can parent the SDK capsule. Keep both on the reachable side.
        character.SetPosition(new Vector3(allowed.x, body.y, allowed.z));
    }

    // Sweep the centre against a solid box expanded by the player's radius.
    // If already touching, use the starting side even for a step longer than the wall is thick.
    internal static bool SweepWall(Vector2 start, Vector2 delta, Vector2 half,
        out float time, out Vector2 normal, out float penetration)
    {
        time = 0f;
        penetration = 0f;
        normal = Vector2.zero;
        Vector2 clearance = half - new Vector2(Mathf.Abs(start.x), Mathf.Abs(start.y));
        if (clearance.x >= 0f && clearance.y >= 0f)
        {
            int axis = clearance.x < clearance.y ? 0 : 1;
            normal[axis] = Mathf.Sign(start[axis]);
            penetration = clearance[axis];
            return Vector2.Dot(delta, normal) < 0f;
        }

        float exit = 1f;
        for (int axis = 0; axis < 2; axis++)
        {
            if (Mathf.Abs(delta[axis]) < 1e-8f)
            {
                if (clearance[axis] < 0f) return false;
                continue;
            }
            float near = (-half[axis] - start[axis]) / delta[axis];
            float far = (half[axis] - start[axis]) / delta[axis];
            float entry = Mathf.Min(near, far);
            if (entry > time)
            {
                time = entry;
                normal = Vector2.zero;
                normal[axis] = -Mathf.Sign(delta[axis]);
            }
            exit = Mathf.Min(exit, Mathf.Max(near, far));
            if (time > exit) return false;
        }
        return normal != Vector2.zero;
    }
}
