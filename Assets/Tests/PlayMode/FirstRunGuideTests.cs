using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NightPatrol.Anomalies;
using NightPatrol.Guide;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Patrol;
using NightPatrol.Phone;
using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/02 첫 회차 안내: 동작마다 처음 한 번 (한판 기준), 카메라 안내는 처음 포착한 이상현상에서 잠깐 느려짐
    public class FirstRunGuideTests
    {
        private class FakeTaskObject : PatrolObject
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

        private class FakeAnomaly : Anomaly
        {
            public override void Activate() => IsActive = true;
            public override void Deactivate() => IsActive = false;
        }

        private readonly List<GameObject> created = new List<GameObject>();
        private PatrolRun run;
        private JournalHolder journal;
        private FirstRunGuide guide;
        private bool spotted;
        private bool canShow;

        [SetUp]
        public void SetUp()
        {
            Time.timeScale = 1f;
            spotted = false;
            canShow = true;
            run = New("PatrolRun").AddComponent<PatrolRun>();
            journal = New("Clipboard").AddComponent<JournalHolder>();
            guide = New("Guide").AddComponent<FirstRunGuide>();   // Awake: PatrolRun·일지를 찾음, OnEnable: 층 시작 구독
            guide.CanShowOverride = () => canShow;
            guide.SpottedOverride = () => spotted;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created)
                if (go != null) Object.DestroyImmediate(go);
            created.Clear();
            Time.timeScale = 1f;
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private IEnumerator WaitFor(GuideStep step, float seconds = 2f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (guide.Showing != step && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(step, guide.Showing);
        }

        // 눈앞 4m에 켜진 이상현상 (보이는 큐브)과 그것을 보는 눈 카메라
        private FakeAnomaly AnomalyInFront(out Camera eye)
        {
            var eyeObject = New("Eye");
            eyeObject.transform.position = new Vector3(0f, 1.6f, 0f);
            eye = eyeObject.AddComponent<Camera>();
            eye.fieldOfView = 60f;
            var anomaly = New("FixedImageAnomaly_01").AddComponent<FakeAnomaly>();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(anomaly.transform, false);
            cube.transform.position = new Vector3(0f, 1.6f, 4f);
            anomaly.Activate();
            return anomaly;
        }

        // 5층 시작 → 일지 안내를 지나 보낸 상태 (카메라 시험용)
        private IEnumerator StartAndReadTheJournal()
        {
            yield return WaitFor(GuideStep.Journal);
            journal.SetRaised(true);
            journal.SetRaised(false);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Journal_ShowsAtTheFirstFloor_AndNotAgainAfterAFailure()
        {
            yield return WaitFor(GuideStep.Journal);
            StringAssert.Contains("<b>Tab</b>", guide.Text);
            Assert.IsTrue(guide.IsCardVisible);

            journal.SetRaised(true);
            yield return null;
            Assert.AreEqual(GuideStep.None, guide.Showing, "일지를 들면 사라짐");
            Assert.IsFalse(guide.IsCardVisible);
            Assert.IsTrue(guide.IsDone(GuideStep.Journal));

            journal.SetRaised(false);
            run.Fail();   // 같은 판: 5층부터 다시
            yield return null;
            yield return null;
            Assert.AreEqual(GuideStep.None, guide.Showing, "실패해도 본 안내는 다시 안 뜸");
        }

        [UnityTest]
        public IEnumerator Journal_Ignored_ComesBackAtTheNextFloorStart()
        {
            SetField(guide, "journalSeconds", 0.1f);
            yield return WaitFor(GuideStep.Journal);
            yield return new WaitForSecondsRealtime(0.25f);
            yield return null;
            Assert.AreEqual(GuideStep.None, guide.Showing, "시간이 다 되면 사라짐");
            Assert.IsFalse(guide.IsDone(GuideStep.Journal), "아직 일지를 안 들었음");

            run.JumpBy(1);
            yield return WaitFor(GuideStep.Journal);
        }

        [UnityTest]
        public IEnumerator Camera_FirstSighting_SlowsDownBriefly_AndShowsThePhoneSteps()
        {
            yield return StartAndReadTheJournal();
            spotted = true;
            yield return WaitFor(GuideStep.Camera);

            StringAssert.Contains("<b>Q</b></color> 휴대폰 → 휠로 카메라", guide.Text);
            Assert.AreEqual(GuideRules.SlowScale, Time.timeScale, 1e-4f, "처음 포착 때 잠깐 느려짐");
            Assert.IsTrue(guide.IsSlowing);

            yield return new WaitForSecondsRealtime(GuideRules.SlowSeconds + 0.1f);
            yield return null;
            Assert.AreEqual(1f, Time.timeScale, "실제 시간으로 잠깐 뒤 되돌림");
            Assert.AreEqual(GuideStep.Camera, guide.Showing, "안내는 카메라를 열 때까지 남음");
        }

        [UnityTest]
        public IEnumerator Camera_IgnoredPrompt_ComesBackLater_WithoutSlowingAgain()
        {
            SetField(guide, "cameraSeconds", 0.1f);
            SetField(guide, "retrySeconds", 0f);
            yield return StartAndReadTheJournal();
            spotted = true;
            yield return WaitFor(GuideStep.Camera);
            yield return new WaitForSecondsRealtime(GuideRules.SlowSeconds + 0.1f);
            yield return null;
            Assert.AreEqual(1f, Time.timeScale);

            yield return WaitFor(GuideStep.None);   // 시간이 다 됨
            yield return WaitFor(GuideStep.Camera); // 다음에 이상현상을 볼 때 한 번 더
            Assert.AreEqual(1f, Time.timeScale, "느려짐은 처음 한 번만");
        }

        // 12/02: 첫 이상현상을 만났을 때 외곽선 (처음에만) — 그것을 찍을 때까지, 한판에 한 번
        [UnityTest]
        public IEnumerator FirstAnomaly_IsOutlined_UntilItIsPhotographed_OnlyOnce()
        {
            var anomaly = AnomalyInFront(out var eye);
            guide.Outline.Eye = eye;
            yield return StartAndReadTheJournal();
            Assert.IsNull(guide.Outlined, "포착 전에는 없음");

            guide.SpottedAnomalyOverride = () => anomaly;
            yield return WaitFor(GuideStep.Camera);
            yield return null;
            Assert.AreSame(anomaly, guide.Outlined);
            Assert.IsTrue(guide.Outline.IsEyeShown, "화면 위 외곽선");
            Assert.Greater(guide.Outline.PartCount, 0, "큐브 렌더러");
            Assert.IsFalse(guide.Outline.IsLensShown, "카메라 앱이 없으면 뷰파인더 외곽선 없음");

            canShow = false;   // ESC 메뉴·검은 화면 등
            yield return null;
            yield return null;
            Assert.IsNull(guide.Outlined, "안내가 가려진 동안은 숨김");
            Assert.IsFalse(guide.Outline.IsEyeShown);
            canShow = true;
            yield return null;
            yield return null;
            Assert.AreSame(anomaly, guide.Outlined, "다시 보이면 이어서");

            SetField(guide, "shutterDone", true);   // 빗나간 한 장 (카메라 앱 Taken) — 외곽선은 남음
            yield return null;
            yield return null;
            Assert.AreSame(anomaly, guide.Outlined, "그것을 찍을 때까지 남음");

            run.Photos.Record(new List<Anomaly> { anomaly }, run.PlaySeconds);   // 찍힘
            yield return null;
            yield return null;
            Assert.IsNull(guide.Outlined, "찍으면 끝");
            Assert.IsFalse(guide.Outline.IsEyeShown);
            Assert.IsTrue(guide.OutlineDone);

            var second = AnomalyInFront(out _);
            guide.SpottedAnomalyOverride = () => second;
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsNull(guide.Outlined, "한판에 한 번");
        }

        // 카메라를 미리 열어 봤어도(아이콘 깜빡임) 처음 만난 이상현상은 외곽선 + 잠깐 느려짐 — 카메라 안내 카드는 생략
        [UnityTest]
        public IEnumerator FirstAnomaly_IsOutlined_EvenIfTheCameraWasOpenedBefore()
        {
            var anomaly = AnomalyInFront(out var eye);
            guide.Outline.Eye = eye;
            yield return StartAndReadTheJournal();
            SetField(guide, "cameraDone", true);
            SetField(guide, "shutterDone", true);

            guide.SpottedAnomalyOverride = () => anomaly;
            float until = Time.realtimeSinceStartup + 2f;
            while (guide.Outlined == null && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreSame(anomaly, guide.Outlined);
            Assert.AreEqual(GuideRules.SlowScale, Time.timeScale, 1e-4f, "처음 만난 순간 잠깐 느려짐");
            Assert.AreEqual(GuideStep.None, guide.Showing, "해 본 동작이라 카메라 안내 카드는 없음");
        }

        [UnityTest]
        public IEnumerator Outline_EndsAfterItsTime_EvenIfNotPhotographed()
        {
            SetField(guide, "outlineSeconds", 0.3f);
            var anomaly = AnomalyInFront(out var eye);
            guide.Outline.Eye = eye;
            yield return StartAndReadTheJournal();
            guide.SpottedAnomalyOverride = () => anomaly;
            yield return WaitFor(GuideStep.Camera);
            Assert.AreSame(anomaly, guide.Outlined);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return null;
            Assert.IsNull(guide.Outlined, "시간이 다 되면 끝");
            Assert.IsTrue(guide.OutlineDone);
            Assert.AreEqual(GuideStep.Camera, guide.Showing, "카메라 안내 카드는 따로");
        }

        [UnityTest]
        public IEnumerator Outline_Stops_WhenTheAnomalyIsGone()
        {
            var anomaly = AnomalyInFront(out var eye);
            guide.Outline.Eye = eye;
            yield return StartAndReadTheJournal();
            guide.SpottedAnomalyOverride = () => anomaly;
            yield return WaitFor(GuideStep.Camera);
            yield return null;
            Assert.AreSame(anomaly, guide.Outlined);

            anomaly.Deactivate();   // 찍혀 사라짐 등
            yield return null;
            yield return null;
            Assert.IsNull(guide.Outlined);
            Assert.IsFalse(guide.Outline.IsEyeShown);
            Assert.IsTrue(guide.OutlineDone, "처음 한 번으로 끝");
        }

        // 12/02: 첫 휴대폰 사용 때 카메라 앱 아이콘 둘레가 깜빡임 — 카메라를 처음 열 때까지 (한판 기준).
        // 12/04 사용자: 이상현상이 없는 5층에서는 안 깜빡이고, 첫 이상현상을 만나 위 카메라 안내 카드가 뜰 때부터
        [UnityTest]
        public IEnumerator CameraIcon_Blinks_FromTheFirstAnomalyCard_UntilTheCameraIsFirstOpened()
        {
            var phoneObject = New("Phone");
            phoneObject.SetActive(false);
            phoneObject.AddComponent<PhoneHolder>();
            var screen = phoneObject.AddComponent<PhoneScreen>();
            var apps = new GameObject("Apps");
            apps.transform.SetParent(phoneObject.transform, false);
            var app = apps.AddComponent<CameraApp>();
            phoneObject.SetActive(true);
            Object.DestroyImmediate(guide.gameObject);   // 휴대폰을 찾도록 휴대폰 뒤에 다시 붙임
            guide = New("Guide").AddComponent<FirstRunGuide>();
            guide.CanShowOverride = () => canShow;
            guide.SpottedOverride = () => spotted;
            SetField(guide, "journalDone", true);   // 5층 시작(일지 안내)은 SetUp의 안내가 이미 받았음 — 카메라 안내만 본다
            yield return null;
            yield return null;
            Assert.IsNull(screen.Hinted, "이상현상을 만나기 전(5층)에는 안 깜빡임");
            Assert.IsFalse(screen.IsHintShown(app));

            spotted = true;   // 첫 이상현상
            yield return WaitFor(GuideStep.Camera);
            yield return null;
            Assert.AreSame(app, screen.Hinted, "위 카메라 안내 카드와 같이");
            Assert.IsTrue(screen.IsHintShown(app), "홈 화면의 카메라 아이콘 둘레");
            float low = 1f, high = 0f;
            float until = Time.realtimeSinceStartup + GuideRules.BlinkPeriod * 1.2f;
            while (Time.realtimeSinceStartup < until)
            {
                low = Mathf.Min(low, screen.HintBrightness);
                high = Mathf.Max(high, screen.HintBrightness);
                yield return null;
            }
            Assert.Greater(high - low, 0.4f, "천천히 깜빡임");

            screen.Open(app);   // 카메라를 처음 엶
            yield return null;
            Assert.IsFalse(screen.IsHintShown(app), "앱 안에서는 안 보임");
            screen.GoHome();
            yield return null;
            yield return null;
            Assert.IsNull(screen.Hinted, "한 번 열어 봤으면 끝");
            Assert.IsFalse(screen.IsHintShown(app));
        }

        [UnityTest]
        public IEnumerator Slowdown_WaitsOutThePauseMenu_ThenRestores()
        {
            yield return StartAndReadTheJournal();
            spotted = true;
            yield return WaitFor(GuideStep.Camera);

            Time.timeScale = 0f;   // ESC 메뉴: 시간 정지 (닫을 때 메뉴가 연 순간의 배율로 되돌림)
            yield return new WaitForSecondsRealtime(GuideRules.SlowSeconds + 0.2f);
            Assert.AreEqual(0f, Time.timeScale, "메뉴가 열린 동안은 건드리지 않음");

            Time.timeScale = GuideRules.SlowScale;   // 메뉴를 닫음
            yield return null;
            yield return null;
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator Disabling_DuringTheSlowdown_PutsTimeBack()
        {
            yield return StartAndReadTheJournal();
            spotted = true;
            yield return WaitFor(GuideStep.Camera);
            Assert.AreEqual(GuideRules.SlowScale, Time.timeScale, 1e-4f);

            guide.enabled = false;   // 씬을 떠남 등
            Assert.AreEqual(1f, Time.timeScale, "느린 채로 남지 않음");
            Assert.AreEqual(GuideStep.None, guide.Showing);
        }

        // 12/02: 엘리베이터 안내는 한판에 처음 한 번 — 점검 사항을 다 처리하면 "엘리베이터로", 버튼을 보면 "E 길게", 엘리베이터를 탈 때까지 남음
        [UnityTest]
        public IEnumerator ElevatorGuide_AfterTheLastTask_StaysUntilTheElevatorIsUsed_OncePerRun()
        {
            var lamp = New("Corridor.Lamp.01").AddComponent<FakeTaskObject>();
            lamp.Id = "Corridor.Lamp.01";
            var tasks = run.gameObject.AddComponent<FloorTasks>();
            var table = ScriptableObject.CreateInstance<TaskTable>();
            try
            {
                SetField(table, "entries", new[] { new TaskTable.Entry { label = "전등 끄기", ids = new[] { "Corridor.Lamp.01" } } });
                SetField(tasks, "table", table);
                SetField(tasks, "minTasks", 1);
                SetField(tasks, "maxTasks", 1);
                bool aiming = false;
                guide.AimingElevatorOverride = () => aiming;
                run.RestartFloor();   // SetUp에서 만든 층 진행은 시험 본문 전에 이미 시작함 — 점검 항목 표를 붙인 뒤 다시 시작
                yield return StartAndReadTheJournal();   // 5층 시작: 전등이 점검 사항 (꺼야 함)
                Assert.IsFalse(lamp.normal);
                aiming = true;
                yield return null;
                yield return null;
                Assert.AreEqual(GuideStep.None, guide.Showing, "할 일이 남은 동안은 버튼을 봐도 없음");
                aiming = false;

                lamp.normal = true;   // 처리
                yield return WaitFor(GuideStep.ElevatorReady);
                StringAssert.Contains("엘리베이터로 돌아가세요", guide.Text);
                yield return new WaitForSecondsRealtime(1f);
                Assert.AreEqual(GuideStep.ElevatorReady, guide.Showing, "시간이 지나도 남음");

                aiming = true;   // 엘리베이터 버튼을 봄
                yield return WaitFor(GuideStep.Elevator);
                StringAssert.Contains("길게", guide.Text);
                aiming = false;   // 눈을 돌려도
                yield return new WaitForSecondsRealtime(1f);
                Assert.AreEqual(GuideStep.Elevator, guide.Showing, "탈 때까지 남음");

                run.Judge();   // 엘리베이터를 E로 길게 눌러 탐 (판정)
                yield return WaitFor(GuideStep.None);
                Assert.IsTrue(guide.IsDone(GuideStep.ElevatorReady));
                Assert.IsTrue(guide.IsDone(GuideStep.Elevator));

                run.RestartFloor();   // 같은 판에서 다시: 점검 사항을 또 처리해도 다시 안 뜸
                yield return null;
                lamp.normal = true;
                yield return new WaitForSecondsRealtime(0.3f);
                Assert.AreEqual(GuideStep.None, guide.Showing, "한판에 처음 한 번");
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        }

        // 12/03 사용자: "엘리베이터로" 안내 뒤 근처에 가면 스위치에 외곽선 + "엘리베이터에 탑승하기 전에 스위치를 눌러 불을 끄세요".
        // 끄기 전에는 버튼을 봐도 "E 길게"로 안 바뀌고, 끄면 버튼을 안 봐도 바로 "E 길게". 엘리베이터 자체는 막지 않음
        [UnityTest]
        public IEnumerator ElevatorGuide_NearTheSwitch_OutlinesIt_ThenSaysHoldE_OnceTheLightsAreOut()
        {
            var car = New("Elevator_Base").transform;   // 스위치가 붙을 엘리베이터 (버튼 판)
            var panel = new GameObject("CarPanel_Main");
            panel.transform.SetParent(car, false);
            panel.AddComponent<Elevator>();
            var lightsOut = New("LightsOut").AddComponent<LightsOut>();
            var lamp = New("Corridor.Lamp.01").AddComponent<FakeTaskObject>();
            lamp.Id = "Corridor.Lamp.01";
            var tasks = run.gameObject.AddComponent<FloorTasks>();
            var table = ScriptableObject.CreateInstance<TaskTable>();
            try
            {
                SetField(table, "entries", new[] { new TaskTable.Entry { label = "전등 끄기", ids = new[] { "Corridor.Lamp.01" } } });
                SetField(tasks, "table", table);
                SetField(tasks, "minTasks", 1);
                SetField(tasks, "maxTasks", 1);
                bool aiming = false, near = true;   // 점검 사항을 엘리베이터 옆에서 끝냄
                guide.AimingElevatorOverride = () => aiming;
                guide.NearSwitchOverride = () => near;
                run.RestartFloor();
                yield return StartAndReadTheJournal();
                lamp.normal = true;   // 점검 사항 처리
                yield return WaitFor(GuideStep.ElevatorReady);
                Assert.IsTrue(LightsOut.Pending, "아직 불을 안 끔");
                Assert.IsNull(guide.OutlinedThing);
                aiming = true;   // 끄기 전에 버튼을 봄
                yield return new WaitForSecondsRealtime(1f);
                Assert.AreEqual(GuideStep.ElevatorReady, guide.Showing, "\"엘리베이터로\"를 읽을 시간 — 버튼을 봐도 \"E 길게\"로 안 바뀜");

                yield return WaitFor(GuideStep.LightsOut, FirstRunGuide.ReadyMinSeconds + 1f);   // 근처: 소등 안내로
                StringAssert.Contains("엘리베이터에 탑승하기 전에", guide.Text);
                Assert.AreSame(lightsOut.Switch, guide.OutlinedThing, "스위치에 외곽선");
                Assert.IsNull(guide.Outlined, "이상현상 외곽선 아님");
                near = false;   // 멀어져도 불을 끌 때까지 남음
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.AreEqual(GuideStep.LightsOut, guide.Showing);

                aiming = false;
                lightsOut.Interact(null);   // 문 옆 스위치로 소등
                yield return WaitFor(GuideStep.Elevator);
                StringAssert.Contains("길게", guide.Text);
                Assert.IsNull(guide.OutlinedThing, "외곽선 끝");
                Assert.IsTrue(guide.IsDone(GuideStep.LightsOut));
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        }

        [UnityTest]
        public IEnumerator ElevatorReady_NotShown_OnAFloorThatHadNothingToDo()
        {
            yield return StartAndReadTheJournal();   // 점검 사항 표 없음 = 할 일 없음
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(GuideStep.None, guide.Showing);
            Assert.IsFalse(guide.IsDone(GuideStep.ElevatorReady));
        }

        // 엘리베이터 판정과 같은 기준: 점검 사항이 아닌 사물을 바꿔 둔 채면 아직 남은 일 — "모두 처리했습니다"라고 하지 않음
        [UnityTest]
        public IEnumerator ElevatorReady_WaitsForEverythingTheJudgmentChecks()
        {
            var lamp = New("Corridor.Lamp.01").AddComponent<FakeTaskObject>();
            lamp.Id = "Corridor.Lamp.01";
            var window = New("Corridor.Window.01").AddComponent<FakeTaskObject>();
            window.Id = "Corridor.Window.01";
            var tasks = run.gameObject.AddComponent<FloorTasks>();
            var table = ScriptableObject.CreateInstance<TaskTable>();
            try
            {
                SetField(table, "entries", new[] { new TaskTable.Entry { label = "전등 끄기", ids = new[] { "Corridor.Lamp.01" } } });
                SetField(tasks, "table", table);
                SetField(tasks, "minTasks", 1);
                SetField(tasks, "maxTasks", 1);
                run.RestartFloor();   // 점검 항목 표를 붙인 뒤 다시 시작 (SetUp의 층 진행은 이미 시작함)
                yield return StartAndReadTheJournal();   // 5층 시작: 전등만 점검 사항
                Assert.IsFalse(lamp.normal);
                Assert.IsTrue(window.normal);

                window.normal = false;   // 점검 사항이 아닌 창문을 열어 둠
                lamp.normal = true;      // 점검 사항은 처리
                yield return new WaitForSecondsRealtime(0.6f);
                Assert.AreEqual(GuideStep.None, guide.Showing, "판정에서 남은 일로 치므로 안내 없음");

                window.normal = true;
                yield return WaitFor(GuideStep.ElevatorReady);
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        }

        [UnityTest]
        public IEnumerator NothingShows_WhileTheGameCannotShowIt_AndTheTimerWaits()
        {
            canShow = false;   // ESC 메뉴·층 이동 화면·조작 잠금
            guide.enabled = false;   // 시험 틀이 본문 전 첫 프레임에 이미 띄운 카드를 내리고(상태는 그대로) 가려진 채로 다시
            guide.enabled = true;
            yield return null;
            yield return null;
            Assert.AreEqual(GuideStep.None, guide.Showing);

            canShow = true;
            yield return WaitFor(GuideStep.Journal);
            canShow = false;
            yield return null;
            Assert.IsFalse(guide.IsCardVisible, "가려진 동안은 숨김");
            Assert.AreEqual(GuideStep.Journal, guide.Showing, "다시 보이면 이어서");
            canShow = true;
            yield return null;
            Assert.IsTrue(guide.IsCardVisible);
        }
    }
}
