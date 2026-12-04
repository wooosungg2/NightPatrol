using System;
using NightPatrol.Anomalies;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Menu;
using NightPatrol.Phone;
using NightPatrol.Photo;
using NightPatrol.Player;
using NightPatrol.Run;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightPatrol.Guide
{
    /// <summary>
    /// 첫 회차 안내 (12/02 사용자 결정). 동작마다 처음 한 번, 화면 위 가운데 카드가 2~3번 반짝이고 그 동작을 하면 사라진다.
    /// - 일지: 층이 시작되면 (5층 처음) "Tab 근무일지 보기"
    /// - 엘리베이터: 처음으로 점검 사항을 모두 처리하면 "엘리베이터로 돌아가세요", 그 뒤 버튼을 보면 "E 길게, 내려갈 때 판정".
    ///   둘 다 엘리베이터를 E로 길게 눌러 탈 때까지 남는다 (12/02 사용자: 엘리베이터를 타야 한다는 것 자체를 모를 수 있음).
    ///   점검 사항을 끝내기 전에 버튼을 보는 것으로는 안 뜬다 (시작 자리가 엘리베이터 앞이라 일하기 전에 누르게 되지 않게).
    /// - 소등 (12/03 사용자): "엘리베이터로" 안내 뒤(최소 2.5초) 엘리베이터 옆 소등 스위치(LightsOut) 근처에 오면 스위치에 노란 외곽선과
    ///   "엘리베이터에 탑승하기 전에 스위치를 눌러 불을 끄세요". 불을 끄면 바로 "E 길게". 불을 끄기 전에는 버튼을 봐도 "E 길게"로 안 바뀐다
    ///   (엘리베이터 자체는 막지 않음)
    /// - 카메라: 찍을 수 있는 이상현상을 처음 화면 가운데에 두면 (4층부터) 잠깐 느려지며 "Q 휴대폰 → 휠로 카메라 → 클릭".
    ///   포착은 셔터와 같은 판정(PhotoJudge)을 눈 카메라로 돌린 것이라, 안내가 뜬 자리에서 실제로 찍힌다
    /// - 촬영: 카메라를 처음 열면 "조준 박스 안에 넣고 클릭, 찍으면 사라짐"
    /// - 카메라 앱 아이콘: 카메라 안내 카드가 처음 뜰 때(첫 이상현상을 만났을 때)부터 카메라를 처음 열 때까지 휴대폰 홈 화면의 카메라 아이콘 둘레가
    ///   노랗게 깜빡인다 (12/02 사용자: 첫 휴대폰 사용 때 간접적으로. 12/04 사용자: 이상현상이 없는 5층에서는 안 깜빡이게 — 위 카드와 같이)
    /// - 첫 이상현상 외곽선: 처음 포착한 이상현상 하나에 노란 외곽선 (GuideOutline, 카메라를 들면 뷰파인더 위에) — 그것을 찍거나 사라지거나
    ///   Outline Seconds가 지나면 끝, 한판에 한 번. 카메라를 미리 열어 봤어도 첫 이상현상에서는 보이고, 처음 포착 때 잠깐 느려지는 것도 같이
    /// 한판 기준: 게임 씬을 불러올 때마다 새로 붙어서, 실패해서 5층부터 다시 해도 본 안내는 다시 안 뜨고, 시작 화면에서 다시 시작하면 다시 뜬다.
    /// 이미 해 본 동작(일지를 들었음, 카메라를 열었음, 찍었음)은 안내하지 않는다. 안내를 무시하고 지나가면 다음 기회에 한 번 더 (느려짐 없이).
    /// 카드는 엘리베이터가 운행하는 동안에도 보이고, 화면이 실제로 어두울 때만 숨는다.
    /// 게임 씬(PatrolRun과 플레이어가 있는 씬)을 불러올 때 스스로 붙는다 — 프리팹·씬 수정 없음
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FirstRunGuide : MonoBehaviour
    {
        /// <summary>끄면 게임 씬에 붙지 않는다 (나중에 설정 칸을 만들 자리)</summary>
        public static bool Enabled = true;

        [Tooltip("일지 안내를 보여 주는 최대 시간 (초). 그 안에 일지를 안 들면 다음 층 시작 때 한 번 더")]
        [SerializeField, Min(1f)] private float journalSeconds = 10f;
        [Tooltip("카메라 안내를 보여 주는 최대 시간 (초). 그 안에 카메라를 안 열면 다음에 이상현상을 볼 때 한 번 더")]
        [SerializeField, Min(1f)] private float cameraSeconds = 12f;
        [Tooltip("무시하고 지나간 안내를 다시 보여 주기까지 기다리는 시간 (초)")]
        [SerializeField, Min(0f)] private float retrySeconds = 20f;
        [Tooltip("이상현상 포착 검사 간격 (실제 시간, 초)")]
        [SerializeField, Min(0.05f)] private float spotInterval = 0.2f;
        [Tooltip("연속 몇 번 보여야 포착으로 칠지 (스쳐 지나간 것 빼기)")]
        [SerializeField, Min(1)] private int spotChecks = 2;
        [Tooltip("첫 이상현상 외곽선을 보여 주는 최대 시간 (초, 안내를 띄울 수 있는 동안만 셈). 그 전에 찍으면 바로 끝")]
        [SerializeField, Min(1f)] private float outlineSeconds = 20f;
        [Tooltip("\"엘리베이터로\" 안내 뒤 엘리베이터 옆 소등 스위치에 이만큼(m, 수평) 다가가면 스위치 외곽선과 소등 안내")]
        [SerializeField, Min(1f)] private float switchNearDistance = 6f;

        /// <summary>"엘리베이터로" 안내를 적어도 이만큼(초) 보여 준 뒤에 소등 안내로 바꾼다 (이미 스위치 근처에 있어도)</summary>
        public const float ReadyMinSeconds = 2.5f;

        private static readonly PhotoRules DefaultRules = new PhotoRules();

        private PatrolRun run;
        private FloorTasks tasks;
        private JournalHolder journal;
        private PhoneHolder phone;
        private CameraApp cameraApp;
        private PlayerInteractor interactor;
        private FloorTransition transition;
        private PauseMenu menu;
        private GuideCard card;
        private GuideOutline outline;
        private Anomaly target;   // 처음 포착한 이상현상 (외곽선)
        private bool outlineDone;   // 첫 이상현상 외곽선을 보여 줬음 (한판에 한 번)
        private float outlineFor;

        private bool journalDone, elevatorDone, cameraDone, shutterDone;
        private bool journalPending, aimingElevator, spotted, slowUsed;
        private bool cameraHinting;   // 카메라 안내 카드가 한 번 떴음 → 카메라를 처음 열 때까지 아이콘 깜빡임 (12/04)
        private bool tasksWereOpen, readyPending, readyDone, elevatorAimed;   // "엘리베이터로" 안내 (한판에 처음 한 번)
        private bool nearSwitch, lightsGuided, lightsDone;   // 소등 안내: 스위치 근처에 왔음(불을 끌 때까지), 이번 층에 띄웠음, 안내 뒤 불을 껐음
        private int spotStreak;
        private float nextSpot, retryAt, shownFor, nextTaskCheck, readyShownFor;
        private const float TaskCheckSeconds = 0.25f;   // 남은 일 검사 간격 (씬 전체를 봄)
        private float restoreAt = -1f;
        private GuideStep showing = GuideStep.None;

        /// <summary>지금 띄운 안내 (없으면 None)</summary>
        public GuideStep Showing => showing;
        /// <summary>지금 카드 글 (안 띄웠으면 빈 글)</summary>
        public string Text => card != null && showing != GuideStep.None ? card.Label.text : string.Empty;
        /// <summary>카드가 화면에 보이는지 (일시정지·화면이 덮인 동안은 숨김)</summary>
        public bool IsCardVisible => card != null && card.IsVisible;
        /// <summary>처음 포착 때 건 느려짐이 아직 남았는지</summary>
        public bool IsSlowing => restoreAt >= 0f;
        /// <summary>이번 판에 이미 끝난 안내인지 (해 봤거나 보여 줬음)</summary>
        public bool IsDone(GuideStep step) =>
            step == GuideStep.Journal ? journalDone :
            step == GuideStep.Elevator ? elevatorDone :
            step == GuideStep.Camera ? cameraDone || shutterDone :
            step == GuideStep.Shutter ? shutterDone :
            step == GuideStep.LightsOut ? lightsDone :
            step == GuideStep.ElevatorReady && readyDone;

        /// <summary>테스트용: 안내를 띄워도 되는지 (null이면 메뉴·화면 덮임·조작 가능 여부로)</summary>
        public Func<bool> CanShowOverride { get; set; }
        /// <summary>테스트용: 이상현상 포착 여부 (null이면 셔터 판정을 눈 카메라로)</summary>
        public Func<bool> SpottedOverride { get; set; }
        /// <summary>테스트용: 지금 눈에 찍히는 이상현상 (null이 아니면 SpottedOverride보다 먼저, 포착과 외곽선 대상)</summary>
        public Func<Anomaly> SpottedAnomalyOverride { get; set; }
        /// <summary>외곽선을 그리는 이상현상 (없으면 null)</summary>
        public Anomaly Outlined => outline != null ? outline.Target : null;
        /// <summary>외곽선 (테스트용)</summary>
        public GuideOutline Outline => outline;
        /// <summary>첫 이상현상 외곽선을 이번 판에 이미 보여 줬는지</summary>
        public bool OutlineDone => outlineDone;
        /// <summary>테스트용: 엘리베이터 버튼을 보고 있는지 (null이면 PlayerInteractor가 조준한 대상)</summary>
        public Func<bool> AimingElevatorOverride { get; set; }
        /// <summary>테스트용: 소등 스위치 근처인지 (null이면 플레이어와 스위치의 수평 거리 ≤ Switch Near Distance)</summary>
        public Func<bool> NearSwitchOverride { get; set; }
        /// <summary>외곽선을 그리는 물체 (소등 안내의 스위치, 없으면 null)</summary>
        public Transform OutlinedThing => outline != null ? outline.Thing : null;

        private void Awake()
        {
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            tasks = FindAnyObjectByType<FloorTasks>();
            journal = FindAnyObjectByType<JournalHolder>(FindObjectsInactive.Include);
            phone = FindAnyObjectByType<PhoneHolder>(FindObjectsInactive.Include);
            cameraApp = FindAnyObjectByType<CameraApp>(FindObjectsInactive.Include);
            interactor = FindAnyObjectByType<PlayerInteractor>();
            transition = FindAnyObjectByType<FloorTransition>();
            menu = FindAnyObjectByType<PauseMenu>();
            card = GuideCard.Create(transform, HudFont());
            outline = gameObject.AddComponent<GuideOutline>();
            outline.App = cameraApp;
        }

        private void OnEnable()
        {
            if (run != null)
            {
                run.FloorStarted += OnFloorStarted;
                run.Judged += OnJudged;
            }
            if (journal != null) journal.RaisedChanged += OnJournalRaised;
            if (cameraApp != null) cameraApp.Taken += OnTaken;
            if (interactor != null) interactor.TargetChanged += OnTargetChanged;
        }

        private void OnDisable()
        {
            if (run != null)
            {
                run.FloorStarted -= OnFloorStarted;
                run.Judged -= OnJudged;
            }
            if (journal != null) journal.RaisedChanged -= OnJournalRaised;
            if (cameraApp != null) cameraApp.Taken -= OnTaken;
            if (interactor != null) interactor.TargetChanged -= OnTargetChanged;
            EndSlow();
            Hide();
            if (outline != null)
            {
                outline.Target = null;
                outline.Thing = null;
            }
            var screen = cameraApp != null ? cameraApp.Screen : null;
            if (screen != null && screen.Hinted == cameraApp) screen.Hinted = null;
        }

        private void OnDestroy()
        {
            card?.Destroy();
            card = null;
        }

        // 층이 시작될 때마다: 일지 안내 기회, 포착은 새로 센다, "엘리베이터로"는 이 층 점검 사항으로 다시 셈 (엘리베이터를 한 번 탔으면 끝)
        private void OnFloorStarted(int floor)
        {
            if (!journalDone) journalPending = true;
            spotStreak = 0;
            spotted = false;
            if (target != null) outlineDone = true;   // 외곽선을 보여 주던 층이 끝남 — 처음 한 번으로 끝
            target = null;
            tasksWereOpen = readyPending = false;
            nearSwitch = lightsGuided = false;
            readyShownFor = 0f;
            if (tasks == null) tasks = FindAnyObjectByType<FloorTasks>();
        }

        private void OnJudged(FloorJudgment judgment)
        {
            elevatorDone = true;
            readyPending = false;   // 엘리베이터를 탔으니 엘리베이터 안내는 끝 (한판에 처음 한 번)
            readyDone = true;
        }

        private void OnJournalRaised(bool raised)
        {
            if (raised) journalDone = true;
        }

        private void OnTaken(CameraApp.Picture picture, int index)
        {
            cameraDone = true;
            shutterDone = true;
        }

        private void OnTargetChanged(IInteractable target) => aimingElevator = target is Elevator;

        private void Update()
        {
            float now = Time.unscaledTime;
            UpdateSlow(now);
            bool cameraOpen = cameraApp != null && cameraApp.IsOpen;
            if (cameraOpen) cameraDone = true;
            UpdateSpotting(now);
            UpdateTasks(now);
            bool aiming = AimingElevatorOverride != null ? AimingElevatorOverride() : aimingElevator;
            bool lightsPending = LightsOut.Pending;
            bool canShow = CanShow();
            if (showing == GuideStep.ElevatorReady && canShow) readyShownFor += Time.unscaledDeltaTime;
            // "엘리베이터로"를 읽을 만큼 보여 준 뒤 스위치 근처면 소등 안내로 (불을 끌 때까지 유지)
            if (readyPending && lightsPending && !nearSwitch && readyShownFor >= ReadyMinSeconds && NearSwitch()) nearSwitch = true;
            if (!lightsPending) nearSwitch = false;
            // 불을 끈 뒤에만 "E 길게": 버튼을 봤거나, 소등 안내를 따라 막 껐으면 바로
            if (readyPending && !lightsPending && (aiming || lightsGuided)) elevatorAimed = true;

            if (showing != GuideStep.None)
            {
                if (canShow) shownFor += Time.unscaledDeltaTime;
                if (Finished(cameraOpen)) Hide();
            }
            if (showing == GuideStep.None && canShow && now >= retryAt)
            {
                var next = GuideRules.Pick(new GuideFacts
                {
                    JournalDone = journalDone,
                    CameraDone = cameraDone,
                    ShutterDone = shutterDone,
                    JournalPending = journalPending,
                    Spotted = spotted,
                    CameraOpen = cameraOpen,
                    ElevatorReady = readyPending,
                    ElevatorAimed = elevatorAimed,
                    LightsPending = lightsPending,
                    NearSwitch = nearSwitch,
                });
                if (next != GuideStep.None) Show(next);
            }
            if (card != null && showing != GuideStep.None)
            {
                if (canShow && !card.IsVisible) card.Show(card.Label.text);
                else if (!canShow && card.IsVisible) card.Hide();
                if (card.IsVisible) card.Pulse(GuideRules.Pulse(shownFor));
            }
            UpdateHints(canShow, now);
        }

        // 카메라 앱 아이콘 깜빡임 (카메라 안내 카드가 뜬 뒤 카메라를 처음 열 때까지)과 첫 이상현상 외곽선 (처음 포착한 것을 찍거나 사라지거나 시간이 다 될 때까지)
        private void UpdateHints(bool canShow, float now)
        {
            var screen = cameraApp != null ? cameraApp.Screen : null;
            if (screen != null)
            {
                bool hint = cameraHinting && !cameraDone && !shutterDone;
                if (hint)
                {
                    screen.Hinted = cameraApp;
                    screen.HintBrightness = GuideRules.Blink(now);
                }
                else if (screen.Hinted == cameraApp) screen.Hinted = null;
            }
            if (outline == null) return;
            // 소등 안내 동안은 스위치 외곽선 (첫 이상현상 외곽선은 그동안 쉼)
            var lights = LightsOut.Current;
            if (showing == GuideStep.LightsOut && lights != null && lights.Switch != null)
            {
                outline.Target = null;
                outline.Thing = canShow ? lights.Switch : null;
                outline.Brightness = GuideRules.Blink(shownFor);
                if (outline.Eye == null || !outline.Eye.isActiveAndEnabled) outline.Eye = EyeCamera();
                return;
            }
            outline.Thing = null;
            bool show = false;
            if (target != null && !outlineDone)
            {
                if (!Outlinable(target)) EndOutline();   // 찍었거나 사라짐
                else if (canShow)
                {
                    outlineFor += Time.unscaledDeltaTime;
                    if (outlineFor >= outlineSeconds) EndOutline();
                    else show = true;
                }
            }
            outline.Target = show ? target : null;
            outline.Brightness = GuideRules.Blink(outlineFor);
            if (outline.Eye == null || !outline.Eye.isActiveAndEnabled) outline.Eye = EyeCamera();
        }

        private void EndOutline()
        {
            outlineDone = true;
            target = null;
        }

        // 아직 켜져 있고 안 찍힌 이상현상
        private bool Outlinable(Anomaly anomaly) =>
            anomaly != null && anomaly.IsActive && (run == null || !run.Photos.IsCaptured(anomaly));

        private Camera EyeCamera() =>
            interactor != null && interactor.PlayerCamera != null ? interactor.PlayerCamera : Camera.main;

        // 지금 안내를 끝낼 때인지. 시간이 다 된 안내는 다음 기회로 미룬다
        private bool Finished(bool cameraOpen)
        {
            switch (showing)
            {
                case GuideStep.Journal:
                    if (journalDone) return true;
                    if (shownFor < journalSeconds) return false;
                    journalPending = false;   // 다음 층 시작 때 한 번 더
                    return true;
                case GuideStep.Camera:
                    if (cameraDone || shutterDone) return true;
                    if (shownFor < cameraSeconds) return false;
                    spotted = false;
                    spotStreak = 0;
                    retryAt = Time.unscaledTime + retrySeconds;   // 다음에 이상현상을 볼 때 한 번 더 (느려짐 없이)
                    return true;
                case GuideStep.Shutter:
                    return shutterDone || !cameraOpen;   // 카메라를 닫으면 다음에 열 때 다시
                case GuideStep.Elevator:
                    return !readyPending;   // 눈을 돌려도 엘리베이터를 E로 길게 눌러 탈 때까지 (점검 사항을 다시 열면 숨김)
                case GuideStep.ElevatorReady:
                    return !readyPending || elevatorAimed || (nearSwitch && LightsOut.Pending);   // 버튼을 보면 "E 길게", 스위치 근처면 소등 안내로
                case GuideStep.LightsOut:
                    if (!readyPending) return true;   // 점검 사항을 다시 열었음
                    if (LightsOut.Pending) return false;   // 불을 끌 때까지
                    lightsDone = true;
                    return true;
                default:
                    return true;
            }
        }

        private void Show(GuideStep step)
        {
            showing = step;
            shownFor = 0f;
            card?.Show(GuideRules.Text(step, journal != null ? journal.ToggleKey : null,
                phone != null ? phone.PhoneKey : null, phone != null ? phone.InteractKey : null));
            if (step == GuideStep.Camera)
            {
                cameraHinting = true;   // 이제부터 카메라를 열 때까지 홈 화면 카메라 아이콘도 깜빡임
                if (!slowUsed) BeginSlow();
            }
            if (step == GuideStep.LightsOut) lightsGuided = true;
            Debug.Log($"[Guide] 안내: {step}", this);
        }

        // 엘리베이터 옆 소등 스위치 근처인지 (같은 층, 수평 거리)
        private bool NearSwitch()
        {
            if (NearSwitchOverride != null) return NearSwitchOverride();
            var lights = LightsOut.Current;
            var player = PlayerControl.Current;
            if (lights == null || lights.Switch == null || player == null) return false;
            var d = lights.Switch.position - player.transform.position;
            if (Mathf.Abs(d.y) > 3f) return false;
            d.y = 0f;
            return d.magnitude <= switchNearDistance;
        }

        private void Hide()
        {
            showing = GuideStep.None;
            shownFor = 0f;
            card?.Hide();
        }

        // 점검 사항이 하나라도 남아 있던 층에서 모두 처리되면 "엘리베이터로" 안내 (엘리베이터를 한 번 탔으면 다시 안 함).
        // 엘리베이터 판정과 같은 기준(PatrolInspection.FindUnfinished): 점검 사항이 아닌 사물을 바꿔 둔 것도 남은 일, 이상현상이 걸린 사물은 처리한 것.
        // 씬 전체를 보므로 0.25초마다
        private void UpdateTasks(float now)
        {
            if (readyDone || tasks == null || now < nextTaskCheck) return;
            nextTaskCheck = now + TaskCheckSeconds;
            if (tasks.CurrentTasks.Count == 0) return;   // 처음부터 할 일이 없던 층
            bool allClear = NightPatrol.Patrol.PatrolInspection.FindUnfinished().Count == 0;
            if (!allClear)
            {
                tasksWereOpen = true;
                readyPending = false;   // 다시 열었으면 처리할 때까지 숨김
                return;
            }
            if (tasksWereOpen) readyPending = true;
        }

        // 카메라 안내나 첫 이상현상 외곽선이 아직 필요한 동안만 0.2초마다 본다 (셔터와 같은 판정을 눈 카메라로)
        private void UpdateSpotting(float now)
        {
            bool forCard = !cameraDone && !shutterDone;
            bool forOutline = !outlineDone && target == null;
            if ((!forCard && !forOutline) || now < nextSpot) return;
            nextSpot = now + spotInterval;
            bool seen = LooksAtAnomaly(out var found);
            spotStreak = seen ? spotStreak + 1 : 0;
            spotted = spotStreak >= spotChecks;
            if (spotted && found != null && forOutline)
            {
                target = found;   // 처음 포착한 이상현상: 찍거나 사라질 때까지 외곽선
                outlineFor = 0f;
                if (!slowUsed) BeginSlow();   // 카메라 안내를 이미 끝냈어도 처음 만난 순간은 잠깐 느려짐
            }
        }

        private bool LooksAtAnomaly(out Anomaly found)
        {
            found = null;
            if (SpottedAnomalyOverride != null)
            {
                found = SpottedAnomalyOverride();
                return found != null;
            }
            if (SpottedOverride != null) return SpottedOverride();
            var eye = EyeCamera();
            if (eye == null || !eye.isActiveAndEnabled) return false;
            var subjects = PhotoSubjects.Active();
            if (subjects.Count == 0) return false;
            var result = PhotoJudge.Capture(eye, cameraApp != null ? cameraApp.Rules : DefaultRules, subjects);
            foreach (Anomaly anomaly in result.Captured)
                if (Outlinable(anomaly))
                {
                    found = anomaly;
                    return true;
                }
            return false;
        }

        private bool CanShow()
        {
            if (CanShowOverride != null) return CanShowOverride();
            if (menu != null && menu.IsOpen) return false;
            if (transition != null && transition.IsScreenDark) return false;   // 검은 화면만 숨김 — 엘리베이터 운행 중에는 보임
            if (run != null && run.IsCleared) return false;
            return PlayerControl.CanAct || (transition != null && transition.IsBusy);
        }

        // 처음 포착 때만: 잠깐 느려졌다가 실제 시간으로 SlowSeconds 뒤 되돌림
        private void BeginSlow()
        {
            slowUsed = true;
            if (Time.timeScale != 1f) return;   // 이미 멈췄거나 다른 코드가 바꿨으면 건드리지 않음
            Time.timeScale = GuideRules.SlowScale;
            restoreAt = Time.unscaledTime + GuideRules.SlowSeconds;
        }

        private void UpdateSlow(float now)
        {
            if (restoreAt < 0f) return;
            switch (GuideRules.SlowStep(now, restoreAt, Time.timeScale))
            {
                case SlowAction.Restore:
                    Time.timeScale = 1f;
                    restoreAt = -1f;
                    break;
                case SlowAction.Drop:
                    restoreAt = -1f;
                    break;
            }
        }

        // 꺼지거나 씬을 떠날 때 게임이 느린 채로 남지 않게
        private void EndSlow()
        {
            if (restoreAt >= 0f && Mathf.Abs(Time.timeScale - GuideRules.SlowScale) < 0.001f) Time.timeScale = 1f;
            restoreAt = -1f;
        }

        // 플레이어 화면 글자와 같은 글꼴 (없으면 TMP 기본)
        private static TMP_FontAsset HudFont()
        {
            var player = PlayerControl.Current != null ? PlayerControl.Current.gameObject : null;
            var text = player != null ? player.GetComponentInChildren<TMP_Text>(true) : null;
            return text != null ? text.font : null;
        }

        // 게임 씬(PatrolRun과 플레이어가 있는 씬)을 불러올 때마다 새로 붙는다 = 한판 기준. 시작 화면 씬에는 붙지 않는다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Enabled = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled || FindAnyObjectByType<FirstRunGuide>() != null) return;
            if (FindAnyObjectByType<PatrolRun>() == null || FindAnyObjectByType<PlayerInteractor>() == null) return;
            var go = new GameObject("FirstRunGuide (첫 회차 안내)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<FirstRunGuide>();
        }
    }
}
