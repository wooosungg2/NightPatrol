using System.Collections;
using System.Collections.Generic;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Lighting;
using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/03 층 소등 스위치 (LightsOut): 엘리베이터 문 옆(호출 버튼 반대편)에 스위치, 누르면 층 조명이 먼 곳부터 차례로 꺼지고
    // 엘리베이터 안 불만 남음. 엘리베이터는 막지 않음 (사용자: 소등 문구 없이 원래대로 — 첫 회차 안내가 가르침). 다음 층은 다시 켜진 채 시작하고,
    // 1층 도착(클리어)이면 꺼 둔 불을 되돌리고 스위치를 숨김. 일지 규정 맨 아래에 소등 규정
    public class LightsOutTests
    {
        private readonly List<GameObject> created = new List<GameObject>();
        private PatrolRun run;
        private Transform car;
        private Elevator elevator;

        [SetUp]
        public void SetUp()
        {
            run = New("PatrolRun").AddComponent<PatrolRun>();
            car = New("Elevator_Base").transform;   // 프리팹처럼: 호출 버튼(홀 쪽 -Z, 문 오른쪽) + 버튼 판(Elevator)
            car.SetPositionAndRotation(new Vector3(10f, 0f, 4f), Quaternion.Euler(0f, 90f, 0f));
            var call = new GameObject("CallPanel").transform;
            call.SetParent(car, false);
            call.localPosition = new Vector3(0.75f, 1.2f, -0.01f);
            var panel = new GameObject("CarPanel_Main");
            panel.transform.SetParent(car, false);
            elevator = panel.AddComponent<Elevator>();   // 칸 바닥(Floor)이 없으면 어디서나 눌림
        }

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

        // 송지우님 LightZone 그대로: 등 하나가 달린 조명 구역 (층 진행보다 나중에 만들어 층 시작 때 다시 켜짐을 구독)
        private LightZone Zone(string name, Vector3 at)
        {
            var go = New(name);
            go.transform.position = at;
            var tube = new GameObject("Tube").AddComponent<Light>();
            tube.transform.SetParent(go.transform, false);
            tube.transform.localPosition = Vector3.up * 3f;
            var zone = go.AddComponent<LightZone>();
            zone.Id = name;
            return zone;
        }

        [UnityTest]
        public IEnumerator Switch_SitsAcrossTheDoorFromTheCallPanel_AndTheElevatorStaysAsItWas()
        {
            var lightsOut = New("LightsOut").AddComponent<LightsOut>();
            yield return null;   // Start: 스위치를 붙이고, 층 진행이 5층을 시작

            Assert.IsNotNull(lightsOut.Switch, "엘리베이터를 찾아 스위치를 붙임");
            var expected = car.TransformPoint(new Vector3(-0.75f, 1.2f, -0.004f));
            Assert.That(Vector3.Distance(expected, lightsOut.Switch.position), Is.LessThan(1e-3f), "호출 버튼 반대편, 같은 높이, 벽면 바로 앞");
            Assert.That(Vector3.Dot(lightsOut.Switch.forward, -car.forward), Is.GreaterThan(0.999f), "앞이 홀 쪽");
            var plate = lightsOut.Switch.GetComponentInChildren<Collider>();
            Assert.IsNotNull(plate, "E로 조준할 판");
            Assert.AreSame(lightsOut, plate.GetComponentInParent<IInteractable>(), "판을 조준하면 이 스위치");
            Assert.AreEqual(LightsOut.OffPrompt, lightsOut.Prompt);

            Assert.IsTrue(LightsOut.Pending, "끄기 전");
            Assert.AreEqual("E 길게 - 아래층으로", elevator.Prompt, "엘리베이터 문구는 원래대로");

            lightsOut.Interact(null);
            Assert.IsTrue(lightsOut.IsOut);
            Assert.IsFalse(LightsOut.Pending);
            elevator.Interact(null);
            Assert.AreEqual(4, run.CurrentFloor, "내려감");
            Assert.IsFalse(lightsOut.IsOut, "다음 층은 다시 켜진 채 시작");
            Assert.IsTrue(LightsOut.Pending, "다음 층은 아직 안 끈 것");

            Assert.AreEqual("E 길게 - 아래층으로", elevator.Prompt);
            elevator.Interact(null);
            Assert.AreEqual(3, run.CurrentFloor, "안 꺼도 내려감 (막지 않음)");
            Assert.AreEqual(1, run.Attempt, "실패로 치지 않음");
        }

        [UnityTest]
        public IEnumerator TurnOut_DarkensFarZonesFirst_AndTurnOnBringsBackOnlyThose()
        {
            var near = Zone("Near", car.position + new Vector3(0f, 0f, 3f));
            var far = Zone("Far", car.position + new Vector3(30f, 0f, 0f));
            var middle = Zone("Middle", car.position + new Vector3(-12f, 0f, 0f));
            var cut = Zone("Cut", car.position + new Vector3(20f, 0f, 5f));
            var lightsOut = New("LightsOut").AddComponent<LightsOut>();
            yield return null;   // 층 시작: 조명은 모두 켜짐
            cut.SetOn(false);    // 원래 꺼져 있던 구역 (정전·복도 스위치)

            lightsOut.TurnOut();
            Assert.IsTrue(lightsOut.IsRunning, "차례로 끄는 중");
            Assert.IsTrue(lightsOut.CarLight.enabled, "엘리베이터 안 불은 켜짐");
            Assert.IsFalse(far.IsOn, "가장 먼 구역부터 바로");
            Assert.IsTrue(near.IsOn, "가까운 구역은 아직");
            float until = Time.time + 3f;
            while (lightsOut.IsRunning && Time.time < until) yield return null;
            Assert.IsFalse(lightsOut.IsRunning);
            CollectionAssert.AreEqual(new[] { far, middle, near }, lightsOut.TurnedOff, "먼 곳 → 가까운 곳, 원래 꺼져 있던 구역은 빠짐");
            Assert.IsFalse(near.IsOn);
            Assert.AreEqual(LightsOut.OnPrompt, lightsOut.Prompt);

            lightsOut.Interact(null);   // 다시 켜기 (놓친 것이 생각났을 때)
            Assert.IsTrue(far.IsOn && middle.IsOn && near.IsOn);
            Assert.IsFalse(cut.IsOn, "원래 꺼져 있던 구역은 그대로");
            Assert.IsFalse(lightsOut.CarLight.enabled);
            Assert.IsTrue(LightsOut.Pending, "다시 켰으면 아직 안 끈 것");
        }

        [UnityTest]
        public IEnumerator NextFloorStartsLit_And1FArrivalRelightsAndHidesTheSwitch()
        {
            var zone = Zone("Hall", car.position + new Vector3(0f, 0f, 4f));
            var lightsOut = New("LightsOut").AddComponent<LightsOut>();
            yield return null;

            lightsOut.TurnOut();
            Assert.IsFalse(zone.IsOn);
            Assert.IsFalse(lightsOut.IsRunning, "구역 하나면 기다림 없이 끝");
            run.Descend(true);   // 4층: 층이 다시 시작 — 조명은 LightZone이 스스로 켜고, 스위치는 처음으로
            Assert.IsTrue(zone.IsOn);
            Assert.IsFalse(lightsOut.IsOut);
            Assert.IsFalse(lightsOut.CarLight.enabled);

            run.Descend(true);   // 3층
            run.Descend(true);   // 2층
            lightsOut.TurnOut();
            Assert.IsFalse(zone.IsOn);
            run.Descend(true);   // 1층 도착(클리어): 층을 다시 시작하지 않으므로 소등 스위치가 되돌림
            Assert.IsTrue(run.IsCleared);
            Assert.IsTrue(zone.IsOn, "1층 엔딩은 불이 켜진 채");
            Assert.IsFalse(lightsOut.Switch.gameObject.activeSelf, "1층에서는 스위치를 숨김");
            Assert.IsFalse(LightsOut.Pending, "1층에서는 끌 것 없음");
            Assert.AreEqual(string.Empty, lightsOut.Prompt);
        }

        [UnityTest]
        public IEnumerator Journal_AddsTheRuleBelowTheOtherRules_NotAsATask()
        {
            var journal = New("Journal").AddComponent<JournalView>();   // 스위치보다 먼저 (스위치가 일지 수정자로 등록)
            var lightsOut = New("LightsOut").AddComponent<LightsOut>();
            yield return null;

            var page = journal.BuildPage();
            int count = page.Rules.Count;
            Assert.That(count, Is.GreaterThanOrEqualTo(2));
            Assert.AreEqual(LightsOut.RuleText(count), page.Rules[count - 1], "규정 맨 아래, 다음 조 번호");
            Assert.AreEqual("제5조. 층을 떠날 때 엘리베이터 옆 스위치로 소등할 것", LightsOut.RuleText(5));
            CollectionAssert.DoesNotContain(page.Tasks, LightsOut.RuleText(count), "점검 사항 줄이 아님 (3·2층 개수 표시에 안 섞임)");

            lightsOut.enabled = false;
            CollectionAssert.DoesNotContain(journal.BuildPage().Rules, LightsOut.RuleText(count), "스위치가 꺼지면 규정도 빠짐");
            Assert.IsFalse(LightsOut.Pending, "스위치가 꺼지면 끌 것 없음");
        }

        [Test]
        public void StepSeconds_ShrinksWithManyZones_AndSwitchSpotMirrorsTheCallPanel()
        {
            Assert.AreEqual(0f, LightsOut.StepSeconds(1, 0.2f, 2.6f));
            Assert.AreEqual(0.2f, LightsOut.StepSeconds(5, 0.2f, 2.6f), 1e-5f);
            Assert.AreEqual(0.1f, LightsOut.StepSeconds(27, 0.2f, 2.6f), 1e-5f, "다 꺼지는 데 2.6초를 넘지 않게");
            Assert.AreEqual(0.2f, LightsOut.StepSeconds(27, 0.2f, 0f), 1e-5f, "최대 시간 0 = 제한 없음");
            var spot = LightsOut.SwitchSpot(new Vector3(0.75f, 1.2f, -0.01f), Vector3.zero);
            Assert.That(Vector3.Distance(new Vector3(-0.75f, 1.2f, -0.004f), spot), Is.LessThan(1e-5f));
            Assert.AreEqual(new Vector3(1f, 2f, 3f), LightsOut.SwitchSpot(null, new Vector3(1f, 2f, 3f)));
        }
    }
}
