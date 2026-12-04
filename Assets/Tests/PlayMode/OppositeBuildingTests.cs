using System.Collections;
using System.Collections.Generic;
using NightPatrol.Exterior;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/03 사용자 "건물 안에서 창으로 옆쪽을 보면 겉면만 있고 텅 빔": 광장 건너편 벽돌 건물(생성기는 앞면 판만)에 몸통·옆면·뒷면
    public class OppositeBuildingTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created)
                if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        private static void Part(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (material != null) go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // 생성기 Ground1FProps.BrickBuilding과 같은 앞면 (46 × 18m 판, 두께 30cm, 앞면이 -Z) — 바깥 땅 아래
        private Transform FrontOnly(Vector3 at, Material pier)
        {
            var ground = New("Campus_Ground");
            var building = new GameObject(OppositeBuilding.TargetName).transform;
            building.SetParent(ground.transform, false);
            building.localPosition = at;
            Part(building, "Mass", new Vector3(0f, 9f, 0.15f), new Vector3(46f, 18f, 0.3f), null);
            Part(building, "Base", new Vector3(0f, 0.5f, -0.04f), new Vector3(46f, 1f, 0.08f), null);
            Part(building, "Cap", new Vector3(0f, 17.85f, -0.06f), new Vector3(46.1f, 0.3f, 0.12f), null);
            Part(building, "WindowBand", new Vector3(-12.5f, 9.5f, -0.03f), new Vector3(21f, 17f, 0.02f), null);
            Part(building, "Pier", new Vector3(-22.5f, 9f, -0.06f), new Vector3(0.38f, 17f, 0.12f), pier);
            return building;
        }

        private static Bounds BoundsOf(Transform t)
        {
            var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        [UnityTest]
        public IEnumerator FrontOnlyBuilding_GetsSidesBackAndRoof_ThatMoveWithTheGround()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) Assert.Ignore("URP Lit 셰이더 없음");
            var pierMaterial = new Material(shader);
            created.Add(pierMaterial);
            pierMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            pierMaterial.SetTextureScale("_BaseMap", new Vector2(1f, 0.5f));
            var building = FrontOnly(new Vector3(10f, -14.4f, 30f), pierMaterial);
            int parts = building.childCount;
            var opposite = New("OppositeBuilding").AddComponent<OppositeBuilding>();
            yield return null;   // Start

            Assert.AreEqual(1, opposite.Bodies.Count);
            var body = building.Find(OppositeBuilding.BodyName);
            Assert.IsNotNull(body, "맞은편 건물 묶음의 자식");
            Assert.AreEqual(parts + 1, building.childCount, "생성기 앞면은 그대로");
            Assert.AreEqual(new Vector3(46f, 18f, 0.3f), building.Find("Mass").localScale);

            var bounds = BoundsOf(body);
            Assert.AreEqual(building.position.z + opposite.Depth, bounds.max.z, 0.3f, "앞면 뒤로 깊이만큼 (뒷면)");
            Assert.LessOrEqual(bounds.min.x, building.position.x - 23f, "서쪽 옆면");
            Assert.GreaterOrEqual(bounds.max.x, building.position.x + 23f, "동쪽 옆면");
            Assert.AreEqual(building.position.y, bounds.min.y, 0.05f, "땅에서");
            Assert.AreEqual(building.position.y + 18f, bounds.max.y, 0.05f, "앞면 높이까지");

            var facade = body.Find("Facade").GetComponent<MeshFilter>().sharedMesh;
            var normals = new HashSet<Vector3>(facade.normals);
            Assert.IsTrue(normals.Contains(Vector3.left) && normals.Contains(Vector3.right) && normals.Contains(Vector3.forward), "옆면 둘·뒷면 창 그림");
            Assert.IsFalse(normals.Contains(Vector3.back), "앞면은 생성기 것");
            var v = facade.vertices;
            var n = facade.normals;
            var t = facade.triangles;
            for (int i = 0; i < t.Length; i += 3)
                Assert.Greater(Vector3.Dot(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]), n[t[i]]), 0f, "바깥에서 보임");

            var piers = body.Find("Piers").GetComponent<MeshRenderer>();
            Assert.AreSame(pierMaterial, piers.sharedMaterial, "앞면 기둥과 같은 재질");
            var block = new MaterialPropertyBlock();
            piers.GetPropertyBlock(block);
            Assert.AreEqual(new Vector4(1f, 0.5f, 0f, 0f), block.GetVector("_BaseMap_ST"), "그림은 1m당 반복 (생성기 TextureTiler와 같은 크기)");

            Assert.IsEmpty(body.GetComponentsInChildren<Collider>(true), "충돌체 없음");
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>(true))
                Assert.AreEqual(ShadowCastingMode.Off, r.shadowCastingMode, r.name);

            building.parent.position += Vector3.down * 3.6f;   // GroundLevelFollower가 바깥 땅을 층 높이만큼 옮김
            Assert.AreEqual(building.position.y, BoundsOf(body).min.y, 0.05f, "바깥 땅과 같이 내려감");

            Assert.AreEqual(0, opposite.Complete(), "이미 붙은 건물은 건너뜀");
            Object.Destroy(opposite.gameObject);
            yield return null;
            yield return null;   // OnDestroy에서 부른 Destroy는 그다음 프레임 끝
            Assert.IsTrue(body == null, "컴포넌트가 없어지면 몸통도 치움");
        }

        [UnityTest]
        public IEnumerator WithoutTheFrontSlab_AddsNothing()
        {
            var ground = New("Campus_Ground");
            new GameObject(OppositeBuilding.TargetName).transform.SetParent(ground.transform, false);
            var opposite = New("OppositeBuilding").AddComponent<OppositeBuilding>();
            yield return null;
            Assert.AreEqual(0, opposite.Bodies.Count, "앞면 판(Mass)이 없으면 크기를 모름");
            Assert.AreEqual(0, ground.transform.GetChild(0).childCount, "아무것도 붙이지 않음");
        }
    }
}
