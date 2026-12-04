using UnityEngine;

// The imported TV's pivot is offset from its curved screen. Fit its screen
// to the parent display anchor so that the readout sits just above the glass.
[ExecuteAlways, RequireComponent(typeof(MeshFilter))]
public sealed class ConsoleTelevisionModel : MonoBehaviour
{
    private const int ScreenSlot = 2;
    private const float ScreenWidth = 1.65f;

    private void OnEnable()
    {
        Mesh mesh = GetComponent<MeshFilter>().sharedMesh;
        if (mesh == null || !mesh.isReadable || mesh.subMeshCount <= ScreenSlot) return;

        int[] indices = mesh.GetTriangles(ScreenSlot);
        Vector3[] vertices = mesh.vertices;
        Vector2[] uv = mesh.uv;
        Vector3 front = Vector3.zero;
        Vector3 up = Vector3.zero;
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            Vector3 ab = vertices[b] - vertices[a], ac = vertices[c] - vertices[a];
            Vector2 st = uv[b] - uv[a], pq = uv[c] - uv[a];
            Vector3 normal = Vector3.Cross(ab, ac);
            front += normal;
            float determinant = st.x * pq.y - st.y * pq.x;
            if (Mathf.Abs(determinant) > 0.000001f)
                up += ((ac * st.x - ab * pq.x) / determinant).normalized * normal.magnitude;
        }

        Quaternion rotation = Quaternion.Inverse(Quaternion.LookRotation(front, up));
        Bounds surface = new Bounds(rotation * vertices[indices[0]], Vector3.zero);
        foreach (int index in indices) surface.Encapsulate(rotation * vertices[index]);
        float scale = ScreenWidth / surface.size.x;
        transform.localRotation = rotation;
        transform.localScale = Vector3.one * scale;
        transform.localPosition = -scale * new Vector3(surface.center.x, surface.center.y, surface.max.z);
    }
}
