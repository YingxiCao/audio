using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Upgrade the open scene too: its mixer placement may not have been saved yet.
[InitializeOnLoad]
internal sealed class SnowMixerMigration : IProcessSceneWithReport
{
    const string Demo = "Assets/SNOW/Snow Shader 3D/Scene/Demo.unity";
    const string Model = "Assets/SNOW/Snow Shader 3D/models/controller.fbx";
    static readonly string[] Caps = { "001", "002", "003", "004", "007" };
    static readonly string[] Tracks = { "005", "004", "003", "002", "006" };

    static SnowMixerMigration()
    {
        EditorApplication.delayCall += () => UpgradeOpenScene(SceneManager.GetSceneByPath(Demo));
        EditorSceneManager.sceneOpened += (scene, mode) => UpgradeOpenScene(scene);
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                UpgradeOpenScene(SceneManager.GetSceneByPath(Demo));
        };
    }

    static void UpgradeOpenScene(Scene scene)
    {
        if (!EditorApplication.isPlaying && scene.IsValid() && scene.isLoaded && scene.path == Demo && Upgrade(scene))
            EditorSceneManager.MarkSceneDirty(scene);
    }

    public int callbackOrder => 0;
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (scene.path == Demo) Upgrade(scene);
    }

    static bool Upgrade(Scene scene)
    {
        var roots = scene.GetRootGameObjects();
        var console = roots.SelectMany(r => r.GetComponentsInChildren<WorkstationConsole>(true)).FirstOrDefault();
        if (!console || console.levers.Length != 5 || !console.levers[0] ||
            !console.levers[0].name.StartsWith("Slider_")) return false;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        if (!prefab) throw new InvalidOperationException("Snow mixer model is missing: " + Model);
        var all = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
        var mixer = all.FirstOrDefault(t => PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) == prefab);
        // An unpacked instance still has the original FBX mesh names.
        if (!mixer)
        {
            var cap = all.FirstOrDefault(t => t.name == "dj-mixer_4.001");
            for (var t = cap; t && !mixer; t = t.parent)
                if (t.GetComponentsInChildren<MeshFilter>(true).Any(m => m.name == "dj-mixer_4.007"))
                    mixer = t;
        }
        if (!mixer)
        {
            mixer = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).transform;
            mixer.SetPositionAndRotation(console.levers[2].transform.position, console.transform.rotation * Quaternion.Euler(0, 180, 0));
            mixer.localScale *= 2f;
        }

        var meshes = mixer.GetComponentsInChildren<MeshFilter>(true);
        MeshFilter Part(string name) => meshes.Single(m => m.name == name);
        var button = Part("dj-mixer_5");
        var preview = console.transform.Find("Original Footsteps - 3 Seconds");
        var handles = Caps.Select(n => Part("dj-mixer_4." + n)).ToArray();
        var rails = Tracks.Select(n => Part("dj-mixer_2." + n)).ToArray();
        if (!preview || console.levers.Any(l => !l))
            throw new InvalidOperationException("Missing original snow workstation bindings.");

        Vector3 across = Center(handles[4]) - Center(handles[0]);
        for (int i = 0; i < handles.Length; i++)
        {
            var cap = handles[i];
            var rail = rails[i];
            Vector3 axis = LongAxis(rail);
            if (Vector3.Dot(axis, Center(rail) - Center(button)) < 0) axis = -axis;
            Vector3 up = Vector3.Cross(axis, across).normalized;
            if (Vector3.Dot(up, mixer.up) < 0) up = -up;
            float travel = Radius(rail, axis) - Radius(cap, axis);
            if (travel <= 0) throw new InvalidOperationException("Invalid mixer rail: " + rail.name);
            Vector3 mid = cap.transform.position + axis * Vector3.Dot(Center(rail) - Center(cap), axis);
            var parent = cap.transform.parent;
            var control = cap.gameObject.AddComponent<SliderControl>();
            EditorUtility.CopySerialized(console.levers[i], control);
            control.SetRail(parent.InverseTransformPoint(mid - axis * travel),
                parent.InverseTransformPoint(mid + axis * travel),
                parent.localToWorldMatrix.transpose.MultiplyVector(up).normalized);
            var box = cap.gameObject.AddComponent<BoxCollider>();
            box.center = cap.sharedMesh.bounds.center;
            box.size = cap.sharedMesh.bounds.size;
            console.levers[i].gameObject.SetActive(false);
            console.levers[i] = control;
            if (i == 0)
            {
                // Keep the preview button's existing manager reference and cooldown.
                preview.SetParent(mixer, true);
                preview.SetPositionAndRotation(Center(button), Quaternion.LookRotation(axis, up));
                preview.GetComponent<Renderer>().enabled = false;
                var hit = preview.GetComponent<BoxCollider>();
                hit.center = Vector3.zero;
                var scale = preview.lossyScale;
                hit.size = new Vector3(2 * Radius(button, preview.right) / Mathf.Abs(scale.x),
                    2 * Radius(button, preview.up) / Mathf.Abs(scale.y), 2 * Radius(button, preview.forward) / Mathf.Abs(scale.z));
            }
        }
        foreach (Transform child in console.transform)
            if (child.name.StartsWith("SliderTrack_") || child.name.StartsWith("Desk_") ||
                child.name.StartsWith("Monitor_") || child.name.StartsWith("Screen_") ||
                child.name.StartsWith("SnowPile_") || child.name.StartsWith("NumLabel_") || child.name == "SnowLabel")
                child.gameObject.SetActive(false);

        var labels = console.GetComponent<WorkstationLabels>();
        labels.showNumbers = false;
        labels.showSnowLabel = false;
        EditorUtility.SetDirty(labels);
        EditorUtility.SetDirty(console);
        for (Transform t = console.transform; t; t = t.parent) t.gameObject.SetActive(true);
        return true;
    }

    static Vector3 Center(MeshFilter part) => part.transform.TransformPoint(part.sharedMesh.bounds.center);

    static Vector3[] Extents(MeshFilter part)
    {
        Vector3 e = part.sharedMesh.bounds.extents;
        return new[] { part.transform.TransformVector(Vector3.right * e.x),
            part.transform.TransformVector(Vector3.up * e.y), part.transform.TransformVector(Vector3.forward * e.z) };
    }

    static Vector3 LongAxis(MeshFilter part) => Extents(part).OrderByDescending(v => v.sqrMagnitude).First().normalized;
    static float Radius(MeshFilter part, Vector3 axis) => Extents(part).Sum(v => Mathf.Abs(Vector3.Dot(v, axis)));
}
