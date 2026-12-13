using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NightPatrol.Editor
{
    /// <summary>
    /// 씬에 이미 만들어진 바깥 나무(이름 Tree, 안에 Trunk)를 새 모양(ProceduralTree)으로 바꾼다.
    /// Generate Floor를 다시 누르지 않아도 됨. 위치·크기는 그대로, Ctrl+Z로 되돌릴 수 있음.
    /// </summary>
    public static class TreeRefreshMenu
    {
        [MenuItem("Night Patrol/바깥 나무 새 모양으로 바꾸기", priority = 40)]
        private static void Refresh()
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t == null || t.name != "Tree") continue;
                if (EditorUtility.IsPersistent(t)) continue;
                var trunk = t.Find("Trunk");
                var old = t.Find("TreeModel");
                if (trunk == null && old == null) continue;

                // 예전 줄기 굵기 = 0.22 × 크기
                float scale = trunk != null ? trunk.localScale.x / 0.22f : old.localScale.x;
                Vector3 p = t.position;
                int variant = Mathf.Abs(Mathf.RoundToInt(p.x * 7f + p.z * 13f)) % ProceduralTree.Variants;

                for (int i = t.childCount - 1; i >= 0; i--)
                    Undo.DestroyObjectImmediate(t.GetChild(i).gameObject);
                var model = ProceduralTree.AddModel(t, scale, variant);
                Undo.RegisterCreatedObjectUndo(model, "바깥 나무 바꾸기");
                EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[나무] {n}그루를 새 모양으로 바꿨습니다. 씬을 저장하세요.");
        }
    }
}
