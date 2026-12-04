using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NightPatrol.Anomalies;
using NightPatrol.Demo;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Patrol;
using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/02 시연 빌드: 층이 시작되면 유연주님 AnomalyManager가 무작위로 켠 이상현상을 시스템이 끄고 정해 둔 것만 켠다 (AnomalyManager는 그대로).
    // 점검 사항도 정해 둔 줄·대상으로 (FloorTasks.Plan). 강의실 확인은 일지 맨 위에 더 적고 찍히면 해결, 강의실 꾸밈은 이번 판에 보여 준 종류를 피함
    public class DemoScenarioTests
    {
        private class FakeAnomaly : Anomaly
        {
            public int resets;
            public override void Activate() => IsActive = true;
            public override void Deactivate() => IsActive = false;
            public override void ResetAfterFloorReset()
            {
                resets++;
                Deactivate();
            }
        }

        private class FakeDoor : PatrolObject
        {
            public bool normal = true;
            public override bool IsNormal => normal;
            public override void ResetToDefault() => normal = true;
            public override bool TrySetAbnormal()
            {
                normal = false;
                return true;
            }
            public override string Prompt => string.Empty;
            public override void Interact(PlayerInteractor who) { }
        }

        private readonly List<GameObject> created = new List<GameObject>();
        private PatrolRun run;
        private FloorTasks tasks;
        private TaskTable table;
        private DemoScenario scenario;
        private JournalView journal;
        private FakeAnomaly random1, planned4a, planned4b, planned3;

        [SetUp]
        public void SetUp()
        {
            var go = New("Run");
            run = go.AddComponent<PatrolRun>();
            tasks = go.AddComponent<FloorTasks>();
            table = ScriptableObject.CreateInstance<TaskTable>();
            SetField(table, "entries", new[]
            {
                new TaskTable.Entry { label = "계단실 방화문 잠금 확인", ids = new[] { "Stair*.Door.*" } },
                new TaskTable.Entry { label = "화장실 문 잠금 확인", ids = new[] { "WCFE.Door.*", "WCME.Door.*" } },
            });
            SetField(tasks, "table", table);
            foreach (string id in new[] { "StairE.Door.01", "StairW.Door.01", "WCFE.Door.01", "WCME.Door.01" })
                New(id).AddComponent<FakeDoor>().Id = id;

            random1 = Anomaly("Random1");
            planned4a = Anomaly("Planned4A");
            planned4b = Anomaly("Planned4B");
            planned3 = Anomaly("Planned3");

            // 유연주님 AnomalyManager 그대로: 4·3·2층에 후보(Random1) 중 1개를 무작위로 켠다
            var manager = New("Anomalies").AddComponent<AnomalyManager>();
            SetField(manager, "redMonitorAnomalies", new Anomaly[] { random1 });
            foreach (int floor in new[] { 4, 3, 2 })
            {
                SetField(manager, $"floor{floor}MinAnomalyCount", 1);
                SetField(manager, $"floor{floor}MaxAnomalyCount", 1);
            }

            journal = New("Journal").AddComponent<JournalView>();   // 시나리오보다 먼저 (시나리오가 일지 수정자로 등록)
            scenario = New("Demo").AddComponent<DemoScenario>();   // OnEnable: 층 시작 구독, FloorTasks.Plan, 일지 수정자
            SetField(scenario, "floors", new[]
            {
                new DemoFloor { floor = 5, tasks = new[] { new DemoTask { row = 1, target = "StairE.Door.*" } } },
                new DemoFloor { floor = 4, anomalies = new[] { "Planned4A", "Planned4B" } },
                new DemoFloor
                {
                    floor = 3, anomalies = new[] { "Planned3", "NoSuchAnomaly" },
                    tasks = new[] { new DemoTask { row = 2, target = "WCME.Door.*" } },
                },
            });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created)
                if (go != null) Object.DestroyImmediate(go);
            created.Clear();
            Object.DestroyImmediate(table);
            ClassroomAnomalyController.ResetUsedTypes();
        }

        // 유연주님 강의실 이상현상 그대로: 원래 가구 + 꾸밈(러버덕·사과 회의·생일 파티·보물 칸 순서). 켜면 그중 하나를 무작위로
        private ClassroomAnomalyController Classroom(string name, params string[] decorations)
        {
            var room = New(name);
            room.SetActive(false);
            var controller = room.AddComponent<ClassroomAnomalyController>();
            var original = new GameObject("OriginalContents_" + name);
            original.transform.SetParent(room.transform, false);
            new GameObject("Desk").transform.SetParent(original.transform, false);
            SetField(controller, "originalContents", original);
            string[] fields = { "rubberDuckAnomaly", "appleMeetingAnomaly", "birthdayPartyAnomaly", "treasureAnomaly" };
            for (int i = 0; i < decorations.Length; i++)
            {
                var decoration = new GameObject(decorations[i]);
                decoration.transform.SetParent(room.transform, false);
                decoration.SetActive(false);
                SetField(controller, fields[i], decoration);
            }
            room.SetActive(true);
            return controller;
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        private FakeAnomaly Anomaly(string name) => New(name).AddComponent<FakeAnomaly>();

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private string[] TaskIds() => tasks.CurrentTasks.Select(t => t.Target.Id).ToArray();

        [UnityTest]
        public IEnumerator Floor5_UsesThePlannedTasks_AndHasNoAnomalies()
        {
            yield return null;   // PatrolRun.Start → 5층
            Assert.AreSame(scenario, tasks.Plan);
            CollectionAssert.AreEqual(new[] { "StairE.Door.01" }, TaskIds(), "정해 둔 줄(1번)의 정해 둔 대상");
            Assert.IsFalse(random1.IsActive || planned4a.IsActive || planned3.IsActive);
        }

        [UnityTest]
        public IEnumerator PlannedFloor_ReplacesTheManagersRandomPick()
        {
            yield return null;
            run.JumpBy(1);   // 4층: 매니저가 Random1을 켠 뒤 시나리오가 바꿈

            Assert.IsFalse(random1.IsActive, "무작위로 켜진 것은 꺼짐");
            Assert.IsTrue(planned4a.IsActive && planned4b.IsActive);
            CollectionAssert.AreEqual(new Anomaly[] { planned4a, planned4b }, scenario.Active.ToArray());
            CollectionAssert.IsEmpty(TaskIds(), "점검 사항이 없게 정한 층");
        }

        [UnityTest]
        public IEnumerator RestartingTheFloor_ResetsThePicks_AndTurnsThemOnAgain()
        {
            yield return null;
            run.JumpBy(1);
            planned4a.Deactivate();   // 찍혀서 사라짐

            run.RestartFloor();

            Assert.AreEqual(1, planned4a.resets, "층이 다시 시작될 때 AnomalyManager처럼 ResetAfterFloorReset");
            Assert.IsTrue(planned4a.IsActive && planned4b.IsActive, "다시 정해 둔 대로");
            Assert.IsFalse(random1.IsActive);
        }

        [UnityTest]
        public IEnumerator NextFloor_ReleasesThePreviousPicks_AndSkipsMissingNames()
        {
            yield return null;
            run.JumpBy(1);
            LogAssert.Expect(LogType.Warning, new Regex("NoSuchAnomaly"));
            run.JumpBy(1);   // 3층

            Assert.IsFalse(planned4a.IsActive || planned4b.IsActive, "앞 층 것은 꺼짐");
            Assert.IsTrue(planned3.IsActive, "없는 이름은 건너뛰고 나머지는 켬");
            CollectionAssert.AreEqual(new Anomaly[] { planned3 }, scenario.Active.ToArray());
            CollectionAssert.AreEqual(new[] { "WCME.Door.01" }, TaskIds(), "같은 줄의 다른 대상(WCFE)이 아니라 정해 둔 대상");
        }

        [UnityTest]
        public IEnumerator FloorMissingFromThePlan_StaysRandom()
        {
            yield return null;
            run.JumpBy(3);   // 2층은 표에 없음

            Assert.IsTrue(random1.IsActive, "AnomalyManager의 무작위 그대로");
            CollectionAssert.IsEmpty(scenario.Active);
            Assert.That(tasks.CurrentTasks.Count, Is.InRange(1, 2), "점검 사항도 표에서 무작위");
        }

        [UnityTest]
        public IEnumerator ArrivingAtTheLastFloor_TurnsThePicksOff()
        {
            yield return null;
            run.JumpBy(1);
            run.JumpBy(4);   // 1층 도착 (클리어): FloorReset이 오지 않음

            Assert.IsTrue(run.IsCleared);
            Assert.IsFalse(planned4a.IsActive || planned4b.IsActive, "엔딩에 남지 않게");
            CollectionAssert.IsEmpty(scenario.Active);
        }

        // 12/02 사용자: 4층 일지에 "427호 강의실 확인" — 맨 위에 적고, 그 방 이상현상이 찍히면 해결. 점검 판정은 그대로 (안 찍으면 "안 찍음")
        [UnityTest]
        public IEnumerator RoomCheck_IsWrittenFirstInTheJournal_AndSolvedOnceItsAnomalyIsPhotographed()
        {
            var room = Anomaly("527");
            SetField(scenario, "floors", new[]
            {
                new DemoFloor
                {
                    floor = 4, anomalies = new[] { "Planned4A", "527" }, roomChecks = new[] { "527" },
                    tasks = new[] { new DemoTask { row = 2, target = "WCME.Door.*" } },
                },
            });
            yield return null;
            CollectionAssert.DoesNotContain(journal.BuildPage().Tasks, "427호 강의실 확인", "5층에는 없음");
            run.JumpBy(1);

            var page = journal.BuildPage();
            CollectionAssert.AreEqual(new[] { "427호 강의실 확인", "화장실 문 잠금 확인" }, page.Tasks, "맨 위에, 원래 점검 사항은 그대로");
            CollectionAssert.DoesNotContain(page.Solved, "427호 강의실 확인");

            run.Photos.Record(new List<Anomaly> { room }, run.PlaySeconds);   // 찍힘 → 사라짐 (CameraApp과 같은 순서)
            room.Deactivate();
            CollectionAssert.Contains(journal.BuildPage().Solved, "427호 강의실 확인", "찍히면 해결 (중간선)");

            run.RestartFloor();   // 층을 다시 시작하면 다시 처리할 것
            page = journal.BuildPage();
            Assert.AreEqual("427호 강의실 확인", page.Tasks[0]);
            CollectionAssert.DoesNotContain(page.Solved, "427호 강의실 확인");

            scenario.enabled = false;   // 시나리오가 꺼지면 일지 수정도 해제
            CollectionAssert.DoesNotContain(journal.BuildPage().Tasks, "427호 강의실 확인");
        }

        [UnityTest]
        public IEnumerator RoomCheck_WhoseRoomIsNotOn_IsNotWritten()
        {
            SetField(scenario, "floors", new[] { new DemoFloor { floor = 4, anomalies = new[] { "Planned4A" }, roomChecks = new[] { "527" } } });
            yield return null;
            run.JumpBy(1);
            CollectionAssert.IsEmpty(journal.BuildPage().Tasks, "켜지지 않은 방은 확인할 것이 없음");
        }

        // 4층 427호와 2층 204호가 같은 꾸밈이면 2층의 놀람이 줄어서, 이번 판에 보여 준 종류는 다시 뽑는다 (유연주님 코드는 그대로)
        [UnityTest]
        public IEnumerator ClassroomDecoration_AvoidsTheKindAlreadyShownThisRun()
        {
            ClassroomAnomalyController.ResetUsedTypes();
            var room427 = Classroom("527", "RubberDuckAnomaly");   // 꾸밈이 하나뿐 → 4층은 반드시 러버덕
            var room204 = Classroom("504", "RubberDuckAnomaly", "AppleMeetingAnomaly", "BirthdayParty_Combined", "Treasure_Classroom_Combined");
            SetField(scenario, "floors", new[]
            {
                new DemoFloor { floor = 4, anomalies = new[] { "527" } },
                new DemoFloor { floor = 2, anomalies = new[] { "504" } },
            });
            yield return null;
            run.JumpBy(1);   // 4층
            Assert.IsTrue(room427.IsActive);
            Assert.AreEqual("RubberDuckAnomaly", room427.ActiveClassroomAnomaly.name);

            run.JumpBy(2);   // 2층 (4층 것은 꺼짐)
            Assert.IsFalse(room427.IsActive);
            Assert.IsTrue(room204.IsActive);
            Assert.AreNotEqual("RubberDuckAnomaly", room204.ActiveClassroomAnomaly.name, "4층에서 보여 준 꾸밈은 피함 (4종 중 남은 3종에서)");
            Assert.IsTrue(room204.ActiveClassroomAnomaly.activeSelf, "고른 꾸밈만 켜짐");
            CollectionAssert.AreEqual(new Anomaly[] { room204 }, scenario.Active.ToArray());
        }

        [UnityTest]
        public IEnumerator Disabled_GivesTheTasksBackToTheRandomTable()
        {
            yield return null;
            scenario.enabled = false;
            Assert.IsNull(tasks.Plan);
            run.JumpBy(1);
            Assert.IsFalse(planned4a.IsActive, "꺼진 시나리오는 이상현상을 바꾸지 않음");
            Assert.IsTrue(random1.IsActive);
        }
    }
}
