using System.Collections;
using System.Collections.Generic;
using NightPatrol.Exterior;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/03 아래층 외벽: 지금 층 바닥 판 윤곽을 따라 땅까지 (5층 4개 층 ~ 2층 1개 층, 1층 숨김), 충돌체 없음
    public class LowerFloorsTests
    {
        private readonly List<GameObject> created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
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

        private static void Slab(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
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
