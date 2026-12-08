using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Part3.Snowball;

/// <summary>
/// 菜单 Tools → Part3 Snowball → Add How-To-Play Board：
/// 在当前场景雪堆的右边放一块玩法提示牌（朝向玩家），之后可以自己拖动、旋转、改文字。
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
                Debug.Log("[Part3] 场景里已经有玩法提示牌了：" + existing.name);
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
            EditorUtility.DisplayDialog("Part3 Snowball", "当前场景里没有雪堆（SnowPile）。请先打开 Part3_SnowballTest 场景。", "好");
            return;
        }

        var go = new GameObject("How To Play Board");
        Undo.RegisterCreatedObjectUndo(go, "Add How-To-Play Board");
        var board = go.AddComponent<SnowballHowToPlay>();
        if (board.ComputeAutoPose(piles, viewer, out var pos, out var rot))
            go.transform.SetPositionAndRotation(pos, rot);
        board.autoPlace = false;   // 之后就用这个物体自己的位置，可以随便拖

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = go;
        EditorGUIUtility.PingObject(go);
        Debug.Log("[Part3] 已在雪堆右边放了玩法提示牌，Scene 窗口里蓝色框就是它，可以拖动调整位置。记得保存场景。");
    }
}
