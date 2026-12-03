using System.IO;
using System.Linq;
using NightPatrol.Demo;
using NightPatrol.Run;
using NightPatrol.Title;
using NUnit.Framework;
using UnityEditor;

namespace NightPatrol.Tests
{
    // 12/02 시연 빌드: 층별 고정 시나리오 표 (DemoPlan)와 시연 표시 (DemoBuild·시작 화면 버전 글자)
    public class DemoPlanTests
    {
        private const string Floor5Scene = "Assets/Scenes/Floor5.unity";
        private const string AnomaliesPrefab = "Assets/Prefabs/Anomalies.prefab";
        private const string TaskTablePath = "Assets/Data/TaskTable_Floor5.asset";

        [TearDown]
        public void TearDown() => DemoBuild.Override = null;

        [Test]
        public void DefaultPlan_CoversFloors5To2_WithNoAnomaliesOn5_AndNoProblems()
        {
            var plan = DemoPlan.Default();
            CollectionAssert.AreEquivalent(new[] { 5, 4, 3, 2 }, plan.Select(f => f.floor).ToArray());
            Assert.IsNull(DemoPlan.Find(plan, 1), "1층은 표에 없음 (클리어)");
            Assert.IsEmpty(DemoPlan.Find(plan, 5).anomalies, "5층은 이상현상이 나오지 않는 층");
            foreach (int floor in new[] { 4, 3, 2 })
                Assert.That(DemoPlan.Find(plan, floor).anomalies.Length, Is.InRange(2, 5), $"{floor}층 이상현상 수");
            CollectionAssert.IsEmpty(DemoPlan.Problems(plan));
        }

        // AnomalyManager 규칙: 우는 아이·권투 글러브·자판기는 4·3층에만
        [Test]
        public void DefaultPlan_KeepsTheFloorLimitedAnomaliesOn4And3()
        {
            var plan = DemoPlan.Default();
            foreach (string name in new[] { "CryingChild_Anomaly", "BoxingGloveAnomaly", "VendingMachineAnomaly" })
            {
                var floors = plan.Where(f => f.anomalies.Contains(name)).Select(f => f.floor).ToArray();
                Assert.That(floors, Is.SubsetOf(new[] { 4, 3 }), name);
            }
        }

        // 팀원이 이상현상 오브젝트 이름을 바꾸면 시연에서 조용히 빠지므로 (경고만), 씬·프리팹 파일에 그 이름이 있는지 본다
        [Test]
        public void DefaultPlan_AnomalyNamesExistInTheGameScene()
        {
            string scene = File.ReadAllText(Floor5Scene);
            string prefab = File.ReadAllText(AnomaliesPrefab);
            foreach (var floor in DemoPlan.Default())
                foreach (string name in floor.anomalies)
                    Assert.IsTrue(scene.Contains($"m_Name: {name}\n") || scene.Contains($"m_Name: {name}\r\n") ||
                                  prefab.Contains($"m_Name: {name}\n") || prefab.Contains($"m_Name: {name}\r\n"),
                        $"{floor.floor}층 '{name}'이(가) Floor5 씬·Anomalies 프리팹에 없음 (이름이 바뀌었으면 DemoPlan도)");
        }

        // 점검 사항: 줄 번호가 실제 표 안이고, 대상이 그 줄의 대상 중 하나와 맞는지 (대상 패턴의 *를 01로 바꾼 Id로)
        [Test]
        public void DefaultPlan_TasksPointAtRealRows_AndTargetsInThoseRows()
        {
            var table = AssetDatabase.LoadAssetAtPath<TaskTable>(TaskTablePath);
            Assert.IsNotNull(table, TaskTablePath + " 없음");
            foreach (var floor in DemoPlan.Default())
                foreach (var task in floor.tasks)
                {
                    Assert.That(task.row, Is.InRange(1, table.Entries.Count), $"{floor.floor}층 줄 번호");
                    Assert.IsNull(TaskIds.PatternError(task.target), $"{floor.floor}층 대상 패턴 {task.target}");
                    string sample = task.target.Replace("*", "01");
                    var entry = table.Entries[task.row - 1];
                    CollectionAssert.Contains(TaskIds.Resolve(entry.ids, new[] { sample }), sample,
                        $"{floor.floor}층: {task.target}이(가) {task.row}번 줄 '{entry.label}'의 대상이 아님");
                }
        }

        [Test]
        public void Problems_CatchRepeatsBlanksAndBadRows()
        {
            var floors = new[]
            {
                new DemoFloor { floor = 4, anomalies = new[] { "A", "" }, tasks = new[] { new DemoTask { row = 0 } } },
                new DemoFloor { floor = 3, anomalies = new[] { "A" } },
                new DemoFloor { floor = 3 },
            };
            var problems = DemoPlan.Problems(floors);
            Assert.AreEqual(4, problems.Count, string.Join("\n", problems));
            Assert.IsTrue(problems.Any(p => p.Contains("빈 이상현상 이름")));
            Assert.IsTrue(problems.Any(p => p.Contains("줄 번호")));
            Assert.IsTrue(problems.Any(p => p.Contains("A이(가) 4층과 3층")));
            Assert.IsTrue(problems.Any(p => p.Contains("3층이 두 번")));
            CollectionAssert.IsEmpty(DemoPlan.Problems(null));
        }

