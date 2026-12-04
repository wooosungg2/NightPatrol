using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;

namespace NightPatrol.Tests
{
    public class TransitionMathTests
    {
        // ── ScreenFader.Step ──
        [Test]
        public void Step_MovesByDeltaOverSeconds()
        {
            Assert.AreEqual(0.2f, ScreenFader.Step(0f, 1f, 0.1f, 0.5f), 1e-5f);
            Assert.AreEqual(0.8f, ScreenFader.Step(1f, 0f, 0.1f, 0.5f), 1e-5f);
        }

        [Test]
        public void Step_ZeroSeconds_JumpsToTarget_AndClamps()
        {
            Assert.AreEqual(1f, ScreenFader.Step(0f, 1f, 0.01f, 0f));
            Assert.AreEqual(1f, ScreenFader.Step(0f, 3f, 0.01f, 0f));
            Assert.AreEqual(1f, ScreenFader.Step(0.9f, 1f, 1f, 0.5f));
        }

        [Test]
        public void Step_NegativeDelta_DoesNotMove()
        {
            Assert.AreEqual(0.4f, ScreenFader.Step(0.4f, 1f, -1f, 0.5f), 1e-5f);
        }

        // ── FloorTransition.BlinkAlpha: 조금 밝아짐 → 다시 감음 → 눈 뜸 ──
        [TestCase(0f, ExpectedResult = 1f)]
        [TestCase(0.15f, ExpectedResult = 0.75f)]
        [TestCase(0.3f, ExpectedResult = 0.5f)]
        [TestCase(0.375f, ExpectedResult = 0.75f)]
        [TestCase(0.45f, ExpectedResult = 1f)]
        [TestCase(1f, ExpectedResult = 0f)]
        [TestCase(-1f, ExpectedResult = 1f)]
        [TestCase(2f, ExpectedResult = 0f)]
        public float BlinkAlpha_Shape(float progress) =>
            (float)System.Math.Round(FloorTransition.BlinkAlpha(progress), 4);

        // ── 1층 엔딩 바깥 (12/04): 걸은 만큼 어두워짐 → 다 어두워진 뒤 뒤돌면 불이 켜짐 ──
        [Test]
        public void StrollTarget_FollowsTheWalk_AndDarkensByItselfAfterTheIdleTime()
        {
            Assert.AreEqual(0f, FloorTransition.StrollTarget(0f, 16f, 0f, 12f), "정문 밖 새벽 그대로");
            Assert.AreEqual(0.5f, FloorTransition.StrollTarget(8f, 16f, 1f, 12f), 1e-5f, "광장 쪽으로 걸은 만큼");
            Assert.AreEqual(1f, FloorTransition.StrollTarget(30f, 16f, 1f, 12f), "다 걸으면 1에서 멈춤");
            Assert.AreEqual(0f, FloorTransition.StrollTarget(-3f, 16f, 1f, 12f), "정문 쪽(뒤)으로는 0");
            Assert.AreEqual(0f, FloorTransition.StrollTarget(0f, 16f, 12f, 12f), "Idle 시간까지는 서 있어도 그대로");
            Assert.AreEqual(0.5f, FloorTransition.StrollTarget(0f, 16f, 16f, 12f), 1e-5f, "그 뒤 8초에 걸쳐 저절로");
            Assert.AreEqual(0.75f, FloorTransition.StrollTarget(8f, 16f, 18f, 12f), 1e-5f, "걸은 것과 저절로 중 큰 쪽");
            Assert.AreEqual(1f, FloorTransition.StrollTarget(0f, 16f, 100f, 12f));
            Assert.AreEqual(0f, FloorTransition.StrollTarget(0f, 16f, 100f, 0f), "Idle 0이면 저절로는 안 어두워짐");
        }

        [Test]
        public void StepToward_FollowsEachStepQuickly_AndLandsExactlyOnIt()
        {
            Assert.AreEqual(0.5f, FloorTransition.StepToward(0.2f, 0.5f, 0.016f, 0f), "0초면 바로");
            float once = FloorTransition.StepToward(0f, 1f, 0.04f, 0.12f);
            Assert.That(once, Is.GreaterThan(0.5f).And.LessThan(1f), "한 프레임(0.04초)에 절반 넘게");
            Assert.AreEqual(0.3f, FloorTransition.StepToward(0.298f, 0.3f, 0.016f, 0.12f), "거의 닿으면 그 값");
            float x = 0f;
            for (int i = 0; i < 30; i++) x = FloorTransition.StepToward(x, 0.25f, 0.016f, 0.12f);
            Assert.AreEqual(0.25f, x, "몇 프레임이면 닿고 넘치지 않음");
        }

        [Test]
        public void FacesToward_OnlyWhenTurnedBackTowardTheBuilding()
        {
            var body = new GameObject("Body").transform;
            try
            {
                body.position = new Vector3(0f, 0f, 20f);
                var door = new Vector3(0f, 0f, 10f);   // 정문(건물)은 −Z 쪽
                body.rotation = Quaternion.LookRotation(Vector3.forward);
                Assert.IsFalse(FloorTransition.FacesToward(body, door, 45f), "광장 쪽을 봄 (등짐)");
                body.rotation = Quaternion.Euler(0f, 180f + 40f, 0f);
                Assert.IsTrue(FloorTransition.FacesToward(body, door, 45f), "45° 안으로 돌아봄");
                body.rotation = Quaternion.Euler(0f, 180f + 60f, 0f);
                Assert.IsFalse(FloorTransition.FacesToward(body, door, 45f), "옆을 봄");
                body.rotation = Quaternion.Euler(-60f, 180f, 0f);
                Assert.IsTrue(FloorTransition.FacesToward(body, door + Vector3.up * 30f, 45f), "위아래는 무시 (수평 방향만)");
                body.position = door;
                Assert.IsFalse(FloorTransition.FacesToward(body, door, 45f), "같은 자리면 방향이 없음");
            }
            finally
            {
                Object.DestroyImmediate(body.gameObject);
            }
        }
    }
}
