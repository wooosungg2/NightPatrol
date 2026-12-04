using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NightPatrol.Exterior;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/03 아래층 외벽: 지금 층 바닥 판 윤곽을 따라 땅까지 (5층 4개 층 ~ 2층 1개 층, 1층 숨김), 충돌체 없음.
    // 00_23i: 위층·처마·지금 층 외장 (순찰용 외관, 씬 맨 위의 PatrolFacade (runtime))
    public class LowerFloorsTests
    {
        private const string FacadeName = "PatrolFacade (runtime)";
        private readonly List<GameObject> created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            // 순찰용 외관은 LowerFloors 밖(씬 맨 위)에 있음 → 먼저 바로 지워 다음 테스트가 남은 것을 찾지 않게
            foreach (var g in SceneManager.GetActiveScene().GetRootGameObjects())
                if (g.name == FacadeName) Object.DestroyImmediate(g);
            foreach (var go in created)
                if (go != null) Object.DestroyImmediate(go);
            created.Clear();
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        private static GameObject Slab(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            return go;
        }

        private static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static GameObject PatrolFacade() =>
            SceneManager.GetActiveScene().GetRootGameObjects().Single(g => g.name == FacadeName);

        private static Bounds WorldBounds(GameObject parent, string child) =>
            parent.transform.Find(child).GetComponent<MeshRenderer>().bounds;

        private static Mesh MeshOf(Transform parent, string child) =>
            parent.Find(child).GetComponent<MeshFilter>().sharedMesh;

        // 창 그림 판(사각형 하나 = 꼭짓점 4개) 중 normal 쪽을 보고 x를 지나는 판의 윗단 (층 꼭대기 기준)
        private static float TopAt(Mesh facade, Vector3 normal, float x)
        {
            var v = facade.vertices;
            var n = facade.normals;
            for (int b = 0; b + 4 <= v.Length; b += 4)
            {
                if (n[b] != normal) continue;
                float x0 = Mathf.Min(v[b].x, v[b + 1].x), x1 = Mathf.Max(v[b].x, v[b + 1].x);
                if (x < x0 || x > x1) continue;
                return Mathf.Max(Mathf.Max(v[b].y, v[b + 1].y), Mathf.Max(v[b + 2].y, v[b + 3].y));
            }
            Assert.Fail($"{normal} 쪽 x {x}m를 지나는 판 없음");
            return 0f;
        }

        // 합친 상자 메시(상자 하나 = 꼭짓점 24개)에서 가운데가 x 근처이고 z가 outsideZ보다 바깥인 상자의 밑면
        private static float BoxBottomAt(Mesh boxes, float x, float outsideZ)
        {
            var v = boxes.vertices;
            for (int b = 0; b + 24 <= v.Length; b += 24)
            {
                var box = new Bounds(v[b], Vector3.zero);
                for (int i = 1; i < 24; i++) box.Encapsulate(v[b + i]);
                if (Mathf.Abs(box.center.x - x) < 0.2f && box.center.z > outsideZ) return box.min.y;
            }
            Assert.Fail($"x {x}m 바깥 상자 없음");
            return 0f;
        }

        [UnityTest]
        public IEnumerator ShowsOneLessThanTheFloor_AndNothingOnTheGroundFloor()
        {
            var root = New(LowerFloors.FloorRootName);
            Slab(root.transform, "Floor", new Vector3(5f, -0.05f, 2f), new Vector3(10f, 0.1f, 4f));
            Slab(root.transform, "Corridor_Floor_0", new Vector3(13f, -0.05f, 2f), new Vector3(6f, 0.1f, 4f));
            Slab(root.transform, "Desk", new Vector3(3f, 0.7f, 2f), new Vector3(1f, 0.05f, 1f));   // 바닥 판 아님 (높이)
            var lower = New("LowerFloors").AddComponent<LowerFloors>();
            yield return null;   // Start

            Assert.AreEqual(4, lower.Runs.Count, "두 판이 한 사각형 (0~16 × 0~4)");
            lower.Show(5);
            Assert.AreEqual(4, lower.VisibleFloors, "5층: 아래 4개 층");
            Assert.AreEqual(LowerFloors.MaxFloorsBelow, lower.transform.childCount);
            Assert.IsTrue(lower.transform.GetChild(3).gameObject.activeSelf);
            Assert.AreEqual(-3 * 3.6f, lower.transform.GetChild(3).position.y, 0.01f, "4번째 아래층 꼭대기 = 바닥 - 3층");
            lower.Show(2);
            Assert.AreEqual(1, lower.VisibleFloors);
            Assert.IsTrue(lower.transform.GetChild(0).gameObject.activeSelf);
            Assert.IsFalse(lower.transform.GetChild(1).gameObject.activeSelf);
            lower.Show(1);
            Assert.AreEqual(0, lower.VisibleFloors, "1층은 생성기의 1층 건물");
            Assert.IsEmpty(lower.GetComponentsInChildren<Collider>(true), "충돌체 없음 (촬영 가림·이동에 안 걸림)");
            Assert.IsNotEmpty(lower.GetComponentsInChildren<MeshRenderer>(true));
        }

        // 12/03 사용자 "창으로 옆에서 보면 뼈대(띠·기둥)만 있고 텅 빔": 창 그림 판이 바깥에서 보이고, 모서리에서 옆 면까지 이어지고, 안쪽은 어두운 면
        [UnityTest]
        public IEnumerator Facade_IsSeenFromOutside_MeetsAtCorners_AndIsDarkInside()
        {
            var root = New(LowerFloors.FloorRootName);
            Slab(root.transform, "Floor", new Vector3(5f, -0.05f, 2f), new Vector3(10f, 0.1f, 4f));
            var lower = New("LowerFloors").AddComponent<LowerFloors>();
            yield return null;   // Start

            var below = lower.transform.GetChild(0);
            var facade = below.Find("Facade").GetComponent<MeshFilter>().sharedMesh;
            var inside = below.Find("Inside").GetComponent<MeshFilter>().sharedMesh;
            AssertFacesAlongNormals(facade);
            AssertFacesAlongNormals(inside);
            var center = new Vector3(5f, 0f, 2f);
            var v = facade.vertices;
            var n = facade.normals;
            float minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < v.Length; i++)
            {
                Assert.Greater(Vector3.Dot(n[i], new Vector3(v[i].x, 0f, v[i].z) - center), 0f, $"창 그림 판 {i}: 건물 밖을 봄");
                if (n[i] != Vector3.back) continue;
                minX = Mathf.Min(minX, v[i].x);
                maxX = Mathf.Max(maxX, v[i].x);
            }
            // 레이가 맞힐 벽이 없어 면 = 윤곽선 + 0.15m. 남쪽 판이 서쪽·동쪽 판의 면까지 가야 모서리에 틈이 없음
            Assert.AreEqual(-0.15f, minX, 0.01f, "서쪽 면까지");
            Assert.AreEqual(10.15f, maxX, 0.01f, "동쪽 면까지");
            v = inside.vertices;
            n = inside.normals;
            for (int i = 0; i < v.Length; i++)
                Assert.Less(Vector3.Dot(n[i], new Vector3(v[i].x, 0f, v[i].z) - center), 0f, $"안쪽 면 {i}: 건물 안을 봄");
            Assert.AreEqual(facade.vertexCount, inside.vertexCount, "창 그림 판마다 안쪽 면");
        }

        // 00_23i: 순찰 층은 늘 다섯 층 건물 — 위층(4층 1개 ~ 2층 3개), 창 위 48cm 처마(밑면이 보이게), 5층 천장 위는 얇은 지붕 테두리.
        // 1층(엔딩)은 씬의 진짜 건물이라 통째로 숨김. 충돌체·그림자 없음
        [UnityTest]
        public IEnumerator UpperFloors_MakeFiveStoreys_WithAnEaveOverTheWindows_AndARoofEdgeOnTop()
        {
            var root = New(LowerFloors.FloorRootName);
            Slab(root.transform, "Floor", new Vector3(5f, -0.05f, 2f), new Vector3(10f, 0.1f, 4f));
            var lower = New("LowerFloors").AddComponent<LowerFloors>();
            yield return null;   // Start (층 진행이 없으면 1층처럼)

            const float H = FacadeKit.FloorHeight;
            var facade = PatrolFacade();
            Assert.IsFalse(facade.activeSelf, "층 진행이 없으면 1층처럼 숨김");
            var above = new[] { 1, 2, 3 }.Select(k => facade.transform.Find($"Above_{k}").gameObject).ToArray();
            var eave = facade.transform.Find("SlabAboveWindows").gameObject;
            var roof = facade.transform.Find("RoofEdge").gameObject;

            lower.Show(5);
            Assert.IsTrue(facade.activeSelf);
            Assert.IsFalse(above.Any(a => a.activeSelf), "5층: 위층 없음");
            Assert.IsTrue(roof.activeSelf, "5층 천장 위는 지붕 테두리");
            Assert.IsFalse(eave.activeSelf);
            Assert.IsNull(roof.transform.Find("Brick"), "지붕 테두리 위로는 벽 없음");
            var edge = WorldBounds(roof, "Concrete");
            Assert.AreEqual(3.02f, edge.min.y, 0.01f, "천장(3m) 바로 위");
            Assert.AreEqual(-0.15f - 0.18f, edge.min.z, 0.01f, "벽 면(윤곽선 -0.15m)에서 띠만큼(18cm)");

            lower.Show(4);
            Assert.IsTrue(above[0].activeSelf, "4층: 5층 하나");
            Assert.IsFalse(above[1].activeSelf);
            Assert.IsTrue(eave.activeSelf);
            Assert.IsFalse(roof.activeSelf);
            var fifth = WorldBounds(above[0], "Facade");
            Assert.AreEqual(H, fifth.min.y, 0.01f, "바로 위층은 이 층 꼭대기부터");
            Assert.AreEqual(2f * H, fifth.max.y, 0.01f);
            var ledge = WorldBounds(eave, "Concrete");
            Assert.AreEqual(3.02f, ledge.min.y, 0.01f, "처마는 천장 바로 위");
            Assert.AreEqual(3.17f, ledge.max.y, 0.01f);
            Assert.AreEqual(-0.15f - 0.48f, ledge.min.z, 0.01f, "벽 면에서 48cm 밖으로");
            Assert.AreEqual(H, WorldBounds(eave, "Brick").max.y, 0.01f, "처마 위는 다음 층 바닥까지 막힘");

            lower.Show(2);
            Assert.IsTrue(above.All(a => a.activeSelf), "2층: 3·4·5층");
            Assert.AreEqual(4f * H, WorldBounds(above[2], "Facade").max.y, 0.01f, "맨 위 = 5층 꼭대기");
            Assert.AreEqual(1, lower.VisibleFloors);

            lower.Show(1);
            Assert.IsFalse(facade.activeSelf, "1층(엔딩)은 씬의 진짜 건물");
            Assert.IsEmpty(facade.GetComponentsInChildren<Collider>(true), "충돌체 없음 (촬영 가림·이동에 안 걸림)");
            var renderers = facade.GetComponentsInChildren<MeshRenderer>(true);
            Assert.IsNotEmpty(renderers);
            Assert.IsTrue(renderers.All(r => r.shadowCastingMode == ShadowCastingMode.Off), "그림자 없음");
        }

        // 00_23i: 계단실은 이 높이 바닥 판이 중간참 때문에 반만 → 천장으로 윤곽을 채움. 동쪽 계단 창은 바닥 1.7m 아래부터라
        // 바로 아래층 외벽만 그 창 앞을 창 아래 틀까지 비우고(창 그림 판이 진짜 창을 안 덮게), 처마는 창 위 틀 위로
        [UnityTest]
        public IEnumerator StairWindow_BelowTheFloor_IsLeftOpen_OnlyInTheStoreyRightBelow()
        {
            var root = New(LowerFloors.FloorRootName);
            Slab(root.transform, "Floor", new Vector3(5f, -0.05f, 2f), new Vector3(10f, 0.1f, 4f));   // 0~10 × 0~4
            var stair = Group(root.transform, "Stair-E");
            Slab(stair, "Ceiling", new Vector3(12f, 3.65f, 2f), new Vector3(4f, 0.1f, 4f));          // 계단실 10~14
            var glass = Slab(Group(Group(stair, "Stairwell"), "Window"), "Glass",
                new Vector3(12f, 0.65f, 3.92f), new Vector3(3f, 4.7f, 0.02f));                      // 북쪽 면, x 10.5~13.5, y -1.7~3.0
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            var lower = New("LowerFloors").AddComponent<LowerFloors>();
            yield return null;

            Assert.IsTrue(lower.Runs.Any(r => !r.AlongX && Mathf.Abs(r.Line - 14f) < 0.01f), "계단실 천장까지 한 건물 (0~14m)");
            lower.Show(5);
            var right = MeshOf(lower.transform.GetChild(0), "Facade");
            var next = MeshOf(lower.transform.GetChild(1), "Facade");
            Assert.AreEqual(-1.76f, TopAt(right, Vector3.forward, 12f), 0.01f, "바로 아래층: 계단 창 앞은 창 아래 틀(6cm 아래)까지만");
            Assert.AreEqual(0f, TopAt(right, Vector3.forward, 5f), 0.01f, "창 밖 구간은 바닥까지");
            Assert.AreEqual(0f, TopAt(right, Vector3.back, 12f), 0.01f, "반대쪽 면은 그대로");
            Assert.AreEqual(0f, TopAt(next, Vector3.forward, 12f), 0.01f, "그 아래층은 창이 안 닿아 그대로");

            lower.Show(4);
            var ledges = MeshOf(PatrolFacade().transform, "SlabAboveWindows/Concrete");
            Assert.AreEqual(3.06f, BoxBottomAt(ledges, 12f, 4.15f), 0.01f, "처마는 창 위 틀(3.0m + 6cm) 위로 (창을 안 가림)");
        }

        // 00_23i: 지금 층은 생성기가 실제로 막아 둔 바깥벽 조각에만 벽돌 외장(긴 벽은 3m 칸마다 기둥)과 창 아래 콘크리트 창턱.
        // 방 칸막이는 안 덮음. 홀 남쪽 창과 2층 비상문(5층 씬에서는 꺼져 있음)은 따로 만들어 2층에서만 비상문 쪽을 보임
        [UnityTest]
        public IEnumerator Cladding_OnlyOnOuterWallPieces_AndTheEmergencyDoorSideOnlyOn2F()
        {
            var root = New(LowerFloors.FloorRootName);
            Slab(root.transform, "Floor", new Vector3(5f, -0.05f, 2f), new Vector3(10f, 0.1f, 4f));   // 0~10 × 0~4
            var room = Group(root.transform, "R01");
            Slab(room, "Wall_N", new Vector3(4f, 1.5f, 4f), new Vector3(6f, 3f, 0.2f));        // 북쪽 바깥벽 x 1~7, 바깥 면 z 4.1
            Slab(room, "Wall_Below", new Vector3(8f, 0.45f, 4f), new Vector3(2f, 0.9f, 0.2f));  // 창 아래 벽 x 7~9
            Slab(room, "Wall_E", new Vector3(5f, 1.5f, 2f), new Vector3(0.2f, 3f, 2f));         // 방 칸막이 (바깥벽과 직각, z 1~3)
            var hall = Group(root.transform, "Window_Hall_S");
            Slab(hall, "Head", new Vector3(3.5f, 2.7f, 0f), new Vector3(2f, 0.6f, 0.2f));       // 홀 남쪽 창 위 벽 x 2.5~4.5
            var exit = Group(root.transform, "Floor2_EmergencyDoor");
            Slab(exit, "Wall_L", new Vector3(7f, 1.5f, 0f), new Vector3(1f, 3f, 0.2f));         // 비상문 옆 벽 x 6.5~7.5
            exit.gameObject.SetActive(false);   // 5층 씬에서는 꺼져 있음
            var lower = New("LowerFloors").AddComponent<LowerFloors>();
            yield return null;

            lower.Show(3);
            var facade = PatrolFacade();
            var brick = WorldBounds(facade, "BrickCladding");
            Assert.AreEqual(1f, brick.min.x, 0.01f, "바깥벽(1~7m)과 창 아래 벽(7~9m)에만");
            Assert.AreEqual(9f, brick.max.x, 0.01f);
            Assert.AreEqual(0f, brick.min.y, 0.01f);
            Assert.AreEqual(3f, brick.max.y, 0.01f, "벽 높이까지");
            Assert.AreEqual(4.1f, brick.min.z, 0.01f, "벽 바깥 면부터 (칸막이 z 1~3은 안 덮음)");
            Assert.AreEqual(4.1f + 0.13f, brick.max.z, 0.01f, "긴 벽에는 3m 칸마다 벽돌 기둥");
            var sills = WorldBounds(facade, "WindowSills");
            Assert.AreEqual(7f, sills.min.x, 0.01f, "창 아래 벽 위에만 창턱");
            Assert.AreEqual(9f, sills.max.x, 0.01f);
            Assert.AreEqual(0.9f, sills.max.y, 0.01f);
            Assert.AreEqual(4.1f + 0.24f, sills.max.z, 0.01f);

            var window = facade.transform.Find("SouthHallWindow").gameObject;
            var door = facade.transform.Find("EmergencyDoor").gameObject;
            Assert.IsTrue(window.activeSelf, "3층: 홀 남쪽 창");
            Assert.IsFalse(door.activeSelf);
            var head = WorldBounds(window, "BrickCladding");
            Assert.AreEqual(2.5f, head.min.x, 0.01f);
            Assert.AreEqual(2.4f, head.min.y, 0.01f, "창 위 벽만");
            Assert.AreEqual(-0.1f - 0.04f, head.min.z, 0.01f, "남쪽 면 바깥으로");

            lower.Show(2);
            Assert.IsFalse(window.activeSelf, "2층은 그 자리가 비상문");
            Assert.IsTrue(door.activeSelf);
            var side = WorldBounds(door, "BrickCladding");
            Assert.AreEqual(6.5f, side.min.x, 0.01f, "꺼져 있던 비상문 옆 벽도 제자리 (충돌 상자로 잼)");
            Assert.AreEqual(7.5f, side.max.x, 0.01f);
            Assert.AreEqual(3f, side.max.y, 0.01f);

            lower.Show(4);
            Assert.IsTrue(window.activeSelf, "다시 다른 층이면 창");
            Assert.IsFalse(door.activeSelf);
        }

        // 12/04 00_23j: 지금 층의 막힌 바깥벽에도 위아래층과 같은 줄에 창 그림 (창 한 칸이 온전히 들어가는 벽만 — 창 아래 벽·좁은 벽은 없음).
        // 계단실 벽은 반 층 아래까지 내려가도 외장은 이 층 바닥에서 끝남 (바로 아래층 창 그림을 덮지 않게)
        [UnityTest]
        public IEnumerator ClosedWalls_GetWindowsInLineWithOtherFloors_AndStairCladdingStopsAtTheFloor()
        {
            var root = New(LowerFloors.FloorRootName);
            Slab(root.transform, "Floor", new Vector3(5f, -0.05f, 2f), new Vector3(10f, 0.1f, 4f));   // 0~10 × 0~4
            var band = Slab(root.transform, "WindowBand", new Vector3(5f, 20f, 2f), Vector3.one);     // 창 그림 재질 (게임에서는 1층 건물의 WindowBand)
            Object.DestroyImmediate(band.GetComponent<Collider>());
            var room = Group(root.transform, "R01");
            Slab(room, "Wall_N", new Vector3(4f, 1.5f, 4f), new Vector3(6f, 3f, 0.2f));        // 막힌 바깥벽 x 1~7
            Slab(room, "Wall_Below", new Vector3(8f, 0.45f, 4f), new Vector3(2f, 0.9f, 0.2f));  // 창 아래 벽 x 7~9
            var stairBack = Group(Group(Group(root.transform, "Stair-W"), "Stairwell"), "Wall_Back");
            Slab(stairBack, "Wall_R", new Vector3(9.5f, 0.9f, 0f), new Vector3(1f, 5.4f, 0.2f)); // 남쪽 면 계단 벽 x 9~10, y -1.8~3.6
            var lower = New("LowerFloors").AddComponent<LowerFloors>();
            yield return null;

            lower.Show(3);
            var facade = PatrolFacade();
            var windows = MeshOf(facade.transform, "ClosedWallWindows");
            Assert.AreEqual(4, windows.vertexCount, "6m 막힌 벽에 창 한 칸 (창 아래 벽·1m 계단 벽에는 없음)");
            var b = windows.bounds;
            Assert.AreEqual(3.3f, b.min.x, 0.01f, "가운데 4.5m = 3m 칸의 가운데 (위아래층 창 줄)");
            Assert.AreEqual(5.7f, b.max.x, 0.01f);
            Assert.AreEqual(0.9f, b.min.y, 0.01f, "위아래층 창과 같은 높이");
            Assert.AreEqual(2.7f, b.max.y, 0.01f);
            Assert.AreEqual(4.15f, b.center.z, 0.01f, "벽 면(4.1m)과 벽돌 외장(4cm)보다 바깥");
            Assert.IsTrue(windows.normals.All(n => n == Vector3.forward), "바깥(북쪽)을 봄");
            var uv = windows.uv;
            Assert.AreEqual(3.3f / FacadeKit.Bay, uv.Min(p => p.x), 1e-3f, "그림 좌표도 위아래층과 같은 월드 기준");
            Assert.AreEqual(0.9f / FacadeKit.FloorHeight, uv.Min(p => p.y), 1e-3f);

            var brick = WorldBounds(facade, "BrickCladding");
            Assert.AreEqual(0f, brick.min.y, 0.01f, "계단 벽(-1.8m부터)도 외장은 이 층 바닥부터");
            Assert.AreEqual(3.6f, brick.max.y, 0.01f, "계단 벽 꼭대기까지");
        }

        // 삼각형마다 앞면(그려지는 쪽)이 저장된 법선 쪽 — 유니티는 Cross(b - a, c - a) 쪽에서 그림
        private static void AssertFacesAlongNormals(Mesh mesh)
        {
            var v = mesh.vertices;
            var n = mesh.normals;
            var t = mesh.triangles;
            Assert.IsNotEmpty(t);
            for (int i = 0; i < t.Length; i += 3)
            {
                var cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                Assert.Greater(Vector3.Dot(cross, n[t[i]]), 0f, $"{mesh.name} 삼각형 {i / 3}: 법선 쪽에서 보임");
            }
        }
    }
}