        // 12/02 사용자: 4층 일지에 "427호 강의실 확인" — 불빛이 새는 문 = 이상현상이 있는 방을 한 번 보여 주고, 2층 204호는 스스로 알아챔
        [Test]
        public void DefaultPlan_Floor4ChecksClassroom427_AndFloor2LeavesItsClassroomUnwritten()
        {
            var plan = DemoPlan.Default();
            var floor4 = DemoPlan.Find(plan, 4);
            CollectionAssert.AreEqual(new[] { "527" }, floor4.roomChecks);
            CollectionAssert.Contains(floor4.anomalies, "527", "확인할 방의 이상현상이 그 층에 켜짐");
            Assert.AreEqual("427호 강의실 확인", DemoPlan.RoomCheckText("527", 4));
            var floor2 = DemoPlan.Find(plan, 2);
            CollectionAssert.Contains(floor2.anomalies, "504", "2층에도 강의실 (다른 방)");
            CollectionAssert.IsEmpty(floor2.roomChecks, "2층은 일지에 안 적음");
            foreach (int floor in new[] { 5, 3 })
                CollectionAssert.IsEmpty(DemoPlan.Find(plan, floor).roomChecks);
        }

        // 12/03 사용자: 5층은 화장실 문 대신 북쪽 날개 524호까지 가서 블라인드를 내린다 — 이상현상이 없는 층에서 맵 전체를 한 번 보여 줌
        [Test]
        public void DefaultPlan_Floor5WalksTo524_ToLowerTheMiddleBlind()
        {
            var floor5 = DemoPlan.Find(DemoPlan.Default(), 5);
            CollectionAssert.AreEqual(new[] { 1, 7 }, floor5.tasks.Select(t => t.row).ToArray(), "방화문, 524호 블라인드");
            CollectionAssert.AreEqual(new[] { "StairE.Door.*", "R24.Blind.03" }, floor5.tasks.Select(t => t.target).ToArray());
            var table = AssetDatabase.LoadAssetAtPath<TaskTable>(TaskTablePath);
            Assert.AreEqual("524호 블라인드 내리기", table.LabelFor(table.Entries[6], DemoPlan.Floor5Blind, 5), "일지 문구");
            // 씬에 그 블라인드가 있고 규정상 내려 있어야 정상 (점검 사항으로 뽑히면 올라가 있음)
            StringAssert.IsMatch(@"  Id: R24\.Blind\.03\r?\n  roomLabel: 524\r?\n  normalDown: 1", File.ReadAllText(Floor5Scene));
        }

        [Test]
        public void RoomCheckText_UsesTheRoomNumberShownOnThatFloor()
        {
            Assert.AreEqual("R03", DemoPlan.RoomArea("503"));
            Assert.AreEqual("R27", DemoPlan.RoomArea("527"));
            Assert.IsNull(DemoPlan.RoomArea("50"));
            Assert.IsNull(DemoPlan.RoomArea("5A3"));
            Assert.IsNull(DemoPlan.RoomArea(null));
            Assert.AreEqual("227호 강의실 확인", DemoPlan.RoomCheckText("527", 2));
            var table = AssetDatabase.LoadAssetAtPath<TaskTable>(TaskTablePath);
            Assert.AreEqual("427호 강의실 확인", DemoPlan.RoomCheckText("527", 4, table), "게임 점검 항목 표의 방 이름 규칙과 같음");
            Assert.AreEqual("403호 강의실 확인", DemoPlan.RoomCheckText("503", 4, table));
        }

        [Test]
        public void Problems_CatchRoomChecksThatAreNotTurnedOn()
        {
            var floors = new[]
            {
                new DemoFloor { floor = 4, anomalies = new[] { "503" }, roomChecks = new[] { "503", "504", "5A3" } },
            };
            var problems = DemoPlan.Problems(floors);
            Assert.AreEqual(2, problems.Count, string.Join("\n", problems));
            Assert.IsTrue(problems.Any(p => p.Contains("504") && p.Contains("이상현상 목록에 없음")));
            Assert.IsTrue(problems.Any(p => p.Contains("5A3") && p.Contains("세 자리")));
        }

        // 방마다 붙은 번호를 떼고 같은 꾸밈인지 본다 (Floor5 씬의 강의실 꾸밈 이름)
        [Test]
        public void DecorationKind_DropsTheRoomNumber()
        {
            Assert.AreEqual("Alice_TeaParty", DemoPlan.DecorationKind("Alice_TeaParty_503"));
            Assert.AreEqual("Camping", DemoPlan.DecorationKind("Camping_527"));
            Assert.AreEqual("SpaceStation", DemoPlan.DecorationKind("SpaceStation_504 (1)"));
            Assert.AreEqual("BirthdayParty_Combined", DemoPlan.DecorationKind("BirthdayParty_Combined"));
            Assert.AreEqual("RubberDuckAnomaly", DemoPlan.DecorationKind("RubberDuckAnomaly"));
            Assert.AreEqual(string.Empty, DemoPlan.DecorationKind(null));
        }

        [Test]
        public void DemoBuild_IsOffInTheEditorBuild_UnlessForced()
        {
            Assert.IsFalse(DemoBuild.Built, "에디터·테스트 어셈블리에는 NIGHTPATROL_DEMO가 없음");
            DemoBuild.Override = true;
            Assert.IsTrue(DemoBuild.IsOn);
            DemoBuild.Override = false;
            Assert.IsFalse(DemoBuild.IsOn);
        }

        [Test]
        public void TitleVersionText_ShowsTheDemoBuild()
        {
            Assert.AreEqual("v0.1", TitleScreen.VersionText("0.1", false));
            Assert.AreEqual("v0.1 · 시연 빌드", TitleScreen.VersionText("0.1", true));
        }
    }
}
