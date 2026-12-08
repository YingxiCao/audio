using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed class ValleySceneTransition : MonoBehaviour
{
    const float FadeSeconds = 0.4f;
    static ValleySceneTransition active;
    Material material;
    Mesh screen;

    public static bool Begin(int destination, SeasonalAmbience carry)
    {
        if (active) return false;
        var load = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
        if (load == null) return false;
        load.allowSceneActivation = false;
        var holder = new GameObject("Valley scene transition");
        DontDestroyOnLoad(holder);
        active = holder.AddComponent<ValleySceneTransition>();
        active.StartCoroutine(active.Cross(load, carry));
        return true;
    }

    IEnumerator Cross(AsyncOperation load, SeasonalAmbience carry)
    {
        // Keep the source scene visible and tracking while the bell rings and assets load.
        yield return new WaitForSecondsRealtime(1.9f);
        while (load.progress < 0.9f) yield return null;
        CreateOverlay();
        yield return Fade(0, 1);
        if (carry) carry.CarryIntoNextSeason();
        load.allowSceneActivation = true;
        yield return load;
        // Render a full frame of the new scene beneath the opaque overlay.
        yield return null;
        yield return Fade(1, 0);
        Destroy(gameObject);
    }

    void CreateOverlay()
    {
        var shader = Resources.Load<Shader>("ValleyTransitionFade");
        if (!shader || !shader.isSupported) return;
        material = new Material(shader);
        material.SetFloat("_Opacity", 0);
        screen = new Mesh { name = "Valley transition screen" };
        screen.vertices = new[] {
            new Vector3(-1, -1, 0), new Vector3(-1, 1, 0),
            new Vector3(1, 1, 0), new Vector3(1, -1, 0)
        };
        screen.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        // Vertices are submitted in clip space for each eye, independent of head movement.
        screen.bounds = new Bounds(Vector3.zero, Vector3.one * 100000);
        gameObject.AddComponent<MeshFilter>().sharedMesh = screen;
        var overlay = gameObject.AddComponent<MeshRenderer>();
        overlay.sharedMaterial = material;
        overlay.shadowCastingMode = ShadowCastingMode.Off;
        overlay.receiveShadows = false;
        overlay.allowOcclusionWhenDynamic = false;
    }

    IEnumerator Fade(float from, float to)
    {
        if (!material) yield break;
        for (float elapsed = 0; elapsed < FadeSeconds; elapsed += Time.unscaledDeltaTime)
        {
            material.SetFloat("_Opacity", Mathf.Lerp(from, to, elapsed / FadeSeconds));
            yield return null;
        }
        material.SetFloat("_Opacity", to);
        yield return null;
    }

    void OnDestroy()
    {
        if (active == this) active = null;
        if (material) Destroy(material);
        if (screen) Destroy(screen);
    }
}
