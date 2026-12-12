using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NightPatrol.Editor
{
    /// <summary>
    /// Generate Floor를 다시 누르지 않고 이것만 만든다 (씬의 다른 것은 그대로, Ctrl+Z로 되돌림):
    /// 1공 앞 나무 줄, 2공 뒤 3공학관·공터, 2층 홀 남쪽 비상문 → 유리문, 바깥 나무 정적 표시 끄기 (예전에 만든 종합실험동·도서관은 지움)
    /// </summary>
    public static class CampusExtrasMenu
    {
        [MenuItem("Night Patrol/바깥 건물·나무 만들기 (3공·나무 줄)", priority = 41)]
        private static void Run()
        {
            var gen = Object.FindAnyObjectByType<FloorGenerator>(FindObjectsInactive.Include);
            if (gen == null) { Debug.LogWarning("[3공] 씬에 FloorGenerator가 없습니다."); return; }
            var campus = gen.transform.Find("Campus_Ground");
            if (campus == null) { Debug.LogWarning("[3공] Campus_Ground가 없습니다."); return; }
            var layout = FloorLayoutData.GetLayout(gen.floorNumber);

            // 예전에 만든 것 지우기
            foreach (var name in CampusExtrasBuilder.Roots)
                foreach (var t in campus.GetComponentsInChildren<Transform>(true))
                    if (t != null && t.name == name) Undo.DestroyObjectImmediate(t.gameObject);

            // 바깥 땅 아래 나무는 정적이면 층마다 안 내려감 (예전 메뉴로 바꾼 나무)
            foreach (var t in campus.GetComponentsInChildren<Transform>(true))
                if (t.gameObject.isStatic) { Undo.RecordObject(t.gameObject, "정적 끄기"); t.gameObject.isStatic = false; }

            CampusExtrasBuilder.Build(gen.transform, layout, campus);
            CampusExtrasBuilder.ApplyMaterials(campus);
            foreach (var name in CampusExtrasBuilder.Roots)
                foreach (var t in campus.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) Undo.RegisterCreatedObjectUndo(t.gameObject, "3공학관·나무 줄");

            GlassEmergencyDoor(gen, layout);

            var tiler = gen.GetComponent<TextureTiler>();
            if (tiler != null) tiler.Apply();
            EditorSceneManager.MarkSceneDirty(gen.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[3공] 1공 앞 나무 줄, 3공학관·공터, 2층 유리 비상문을 만들었습니다. 씬을 저장하세요.");
        }

        // 2층 홀 남쪽 비상문: 회색 철문 → 투명 유리 양문 (Id·잠금 그대로)
        private static void GlassEmergencyDoor(FloorGenerator gen, FloorLayoutData.FloorLayout layout)
        {
            var g2 = gen.transform.Find("Floor2_EmergencyDoor");
            if (g2 == null || layout == null) return;
            if (g2.Find("Door_GlassClear") != null) return;
            var old = g2.Find("Door_SteelDouble");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            float span = layout.hallSouth.width, dw = Mathf.Min(1.8f, span - 0.6f);
            var door = DoorBuilder.Build(g2, dw, gen.stairDoorHeight, gen.wallThickness, DoorStyle.GlassClear, gen.doorSettings, "Emergency_2F");
            if (door == null) return;
            door.playerCanUnlock = false;
            door.Id = "F2.EmergencyDoor.01";
            Undo.RegisterCreatedObjectUndo(FindDoorRoot(g2), "2층 유리 비상문");
        }

        private static GameObject FindDoorRoot(Transform g2)
        {
            var t = g2.Find("Door_GlassClear");
            return t != null ? t.gameObject : g2.gameObject;
        }
    }
}
