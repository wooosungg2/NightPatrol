using System.Collections;
using System.Collections.Generic;
using NightPatrol.Exterior;
using NightPatrol.Title;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/03 시작 화면: 광장 쪽 공중에서 본 비 오는 밤의 건물, 곳곳에 불이 남은 창 (듬성듬성, 방 하나씩 묶여 — 층마다 소등하며 내려가는 근무).
    // 메뉴가 시간을 멈춰도 비·카메라는 실제 시간으로, 근무 시작이면 5층 창 쪽으로 다가감. 충돌체 없음, 끝나면 밤 설정(안개 등)을 되돌림
    public class TitleBackdropTests
    {
        private readonly List<GameObject> created = new List<GameObject>();
        private float timeScale;

        [SetUp]
        public void SetUp() => timeScale = Time.timeScale;

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = timeScale;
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

        [UnityTest]
        public IEnumerator NightBuilding_WithScatteredLitWindows_KeepsMovingWhileTimeStops_AndPushesInOnStart()
        {
            var camObject = New("Main Camera");
            camObject.tag = "MainCamera";
            var cam = camObject.AddComponent<Camera>();
            bool fogBefore = RenderSettings.fog;
            var backdrop = New("Backdrop").AddComponent<TitleBackdrop>();
            yield return null;   // Start: 배경을 만들고 카메라를 맞춤

            Assert.IsNotNull(backdrop.Set);
            Assert.AreEqual(1, cam.cullingMask, "배경(Default)만 그림");
            Assert.IsTrue(RenderSettings.fog, "밤안개");
            Assert.IsNotNull(backdrop.Set.Find("LitWindows"), "곳곳에 켜진 창 불빛");
            int spots = TitleBackdrop.WindowSpots(FacadeKit.OutlineRuns(new[] { TitleBackdrop.MainBlock, TitleBackdrop.Wing }, 0.5f, 0, 1.5f)).Count;
            Assert.That(backdrop.LitWindowCount, Is.InRange(spots / 8, spots / 2), "듬성듬성 (모든 창은 과함)");
            Assert.IsEmpty(backdrop.GetComponentsInChildren<Collider>(true), "충돌체 없음");
            Assert.IsTrue(backdrop.Rain.main.useUnscaledTime, "메뉴가 시간을 멈춰도 비는 내림");
            var window = cam.WorldToViewportPoint(backdrop.LitWindow);
            Assert.That(window.z, Is.GreaterThan(0f), "카메라 앞");
            // 12/03 오후 사용자: 예전 창(x 49.5)은 근무를 시작하는 자리와 먼 서쪽이라 엉뚱한 곳으로 다가가 보였음 →
            // 시작 자리(5층 엘리베이터 앞, 정문에서 동쪽 약 7m)와 같은 쪽 = 정문 유리탑 바로 왼쪽 칸. 화면에서는 가운데보다 왼쪽,
            // 메뉴 단추보다 오른쪽·제목 글자보다 아래 (16:9에서 가로 약 0.37)
            Assert.AreEqual(22.5f, backdrop.LitWindow.x, 0.01f, "정문 유리탑 바로 왼쪽 칸 가운데");
            Assert.IsFalse(TitleBackdrop.BehindTower(backdrop.LitWindow), "유리탑에 가리지 않음");
            Assert.That(window.x, Is.InRange(0.05f, 0.5f), "유리탑(화면 가운데쯤) 왼쪽");
            Assert.That(window.y, Is.InRange(0.45f, 1f), "위쪽");

            Time.timeScale = 0f;   // 시작 화면 메뉴처럼
            var before = cam.transform.position;
            float until = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.AreNotEqual(before, cam.transform.position, "카메라는 실제 시간으로 천천히 흐름");

            float far = Vector3.Distance(cam.transform.position, backdrop.LitWindow);
            backdrop.Push();
            Assert.IsTrue(backdrop.IsPushing);
            until = Time.realtimeSinceStartup + 0.9f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.Less(Vector3.Distance(cam.transform.position, backdrop.LitWindow), far * 0.5f, "근무 시작: 켜진 창 쪽으로 다가감");

            Object.DestroyImmediate(backdrop.gameObject);
            Assert.AreEqual(fogBefore, RenderSettings.fog, "밤 설정을 되돌림");
        }

        // 북쪽 면(0~58m): 3m 칸 19개 × 5개 층, 정문 유리탑(26~34m) 뒤 칸 4개는 2층부터 가려져 뺌. 근무 시작 때 다가가는 5층 창도 켜짐
        [Test]
        public void WindowSpots_FillEveryFloorOfEveryBay_ExceptBehindTheGlassTower()
        {
            var outline = FacadeKit.OutlineRuns(new[] { TitleBackdrop.MainBlock, TitleBackdrop.Wing }, 0.5f, 0, 1.5f);
            var spots = TitleBackdrop.WindowSpots(outline);
            var front = spots.FindAll(s => Mathf.Abs(s.center.z + 0.05f) < 0.01f && s.center.x < TitleBackdrop.Wing.xMin);
            Assert.AreEqual(19 * 5 - 4 * 4, front.Count);
            var pushTarget = new Vector3(22.5f, 4 * FacadeKit.FloorHeight + TitleBackdrop.WindowY, -0.05f);   // 정문 유리탑 바로 왼쪽 칸 (12/03 오후)
            Assert.IsTrue(front.Exists(s => Vector3.Distance(s.center, pushTarget) < 0.01f), "다가가는 5층 창");
            Assert.IsFalse(front.Exists(s => s.center.y > FacadeKit.FloorHeight && s.center.x > 25f && s.center.x < 35f), "유리탑 뒤 (2층부터)");
            Assert.IsTrue(front.Exists(s => s.center.y < FacadeKit.FloorHeight && s.center.x > 25f && s.center.x < 35f), "1층은 아케이드 아래로 보임");
            foreach (var s in spots) Assert.AreEqual(TitleBackdrop.WindowSize.y, s.size.y, 1e-4f);
        }

        // 12/03 사용자: 모든 창은 과함 → 듬성듬성. 약 1/4, 바로 옆 칸이 이어서 켜져 방 하나씩 묶임, 다가가는 5층 창은 늘 켬, 늘 같은 모습
        [Test]
        public void PickLit_LightsAboutAQuarter_InRoomSizedRuns_AndAlwaysThePushWindow()
        {
            var outline = FacadeKit.OutlineRuns(new[] { TitleBackdrop.MainBlock, TitleBackdrop.Wing }, 0.5f, 0, 1.5f);
            var spots = TitleBackdrop.WindowSpots(outline);
            var push = new Vector3(22.5f, 4 * FacadeKit.FloorHeight + TitleBackdrop.WindowY, -0.05f);

            var lit = TitleBackdrop.PickLit(spots, 0.25f, 0.6f, 0.5f, 1203, push, out int target);

            Assert.AreEqual(spots.Count, lit.Length);
            Assert.That(Vector3.Distance(push, spots[target].center), Is.LessThan(0.01f), "다가가는 5층 창");
            Assert.IsTrue(lit[target], "늘 켬");
            Assert.That(Count(lit), Is.InRange(spots.Count / 8, spots.Count / 2), "듬성듬성");
            int pairs = 0;
            for (int i = 1; i < spots.Count; i++)
                if (lit[i] && lit[i - 1] && TitleBackdrop.Beside(spots[i - 1].center, spots[i].center)) pairs++;
            Assert.Greater(pairs, 0, "옆 칸이 이어서 켜짐 (방 하나씩)");
            CollectionAssert.AreEqual(lit, TitleBackdrop.PickLit(spots, 0.25f, 0.6f, 0.5f, 1203, push, out _), "실행할 때마다 같은 모습");
            Assert.AreEqual(1, Count(TitleBackdrop.PickLit(spots, 0f, 0.6f, 0.5f, 1203, push, out _)), "0이면 다가가는 창 하나만");
            Assert.AreEqual(spots.Count, Count(TitleBackdrop.PickLit(spots, 1f, 0.6f, 0.5f, 1203, push, out _)), "1이면 모든 창");
            Assert.IsTrue(TitleBackdrop.Beside(new Vector3(0f, 1.75f, 0f), new Vector3(3f, 1.75f, 0f)));
            Assert.IsFalse(TitleBackdrop.Beside(new Vector3(0f, 1.75f, 0f), new Vector3(0f, 5.35f, 0f)), "다른 층");
            Assert.IsFalse(TitleBackdrop.Beside(new Vector3(24f, 1.75f, 0f), new Vector3(36f, 1.75f, 0f)), "유리탑 너머");
        }

        private static int Count(bool[] flags)
        {
            int n = 0;
            foreach (bool f in flags) if (f) n++;
            return n;
        }
    }
}
