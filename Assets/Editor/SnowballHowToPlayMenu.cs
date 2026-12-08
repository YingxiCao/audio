using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Part3.Snowball;

/// <summary>
/// Tools > Part3 Snowball > Add How-To-Play Board.
/// Place an editable board to the right of the piles, facing the player.
/// </summary>
static class SnowballHowToPlayMenu
{
    [MenuItem("Tools/Part3 Snowball/Add How-To-Play Board")]
    static void AddBoard()
    {
        var scene = SceneManager.GetActiveScene();
        var piles = new List<Vector3>();
        Vector3? viewer = null;

        foreach (var root in scene.GetRootGameObjects())
        {
            var existing = root.GetComponentInChildren<SnowballHowToPlay>(true);
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[Part3] This scene already has an instruction board: " + existing.name);
                return;
            }
            foreach (var pile in root.GetComponentsInChildren<SnowPile>(true))
                piles.Add(pile.transform.position);
            if (viewer == null)
                foreach (var cam in root.GetComponentsInChildren<Camera>(true))
                    if (cam.CompareTag("MainCamera")) { viewer = cam.transform.position; break; }
        }

        if (piles.Count == 0)
        {
            EditorUtility.DisplayDialog("Part3 Snowball", "This scene has no SnowPile. Open Part3_SnowballTest first.", "OK");
            return;
        }

        var go = new GameObject("How To Play Board");
        Undo.RegisterCreatedObjectUndo(go, "Add How-To-Play Board");
        var board = go.AddComponent<SnowballHowToPlay>();
        if (board.ComputeAutoPose(piles, viewer, out var pos, out var rot))
            go.transform.SetPositionAndRotation(pos, rot);
        board.autoPlace = false;   // Allow manual placement without recalculating the pose.

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = go;
        EditorGUIUtility.PingObject(go);
        Debug.Log("[Part3] Instruction board placed to the right of the piles. Drag the blue outline in the Scene view to reposition it, then save the scene.");
    }
}
