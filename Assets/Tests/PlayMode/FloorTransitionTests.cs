using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NightPatrol.Audio;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Patrol;
using NightPatrol.Phone;
using NightPatrol.Player;
using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // All durations are 0, so a whole transition finishes within a few frames.
    // Each UnityTest first waits a frame: PatrolRun.Start then starts floor 5 and resets every object.
    public class FloorTransitionTests
    {
        private class FakePatrolObject : PatrolObject
        {
            public bool normal = true;
            public override bool IsNormal => normal;
            public override void ResetToDefault() => normal = true;
            public override string Prompt => string.Empty;
            public override void Interact(PlayerInteractor who) { }
        }

        // A teammate's object whose state check has a bug.
        private class ThrowingPatrolObject : PatrolObject
        {
            public override bool IsNormal => throw new System.InvalidOperationException("IsNormal bug");
            public override void ResetToDefault() { }
            public override string Prompt => string.Empty;
            public override void Interact(PlayerInteractor who) { }
        }

        private readonly List<GameObject> created = new List<GameObject>();
        private readonly List<string> events = new List<string>();
        private PatrolRun run;
        private PlayerMovement movement;
        private PlayerLook look;
        private Transform cam;
        private JournalHolder journal;
        private ScreenFader fader;
        private FloorTransition transition;

        [SetUp]
        public void SetUp()
        {
            run = New("PatrolRun").AddComponent<PatrolRun>();

            // The player scripts log an error when their input references are empty; that is expected here.
            LogAssert.Expect(LogType.Error, new Regex("PlayerMovement에 PlayerSettings와 Player/Move"));
            LogAssert.Expect(LogType.Error, new Regex("PlayerLook에 PlayerSettings, 자식 카메라, Player/Look"));
            var body = New("Player");
            movement = body.AddComponent<PlayerMovement>();
            look = body.AddComponent<PlayerLook>();
            cam = new GameObject("Camera").transform;
            cam.SetParent(body.transform);
            SetField(look, "cameraTransform", cam);
            var clipboard = new GameObject("Clipboard");   // like the prefab: Player/PlayerCamera/Clipboard
            clipboard.transform.SetParent(cam);
            journal = clipboard.AddComponent<JournalHolder>();

            var faderObject = New("Fader");
            faderObject.AddComponent<CanvasGroup>();
            fader = faderObject.AddComponent<ScreenFader>();

            transition = New("Transition").AddComponent<FloorTransition>();   // Awake finds run, player and fader
            SetField(transition, "fadeSeconds", 0f);
            SetField(transition, "holdSeconds", 0f);
            SetField(transition, "wakeSeconds", 0f);
            SetField(transition, "rideSeconds", 0f);   // 문이 있으면 검은 화면 대신 운행 (12/02)
            SetField(transition, "fadeInOnStart", false);

            events.Clear();
            transition.DescendStarted += () => events.Add("Descend");
            transition.Arrived += floor => events.Add($"Arrived {floor}");
            transition.WakeStarted += () => events.Add("Wake");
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

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private IEnumerator WaitUntilIdle()
        {
            for (int i = 0; i < 60 && transition.IsBusy; i++) yield return null;
            Assert.IsFalse(transition.IsBusy, "연출이 끝나지 않음");
        }

        // 송지우님 ElevatorDoors (Elevator_Base 루트): 자식 Door_Left·Door_Right를 이름으로 찾고, 기본은 열린 채 시작
        private NightPatrol.ElevatorDoors MakeDoors(float moveSeconds)
        {
            var root = New("Elevator_Base");
            new GameObject("Door_Left").transform.SetParent(root.transform);
            new GameObject("Door_Right").transform.SetParent(root.transform);
            var doors = root.AddComponent<NightPatrol.ElevatorDoors>();
            doors.moveSeconds = moveSeconds;
            SetField(transition, "doors", doors);
            return doors;
        }

        [UnityTest]
        public IEnumerator Descend_ChangesFloor_LocksDuring_UnlocksAfter()
        {
            yield return null;
            transition.Descend();
            Assert.IsTrue(transition.IsBusy);
            Assert.IsTrue(movement.IsBlocked);
            Assert.IsTrue(look.IsBlocked);

            yield return WaitUntilIdle();
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.IsFalse(movement.IsBlocked);
            Assert.IsFalse(look.IsBlocked);
            Assert.AreEqual(0f, fader.Alpha);
            CollectionAssert.AreEqual(new[] { "Descend", "Arrived 4" }, events);
        }

        // 01_10: 엘리베이터에 붙인 SoundEmitter의 "하행 시작"·"도착" 묶음이 연출에 맞춰 저절로 울림 (도착은 층 시작이 끝난 뒤라 조용하지 않음)
        [UnityTest]
        public IEnumerator SoundEmitter_PlaysDescendAndArrivalCues()
        {
            yield return null;
            var descendClip = AudioClip.Create("descend", 441, 1, 44100, false);
            var arriveClip = AudioClip.Create("arrive", 441, 1, 44100, false);
            var elevator = New("Elevator");
            elevator.SetActive(false);
            var emitter = elevator.AddComponent<NightPatrol.Audio.SoundEmitter>();
            SetField(emitter, "cues", new[]
            {
                new NightPatrol.Audio.SoundEmitter.Cue { name = "하행", clips = new[] { descendClip }, playOn = NightPatrol.Audio.SoundEmitter.Moment.DescendStarted },
                new NightPatrol.Audio.SoundEmitter.Cue { name = "도착", clips = new[] { arriveClip }, playOn = NightPatrol.Audio.SoundEmitter.Moment.Arrived },
            });
            elevator.SetActive(true);   // OnEnable에서 FloorTransition을 찾아 구독

            try
            {
                transition.Descend();
                yield return WaitUntilIdle();

                Assert.AreEqual(2, emitter.PlayCount);
                Assert.AreSame(arriveClip, emitter.LastClip);
            }
            finally
            {
                Object.DestroyImmediate(descendClip);
                Object.DestroyImmediate(arriveClip);
            }
        }

        [UnityTest]
        public IEnumerator SecondDescendWhileBusy_IsIgnored()
        {
            yield return null;
            transition.Descend();
            transition.Descend();
            yield return WaitUntilIdle();
            Assert.AreEqual(4, run.CurrentFloor);
        }

        [UnityTest]
        public IEnumerator Fail_WakesUp_WithLevelViewAndClearScreen()
        {
            yield return null;
            New("Lamp").AddComponent<FakePatrolObject>().normal = false;   // judged abnormal → fail
            cam.localRotation = Quaternion.Euler(-20f, 0f, 0f);

            transition.Descend();
            yield return WaitUntilIdle();

            Assert.AreEqual(2, run.Attempt);
            Assert.AreEqual(5, run.CurrentFloor);
            Assert.That(Quaternion.Angle(cam.localRotation, Quaternion.identity), Is.LessThan(0.01f));
            Assert.AreEqual(0f, fader.Alpha);
            Assert.IsFalse(movement.IsBlocked);
            CollectionAssert.AreEqual(new[] { "Descend", "Wake" }, events);
        }

        [UnityTest]
        public IEnumerator FailOutsideTheElevator_AlsoWakesUp()
        {
            yield return null;
            run.Fail();   // 개발자 메뉴 F3과 같은 경로
            yield return WaitUntilIdle();
            Assert.AreEqual(0f, fader.Alpha);
            CollectionAssert.AreEqual(new[] { "Wake" }, events);
        }

        [UnityTest]
        public IEnumerator Elevator_UsesTransition_AndHidesPromptWhileBusy()
        {
            yield return null;
            var elevator = New("Elevator").AddComponent<Elevator>();   // Awake finds the run and the transition
            elevator.Interact(null);
            Assert.AreEqual(string.Empty, elevator.Prompt);

            yield return WaitUntilIdle();
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.AreEqual("E 길게 - 아래층으로", elevator.Prompt);
        }

        [Test]
        public void Descend_AfterClear_IsIgnored()
        {
            run.JumpBy(4);
            transition.Descend();
            Assert.IsFalse(transition.IsBusy);
        }

        // ── 시작 페이드 (00_12: 이 동안 ESC 메뉴가 안 열림) ──
        // SetUp에서 만든 연출은 테스트 본문 전에 이미 Start를 마쳐서(시작 페이드 끔) 시작 페이드를 켠 새 연출을 만든다
        private void UseTransitionWithStartFade()
        {
            Object.DestroyImmediate(transition.gameObject);
            transition = New("Transition").AddComponent<FloorTransition>();   // 시작 페이드 켜짐 (기본). Awake가 run·player·fader를 찾음
            SetField(transition, "fadeSeconds", 1f);   // 첫 프레임이 길어도(최대 0.33초) 한 번에 끝나지 않게
        }

        [UnityTest]
        public IEnumerator StartFade_CoversTheScreen_UntilItEnds()
        {
            UseTransitionWithStartFade();
            yield return null;   // Start: 검은 화면에서 밝아지기 시작
            Assert.IsTrue(transition.IsScreenCovered);
            Assert.IsFalse(transition.IsBusy);   // 조작은 안 잠금

            float until = Time.realtimeSinceStartup + 3f;
            while (transition.IsScreenCovered && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsFalse(transition.IsScreenCovered, "시작 페이드가 끝났는데 계속 덮여 있음");
            Assert.AreEqual(0f, fader.Alpha);
        }

        // ── 퇴근 (1층 도착 뒤, 00_12. 엔딩이 정해지기 전 임시 끝) ──
        [Test]
        public void EndShift_BeforeClear_IsIgnored()
        {
            transition.EndShift();
            Assert.IsFalse(transition.IsBusy);
        }

        [UnityTest]
        public IEnumerator EndShift_AfterClear_LocksDarkensAndRestarts()
        {
            yield return null;
            run.JumpBy(4);   // 1층 도착 = 클리어
            SetField(transition, "endSeconds", 0f);
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                Assert.IsTrue(transition.IsBusy);
                Assert.IsTrue(movement.IsBlocked);

                for (int i = 0; i < 60 && restarts == 0; i++) yield return null;
                Assert.AreEqual(1, restarts, "처음으로 돌아가지 않음");
                Assert.AreEqual(1f, fader.Alpha);   // 검은 화면인 채로 씬을 다시 부른다
            }
            finally
            {
                GameRestart.Override = null;
            }
        }

        // 12/03 엔딩: 퇴근하면 휴대폰을 두 번 본다 — "05:32 · 1층"(12/04부터 1층 근무 시각) → 넣었다가 → "00:00 · 5층" → 엘리베이터 도착 소리 → 어두워짐 → 처음으로
        [UnityTest]
        public IEnumerator EndShift_WithAPhone_ShowsTwoTimes_ThenTheArrivalChime_ThenRestarts()
        {
            cam.gameObject.AddComponent<Camera>().enabled = false;
            var phoneObject = new GameObject("Phone");
            phoneObject.transform.SetParent(cam, false);
            phoneObject.SetActive(false);
            var holder = phoneObject.AddComponent<PhoneHolder>();
            var screen = phoneObject.AddComponent<PhoneScreen>();
            phoneObject.SetActive(true);
            var emitter = transition.gameObject.AddComponent<SoundEmitter>();
            var chime = AudioClip.Create("chime", 4410, 1, 44100, false);
            SetField(emitter, "cues", new[]
            {
                new SoundEmitter.Cue { name = FloorTransition.ArrivalCue, clips = new[] { chime }, pitchJitter = 0f, playOn = SoundEmitter.Moment.Arrived },
            });
            SetField(transition, "phonePauseSeconds", 0f);
            SetField(transition, "phoneLookSeconds", 0.2f);
            SetField(transition, "phoneAwaySeconds", 0.1f);
            SetField(transition, "chimeSeconds", 0f);
            SetField(transition, "blackSeconds", 0f);
            yield return null;
            run.JumpBy(4);   // 1층 도착 = 클리어
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                Assert.IsTrue(movement.IsBlocked, "조작은 잠긴 채");
                float until = Time.realtimeSinceStartup + 5f;
                while (!(holder.IsInHand && screen.ClockOverride == 332) && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(holder.IsInHand, "조작이 잠겨 있어도 연출로 꺼냄");
                Assert.AreEqual(5 * 60 + 32, screen.ClockMinutes, "05:32 (1층 근무 시각, 흐른 시각이 그보다 이름)");
                Assert.AreEqual(1, screen.FloorOverride, "1층");
                Assert.IsTrue(transition.IsPhoneEnding);
                while (screen.ClockOverride != 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(0, screen.ClockMinutes, "다시 보면 00:00");
                Assert.AreEqual(5, screen.FloorOverride, "5층");
                while (restarts == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(1, restarts, "처음으로 돌아감");
                Assert.AreEqual(1, emitter.PlayCount, "엘리베이터 도착 소리 한 번 (층 이동 때와 같은 묶음)");
                Assert.AreEqual(1f, fader.Alpha, "검은 화면인 채로 씬을 다시 부름");
            }
            finally
            {
                GameRestart.Override = null;
            }
        }

        // 12/04 사용자 "엔딩 때 시간이 05:32보다 크면 플레이 시간 기준": 오래 걸렸으면 정문 밖 휴대폰도 그 시각
        [UnityTest]
        public IEnumerator EndShift_AfterALongShift_ShowsThePlayClock()
        {
            cam.gameObject.AddComponent<Camera>().enabled = false;
            var phoneObject = new GameObject("Phone");
            phoneObject.transform.SetParent(cam, false);
            phoneObject.SetActive(false);
            var holder = phoneObject.AddComponent<PhoneHolder>();
            var screen = phoneObject.AddComponent<PhoneScreen>();
            phoneObject.SetActive(true);
            SetField(transition, "phonePauseSeconds", 0f);
            SetField(transition, "phoneLookSeconds", 0.2f);
            SetField(transition, "phoneAwaySeconds", 0.1f);
            SetField(transition, "chimeSeconds", 0f);
            SetField(transition, "blackSeconds", 0f);
            yield return null;
            run.JumpBy(4);   // 1층 도착 = 클리어 (근무 시간은 여기서 멈춤)
            typeof(PatrolRun).GetField("<PlaySeconds>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(run, 780f);   // 13분 걸림
            Assert.AreEqual("06:10", PatrolRun.ClockText(run.ClockMinutes), "13분 × 10 = 130분 + 내려온 4개 층 240분");
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                float until = Time.realtimeSinceStartup + 5f;
                while (!(holder.IsInHand && screen.ClockOverride.HasValue && screen.ClockOverride != 0) && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(6 * 60 + 10, screen.ClockOverride, "05:32보다 늦으면 플레이 시간 기준");
                Assert.AreEqual(1, screen.FloorOverride, "1층");
                while (restarts == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(1, restarts);
            }
            finally
            {
                GameRestart.Override = null;
            }
        }

        // 엔딩 바깥: 정문 문틀(송지우님 GroundExit, 로컬 +Z = 바깥)과 생성기처럼 문 앞 포장만 걷게 막는 보이지 않는 경계 Outside_Bounds (Far·L·R)
        private GroundExit MakeExit(Vector3 position, out Collider far, out Collider side)
        {
            var frame = New("Exit_N_Outer");
            frame.transform.position = position;
            var bounds = new GameObject("Outside_Bounds").transform;
            bounds.SetParent(frame.transform, false);
            far = Invisible(bounds, "Far", new Vector3(0f, 1.5f, 3.4f), new Vector3(6f, 3f, 0.2f));
            side = Invisible(bounds, "L", new Vector3(-2.2f, 1.5f, 2f), new Vector3(0.2f, 3f, 3f));
            Invisible(bounds, "R", new Vector3(2.2f, 1.5f, 2f), new Vector3(0.2f, 3f, 3f));
            var exit = frame.AddComponent<GroundExit>();
            exit.Setup(1.4f, 2f, far);
            return exit;
        }

        private static Collider Invisible(Transform parent, string name, Vector3 local, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        // 카메라 아래 휴대폰 (홈 화면의 큰 시계·층)
        private PhoneHolder MakePhone(out PhoneScreen screen)
        {
            cam.gameObject.AddComponent<Camera>().enabled = false;
            var phoneObject = new GameObject("Phone");
            phoneObject.transform.SetParent(cam, false);
            phoneObject.SetActive(false);
            var holder = phoneObject.AddComponent<PhoneHolder>();
            screen = phoneObject.AddComponent<PhoneScreen>();
            phoneObject.SetActive(true);
            return holder;
        }

        // 빠른 엔딩: 걸음마다 바로 어두워지고(걸음 소리를 못 세면 걸은 만큼 바로) 저절로는 어두워지지 않음
        private void UseStrollEnding(float darkenMeters, float turnWaitSeconds)
        {
            SetField(transition, "phonePauseSeconds", 0f);
            SetField(transition, "phoneLookSeconds", 0.2f);
            SetField(transition, "chimeSeconds", 0f);
            SetField(transition, "blackSeconds", 0f);
            SetField(transition, "darkenMeters", darkenMeters);
            SetField(transition, "stepFadeSeconds", 0f);
            SetField(transition, "idleSeconds", 0f);
            SetField(transition, "turnWaitSeconds", turnWaitSeconds);
            SetField(transition, "lightUpSeconds", 0.2f);
            SetField(transition, "litSeconds", 0f);
            SetField(transition, "autoStroll", false);   // 이 테스트들은 직접 걷기·뒤돌기 (자동 보행은 시연용, 12/04)
        }

        // 12/04 사용자: 나가자마자 휴대폰으로 시간(05:42) 확인 → 직접 걸으며 한 걸음마다 어두워짐(새벽 → 밤) → 다 어두워진 뒤 뒤돌면 창에 불이 켜짐 → 00:00.
        // 광장 바닥엔 충돌체가 없어 보이지 않는 바닥·벽을 깔고 정문 밖 경계를 연다. 걷는 동안 이동·시점만 풀림 (E·일지·휴대폰은 잠김)
        [UnityTest]
        public IEnumerator EndShift_WithBuildingWindows_WalkingOutDarkensIt_TurningBackLightsTheWindows()
        {
            var holder = MakePhone(out var screen);
            created.Add(EndingWindowsTests.Building(out var winLit));   // 북쪽 외벽 z 10, 바깥 +Z
            var windows = New("EndingWindows").AddComponent<NightPatrol.Exterior.EndingWindows>();   // 클리어 때 스스로 준비
            MakeExit(new Vector3(4.5f, 0f, 10f), out var far, out var side);
            var body = movement.transform;
            movement.Teleport(new Vector3(4.5f, 0f, 12.6f), Quaternion.identity);   // 엔딩 보행이 끝난 자리 (정문 밖, 광장 쪽 +Z를 봄)
            UseStrollEnding(4f, 30f);
            var sky = RenderSettings.skybox;
            var ambient = RenderSettings.ambientLight;
            yield return null;
            run.JumpBy(4);   // 1층 도착 = 클리어
            Assert.IsTrue(windows.Ready, "클리어 때 창 자리를 찾음");
            Assert.IsFalse(winLit.enabled, "건물이 다 어두움");
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                float until = Time.realtimeSinceStartup + 8f;
                while (!(holder.IsInHand && screen.ClockOverride == 332) && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(5 * 60 + 32, screen.ClockOverride, "나가자마자 05:32");
                Assert.IsTrue(movement.IsBlocked, "휴대폰을 보는 동안은 멈춤");
                Assert.IsFalse(transition.IsStrolling);
                Assert.IsFalse(windows.IsMisted, "아직 새벽 그대로");

                while (!transition.IsStrolling && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(transition.IsStrolling, "휴대폰을 넣으면 다시 걸을 수 있음");
                Assert.IsFalse(holder.IsInHand);
                Assert.IsFalse(movement.IsBlocked, "직접 걸음");
                Assert.IsFalse(look.IsBlocked, "직접 둘러봄");
                Assert.IsTrue(journal.IsBlocked, "일지는 잠긴 채");
                Assert.IsTrue(transition.IsBusy, "퇴근 연출 중 (엘리베이터·메뉴는 안 열림)");
                Assert.IsFalse(far.enabled, "문 앞 포장만 걷게 막던 경계를 엶");
                Assert.IsFalse(side.enabled);
                Assert.IsTrue(Physics.Raycast(new Vector3(4.5f, 1f, 30f), Vector3.down, out var hit, 3f), "광장에 보이지 않는 바닥");
                Assert.AreEqual(0f, hit.point.y, 0.01f, "서 있던 높이");
                Assert.AreEqual("EndingPlaza (runtime)", hit.collider.transform.parent.name);
                Assert.IsTrue(Physics.Raycast(new Vector3(4.5f, 1.5f, 12.6f), Vector3.back, out hit, 5f), "정문 쪽 뒤는 막힘");
                Assert.AreEqual("Back", hit.collider.name);
                Assert.IsTrue(windows.IsMisted, "밤 안개로 바뀌기 시작");
                Assert.AreEqual(0f, transition.StrollDarkness, "아직 새벽");

                movement.Teleport(new Vector3(4.5f, 0f, 14.6f), Quaternion.identity);   // 광장 쪽으로 2m (Darken Meters 4의 반)
                yield return null;
                yield return null;
                Assert.AreEqual(0.5f, transition.StrollDarkness, 0.01f, "걸은 만큼 어두워짐");
                Assert.AreEqual(0.5f, windows.Darkness, 0.01f);
                Assert.IsFalse(windows.IsMidnight);

                movement.Teleport(new Vector3(4.5f, 0f, 12.6f), Quaternion.identity);   // 정문 쪽으로 돌아와도
                yield return null;
                yield return null;
                Assert.AreEqual(0.5f, transition.StrollDarkness, 0.01f, "다시 밝아지지 않음");

                movement.Teleport(new Vector3(4.5f, 0f, 18f), Quaternion.identity);   // Darken Meters보다 멀리, 여전히 광장 쪽을 봄
                for (int i = 0; i < 6; i++) yield return null;
                Assert.AreEqual(1f, transition.StrollDarkness, "다 어두워짐");
                Assert.IsTrue(windows.IsMidnight, "밤");
                Assert.IsTrue(transition.IsStrolling, "뒤돌 때까지 기다림");
                Assert.AreEqual(0, windows.LitCount, "등지고 있는 동안은 불이 안 켜짐");

                movement.Teleport(new Vector3(4.5f, 0f, 18f), Quaternion.LookRotation(Vector3.back));   // 뒤돌아 건물을 봄
                while (windows.LitCount == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.Greater(windows.LitCount, 0, "뒤돌면 위층부터 불이 켜짐");
                Assert.Less(windows.LitCount, windows.WindowCount, "한 번에 다 켜지지 않음");
                Assert.IsFalse(transition.IsStrolling);
                Assert.IsTrue(movement.IsBlocked, "불이 켜지는 동안 멈춰 섬");
                Assert.IsFalse(look.IsBlocked, "둘러보기는 그대로");

                while (screen.ClockOverride != 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(0, screen.ClockOverride, "00:00");
                Assert.AreEqual(5, screen.FloorOverride, "5층");
                Assert.AreEqual(windows.WindowCount, windows.LitCount, "창에 불이 다 켜짐");
                Assert.IsTrue(movement.IsBlocked);
                Assert.IsTrue(look.IsBlocked, "휴대폰을 볼 때는 다시 잠김");
                while (restarts == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(1, restarts, "처음으로 돌아감");
                Assert.That(Vector3.Distance(new Vector3(4.5f, 0f, 18f), body.position), Is.LessThan(0.01f), "연출이 몸을 옮기지 않음");

                Object.DestroyImmediate(transition.gameObject);
                Assert.IsTrue(far.enabled, "없어지면 정문 밖 경계를 되돌림");
                Assert.IsTrue(side.enabled);
            }
            finally
            {
                GameRestart.Override = null;
                RenderSettings.skybox = sky;
                RenderSettings.ambientLight = ambient;
            }
        }

        // 다 어두워진 뒤 Turn Wait 동안 뒤돌지 않아도 등 뒤에서 불이 켜지고 휴대폰(00:00)으로 이어짐 (시연이 멈추지 않게). 시점을 저절로 돌리지 않음
        [UnityTest]
        public IEnumerator EndShift_Stroll_NotTurningBack_StillLightsTheWindows_AndEnds()
        {
            MakePhone(out var screen);
            created.Add(EndingWindowsTests.Building(out _));
            var windows = New("EndingWindows").AddComponent<NightPatrol.Exterior.EndingWindows>();
            MakeExit(new Vector3(4.5f, 0f, 10f), out _, out _);
            var body = movement.transform;
            movement.Teleport(new Vector3(4.5f, 0f, 12.6f), Quaternion.identity);
            UseStrollEnding(4f, 0.3f);
            var sky = RenderSettings.skybox;
            var ambient = RenderSettings.ambientLight;
            yield return null;
            run.JumpBy(4);
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                float until = Time.realtimeSinceStartup + 8f;
                while (!transition.IsStrolling && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(transition.IsStrolling);
                movement.Teleport(new Vector3(4.5f, 0f, 20f), Quaternion.identity);   // 다 어두워질 만큼 걷고 광장 쪽만 봄
                while (windows.LitCount == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.Greater(windows.LitCount, 0, "뒤돌지 않아도 불이 켜짐");
                Assert.IsTrue(windows.IsMidnight);
                Assert.That(Vector3.Angle(Vector3.forward, body.forward), Is.LessThan(0.01f), "시점을 저절로 돌리지 않음");
                while (restarts == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(0, screen.ClockOverride, "00:00");
                Assert.AreEqual(1, restarts, "처음으로 돌아감");
            }
            finally
            {
                GameRestart.Override = null;
                RenderSettings.skybox = sky;
                RenderSettings.ambientLight = ambient;
            }
        }

        // 엔딩 보행 없이 1층 엘리베이터로 퇴근한 때처럼 건물 안이면 바깥 장면 없이 그 자리에서 휴대폰만 두 번 (정문 밖 보이지 않는 벽에 갇히지 않게)
        [UnityTest]
        public IEnumerator EndShift_FromInsideTheBuilding_OnlyLooksAtThePhoneTwice()
        {
            MakePhone(out var screen);
            created.Add(EndingWindowsTests.Building(out _));
            var windows = New("EndingWindows").AddComponent<NightPatrol.Exterior.EndingWindows>();
            var exit = MakeExit(new Vector3(4.5f, 0f, 10f), out var far, out _);
            movement.Teleport(new Vector3(4.5f, 0f, 4f), Quaternion.identity);   // 정문 안쪽 6m (엘리베이터 쪽)
            UseStrollEnding(4f, 30f);
            SetField(transition, "phoneAwaySeconds", 0.1f);
            Assert.IsFalse(FloorTransition.StandsOutside(exit, movement.transform.position));
            Assert.IsTrue(FloorTransition.StandsOutside(exit, new Vector3(4.5f, 0f, 12.6f)), "아케이드 밑 (엔딩 보행이 끝나는 자리)");
            Assert.IsFalse(FloorTransition.StandsOutside(exit, new Vector3(4.5f, 0f, 10.3f)), "문틀에 붙어 선 자리는 아님");
            Assert.IsFalse(FloorTransition.StandsOutside(null, new Vector3(4.5f, 0f, 12.6f)), "정문이 없으면 아님");
            yield return null;
            run.JumpBy(4);
            Assert.IsTrue(windows.Ready);
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                float until = Time.realtimeSinceStartup + 8f;
                bool strolled = false;
                while (restarts == 0 && Time.realtimeSinceStartup < until)
                {
                    strolled |= transition.IsStrolling || !movement.IsBlocked;
                    yield return null;
                }
                Assert.AreEqual(1, restarts, "처음으로 돌아감");
                Assert.AreEqual(0, screen.ClockOverride, "00:00까지 봄");
                Assert.IsFalse(strolled, "걷게 하지 않음");
                Assert.IsFalse(windows.IsMisted, "바깥 장면 없음");
                Assert.AreEqual(0, windows.LitCount);
                Assert.IsTrue(far.enabled, "정문 밖 경계는 그대로");
            }
            finally
            {
                GameRestart.Override = null;
            }
        }

        // 12/03 엘리베이터 소리: 하행 시작 순간에 건 소리가 도착보다 길면 도착할 때 줄여 끄고 도착 소리 (이 HUD의 SoundEmitter, 순간에 저절로).
        // 12/04부터 프리팹의 "하행" 묶음은 출발 순간 (아래 테스트) — 하행 시작 순간도 그대로 줄여 끔
        [UnityTest]
        public IEnumerator ElevatorSounds_DescendFadesOut_WhenTheArrivalChimes()
        {
            var go = New("ElevatorSounds");
            go.SetActive(false);
            var emitter = go.AddComponent<SoundEmitter>();
            var hum = AudioClip.Create("hum", 44100 * 3, 1, 44100, false);
            var ding = AudioClip.Create("ding", 4410, 1, 44100, false);
            SetField(emitter, "cues", new[]
            {
                new SoundEmitter.Cue { name = FloorTransition.DescendCue, clips = new[] { hum }, pitchJitter = 0f, playOn = SoundEmitter.Moment.DescendStarted },
                new SoundEmitter.Cue { name = FloorTransition.ArrivalCue, clips = new[] { ding }, pitchJitter = 0f, playOn = SoundEmitter.Moment.Arrived },
            });
            go.SetActive(true);   // OnEnable: 층 이동 연출의 순간을 듣는다
            yield return null;    // PatrolRun.Start → 5층
            MakeDoors(0f);
            transition.Descend();
            for (int i = 0; i < 120 && !events.Contains("Arrived 4"); i++) yield return null;
            CollectionAssert.Contains(events, "Arrived 4");
            Assert.AreEqual(2, emitter.PlayCount, "하행 + 도착");
            Assert.AreSame(ding, emitter.LastClip);
            float until = Time.realtimeSinceStartup + SoundEmitter.ArrivalFadeSeconds + 0.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            var sources = go.GetComponents<AudioSource>();
            Assert.IsFalse(sources[0].isPlaying, "하행 소리는 도착하면서 꺼짐");
            Assert.AreEqual(1f, sources[0].volume, 1e-4f, "다음 하행을 위해 크기는 되돌려 둠");
        }

        private static string NameOf(Object o) => o != null ? o.name : "-";

        // 12/04 사용자 "문 닫힐 때 열릴 때 내려갈 때, 도착했을 땐 띵~, 내려갈 땐 덜크덩": Player HUD의 SoundEmitter가 순간에 맞춰 저절로
        // 문 닫힘 → 다 닫히면 출발(덜크덩, 화면 덜컹과 같은 순간) → 도착(띵) → 문 열림. 출발 소리가 도착보다 길면 도착할 때 줄여 끔
        [UnityTest]
        public IEnumerator ElevatorSounds_DoorsClose_RideClunks_Chimes_DoorsOpen_InOrder()
        {
            var go = New("ElevatorSounds");
            go.SetActive(false);
            var emitter = go.AddComponent<SoundEmitter>();
            var close = AudioClip.Create("close", 4410, 1, 44100, false);
            var clunk = AudioClip.Create("clunk", 44100 * 3, 1, 44100, false);
            var ding = AudioClip.Create("ding", 4410, 1, 44100, false);
            var open = AudioClip.Create("open", 4410, 1, 44100, false);
            SetField(emitter, "cues", new[]
            {
                new SoundEmitter.Cue { name = FloorTransition.DoorCloseCue, clips = new[] { close }, pitchJitter = 0f, playOn = SoundEmitter.Moment.DoorsClosing },
                new SoundEmitter.Cue { name = FloorTransition.DescendCue, clips = new[] { clunk }, pitchJitter = 0f, playOn = SoundEmitter.Moment.RideStarted },
                new SoundEmitter.Cue { name = FloorTransition.ArrivalCue, clips = new[] { ding }, pitchJitter = 0f, playOn = SoundEmitter.Moment.Arrived },
                new SoundEmitter.Cue { name = FloorTransition.DoorOpenCue, clips = new[] { open }, pitchJitter = 0f, playOn = SoundEmitter.Moment.DoorsOpening },
            });
            go.SetActive(true);   // OnEnable에서 먼저 구독 → 아래 기록 때 LastClip이 그 순간에 방금 낸 소리
            var heard = new List<string>();
            transition.DoorsClosing += () => heard.Add("닫힘 " + NameOf(emitter.LastClip));
            transition.RideStarted += () => heard.Add("출발 " + NameOf(emitter.LastClip));
            transition.Arrived += _ => heard.Add("도착 " + NameOf(emitter.LastClip));
            transition.DoorsOpening += () => heard.Add("열림 " + NameOf(emitter.LastClip));
            yield return null;    // PatrolRun.Start → 5층
            var doors = MakeDoors(0f);
            SetField(transition, "rideSeconds", 0.3f);   // 출발 소리가 나는 동안 내려가다 도착
            try
            {
                transition.Descend();
                yield return WaitUntilIdleFor(5f);
                CollectionAssert.AreEqual(new[] { "닫힘 close", "출발 clunk", "도착 ding", "열림 open" }, heard);
                Assert.AreEqual(4, emitter.PlayCount);
                Assert.IsTrue(doors.IsOpen);

                var sources = (AudioSource[])typeof(SoundEmitter).GetField("sources", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(emitter);
                float until = Time.realtimeSinceStartup + SoundEmitter.ArrivalFadeSeconds + 0.5f;
                while (Time.realtimeSinceStartup < until) yield return null;
                Assert.IsFalse(sources[1].isPlaying, "3초짜리 출발 소리는 도착하면서 줄여 끔");
                Assert.AreEqual(1f, sources[1].volume, 1e-4f, "다음 하행을 위해 크기는 되돌려 둠");
            }
            finally
            {
                Object.DestroyImmediate(close);
                Object.DestroyImmediate(clunk);
                Object.DestroyImmediate(ding);
                Object.DestroyImmediate(open);
            }
        }

        // 실패면 문만 닫히고 경비석에서 깨어남 — 내려가지 않으니 덜크덩·문 열림 소리 없음
        [UnityTest]
        public IEnumerator ElevatorSounds_OnFail_OnlyTheDoorsClose()
        {
            yield return null;
            MakeDoors(0f);
            New("Lamp").AddComponent<FakePatrolObject>().normal = false;   // 판정 실패
            var moments = new List<string>();
            transition.DoorsClosing += () => moments.Add("닫힘");
            transition.RideStarted += () => moments.Add("출발");
            transition.DoorsOpening += () => moments.Add("열림");
            transition.Descend();
            yield return WaitUntilIdleFor(3f);
            Assert.AreEqual(2, run.Attempt);
            CollectionAssert.AreEqual(new[] { "닫힘" }, moments);
        }

        // 문이 이미 닫혀 있으면 닫히는 소리 없이 바로 출발
        [UnityTest]
        public IEnumerator ElevatorSounds_DoorsAlreadyClosed_NoClosingSound()
        {
            yield return null;
            var doors = MakeDoors(0f);
            doors.SetOpenImmediate(false);
            var moments = new List<string>();
            transition.DoorsClosing += () => moments.Add("닫힘");
            transition.RideStarted += () => moments.Add("출발");
            transition.DoorsOpening += () => moments.Add("열림");
            transition.Descend();
            yield return WaitUntilIdleFor(3f);
            Assert.AreEqual(4, run.CurrentFloor);
            CollectionAssert.AreEqual(new[] { "출발", "열림" }, moments);
        }

        // 퇴근 때 닫히는 엘리베이터 문은 조용함 (정문 밖에 있을 수 있음) — 문 소리는 하행 연출에서만
        [UnityTest]
        public IEnumerator EndShift_ClosesTheElevatorDoorsQuietly()
        {
            yield return null;
            run.JumpBy(4);
            SetField(transition, "endSeconds", 0f);
            var doors = MakeDoors(0f);
            var moments = new List<string>();
            transition.DoorsClosing += () => moments.Add("닫힘");
            transition.DoorsOpening += () => moments.Add("열림");
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                transition.EndShift();
                float until = Time.realtimeSinceStartup + 3f;
                while (restarts == 0 && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(1, restarts);
                Assert.IsTrue(doors.IsClosed, "문은 닫힘");
                CollectionAssert.IsEmpty(moments, "문 소리 없음");
            }
            finally
            {
                GameRestart.Override = null;
            }
        }

        [UnityTest]
        public IEnumerator Elevator_AfterClear_EndsTheShift()
        {
            yield return null;
            run.JumpBy(4);
            SetField(transition, "endSeconds", 0f);
            var elevator = New("Elevator").AddComponent<Elevator>();   // Awake finds the run and the transition
            Assert.AreEqual("E 길게 - 퇴근하기", elevator.Prompt);
            int restarts = 0;
            GameRestart.Override = _ => restarts++;
            try
            {
                elevator.Interact(null);
                Assert.IsTrue(transition.IsBusy);
                Assert.AreEqual(string.Empty, elevator.Prompt);   // 연출 중에는 문구 없음

                for (int i = 0; i < 60 && restarts == 0; i++) yield return null;
                Assert.AreEqual(1, restarts);
                Assert.IsTrue(run.IsCleared);
            }
            finally
            {
                GameRestart.Override = null;
            }
        }

        [Test]
        public void Disabling_WhileBusy_UnlocksAndClearsScreen()
        {
            transition.Descend();
            transition.enabled = false;
            Assert.IsFalse(transition.IsBusy);
            Assert.IsFalse(movement.IsBlocked);
            Assert.AreEqual(0f, fader.Alpha);
        }

        // ── 일지 ──
        [UnityTest]
        public IEnumerator Descend_LowersAndBlocksJournal_UntilDone()
        {
            yield return null;
            journal.SetRaised(true);
            transition.Descend();
            Assert.IsFalse(journal.IsRaised);
            journal.Toggle();   // Tab during the show
            Assert.IsFalse(journal.IsRaised);

            yield return WaitUntilIdle();
            Assert.IsFalse(journal.IsBlocked);
        }

        // ── 팀원 코드 오류에도 잠금이 풀림 ──
        [UnityTest]
        public IEnumerator SubscriberException_StillFinishes_AndUnlocks()
        {
            yield return null;
            transition.DescendStarted += () => throw new System.InvalidOperationException("sound bug");
            transition.Arrived += _ => throw new System.InvalidOperationException("ding bug");
            LogAssert.Expect(LogType.Exception, new Regex("sound bug"));
            LogAssert.Expect(LogType.Exception, new Regex("ding bug"));

            transition.Descend();
            yield return WaitUntilIdle();

            Assert.AreEqual(4, run.CurrentFloor);
            Assert.IsFalse(movement.IsBlocked);
            Assert.AreEqual(0f, fader.Alpha);
        }

        // 판정 중 사물 코드 오류(IsNormal 예외): 그 사물은 비정상으로 세서 실패 (00_08a — 조용히 통과시키면 버그가 묻힘)
        [UnityTest]
        public IEnumerator JudgeException_CountsAsAbnormal_FailsAndUnlocks()
        {
            yield return null;
            New("Broken").AddComponent<ThrowingPatrolObject>();   // after floor 5 started, so only the judgment hits it
            LogAssert.Expect(LogType.Exception, new Regex("IsNormal bug"));   // 판정
            LogAssert.Expect(LogType.Exception, new Regex("IsNormal bug"));   // 실패 뒤 새 층의 초기화 직후 검사 (층마다 한 번)

            transition.Descend();
            yield return WaitUntilIdle();

            Assert.AreEqual(5, run.CurrentFloor);
            Assert.AreEqual(2, run.Attempt);
            Assert.IsFalse(movement.IsBlocked);
            Assert.AreEqual(0f, fader.Alpha);
        }

        // 판정 밖으로 예외가 나오면(진행 코드 오류) 정상 도착으로 알리지 않고 화면·잠금만 되돌린다
        [UnityTest]
        public IEnumerator JudgeError_NoArrival_Unlocks()
        {
            yield return null;
            SetField(run, "floors", null);   // 하행 계산에서 NullReferenceException이 나게
            LogAssert.Expect(LogType.Exception, new Regex("NullReferenceException"));
            LogAssert.Expect(LogType.Error, new Regex("하행 판정 중 오류"));

            transition.Descend();
            yield return WaitUntilIdle();

            Assert.IsFalse(events.Exists(e => e.StartsWith("Arrived")), "오류인데 도착 알림이 나감");
            Assert.IsFalse(movement.IsBlocked);
            Assert.AreEqual(0f, fader.Alpha);
        }

        // ── 꺼져 있을 때 ──
        [Test]
        public void Descend_WhileDisabled_IsIgnored()
        {
            transition.enabled = false;
            transition.Descend();
            Assert.IsFalse(transition.IsBusy);
            Assert.AreEqual(5, run.CurrentFloor);
        }

        [Test]
        public void Elevator_WithTransitionDisabled_DescendsWithoutShow()
        {
            transition.enabled = false;
            var elevator = New("Elevator").AddComponent<Elevator>();
            elevator.Interact(null);
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.IsFalse(transition.IsBusy);
        }

        // ── 엘리베이터 문 (송지우님 ElevatorDoors, 03_05c) ──
        [UnityTest]
        public IEnumerator Descend_ClosesDoorsBeforeArriving_ThenOpens()
        {
            yield return null;
            var doors = MakeDoors(0.05f);
            bool closedOnArrive = false;
            transition.Arrived += _ => closedOnArrive = doors.IsClosed;
            transition.Descend();
            yield return WaitUntilIdleFor(3f);
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.IsTrue(closedOnArrive, "도착(띵)할 때는 문이 닫혀 있어야 함");
            Assert.IsTrue(doors.IsOpen);
        }

        [UnityTest]
        public IEnumerator Fail_WithDoors_LeavesDoorsOpen()
        {
            yield return null;
            var doors = MakeDoors(0.05f);
            New("Lamp").AddComponent<FakePatrolObject>().normal = false;
            transition.Descend();
            yield return WaitUntilIdleFor(3f);
            Assert.AreEqual(2, run.Attempt);
            Assert.IsTrue(doors.IsOpen);
        }

        [UnityTest]
        public IEnumerator Disabling_WhileDoorsClose_LeavesThemOpen()
        {
            yield return null;
            var doors = MakeDoors(10f);   // slow, so they are still closing a frame later
            transition.Descend();
            float start = Time.realtimeSinceStartup;   // 프레임 간격이 짧아도 닫히기 시작할 때까지
            while (doors.IsOpen && Time.realtimeSinceStartup - start < 1f) yield return null;
            Assert.IsFalse(doors.IsOpen);
            Assert.IsTrue(transition.IsBusy);

            transition.enabled = false;
            Assert.IsTrue(doors.IsOpen);
        }

        // 문이 끝까지 안 닫혀도(다른 코드가 계속 엶 등) moveSeconds + 0.5초 뒤에는 연출이 계속되어 잠금이 풀린다
        [UnityTest]
        public IEnumerator StuckDoors_TimeOut_TransitionStillEnds()
        {
            yield return null;
            var doors = MakeDoors(0.05f);
            transition.Descend();
            float start = Time.realtimeSinceStartup;
            while (transition.IsBusy && Time.realtimeSinceStartup - start < 3f)
            {
                if (run.CurrentFloor == 5) doors.Open();   // 닫히지 못하게 계속 엶
                yield return null;
            }
            Assert.IsFalse(transition.IsBusy, "문이 안 닫혀도 연출이 끝나야 함");
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.IsFalse(movement.IsBlocked);
        }

        [UnityTest]
        public IEnumerator DisabledDoors_AreSkipped()
        {
            yield return null;
            var doors = MakeDoors(10f);
            doors.enabled = false;
            transition.Descend();
            yield return WaitUntilIdle();
            Assert.AreEqual(4, run.CurrentFloor);
        }

        private IEnumerator WaitUntilIdleFor(float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (transition.IsBusy && Time.realtimeSinceStartup - start < seconds) yield return null;
            Assert.IsFalse(transition.IsBusy, "연출이 끝나지 않음");
        }

        // 00_08c: PlayerControl이 있으면 그걸로 잠그고 푼다
        [UnityTest]
        public IEnumerator Descend_WithPlayerControl_LocksThroughIt()
        {
            yield return null;
            var control = movement.gameObject.AddComponent<PlayerControl>();
            SetField(transition, "control", control);

            transition.Descend();
            Assert.IsTrue(control.IsLocked);
            yield return WaitUntilIdle();

            Assert.IsFalse(control.IsLocked);
            Assert.IsFalse(movement.IsBlocked);
        }

        // ── 15번 실패 후 일지 자동 들기 (기본 꺼짐) ──
        private IEnumerator WaitForTransitionEnd(float seconds)
        {
            for (float t = 0f; t < seconds && transition.IsBusy; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsFalse(transition.IsBusy, "연출이 끝나지 않음");
        }

        [UnityTest]
        public IEnumerator RaiseAfterFailure_WaitsForTheWakeUp_ThenRaisesTheJournal()
        {
            SetField(journal, "raiseAfterFailure", true);
            SetField(transition, "wakeSeconds", 0.3f);   // 깨어나는 동안 확인할 수 있게
            yield return null;                           // PatrolRun.Start
            run.Fail();                                  // 개발자 키처럼 엘리베이터 밖에서 실패 → 깨어나기 연출
            yield return null;
            Assert.IsTrue(transition.IsBusy);
            Assert.IsTrue(journal.IsBlocked);
            Assert.IsFalse(journal.IsRaised, "깨어나는 동안에는 안 듦");

            yield return WaitForTransitionEnd(3f);
            yield return null;                           // 잠금이 풀린 다음 프레임
            Assert.IsTrue(journal.IsRaised);
        }

        [UnityTest]
        public IEnumerator RaiseAfterFailure_Off_LeavesTheJournalDown()
        {
            yield return null;
            run.Fail();
            yield return WaitForTransitionEnd(3f);
            yield return null;
            yield return null;
            Assert.IsFalse(journal.IsRaised);
        }

        [UnityTest]
        public IEnumerator RaiseAfterFailure_DescendingNormally_DoesNotRaise()
        {
            SetField(journal, "raiseAfterFailure", true);
            yield return null;
            transition.Descend();                        // 사물이 없으니 하행 성공
            yield return WaitForTransitionEnd(3f);
            yield return null;
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.IsFalse(journal.IsRaised);
        }

        // 12/02 사용자 "검정화면 없이 문 열리면 갈 수 있게, 엘베에 덜덜거리는 효과": 문이 닫힌 칸 안에서 덜컹거리며 운행
        private IEnumerator RunDescend(float maxSeconds, System.Action<float, float> each)
        {
            transition.Descend();
            float start = Time.realtimeSinceStartup;
            while (transition.IsBusy && Time.realtimeSinceStartup - start < maxSeconds)
            {
                each(fader.Alpha, transition.RideShake);
                yield return null;
            }
            Assert.IsFalse(transition.IsBusy, "연출이 끝나지 않음");
        }

        [UnityTest]
        public IEnumerator Descend_WithClosedDoors_RidesWithoutDarkening_AndShakes()
        {
            yield return null;
            fader.SetAlpha(0f);   // 게임은 시작 페이드로 밝아진 뒤 (SetUp은 시작 페이드를 꺼서 CanvasGroup 기본값 1)
            MakeDoors(0.05f);
            SetField(transition, "rideSeconds", 0.4f);
            float darkest = 0f, strongest = 0f;
            yield return RunDescend(3f, (alpha, shake) => { darkest = Mathf.Max(darkest, alpha); strongest = Mathf.Max(strongest, shake); });

            Assert.AreEqual(4, run.CurrentFloor);
            Assert.AreEqual(0f, darkest, "검은 화면 없음");
            Assert.Greater(strongest, 0.3f, "운행 중 덜컹임");
            Assert.AreEqual(0f, transition.RideShake, "도착하면 멈춤");
            CollectionAssert.AreEqual(new[] { "Descend", "Arrived 4" }, events);
            Assert.IsFalse(movement.IsBlocked);
        }

        // 12/02 사용자 "엘리베이터 내려갈 때 화면 고정도 풀어": 운행 중 시점만 풀리고 이동은 잠김
        [UnityTest]
        public IEnumerator Ride_LetsThePlayerLookAround_ButNotMove()
        {
            yield return null;
            MakeDoors(0.05f);
            SetField(transition, "rideSeconds", 0.4f);
            bool lookedDuringRide = false, movedDuringRide = false, rode = false;
            yield return RunDescend(3f, (alpha, shake) =>
            {
                if (shake <= 0f) return;
                rode = true;
                if (!look.IsBlocked) lookedDuringRide = true;
                if (!movement.IsBlocked) movedDuringRide = true;
            });
            Assert.IsTrue(rode);
            Assert.IsTrue(lookedDuringRide, "운행 중 둘러볼 수 있음");
            Assert.IsFalse(movedDuringRide, "운행 중 움직일 수는 없음");
            Assert.IsFalse(look.IsBlocked);
            Assert.IsFalse(movement.IsBlocked);
        }

        [UnityTest]
        public IEnumerator Descend_Failing_StillGoesDark_ToMoveToTheDesk()
        {
            yield return null;
            MakeDoors(0.05f);
            New("Lamp").AddComponent<FakePatrolObject>().normal = false;   // 판정 실패
            SetField(transition, "fadeSeconds", 0.3f);   // 어두워지는 동안을 프레임으로 볼 수 있게
            float darkest = 0f;
            yield return RunDescend(3f, (alpha, shake) => darkest = Mathf.Max(darkest, alpha));
            Assert.AreEqual(2, run.Attempt);
            Assert.Greater(darkest, 0.3f, "경비석으로 옮기는 동안은 어둡게");
        }

        [UnityTest]
        public IEnumerator Descend_DoorsThatDoNotClose_FallBackToTheDarkScreen()
        {
            yield return null;
            var doors = MakeDoors(0.05f);
            SetField(transition, "fadeSeconds", 0.3f);
            float darkest = 0f;
            yield return RunDescend(3f, (alpha, shake) =>
            {
                darkest = Mathf.Max(darkest, alpha);
                if (run.CurrentFloor == 5) doors.Open();   // 닫히지 못하게 계속 엶 → 밖이 보이므로 어둡게
            });
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.Greater(darkest, 0.3f);
        }

        [UnityTest]
        public IEnumerator FadeBetweenFloors_On_KeepsTheOldDarkScreen()
        {
            yield return null;
            MakeDoors(0.05f);
            SetField(transition, "fadeBetweenFloors", true);
            SetField(transition, "fadeSeconds", 0.3f);
            float darkest = 0f, strongest = 0f;
            yield return RunDescend(3f, (alpha, shake) => { darkest = Mathf.Max(darkest, alpha); strongest = Mathf.Max(strongest, shake); });
            Assert.AreEqual(4, run.CurrentFloor);
            Assert.Greater(darkest, 0.3f);
            Assert.AreEqual(0f, strongest);
        }

        // 12/02 시연 빌드 비상 키 (DemoScenario): 판정 없이 다음 층 / 지금 층 처음부터, 둘 다 시작 자리(엘리베이터 앞)로
        private Transform MakeStartPoint(Vector3 position)
        {
            var start = New("StartPoint").transform;
            start.position = position;
            SetField(run, "startPoint", start);
            return start;
        }

        [UnityTest]
        public IEnumerator Skip_Next_GoesDownWithoutJudging_AndMovesToTheStart()
        {
            yield return null;
            MakeStartPoint(new Vector3(10f, 0f, 3f));
            var lamp = New("Lamp").AddComponent<FakePatrolObject>();
            lamp.normal = false;                         // 판정했다면 실패할 상태
            int rides = 0;
            transition.RideStarted += () => rides++;

            transition.Skip(true);
            Assert.IsTrue(transition.IsBusy);
            Assert.IsTrue(movement.IsBlocked, "연출 동안 잠금");
            yield return WaitUntilIdle();

            Assert.AreEqual(4, run.CurrentFloor, "판정 없이 아래층");
            Assert.AreEqual(1, run.Attempt, "실패가 아님");
            Assert.That(Vector3.Distance(movement.transform.position, new Vector3(10f, 0f, 3f)), Is.LessThan(0.01f), "엘리베이터 앞으로");
            Assert.IsFalse(movement.IsBlocked);
            Assert.AreEqual(0f, fader.Alpha);
            CollectionAssert.AreEqual(new[] { "Descend", "Arrived 4" }, events);
            Assert.AreEqual(1, rides, "넘길 때도 출발 덜크덩 → 도착 띵");
        }

        [UnityTest]
        public IEnumerator Skip_Restart_StaysOnTheFloor_ResetsIt_AndMovesToTheStart()
        {
            yield return null;
            MakeStartPoint(new Vector3(-4f, 0f, 1f));
            run.JumpBy(1);                               // 4층
            var lamp = New("Lamp").AddComponent<FakePatrolObject>();
            lamp.normal = false;
            int rides = 0;
            transition.RideStarted += () => rides++;

            transition.Skip(false);
            yield return WaitUntilIdle();

            Assert.AreEqual(4, run.CurrentFloor);
            Assert.AreEqual(FloorStartReason.Restart, run.LastStart);
            Assert.IsTrue(lamp.normal, "층 처음 상태로");
            Assert.That(Vector3.Distance(movement.transform.position, new Vector3(-4f, 0f, 1f)), Is.LessThan(0.01f));
            CollectionAssert.IsEmpty(events, "다시 시작은 엘리베이터 소리·도착(\"N층\") 없음");
            Assert.AreEqual(0, rides);
        }

        [UnityTest]
        public IEnumerator Skip_FromTheSecondLastFloor_ArrivesAtTheLastFloor()
        {
            yield return null;
            run.JumpBy(3);                               // 2층
            transition.Skip(true);
            yield return WaitUntilIdle();
            Assert.IsTrue(run.IsCleared, "1층 도착 = 클리어 (엔딩이 이어짐)");
            Assert.AreEqual(1, run.CurrentFloor);

            transition.Skip(true);                       // 클리어 뒤에는 무시
            Assert.IsFalse(transition.IsBusy);
        }

        [UnityTest]
        public IEnumerator Skip_WhileBusy_IsIgnored()
        {
            yield return null;
            transition.Descend();
            transition.Skip(true);
            yield return WaitUntilIdle();
            Assert.AreEqual(4, run.CurrentFloor, "한 층만");
        }
    }
}
