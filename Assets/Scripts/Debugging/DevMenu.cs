using System.Globalization;
using System.Collections.Generic;
using System.Text;
using NightPatrol.Anomalies;
using NightPatrol.Demo;
using NightPatrol.Photo;
using NightPatrol.Phone;
using NightPatrol.Run;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace NightPatrol.Debugging
{
    /// <summary>
    /// 개발자 키 (에디터·개발 빌드만). F1 개발자 정보 표시(InteractionDebugView)가 켜진 동안에만 동작한다 —
    /// 플레이테스트 빌드에서 테스터가 F3(강제 실패)·F5(폴더 열기)를 실수로 누르지 않게.
    /// 키 안내는 F1 패널의 "개발자 키" 구역으로 보인다 (DevInfo)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DevMenu : MonoBehaviour
    {
#pragma warning disable 0414   // 릴리스 빌드에서는 안 쓰지만 직렬화 구조를 빌드마다 같게 두려고 #if 밖에 둔다
        [Tooltip("F1 패널에 개발자 키 안내 구역을 넣을지")]
        [SerializeField] private bool showHelp = true;
#pragma warning restore 0414

        /// <summary>F1 패널의 개발자 키 안내.</summary>
        public static string HelpText(bool hasRun) => hasRun
            ? "F1 표시 전환 · F2 하행 · F3 실패 · F4 층 재시작\nF5 기록 폴더 · F6 예약 바로 실행 · F7 시험 전화 · F8 찍힘 표시 · F9 찍으면 사라짐 · F10 레이 점 · PgUp/PgDn 층 이동" + AuditionHelp
            : "F1 표시 전환 · F5 기록 폴더 · F8 찍힘 표시 · F9 찍으면 사라짐 · F10 레이 점" + AuditionHelp + "  (PatrolRun 없음)";

#if UNITY_EDITOR
        // 배경음 후보 듣기 (AmbienceAudition)는 에디터에서만 — 후보 파일이 프로젝트의 .ai/ 폴더에 있다
        private const string AuditionHelp = " · F11 배경음 후보";
#else
        private const string AuditionHelp = "";
#endif

        private const int MaxScheduleLines = 5;

        /// <summary>F1 "예약" 구역: 구간·이번 구간에서 흐른 시간, 남은 예약을 남은 시간 순으로 5줄까지</summary>
        public static string ScheduleText(FloorSchedule schedule)
        {
            if (schedule == null) return "PatrolRun 없음";
            var text = new StringBuilder($"구간 {schedule.Segment} · {PlaytestLog.Clock(schedule.Elapsed)}");
            var pending = schedule.Snapshot();
            if (pending.Count == 0) return text.Append("\n없음").ToString();
            int shown = Mathf.Min(MaxScheduleLines, pending.Count);
            for (int i = 0; i < shown; i++)
            {
                string label = string.IsNullOrEmpty(pending[i].Label) ? "이름 없음" : pending[i].Label;
                text.Append('\n').Append(label).Append(' ')
                    .Append(pending[i].Remaining.ToString("F1", CultureInfo.InvariantCulture)).Append('초');
            }
            if (pending.Count > shown) text.Append($"\n외 {pending.Count - shown}개");
            return text.ToString();
        }

        /// <summary>
        /// F1 "사진": 이번 층 찍은 것/찍어야 할 것, 장수, 아직 안 찍은 이상현상(괄호 안 = 시스템이 찾은 찍을 곳),
        /// 아직 안 나타나 요구하지 않는 이상현상과 촬영 후 사라짐 설정 (개발용 — 플레이어에게는 안 보임)
        /// </summary>
        public static string PhotoText(PatrolRun run)
        {
            if (run == null) return "PatrolRun 없음";
            var photos = run.Photos;
            var subjects = PhotoSubjects.Active();
            var where = new Dictionary<Anomaly, string>();
            foreach (var subject in subjects) where[subject.Source] = subject.Where;
            var unknown = new List<string>();
            var notYet = new StringBuilder();
            int remaining = 0;
            foreach (var anomaly in PhotoSubjects.ActiveAnomalies())
            {
                if (photos.IsCaptured(anomaly)) continue;
                if (!PhotoSubjects.HasAppeared(anomaly)) { unknown.Add(anomaly.name); continue; }
                remaining++;
                notYet.Append(notYet.Length > 0 ? ", " : "").Append(anomaly.name).Append('(')
                    .Append(where.TryGetValue(anomaly, out string description) ? description : "현재 보이는 물체 없음").Append(')');
            }
            var camera = UnityEngine.Object.FindAnyObjectByType<CameraApp>(FindObjectsInactive.Include);
            string vanish = camera != null ? (camera.VanishOnCapture ? "켜짐" : "꺼짐") : "카메라 앱 없음";
            var text = new StringBuilder($"이번 층 {run.RequiredPhotos().Count} (찍음 {photos.Captured.Count}, 남음 {remaining}) · 장수 {photos.Shots} (일반 {photos.EmptyShots}, 다시 {photos.RepeatShots}) · 사라짐 {vanish} (F9)");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            text.Append(PhotoDebugView.IsVisible ? " · 표시 켜짐 (F8)" : " · 표시 꺼짐 (F8)");
            text.Append(PhotoDebugView.RaysVisible ? " · 점 켜짐 (F10)" : " · 점 꺼짐 (F10)");
#endif
            if (notYet.Length > 0) text.Append("\n남음: ").Append(notYet);
            if (unknown.Count > 0)
            {
                text.Append('\n').Append(DevInfo.Paint("아직 안 나타남 (요구 안 함): " + string.Join(", ", unknown), DevInfo.DimColor));
            }
            return text.ToString();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // F7 시험 전화: 손에 드는 전화가 받기·자막·끊기까지 되는지 (통화 표 없이)
        private static readonly PhoneCall TestCall = new PhoneCall
        {
            id = "시험",
            lines = new[] { new PhoneLine { text = "시험 전화입니다." }, new PhoneLine { text = "Q로 끊을 수 있어요." } },
        };

        private PatrolRun run;
        private FloorTransition transition;
        private PlaytestLog playtest;
        private InteractionDebugView debugView;
        private PhoneHolder phone;

        /// <summary>개발자 키가 동작하는지: F1 디버그 표시가 켜져 있을 때만</summary>
        public bool KeysActive => debugView != null && debugView.IsVisible;

        private void Awake()
        {
            run = UnityEngine.Object.FindAnyObjectByType<PatrolRun>();
            transition = UnityEngine.Object.FindAnyObjectByType<FloorTransition>();
            playtest = UnityEngine.Object.FindAnyObjectByType<PlaytestLog>();
            debugView = GetComponent<InteractionDebugView>();
            if (debugView == null) debugView = UnityEngine.Object.FindAnyObjectByType<InteractionDebugView>();
            phone = UnityEngine.Object.FindAnyObjectByType<PhoneHolder>();
        }

        private void OnEnable()
        {
            if (showHelp) DevInfo.Register(this, "개발자 키", () => HelpText(run != null), 200);
            if (run != null) DevInfo.Register(this, "예약", () => ScheduleText(run != null ? run.Schedule : null), 210);
            if (run != null) DevInfo.Register(this, "사진", () => PhotoText(run), 215);
        }

        private void OnDisable() => DevInfo.Unregister(this);

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !KeysActive) return;
            if (keyboard.f5Key.wasPressedThisFrame)
            {
                // logs/(게임 로그)와 playtest/(플레이테스트 기록)가 있는 폴더
                Debug.Log($"[Dev] 기록 폴더 열기: {Application.persistentDataPath}", this);
                Application.OpenURL("file:///" + Application.persistentDataPath);
            }
            if (keyboard.f8Key.wasPressedThisFrame)
            {
                PhotoDebugView.SetVisible(!PhotoDebugView.IsVisible);
                Debug.Log(PhotoDebugView.IsVisible ? "[Dev] 찍힘 표시 켬" : "[Dev] 찍힘 표시 끔", this);
            }
            if (keyboard.f9Key.wasPressedThisFrame)
            {
                var camera = UnityEngine.Object.FindAnyObjectByType<CameraApp>(FindObjectsInactive.Include);
                if (camera == null) Debug.Log("[Dev] 카메라 앱 없음", this);
                else
                {
                    camera.VanishOnCapture = !camera.VanishOnCapture;
                    Debug.Log(camera.VanishOnCapture ? "[Dev] 찍으면 사라짐 켬" : "[Dev] 찍으면 사라짐 끔", this);
                }
            }
            if (keyboard.f10Key.wasPressedThisFrame)
            {
                PhotoDebugView.SetRaysVisible(!PhotoDebugView.RaysVisible);
                Debug.Log(PhotoDebugView.RaysVisible ? "[Dev] 레이 점 켬" : "[Dev] 레이 점 끔", this);
            }
#if UNITY_EDITOR
            AmbienceAudition.HandleKeys(keyboard);   // F11·F12·] [: 배경음 후보 듣기
#endif
            if (run == null) return;
            // 층 이동 연출 중에 층을 바꾸면 연출이 끝날 때 판정이 엉키므로 기다린다.
            // ESC 메뉴가 열린 동안(시간 정지)도: 실패 연출의 검은 화면이 메뉴를 덮어 버림
            if ((transition != null && transition.IsBusy) || Time.timeScale == 0f) return;
            if (keyboard.f2Key.wasPressedThisFrame)
            {
                Debug.Log("[Dev] 판정 무시 하행", this);
                AsDev("F2 하행", () => run.Descend(true));
            }
            if (keyboard.f3Key.wasPressedThisFrame)
            {
                Debug.Log("[Dev] 강제 실패", this);
                AsDev("F3 실패", run.Fail);
            }
            // 시연 모드에서는 F4·PgDn을 시연 비상 키(DemoScenario)가 쓴다 — 두 번 눌리지 않게
            bool demoKeys = DemoBuild.IsOn;
            if (!demoKeys && keyboard.f4Key.wasPressedThisFrame)
            {
                Debug.Log("[Dev] 현재 층 다시 시작", this);
                AsDev("F4 재시작", run.RestartFloor);
            }
            if (keyboard.f6Key.wasPressedThisFrame)
            {
                // 실행한 예약은 지워져 두 번 돌지 않는다. 이 로그가 게임 로그에 개발 개입으로 남는다
                string label = run.Schedule.RunNext();
                Debug.Log(label != null ? $"[Dev] 예약 바로 실행: {label}" : "[Dev] 남은 예약 없음", this);
            }
            if (keyboard.f7Key.wasPressedThisFrame)
            {
                if (phone == null) Debug.Log("[Dev] 전화 없음 (Player 프리팹에 PhoneHolder)", this);
                else Debug.Log(phone.Ring(TestCall) ? "[Dev] 시험 전화" : "[Dev] 시험 전화 못 함 (통화 중·막힘)", this);
            }
            if (keyboard.pageUpKey.wasPressedThisFrame) Jump(-1);
            if (!demoKeys && keyboard.pageDownKey.wasPressedThisFrame) Jump(1);
        }

        private void Jump(int steps)
        {
            int before = run.CurrentFloor;
            AsDev("층 이동", () => run.JumpBy(steps));
            if (run.CurrentFloor != before) Debug.Log($"[Dev] 층 이동 → {run.CurrentFloor}층", this);
        }

        // 개발자 키로 끝난 층은 플레이테스트 기록에 "통과"·"실패" 대신 키 이름으로 남긴다
        private void AsDev(string result, System.Action action)
        {
            if (playtest != null) playtest.ResultOverride = result;
            try { action(); }
            finally
            {
                if (playtest != null) playtest.ResultOverride = null;
            }
        }
#endif
    }
}
