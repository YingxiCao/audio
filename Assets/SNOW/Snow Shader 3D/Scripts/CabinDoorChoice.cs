using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;
#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(BoxCollider))]
public sealed class CabinDoorChoice : MonoBehaviour
{
    [SerializeField] private bool leaveCabin;
    private CabinDoorPrompt owner;
    private RayInteractable ray;
    private PokeInteractable poke;

    private void Awake()
    {
        owner = GetComponentInParent<CabinDoorPrompt>();
        var box = GetComponent<BoxCollider>();
        var surface = new GameObject("Choice Interaction");
        surface.SetActive(false);
        surface.transform.SetParent(transform, false);
        surface.transform.localPosition = box.center + Vector3.back * box.size.z * .5f;
        surface.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        var colliderSurface = surface.AddComponent<ColliderSurface>();
        colliderSurface.InjectAllColliderSurface(box);
        ray = surface.AddComponent<RayInteractable>();
        ray.InjectAllRayInteractable(colliderSurface);
        var plane = surface.AddComponent<PlaneSurface>();
        plane.InjectAllPlaneSurface(PlaneSurface.NormalFacing.Forward, false);
        var clip = surface.AddComponent<BoundsClipper>();
        clip.Size = box.size;
        var patch = surface.AddComponent<ClippedPlaneSurface>();
        patch.InjectAllClippedPlaneSurface(plane, new IBoundsClipper[] { clip });
        poke = surface.AddComponent<PokeInteractable>();
        poke.InjectAllPokeInteractable(patch);
        surface.SetActive(true);
    }

    private void OnEnable()
    {
        ray.WhenStateChanged += OnSelection;
        poke.WhenStateChanged += OnSelection;
    }

    private void OnDisable()
    {
        ray.WhenStateChanged -= OnSelection;
        poke.WhenStateChanged -= OnSelection;
    }

    private void OnSelection(InteractableStateChangeArgs args)
    {
        if (args.NewState == InteractableState.Select) owner.Choose(leaveCabin);
    }

#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
    private void Update()
    {
        if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame || !Camera.main) return;
        var pointer = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (Physics.Raycast(pointer, out var hit, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide)
            && hit.collider.gameObject == gameObject) owner.Choose(leaveCabin);
    }
#endif
}
