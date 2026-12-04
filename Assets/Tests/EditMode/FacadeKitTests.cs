using System.Collections.Generic;
using System.Linq;
using NightPatrol.Exterior;
using NUnit.Framework;
using UnityEngine;

namespace NightPatrol.Tests
{
    // 12/03 아래층 외벽·시작 화면 건물: 바닥 판 사각형들 → 바깥 윤곽선 (격자, 작은 틈 메움)
    public class FacadeKitTests
    {
        private static FacadeRun Find(List<FacadeRun> runs, bool alongX, float line) =>
            runs.Single(r => r.AlongX == alongX && Mathf.Abs(r.Line - line) < 0.01f);

        [Test]
        public void Rectangle_HasFourSides_FacingOut()
        {
            var runs = FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 10f, 4f) });
            Assert.AreEqual(4, runs.Count, string.Join("\n", runs.Select(r => $"{r.AlongX} {r.Line} {r.From}~{r.To} {r.Outward}")));
            var south = Find(runs, true, 0f);
            Assert.AreEqual(-1, south.Outward, "아래(남쪽) 면은 -Z를 봄");
            Assert.AreEqual(0f, south.From, 0.01f);
            Assert.AreEqual(10f, south.To, 0.01f);
            Assert.AreEqual(+1, Find(runs, true, 4f).Outward);
            Assert.AreEqual(-1, Find(runs, false, 0f).Outward);
            var east = Find(runs, false, 10f);
            Assert.AreEqual(+1, east.Outward);
            Assert.AreEqual(4f, east.Length, 0.01f);
            Assert.AreEqual(new Vector3(1f, 0f, 0f), east.Normal);
        }

        [Test]
        public void SmallGaps_AreFilled_LikeOneBuilding()
        {
            var runs = FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 4f, 4f), Rect.MinMaxRect(5f, 0f, 9f, 4f) });
            Assert.AreEqual(4, runs.Count, "1m 틈(문 자리·빠진 판)은 메워 한 건물로");
            Assert.AreEqual(9f, Find(runs, true, 0f).Length, 0.01f);
        }

        [Test]
        public void LShape_HasSixSides_AndKeepsTheInsideCorner()
        {
            var runs = FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 10f, 4f), Rect.MinMaxRect(0f, 4f, 4f, 10f) });
            Assert.AreEqual(6, runs.Count);
            var inner = Find(runs, false, 4f);
            Assert.AreEqual(+1, inner.Outward, "안쪽 모서리의 세로 면은 +X를 봄");
            Assert.AreEqual(4f, inner.From, 0.01f);
            Assert.AreEqual(10f, inner.To, 0.01f);
            var step = Find(runs, true, 4f);
            Assert.AreEqual(4f, step.From, 0.01f);
            Assert.AreEqual(10f, step.To, 0.01f);
        }

        [Test]
        public void ShortSides_AndEmptyInput_GiveNothing()
        {
            CollectionAssert.IsEmpty(FacadeKit.OutlineRuns(new Rect[0]));
            CollectionAssert.IsEmpty(FacadeKit.OutlineRuns(null));
            CollectionAssert.IsEmpty(FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 1f, 1f) }), "1.5m보다 짧은 면은 뺌");
        }

        // 12/03: 아래층 외벽은 1m 꺾임도 벽으로 둬야 그 자리가 뚫려 보이지 않음
        [Test]
        public void ShortJogs_AreKept_WhenAsked()
        {
            var slabs = new[] { Rect.MinMaxRect(0f, 0f, 10f, 4f), Rect.MinMaxRect(10f, 0f, 20f, 5f) };
            var all = FacadeKit.OutlineRuns(slabs, 0.5f, 3, 0.4f);
            Assert.AreEqual(6, all.Count, string.Join("\n", all.Select(r => $"{r.AlongX} {r.Line} {r.From}~{r.To} {r.Outward}")));
            var jog = Find(all, false, 10f);
            Assert.AreEqual(1f, jog.Length, 0.01f);
            Assert.AreEqual(-1, jog.Outward, "높은 쪽 판의 옆면은 낮은 쪽(-X)을 봄");
            Assert.IsFalse(FacadeKit.OutlineRuns(slabs).Any(r => !r.AlongX && Mathf.Abs(r.Line - 10f) < 0.01f), "기본값(1.5m)은 1m 꺾임을 뺌");
        }

        // 12/03 사용자 "창으로 보면 뼈대만 있고 텅 빔": 창 그림 판이 뒤집혀 바깥에서 안 보였음.
        // 유니티는 삼각형 (a, b, c)의 Cross(b - a, c - a) 쪽에서 그림 (Unity 매뉴얼의 사각형 예제: 0,2,1 / 법선 -forward)
        [Test]
        public void FacadeQuads_AreSeenFromOutside_AndTheLiningFromInside()
        {
            var runs = FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 10f, 4f) });
            var panels = runs.Select(r => (r, r.Line + r.Outward * 0.1f, 0f, 3.6f)).ToList();
            var center = new Vector3(5f, 0f, 2f);
            var outside = FacadeKit.FacadeQuads("test", panels);
            var lining = FacadeKit.FacadeQuads("test", panels, facingIn: true);
            try
            {
                Assert.AreEqual(16, outside.vertexCount);
                AssertFacesAlongNormals(outside);
                AssertFacesAlongNormals(lining);
                var v = outside.vertices;
                var n = outside.normals;
                for (int i = 0; i < v.Length; i++)
                    Assert.Greater(Vector3.Dot(n[i], Flat(v[i]) - center), 0f, $"바깥 판 {i}: 건물 밖을 봄");
                v = lining.vertices;
                n = lining.normals;
                for (int i = 0; i < v.Length; i++)
                    Assert.Less(Vector3.Dot(n[i], Flat(v[i]) - center), 0f, $"안쪽 판 {i}: 건물 안을 봄");
                var uv = outside.uv;
                Assert.AreEqual(10f / FacadeKit.Bay, uv.Max(p => p.x) - uv.Min(p => p.x), 1e-3f, "창 그림은 3m 칸마다 한 번");
                Assert.AreEqual(1f, uv.Max(p => p.y), 1e-3f, "층 높이마다 한 번");
            }
            finally
            {
                Object.DestroyImmediate(outside);
                Object.DestroyImmediate(lining);
            }
        }

        // 12/03: 선 끝을 모서리에서 만나는 선의 실제 면까지 — 바깥 모서리는 늘어나 틈이 메워지고, 안쪽 모서리는 옆 면에서 멈춤
        [Test]
        public void Spans_MeetTheNextFace_AtEveryCorner()
        {
            var box = FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 10f, 4f) });
            var spans = FacadeKit.Spans(box, box.Select(r => r.Line + r.Outward * 0.3f).ToList());
            var south = box.FindIndex(r => r.AlongX && Mathf.Abs(r.Line) < 0.01f);
            Assert.AreEqual(-0.3f, spans[south].from, 1e-3f, "서쪽 면까지");
            Assert.AreEqual(10.3f, spans[south].to, 1e-3f, "동쪽 면까지");
            var west = box.FindIndex(r => !r.AlongX && Mathf.Abs(r.Line) < 0.01f);
            Assert.AreEqual(-0.3f, spans[west].from, 1e-3f);
            Assert.AreEqual(4.3f, spans[west].to, 1e-3f);

            var l = FacadeKit.OutlineRuns(new[] { Rect.MinMaxRect(0f, 0f, 10f, 4f), Rect.MinMaxRect(0f, 4f, 4f, 10f) });
            spans = FacadeKit.Spans(l, l.Select(r => r.Line + r.Outward * 0.3f).ToList());
            var step = l.FindIndex(r => r.AlongX && Mathf.Abs(r.Line - 4f) < 0.01f);
            Assert.AreEqual(4.3f, spans[step].from, 1e-3f, "안쪽 모서리: 날개 옆면에서 멈춤");
            Assert.AreEqual(10.3f, spans[step].to, 1e-3f, "바깥 모서리: 동쪽 면까지");
            var inner = l.FindIndex(r => !r.AlongX && Mathf.Abs(r.Line - 4f) < 0.01f);
            Assert.AreEqual(4.3f, spans[inner].from, 1e-3f);

            var alone = new List<FacadeRun> { new FacadeRun { AlongX = true, Line = 0f, From = 0f, To = 5f, Outward = 1 } };
            var open = FacadeKit.Spans(alone, new List<float> { 0.2f }, pad: 0.25f);
            Assert.AreEqual(-0.25f, open[0].from, 1e-3f, "만나는 선이 없으면 pad만큼");
            Assert.AreEqual(5.25f, open[0].to, 1e-3f);
        }

        // 12/03 00_23i: 동쪽 계단 창은 바닥 1.7m 아래(중간참)부터 천장까지 → 바로 아래층 외벽은 그 창 앞만 창 아래 틀까지 비우고,
        // 처마는 창 위 틀 위로. 바닥 위에만 있는 창·옆 면 창·실내 쪽 창은 안 자르고, 선은 빈틈·겹침 없이 한 번씩
        [Test]
        public void SplitAtStairWindows_CutsOnlyInFrontOfTheWindow_AndCoversTheRunOnce()
        {
            var north = new FacadeRun { AlongX = true, Line = 12.5f, From = 0f, To = 20f, Outward = 1 };
            var east = new Bounds(new Vector3(10f, 0.65f, 12.42f), new Vector3(3.84f, 4.7f, 0.02f));   // 씬 값: x 8.08~11.92, y -1.7~3.0

            var below = FacadeKit.SplitAtStairWindows(north, new[] { east }, 0f, below: true).ToList();
            AssertCoversOnce(north, below);
            Assert.AreEqual(3, below.Count);
            Assert.AreEqual(8.02f, below[1].run.From, 1e-3f, "창틀 6cm 바깥부터");
            Assert.AreEqual(11.98f, below[1].run.To, 1e-3f);
            Assert.AreEqual(-1.76f, below[1].limit, 1e-3f, "창 앞은 창 아래 틀까지만");
            Assert.AreEqual(0f, below[0].limit, 1e-4f, "나머지는 바닥까지");
            Assert.AreEqual(0f, below[2].limit, 1e-4f);

            var eave = FacadeKit.SplitAtStairWindows(north, new[] { east }, 3.02f, below: false).ToList();
            AssertCoversOnce(north, eave);
            Assert.AreEqual(3.06f, eave[1].limit, 1e-3f, "처마는 창 위 틀 위로");
            Assert.AreEqual(3.02f, eave[0].limit, 1e-4f);

            var west = new Bounds(new Vector3(1.43f, 2.675f, 12.42f), new Vector3(1.3f, 1.55f, 0.02f));   // 서쪽 계단 창: y 1.9~3.45
            var side = new Bounds(new Vector3(20.4f, 0f, 5f), new Vector3(0.02f, 4f, 2f));   // 동쪽 면 창 (이 선과 직각)
            var inside = new Bounds(new Vector3(5f, 0f, 8f), new Vector3(2f, 4f, 0.02f));   // 벽에서 4.5m 안쪽
            var whole = FacadeKit.SplitAtStairWindows(north, new[] { west, side, inside }, 0f, below: true).Single();
            Assert.AreEqual(0f, whole.limit, 1e-4f, "바닥 아래로 안 내려오는 창은 아래층을 안 자름");
            Assert.AreEqual(0f, whole.run.From, 1e-4f);
            Assert.AreEqual(20f, whole.run.To, 1e-4f);
            var westEave = FacadeKit.SplitAtStairWindows(north, new[] { west }, 3.02f, below: false).ToList();
            AssertCoversOnce(north, westEave);
            Assert.AreEqual(3.51f, westEave.Single(p => p.run.From <= 1.43f && p.run.To >= 1.43f).limit, 1e-3f, "서쪽 창 위 틀(3.45m) 위로");
            Assert.AreEqual(north.Line, FacadeKit.SplitAtStairWindows(north, null, 0f, below: true).Single().run.Line, "창 목록이 없으면 그대로");

            var a = new Bounds(new Vector3(6f, 0f, 12.42f), new Vector3(4f, 4f, 0.02f));     // x 4~8, 아래 -2
            var b = new Bounds(new Vector3(8f, 0.5f, 12.42f), new Vector3(4f, 4f, 0.02f));   // x 6~10, 아래 -1.5
            var both = FacadeKit.SplitAtStairWindows(north, new[] { a, b }, 0f, below: true).ToList();
            AssertCoversOnce(north, both);
            Assert.AreEqual(-2.06f, both.Single(p => p.run.From <= 7f && p.run.To >= 7f).limit, 1e-3f, "겹친 곳은 더 낮게 내려온 창에 맞춤");
            Assert.AreEqual(-1.56f, both.Single(p => p.run.From <= 9f && p.run.To >= 9f).limit, 1e-3f);
        }

        private static void AssertCoversOnce(FacadeRun edge, List<(FacadeRun run, float limit)> parts)
        {
            float cursor = edge.From;
            foreach (var (run, _) in parts)
            {
                Assert.AreEqual(cursor, run.From, 1e-4f, "앞 조각 끝에서 이어짐 (빈틈·겹침 없음)");
                Assert.Greater(run.To, run.From);
                Assert.AreEqual(edge.Line, run.Line, "선 위치·방향은 그대로");
                Assert.AreEqual(edge.Outward, run.Outward);
                cursor = run.To;
            }
            Assert.AreEqual(edge.To, cursor, 1e-4f, "선 끝까지");
        }

        // 12/03 맞은편 건물 기둥·받침: 생성기 재질(Tiling = 1m당 반복)을 그대로 쓰려면 UV가 미터
        [Test]
        public void CombineBoxesMeters_UsesMetres_AndFacesOut()
        {
            var mesh = FacadeKit.CombineBoxesMeters("test", new List<(Vector3, Vector3)> { (new Vector3(1f, 2f, 3f), new Vector3(4f, 2f, 0.5f)) });
            try
            {
                Assert.AreEqual(24, mesh.vertexCount);
                Assert.AreEqual(36, mesh.triangles.Length);
                AssertFacesAlongNormals(mesh);
                var v = mesh.vertices;
                var n = mesh.normals;
                var uv = mesh.uv;
                var front = Enumerable.Range(0, v.Length).Where(i => n[i] == Vector3.back).ToList();
                Assert.AreEqual(4, front.Count);
                Assert.AreEqual(4f, front.Max(i => uv[i].x) - front.Min(i => uv[i].x), 1e-4f, "앞면 가로 4m");
                Assert.AreEqual(2f, front.Max(i => uv[i].y) - front.Min(i => uv[i].y), 1e-4f, "세로 2m");
                Assert.AreEqual(-1f, front.Min(i => uv[i].x), 1e-4f, "u = x (상자 위치 그대로)");
                Assert.IsNull(FacadeKit.CombineBoxesMeters("none", new List<(Vector3, Vector3)>()));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }

            Assert.AreEqual(new Vector4(1f, 1f, 0f, 0f), FacadeKit.MeterTiling(null));
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) Assert.Ignore("URP Lit 셰이더 없음");
            var material = new Material(shader);
            try
            {
                Assert.AreEqual(new Vector4(1f, 1f, 0f, 0f), FacadeKit.MeterTiling(material), "그림이 없으면 그대로");
                material.SetTexture("_BaseMap", Texture2D.whiteTexture);
                material.SetTextureScale("_BaseMap", new Vector2(0.5f, 0.25f));
                Assert.AreEqual(new Vector4(0.5f, 0.25f, 0f, 0f), FacadeKit.MeterTiling(material));
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        private static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0f, p.z);

        // 삼각형마다 앞면(그려지는 쪽)이 저장된 법선 쪽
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
