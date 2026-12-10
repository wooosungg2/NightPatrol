using System;
using System.Collections;
using NightPatrol.Audio;
using NightPatrol.Exterior;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Phone;
using NightPatrol.Player;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace NightPatrol.Run
{
    /// <summary>
    /// 층 이동 연출. 엘리베이터 E → 조작 잠금·판정 고정 → 문 닫힘 → 덜컹거리며 운행 (닫힌 칸 안이라 밖이 안 보이는 동안 판정 적용·층 바꾸기) →
    /// 도착(띵) → 문 열림 → 잠금 해제 (12/02 사용자: 검은 화면·"N층" 대신). 실패, 문이 없거나 안 닫힘, 판정 오류, Fade Between Floors를 켜면
    /// 예전처럼 화면 어두워짐 → (어두운 동안) 적용 → "N층" → 밝아짐. 실패하면 어두운 동안 시작 자리로 옮겨진 뒤 졸다 깨는 연출(기획서 3.3).
    /// 1층 도착(클리어) 뒤 퇴근(1층 자동 보행 끝 EndingWalk, 또는 엘리베이터를 한 번 더 탐): 휴대폰을 두 번 본다 —
    /// "05:32 · 1층" (1층 근무 시각 — 그때까지 흐른 시각이 늦으면 그 시각) → 넣었다가 → "00:00 · 5층" → 엘리베이터 도착 소리(층 이동 때와 같은 "도착" 소리) → 어두워짐 → 처음으로 (12/03 엔딩).
    /// 건물 창 불빛(EndingWindows)이 준비돼 있고 정문 밖에 서 있으면 (12/04 사용자): 정문을 나서자마자 1층 시각을 보고 넣은 뒤 다시 직접 걸을 수 있다.
    /// 광장 쪽으로 한 걸음 걸을 때마다 새벽이 어두워져 밤으로 돌아가고(해가 다시 지고 안개가 짙어짐), 다 어두워진 뒤 뒤돌아 건물을 보면
    /// 위층부터 창에 불이 켜진다 → 00:00. 걷는 동안 E·일지·휴대폰은 잠긴 채.
    /// 휴대폰이 없거나 Phone Ending을 끄면 예전처럼 어두워짐 → "근무 종료" → 처음으로.
    /// 잠그는 것: 이동·시점·E·일지(들고 있었으면 내림). Player 프리팹의 HUD에 붙는다.
    /// 판정·층 진행 규칙은 PatrolRun 그대로 — 여기는 그 바깥을 감싸기만 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FloorTransition : MonoBehaviour
    {
        private enum DescendResult { Descended, Failed, Error }

        [Tooltip("비어 있으면 씬에서 찾는다")]
        [SerializeField] private PatrolRun run;
        [Tooltip("비어 있으면 부모에서, 없으면 씬에서 찾는다")]
        [SerializeField] private PlayerMovement player;
        [Tooltip("비어 있으면 자식에서, 없으면 씬에서 찾는다. 없으면 화면 연출 없이 진행")]
        [SerializeField] private ScreenFader fader;
        [Tooltip("비어 있으면 씬에서 찾는다. 없으면 문 연출 없이 진행")]
        [SerializeField] private NightPatrol.ElevatorDoors doors;
        [Tooltip("도착할 때 \"N층\"을 띄울 글자. 없으면 안 띄움")]
        [SerializeField] private TMP_Text floorCaption;
        [Tooltip("어두워지는·밝아지는 시간(초)")]
        [SerializeField] private float fadeSeconds = 0.6f;
        [Tooltip("어두운 화면에 \"N층\"을 보여주는 시간(초)")]
        [SerializeField] private float holdSeconds = 0.8f;
        [Tooltip("졸다 깨는 연출 시간(초)")]
        [SerializeField] private float wakeSeconds = 1.6f;
        [Tooltip("깨어날 때 처음 시선 각도 (+ = 아래, 책상을 보고 졸던 자세)")]
        [SerializeField] private float wakeStartPitch = 35f;
        [Tooltip("게임 시작 때 검은 화면에서 밝아짐")]
        [SerializeField] private bool fadeInOnStart = true;
        [Tooltip("1층 도착(클리어) 뒤 엘리베이터로 퇴근할 때 검은 화면에 띄울 글")]
        [SerializeField] private string endCaption = "근무 종료";
        [Tooltip("퇴근 글을 보여 주는 시간(초). 끝나면 처음(5층 1회차)으로")]
        [SerializeField] private float endSeconds = 3f;
        [Header("엘리베이터 운행 (검은 화면 대신)")]
        [Tooltip("문이 닫힌 뒤 덜컹거리며 내려가는 시간(초). 가운데쯤 층이 바뀐다 (닫힌 칸 안이라 밖이 안 보임)")]
        [SerializeField, Min(0f)] private float rideSeconds = 2.2f;
        [Tooltip("운행 중 화면 흔들림 세기 (0 = 안 흔듦). ESC 설정의 화면 흔들림을 끄면 안 흔듦")]
        [SerializeField, Range(0f, 2f)] private float rideShake = 1f;
        [Tooltip("켜면 예전처럼 층마다 검은 화면 + \"N층\"")]
        [SerializeField] private bool fadeBetweenFloors = false;
        [Header("1층 엔딩 휴대폰 (12/03)")]
        [Tooltip("퇴근 때 검은 화면 전에 휴대폰을 두 번 본다 (1층 근무 시각·층 → 넣었다가 → 둘째 시각·층 → 도착 소리). 끄면 예전처럼 \"근무 종료\". " +
                 "처음 시각은 PatrolRun의 1층 시각 (05:32, 그때까지 흐른 시각이 늦으면 그 시각 — 12/04 사용자)")]
        [SerializeField] private bool phoneEnding = true;
        [SerializeField, Min(1)] private int firstFloor = 1;
        [Tooltip("다시 볼 때 시각 (분). 00:00 = 0")]
        [SerializeField, Min(0)] private int secondClockMinutes = 0;
        [SerializeField, Min(1)] private int secondFloor = 5;
        [Tooltip("멈춰 서서 휴대폰을 꺼내기까지(초)")]
        [SerializeField, Min(0f)] private float phonePauseSeconds = 0.8f;
        [Tooltip("휴대폰을 들고 보는 시간(초, 한 번마다)")]
        [SerializeField, Min(0f)] private float phoneLookSeconds = 2.6f;
        [Tooltip("두 번 사이 휴대폰을 넣어 둔 시간(초)")]
        [SerializeField, Min(0f)] private float phoneAwaySeconds = 1.6f;
        [Tooltip("도착 소리 뒤 어두워지기까지(초)")]
        [SerializeField, Min(0f)] private float chimeSeconds = 0.9f;
        [Tooltip("다 어두워진 뒤 처음으로 가기까지(초)")]
        [SerializeField, Min(0f)] private float blackSeconds = 1.6f;
        [Header("1층 엔딩 바깥 (12/04)")]
        [Tooltip("정문 밖에서 휴대폰(1층 시각, 05:32)을 본 뒤 직접 걷게 하고, 광장 쪽으로 걸을수록(한 걸음마다) 밤으로 어두워진다. 다 어두워진 뒤 뒤돌아 건물을 보면 " +
                 "창에 불이 켜지고 휴대폰(00:00)을 본다. 건물 창 불빛(EndingWindows)이 없거나, 정문 밖이 아니거나(엘리베이터로 퇴근), 끄면 그 자리에서 휴대폰만 두 번")]
        [FormerlySerializedAs("walkOutEnding")]
        [SerializeField] private bool strollEnding = true;
        [Tooltip("다 어두워지기까지 광장 쪽으로 걷는 거리 (m). 걸음마다 그만큼씩 어두워짐")]
        [SerializeField, Min(0.5f)] private float darkenMeters = 16f;
        [Tooltip("걸음마다 어두워지는 데 걸리는 시간 (초). 0이면 걸음 소리와 함께 바로")]
        [SerializeField, Min(0f)] private float stepFadeSeconds = 0.12f;
        [Tooltip("다 어두워진 뒤 건물 쪽을 이 각도 안으로 보면 창에 불이 켜짐 (°)")]
        [SerializeField, Range(10f, 90f)] private float turnAngle = 45f;
        [Tooltip("다 어두워진 뒤 이 시간 동안 뒤돌지 않으면 등 뒤에서 그냥 불이 켜짐 (초)")]
        [SerializeField, Min(0f)] private float turnWaitSeconds = 10f;
        [Tooltip("걸을 수 있게 된 뒤 이 시간이 지나면 걷지 않아도 8초에 걸쳐 저절로 어두워짐 (멈춰 서 있어도 끝나게, 초). 0이면 저절로는 안 어두워짐")]
        [SerializeField, Min(0f)] private float idleSeconds = 12f;
        [Tooltip("걸을 수 있는 광장 넓이: 정문에서 좌우 (m), 앞으로 (m). 광장 바닥엔 충돌체가 없어 이 넓이만큼 보이지 않는 바닥·벽을 깐다")]
        [SerializeField] private Vector2 strollArea = new Vector2(16f, 28f);
        [Header("자동 보행 (12/04)")]
        [Tooltip("정문 밖 장면을 자동으로 (12/04 사용자): 휴대폰을 넣고 잠깐 섰다가 → 새벽 광장 쪽으로 천천히 걸어감 (어두워지지 않음) → " +
                 "등 뒤 건물에서 엘리베이터 '띵' 소리와 함께 한 번에 밤이 됨 → 잠깐 정적 → 저절로 뒤돌아 건물을 봄 → 창에 불. 끄면 예전처럼 직접 걷고 뒤돌기")]
        [SerializeField] private bool autoStroll = true;
        [Tooltip("휴대폰을 넣은 뒤 걷기 전에 가만히 서 있는 시간 (초). 새벽 새소리를 듣는 숨 고르기")]
        [SerializeField, Min(0f)] private float autoStartDelay = 2f;
        [Tooltip("광장 쪽으로 걸어가는 거리 (m). 끝나기 조금 전(Auto Chime Lead Meters)에 '띵'과 함께 밤이 됨")]
        [SerializeField, Min(0.5f)] private float autoWalkMeters = 7f;
        [Tooltip("걷는 빠르기 (m/s). 건물 안 엔딩 보행(EndingWalk Walk Speed Override 1.6)과 같게")]
        [SerializeField, Min(0.3f)] private float autoWalkSpeed = 1.6f;
        [Tooltip("'띵'이 나는 지점: 다 걷기 이만큼 전 (m). 소리가 난 뒤 몇 걸음 느려지며 멈춘다 (12/04 사용자: 멈춘 뒤에 소리가 나면 어색)")]
        [SerializeField, Min(0f)] private float autoChimeLeadMeters = 1.5f;
        [Tooltip("멈춘 뒤 뒤돌기 전 정적 (초)")]
        [SerializeField, Min(0f)] private float autoTurnDelay = 0.6f;
        [Tooltip("뒤도는 빠르기 (도/초). 120이면 1.5초에 반 바퀴")]
        [SerializeField, Range(20f, 360f)] private float autoTurnSpeed = 120f;
        [Tooltip("뒤돌며 건물을 올려다보는 시선 (도, − = 위)")]
        [SerializeField, Range(-30f, 10f)] private float autoLookPitch = -10f;
        [Header("엔딩 휴대폰 (12/04)")]
        [Tooltip("엔딩에서 휴대폰을 손 자리 대신 화면 가운데로 크게 든다 (시각이 바뀌는 게 잘 보이게)")]
        [SerializeField] private bool centerPhone = true;
        [Tooltip("두 번째로 볼 때 처음엔 첫 시각(05:32 · 1층)이 보이다가 이 시간 뒤 00:00 · 5층으로 바뀜 (초). 0이면 처음부터 00:00")]
        [SerializeField, Min(0f)] private float flipSeconds = 0.9f;
        [Tooltip("위층부터 창에 불이 다 켜지는 시간 (초)")]
        [SerializeField, Min(0f)] private float lightUpSeconds = 3f;
        [Tooltip("다 켜진 뒤 휴대폰을 꺼내기까지 (초)")]
        [SerializeField, Min(0f)] private float litSeconds = 1.2f;
        private PlayerLook look;
        private PlayerControl control;
        private PlayerInteractor interactor;
        private JournalHolder journal;
        private PatrolRun subscribedRun;
        private Coroutine startFade;
        private PlayerFeel feel;
        // 엔딩에서 광장을 걷는 동안: 보이지 않는 바닥·벽, 잠시 끈 정문 밖 경계, 걸음 수·마지막 걸음 시각, 걸음을 디뎌 어두움 목표를 새로 잡을 차례인지
        private GameObject strollFloor;
        private readonly System.Collections.Generic.List<Collider> openedBounds = new System.Collections.Generic.List<Collider>();
        private int strollSteps;
        private float lastStepTime;
        private bool stepGoalPending;
        // 자동 보행에서 '띵'을 이미 울렸는지 (그러면 마지막 휴대폰 뒤의 '띵'은 생략)
        private bool strollChimed;

        /// <summary>1층 엔딩에서 정문 밖을 직접 걷는 중인지 (1층 시각을 본 뒤 ~ 뒤돌아 건물을 볼 때까지)</summary>
        public bool IsStrolling { get; private set; }
        /// <summary>걸은 만큼의 어두움 (0 = 정문 밖 새벽, 1 = 밤). 걸음마다 따라감</summary>
        public float StrollDarkness { get; private set; }

        /// <summary>연출 중인지 (이 동안 엘리베이터는 다시 안 눌림)</summary>
        public bool IsBusy { get; private set; }
        /// <summary>
        /// 화면이 어둡게 덮인 동안인지: 연출 중이거나 게임 시작 페이드 중. ESC 메뉴는 이때 열리지 않는다
        /// (메뉴가 시간을 멈추면 페이드도 멈춰 검은 화면 아래 메뉴가 안 보임)
        /// </summary>
        public bool IsScreenCovered => IsBusy || startFade != null;
        /// <summary>지금 엘리베이터 덜컹임 세기 (0 = 운행 중 아님). 화면 흔들림(PlayerFeel)에 넣고, 운행 소리 같은 연출도 읽을 수 있다</summary>
        public float RideShake { get; private set; }
        /// <summary>화면이 실제로 검게 덮였는지 (게임 시작 페이드, 실패·예전 방식 하행·퇴근의 검은 화면). 엘리베이터 운행 중에는 아님</summary>
        public bool IsScreenDark => startFade != null || (fader != null && fader.Alpha > 0.01f);
        /// <summary>하행 연출 시작 (예: 버튼음). 바로 뒤에 문이 닫히기 시작한다</summary>
        public event Action DescendStarted;
        /// <summary>하행 연출에서 엘리베이터 문이 닫히기 시작 (예: 문 닫히는 소리). 이미 닫혀 있거나 문이 없으면 없음. 퇴근 때 닫히는 문은 조용함</summary>
        public event Action DoorsClosing;
        /// <summary>문이 다 닫혀 칸이 출발 (예: 덜크덩). 시연 비상 키로 아래층에 넘길 때도 (어두워지기 시작할 때). 실패면 없음 (경비석에서 깨어남)</summary>
        public event Action RideStarted;
        /// <summary>하행 성공 후 "N층"을 띄우기 직전, 도착한 층 번호 (예: "띵" 소리)</summary>
        public event Action<int> Arrived;
        /// <summary>도착한 뒤 엘리베이터 문이 열리기 시작 (예: 문 열리는 소리)</summary>
        public event Action DoorsOpening;
        /// <summary>졸다 깨는 연출 시작 (예: 숨 들이쉬는 소리)</summary>
        public event Action WakeStarted;

        /// <summary>엘리베이터 도착 소리 묶음 이름 (이 오브젝트의 SoundEmitter, 도착 순간에 울림). 엔딩 마지막에도 같은 소리</summary>
        public const string ArrivalCue = "도착";
        /// <summary>엘리베이터 출발 소리 묶음 이름 (문이 다 닫혀 칸이 출발하는 순간에 덜크덩, 도착하면 줄여 끔)</summary>
        public const string DescendCue = "하행";
        /// <summary>엘리베이터 문 닫히는 소리 묶음 이름 (하행 연출에서 문이 닫히기 시작할 때)</summary>
        public const string DoorCloseCue = "문 닫힘";
        /// <summary>엘리베이터 문 열리는 소리 묶음 이름 (도착한 뒤 문이 열리기 시작할 때)</summary>
        public const string DoorOpenCue = "문 열림";

        /// <summary>엔딩 휴대폰 연출 중인지 (테스트·진단용)</summary>
        public bool IsPhoneEnding { get; private set; }

        // 꺼진 문(Awake 전)은 닫힘 위치를 모르므로 건드리지 않는다
        private bool HasDoors => doors != null && doors.isActiveAndEnabled;

        private void Awake()
        {
            if (run == null) run = UnityEngine.Object.FindAnyObjectByType<PatrolRun>();
            if (player == null) player = GetComponentInParent<PlayerMovement>();
            if (player == null) player = UnityEngine.Object.FindAnyObjectByType<PlayerMovement>();
            if (fader == null) fader = GetComponentInChildren<ScreenFader>(true);
            if (fader == null) fader = UnityEngine.Object.FindAnyObjectByType<ScreenFader>();
            if (doors == null) doors = UnityEngine.Object.FindAnyObjectByType<NightPatrol.ElevatorDoors>();
            if (player != null)
            {
                control = player.GetComponent<PlayerControl>();
                look = player.GetComponent<PlayerLook>();
                interactor = player.GetComponent<PlayerInteractor>();
                journal = player.GetComponentInChildren<JournalHolder>(true);
            }
        }

        private void OnEnable()
        {
            subscribedRun = run;
            if (subscribedRun != null) subscribedRun.Failed += OnFailed;
        }

        private void OnDisable()
        {
            if (subscribedRun != null) subscribedRun.Failed -= OnFailed;
            subscribedRun = null;
            StopAllCoroutines();
            startFade = null;
            SetShake(0f);
            if (IsBusy && HasDoors) doors.SetOpenImmediate(true);   // 문이 닫힌 채로 멈추지 않게
            End();
            SetCaption(string.Empty);
            if (fader != null) fader.SetAlpha(0f);
        }

        private void Start()
        {
            if (!fadeInOnStart || fader == null) return;
            fader.SetAlpha(1f);
            startFade = StartCoroutine(StartFadeRoutine());
        }

        // 끝나면 비운다 (IsScreenCovered가 시작 페이드 동안만 true)
        private IEnumerator StartFadeRoutine()
        {
            yield return fader.FadeTo(0f, fadeSeconds);
            startFade = null;
        }

        /// <summary>엘리베이터 하행 연출 (엘리베이터가 부름). 연출 중·클리어 뒤·이 컴포넌트가 꺼져 있으면 무시</summary>
        public void Descend()
        {
            if (IsBusy || !isActiveAndEnabled || run == null || run.IsCleared) return;
            StartCoroutine(DescendRoutine());
        }

        /// <summary>
        /// 퇴근 (1층 엔딩 걷기 끝 EndingWalk, 또는 1층에서 엘리베이터): 잠금 → 휴대폰 엔딩(바깥 장면) → 어두워짐 → 처음(5층 1회차)으로.
        /// 휴대폰이 없으면 어두워짐 → "근무 종료". 클리어 전·연출 중·이 컴포넌트가 꺼져 있으면 무시
        /// </summary>
        public void EndShift()
        {
            if (IsBusy || !isActiveAndEnabled || run == null || !run.IsCleared) return;
            StartCoroutine(EndShiftRoutine());
        }

        /// <summary>
        /// 시연 비상 키 (DemoScenario): 판정 없이 다음 층으로(toNextFloor) 또는 지금 층을 처음부터.
        /// 화면이 어두운 동안 층을 바꾸고 시작 자리(엘리베이터 앞)로 옮긴 뒤, 다음 층이면 "N층"을 띄운다.
        /// 2층에서 넘기면 1층 도착(클리어)이라 엔딩이 이어진다. 연출 중·클리어 뒤·이 컴포넌트가 꺼져 있으면 무시
        /// </summary>
        public void Skip(bool toNextFloor)
        {
            if (IsBusy || !isActiveAndEnabled || run == null || run.IsCleared) return;
            StartCoroutine(SkipRoutine(toNextFloor));
        }

        private IEnumerator SkipRoutine(bool toNextFloor)
        {
            Begin();
            if (toNextFloor)   // 엘리베이터 소리는 내려갈 때만 (문은 그대로라 출발 덜크덩 → 도착 띵)
            {
                SafeEvent.Raise(DescendStarted, this);
                SafeEvent.Raise(RideStarted, this);
            }
            if (fader != null) yield return fader.FadeTo(1f, fadeSeconds);
            bool moved;
            try
            {
                if (toNextFloor) run.Descend(true);
                else run.RestartFloor();
                MoveToStart();
                moved = true;
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                moved = false;
            }
            if (moved && toNextFloor)
            {
                SafeEvent.Raise(Arrived, run.CurrentFloor, this);
                SetCaption($"{run.CurrentFloor}층");
                yield return new WaitForSeconds(holdSeconds);
            }
            SetCaption(string.Empty);
            if (fader != null) yield return fader.FadeTo(0f, fadeSeconds);
            End();
        }

        // 시작 자리(5층 경비 데스크 앞 = 모든 층의 엘리베이터 앞)로. 시작 자리가 없으면 그 자리에 둔다
        private void MoveToStart()
        {
            var start = run.StartPoint;
            if (player != null && start != null) player.Teleport(start.position, start.rotation);
        }

        private IEnumerator EndShiftRoutine()
        {
            Begin();
            // 정문 밖이면 등 뒤 엘리베이터 문이 닫히길 기다리지 않음 (12/04 사용자: 나와서 시각을 보기까지 너무 김)
            if (HasDoors && player != null && StandsOutside(NearestExit(player.transform.position), player.transform.position)) doors.Close();
            else yield return WaitDoors(false);
            var phone = phoneEnding && player != null ? player.GetComponentInChildren<PhoneHolder>(true) : null;
            if (phone != null && phone.isActiveAndEnabled)
            {
                yield return PhoneEndingRoutine(phone);
                if (fader != null) yield return fader.FadeTo(1f, fadeSeconds);
                yield return new WaitForSeconds(blackSeconds);
            }
            else
            {
                if (fader != null) yield return fader.FadeTo(1f, fadeSeconds);
                SetCaption(endCaption);
                yield return new WaitForSeconds(endSeconds);
            }
            GameRestart.Restart();
        }

        // 정문 밖에서 휴대폰을 두 번 본다: 첫 시각·층 → 넣음 → 둘째 시각·층 → 엘리베이터 도착 소리. 조작은 잠긴 채 (연출용 꺼내기).
        // 건물 창 불빛이 준비돼 있으면 (12/04 사용자): 1층 시각(05:32) → 넣음 → 직접 걸으며 한 걸음마다 밤으로 어두워짐 → 다 어두워진 뒤 뒤돌아 건물을 보면
        // 위층부터 창에 불이 켜짐 → 00:00
        private IEnumerator PhoneEndingRoutine(PhoneHolder phone)
        {
            IsPhoneEnding = true;
            var screen = phone.GetComponentInChildren<PhoneScreen>(true);
            if (phone.IsInHand) phone.Stow();
            var windows = strollEnding ? EndingWindows.Current : null;
            var exit = player != null ? NearestExit(player.transform.position) : null;
            bool outside = exit != null && windows != null && windows.Ready && StandsOutside(exit, player.transform.position);
            yield return new WaitForSeconds(phonePauseSeconds);
            int firstMinutes = run.ClockMinutes;
            ShowPhoneFace(screen, firstMinutes, firstFloor);   // 1층 근무 시각 (05:32, 플레이가 길었으면 그 시각)
            phone.TakeOutForCutscene(centerPhone);
            yield return new WaitForSeconds(phoneLookSeconds);
            phone.Stow();
            if (outside)
            {
                yield return StrollIntoNight(windows, exit);
                yield return windows.LightUp(lightUpSeconds);
                yield return new WaitForSeconds(litSeconds);
                SetStrollFree(false);
            }
            else yield return new WaitForSeconds(phoneAwaySeconds);
            // 둘째: 아까 본 시각이 잠깐 보이다가 눈앞에서 00:00 · 5층으로 바뀐다 (12/04 사용자: 시간 변화가 확 느껴지게)
            ShowPhoneFace(screen, flipSeconds > 0f ? firstMinutes : secondClockMinutes, flipSeconds > 0f ? firstFloor : secondFloor);
            phone.TakeOutForCutscene(centerPhone);
            if (flipSeconds > 0f)
            {
                yield return new WaitForSeconds(flipSeconds);
                ShowPhoneFace(screen, secondClockMinutes, secondFloor);
            }
            yield return new WaitForSeconds(phoneLookSeconds);
            if (!strollChimed) PlayCue(ArrivalCue);   // 자동 보행에서 이미 '띵'이 났으면 다시 울리지 않음
            strollChimed = false;
            yield return new WaitForSeconds(chimeSeconds);
            IsPhoneEnding = false;
        }

        private static void ShowPhoneFace(PhoneScreen screen, int minutes, int floor)
        {
            if (screen == null) return;
            screen.GoHome();   // 홈 화면의 큰 시계·층
            screen.ClockOverride = minutes;
            screen.FloorOverride = floor;
        }

        // 정문 밖을 직접 걷는다 (12/04 사용자: 나가자마자 시간 확인 → 한 걸음 걸을 때마다 어두워짐 → 마지막에 뒤돌았을 때 불이 켜짐).
        // 광장 바닥엔 충돌체가 없어 보이지 않는 바닥·벽을 깔고 정문 밖 경계를 연다. 이동·시점만 풀고 E·일지·휴대폰은 잠긴 채.
        // 어두움은 정문에서 광장 쪽으로 걸은 거리 / Darken Meters를 걸음(PlayerFeel.Stepped)마다 따라간다. 다 어두워지면(자정) 건물 쪽을 볼 때까지 기다림
        private IEnumerator StrollIntoNight(EndingWindows windows, GroundExit exit)
        {
            if (player == null || exit == null) yield break;
            var body = player.transform;
            Vector3 door = exit.transform.position;
            Vector3 outward = Outward(exit);
            OpenPlaza(exit, door, outward, body.position);
            float start = Vector3.Dot(body.position - door, outward);
            windows.BeginDusk();
            StrollDarkness = 0f;
            if (autoStroll)
            {
                yield return AutoStroll(windows, body, door, outward, start);
                yield break;
            }
            float goal = 0f, freeAt = Time.time, darkFor = 0f;
            if (feel == null) feel = player.GetComponent<PlayerFeel>();
            strollSteps = 0;
            stepGoalPending = false;
            if (feel != null) feel.Stepped += OnStrollStep;
            IsStrolling = true;
            SetStrollFree(true);
            try
            {
                while (true)
                {
                    float walked = Vector3.Dot(body.position - door, outward) - start;
                    float target = StrollTarget(walked, darkenMeters, Time.time - freeAt, idleSeconds);
                    // 걸음마다 따라감 (발소리와 같이). 발걸음을 못 세면(흔들림 없음·테스트) 걸은 만큼 바로
                    if (feel == null || strollSteps == 0 || Time.time - lastStepTime > 0.6f || stepGoalPending) goal = Mathf.Max(goal, target);
                    stepGoalPending = false;
                    StrollDarkness = StepToward(StrollDarkness, goal, Time.deltaTime, stepFadeSeconds);
                    windows.Dusk(StrollDarkness);
                    if (StrollDarkness >= 1f)
                    {
                        if (FacesToward(body, door, turnAngle) || darkFor >= turnWaitSeconds) break;
                        darkFor += Time.deltaTime;
                    }
                    yield return null;
                }
            }
            finally
            {
                if (feel != null) feel.Stepped -= OnStrollStep;
                IsStrolling = false;
            }
            if (player != null) player.SetBlocked(this, true);   // 불이 켜지는 동안 멈춰 섬 (시점은 그대로 둘러볼 수 있음)
        }

        // 자동 보행 (12/04 사용자: 휴대폰 보고 바로 걸어가는 게 어색 + 뒤돌아볼 계기가 필요).
        // 조작은 잠긴 채 몸만 옮긴다 (잠긴 채 옮겨지면 PlayerFeel이 그 빠르기로 흔들리고 발소리를 냄).
        // 숨 고르기 → 새벽 광장 쪽으로 걸음 → 등 뒤에서 엘리베이터 '띵' + 한 번에 밤 → 정적 → 정문 쪽으로 돌며 건물을 올려다봄
        private IEnumerator AutoStroll(EndingWindows windows, Transform body, Vector3 door, Vector3 outward, float start)
        {
            var cc = player.GetComponent<CharacterController>();
            IsStrolling = true;
            strollChimed = false;
            try
            {
                windows.Dusk(0f);
                yield return new WaitForSeconds(autoStartDelay);
                Quaternion away = Quaternion.LookRotation(outward, Vector3.up);
                float lead = Mathf.Min(autoChimeLeadMeters, autoWalkMeters * 0.5f);
                while (body != null)
                {
                    float walked = Vector3.Dot(body.position - door, outward) - start;
                    float left = autoWalkMeters - walked;
                    if (left <= 0.02f) break;
                    if (!strollChimed && left <= lead)
                    {
                        // 계기: 걷는 중에 등 뒤 건물에서 엘리베이터 도착 소리, 그 순간 새벽이 한 번에 밤으로 (새소리도 뚝)
                        PlayCue(ArrivalCue);
                        strollChimed = true;
                        StrollDarkness = 1f;
                        windows.Dusk(1f);
                    }
                    float dt = Time.deltaTime;
                    // 소리가 난 뒤엔 남은 거리만큼 느려지며 멈춤 (놀라서 걸음이 멎는 느낌)
                    float speed = strollChimed && lead > 0f ? autoWalkSpeed * Mathf.Clamp(left / lead, 0.3f, 1f) : autoWalkSpeed;
                    body.rotation = Quaternion.RotateTowards(body.rotation, away, autoTurnSpeed * dt);
                    Vector3 step = outward * Mathf.Min(left, speed * dt) + Vector3.down * 2f * dt;
                    if (cc != null && cc.enabled) cc.Move(step); else body.position += new Vector3(step.x, 0f, step.z);
                    yield return null;
                }
                if (!strollChimed)
                {
                    PlayCue(ArrivalCue);
                    strollChimed = true;
                    StrollDarkness = 1f;
                    windows.Dusk(1f);
                }
                yield return new WaitForSeconds(autoTurnDelay);
                float pitch0 = look != null ? look.Pitch : 0f, turned = 0f;
                while (body != null && !FacesToward(body, door, 2f))
                {
                    float dt = Time.deltaTime;
                    Vector3 to = Vector3.ProjectOnPlane(door - body.position, Vector3.up);
                    if (to.sqrMagnitude < 1e-4f) break;
                    body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(to.normalized, Vector3.up), autoTurnSpeed * dt);
                    turned = Mathf.Min(1f, turned + autoTurnSpeed * dt / 180f);
                    if (look != null) look.SetPitch(Mathf.Lerp(pitch0, autoLookPitch, Mathf.SmoothStep(0f, 1f, turned)));
                    yield return null;
                }
                if (look != null) look.SetPitch(autoLookPitch);
            }
            finally
            {
                IsStrolling = false;
            }
        }

        private void OnStrollStep(bool running)
        {
            strollSteps++;
            lastStepTime = Time.time;
            stepGoalPending = true;
        }

        /// <summary>
        /// 엔딩에서 걸은 만큼의 어두움 목표 (0~1): 정문에서 광장 쪽으로 걸은 거리 / darkenMeters. 걸을 수 있게 된 뒤 idleSeconds가 지나면
        /// 그때부터 8초에 걸쳐 저절로 (멈춰 있어도 끝나게, idleSeconds 0이면 안 함). 뒤로 걸어도 밝아지지 않는 것은 부르는 쪽이 큰 값을 남김
        /// </summary>
        public static float StrollTarget(float walkedMeters, float darkenMeters, float secondsFree, float idleSeconds)
        {
            float byWalk = Mathf.Clamp01(walkedMeters / Mathf.Max(0.01f, darkenMeters));
            float byTime = idleSeconds > 0f ? Mathf.Clamp01((secondsFree - idleSeconds) / 8f) : 0f;
            return Mathf.Max(byWalk, byTime);
        }

        /// <summary>어두움을 목표 쪽으로 한 프레임: 걸음마다 seconds쯤에 걸쳐 따라감 (지수, 거의 닿으면 그 값). seconds 0이면 바로</summary>
        public static float StepToward(float current, float goal, float dt, float seconds)
        {
            if (seconds <= 0f || Mathf.Abs(goal - current) < 0.005f) return goal;
            return Mathf.Lerp(current, goal, 1f - Mathf.Exp(-dt * 3f / seconds));
        }

        /// <summary>body가 수평으로 target 쪽을 angle° 안으로 보는지 (뒤돌아 건물을 봤는지)</summary>
        public static bool FacesToward(Transform body, Vector3 target, float angle)
        {
            Vector3 to = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
            Vector3 facing = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (to.sqrMagnitude < 1e-4f || facing.sqrMagnitude < 1e-6f) return false;
            return Vector3.Angle(facing, to) <= angle;
        }

        // 걷는 동안 이동·시점만 푼다 (E·일지·휴대폰은 퇴근 연출 잠금 그대로). 1층 엔딩 보행(EndingWalk)은 퇴근을 시작하며 자기 잠금을 푼다
        private void SetStrollFree(bool free)
        {
            if (player != null) player.SetBlocked(this, !free);
            if (look != null) look.SetBlocked(this, !free);
        }

        // 광장을 걸을 수 있게: 정문 밖 보이지 않는 경계(생성기 Outside_Bounds — 문 앞 포장만 걷게 막음)를 열고,
        // 정문 앞(뒤로는 못 들어가게) ~ Stroll Area까지 보이지 않는 바닥(지금 밟은 높이)과 둘레 벽을 깐다. 정문 문틀에 붙여 층과 함께 없어짐
        private void OpenPlaza(GroundExit exit, Vector3 door, Vector3 outward, Vector3 feet)
        {
            openedBounds.Clear();
            if (exit != null)
            {
                var bounds = exit.transform.Find("Outside_Bounds");
                if (bounds != null)
                    foreach (var c in bounds.GetComponentsInChildren<Collider>()) Open(c);
                Open(exit.FarBoundary);
            }
            float floorTop = feet.y;
            if (Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, out var hit, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                floorTop = hit.point.y;
            if (strollFloor != null) Destroy(strollFloor);
            strollFloor = new GameObject("EndingPlaza (runtime)");
            var t = strollFloor.transform;
            t.SetPositionAndRotation(new Vector3(door.x, floorTop, door.z), Quaternion.LookRotation(outward, Vector3.up));
            if (exit != null) t.SetParent(exit.transform, true);
            float half = Mathf.Max(2f, strollArea.x), depth = Mathf.Max(4f, strollArea.y);
            float back = Mathf.Clamp(Vector3.Dot(feet - door, outward) - 1.4f, 0.6f, 1.2f);   // 선 자리 뒤 (정문 안으로는 못 들어감)
            Wall(t, "Floor", new Vector3(0f, -0.1f, (back + depth) * 0.5f), new Vector3(half * 2f + 1f, 0.2f, depth - back + 1f));
            Wall(t, "Back", new Vector3(0f, 1.5f, back - 0.1f), new Vector3(half * 2f, 3f, 0.2f));
            Wall(t, "Far", new Vector3(0f, 1.5f, depth + 0.1f), new Vector3(half * 2f, 3f, 0.2f));
            Wall(t, "Left", new Vector3(-half - 0.1f, 1.5f, (back + depth) * 0.5f), new Vector3(0.2f, 3f, depth - back));
            Wall(t, "Right", new Vector3(half + 0.1f, 1.5f, (back + depth) * 0.5f), new Vector3(0.2f, 3f, depth - back));
            Physics.SyncTransforms();
        }

        private void Open(Collider c)
        {
            if (c == null || !c.enabled) return;
            c.enabled = false;
            openedBounds.Add(c);
        }

        private static void Wall(Transform parent, string name, Vector3 local, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.AddComponent<BoxCollider>().size = size;
        }

        // 정문 문틀의 바깥(광장 쪽) 수평 방향 (로컬 +Z)
        private static Vector3 Outward(GroundExit exit)
        {
            Vector3 outward = Vector3.ProjectOnPlane(exit.transform.forward, Vector3.up);
            return outward.sqrMagnitude < 1e-6f ? Vector3.forward : outward.normalized;
        }

        /// <summary>
        /// 정문 문틀보다 바깥(광장 쪽)으로 0.5m 넘게 나와 서 있는지. 엔딩 보행은 아케이드 밑(약 2.6m)에서 끝난다.
        /// 엔딩 보행 없이 1층 엘리베이터로 퇴근한 때처럼 건물 안이면 바깥 장면 없이 휴대폰만 두 번 본다 (보이지 않는 벽에 갇히지 않게)
        /// </summary>
        public static bool StandsOutside(GroundExit exit, Vector3 position) =>
            exit != null && Vector3.Dot(position - exit.transform.position, Outward(exit)) > 0.5f;

        // 가장 가까운 정문 (1층에서 켜진 GroundExit 중). 정문 밖 엔딩 보행이 끝난 자리라면 그 문
        private static GroundExit NearestExit(Vector3 position)
        {
            GroundExit best = null;
            float bestDistance = float.MaxValue;
            foreach (var exit in UnityEngine.Object.FindObjectsByType<GroundExit>(FindObjectsInactive.Exclude))
            {
                float d = (exit.transform.position - position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = exit; }
            }
            return best;
        }

        private void OnDestroy()
        {
            foreach (var c in openedBounds) if (c != null) c.enabled = true;
            openedBounds.Clear();
            if (strollFloor != null) Destroy(strollFloor);
        }

        // 이 오브젝트(HUD)의 엘리베이터 소리 묶음을 낸다. 없으면 조용히 넘어감
        private void PlayCue(string cue)
        {
            var emitter = GetComponent<SoundEmitter>();
            if (emitter != null && emitter.Has(cue)) emitter.Play(cue);
        }

        private IEnumerator DescendRoutine()
        {
            Begin();
            var judgment = JudgeNow();   // 누른 순간의 상태로 고정 — 문이 닫히는 동안 켜진 이상현상까지 요구하지 않게
            SafeEvent.Raise(DescendStarted, this);
            // 통과면 검은 화면 없이 닫힌 칸 안에서 운행. 실패(경비석으로 옮김)·판정 오류·문이 없거나 안 닫힘은 밖이 보일 수 있어 예전처럼 어둡게
            bool ride = !fadeBetweenFloors && judgment != null && judgment.Passed && HasDoors;
            SetLookFree(ride);   // 12/02: 내려가는 동안 둘러볼 수 있게 (이동·E·일지·휴대폰은 잠금)
            yield return WaitDoors(false, announce: true);
            if (ride && doors.IsClosed)
            {
                yield return RideRoutine(judgment);
                yield break;
            }
            SetLookFree(false);
            if (fader != null) yield return fader.FadeTo(1f, fadeSeconds);

            var result = ApplyInTheDark(judgment);
            if (result == DescendResult.Failed)
            {
                if (HasDoors) doors.SetOpenImmediate(true);   // 다음 하행을 위해 문은 열어 둠
                yield return WakeUp();
            }
            else
            {
                if (result == DescendResult.Descended)
                {
                    SafeEvent.Raise(Arrived, run.CurrentFloor, this);
                    SetCaption($"{run.CurrentFloor}층");
                    yield return new WaitForSeconds(holdSeconds);
                }
                else
                {
                    Debug.LogError("[Transition] 하행 판정 중 오류 — 층 상태를 확인하세요", this);
                }
                SetCaption(string.Empty);
                if (fader != null) yield return fader.FadeTo(0f, fadeSeconds);
                yield return WaitDoors(true, announce: true);
            }
            End();
        }

        // 덜컹거리며 운행: 출발(덜크덩) → 가운데쯤(문이 닫혀 밖이 안 보임) 판정을 적용해 층을 바꾸고, 다 내려오면 도착(띵) → 문 열림
        private IEnumerator RideRoutine(FloorJudgment judgment)
        {
            SafeEvent.Raise(RideStarted, this);   // 화면이 덜컹하는 순간 (RideEnvelope의 출발 덜컹)
            float half = rideSeconds * 0.5f;
            float t = 0f;
            for (; t < half; t += Time.deltaTime)
            {
                SetShake(rideShake * RideEnvelope(t, rideSeconds));
                yield return null;
            }
            var result = ApplyInTheDark(judgment);
            if (run.IsCleared) SetLookFree(false);   // 1층 도착: 엔딩 걷기가 출구 쪽으로 돌려세우므로 시점을 다시 잠금
            if (result == DescendResult.Failed)
            {
                // 고정한 판정은 통과였는데 적용에서 실패한 경우 (드묾): 이미 경비석으로 옮겨졌으니 어둡게 덮고 깨어나기
                SetShake(0f);
                SetLookFree(false);
                if (fader != null) fader.SetAlpha(1f);
                if (HasDoors) doors.SetOpenImmediate(true);
                yield return WakeUp();
                End();
                yield break;
            }
            for (; t < rideSeconds; t += Time.deltaTime)
            {
                SetShake(rideShake * RideEnvelope(t, rideSeconds));
                yield return null;
            }
            SetShake(0f);
            if (result == DescendResult.Descended) SafeEvent.Raise(Arrived, run.CurrentFloor, this);
            else Debug.LogError("[Transition] 하행 판정 중 오류 — 층 상태를 확인하세요", this);
            yield return WaitDoors(true, announce: true);
            End();
        }

        /// <summary>
        /// 운행 t초째의 덜컹임 세기 (전체 seconds초): 출발할 때 한 번 덜컹 → 내려가는 동안 잔잔히 떨림 → 멈출 때 한 번 덜컹 → 0
        /// </summary>
        public static float RideEnvelope(float t, float seconds)
        {
            if (seconds <= 0f || t < 0f || t > seconds) return 0f;
            float steady = 0.45f * Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((seconds - t) / 0.4f);
            float start = Mathf.Exp(-t * 10f);
            float stop = 0.8f * Mathf.Exp(-(seconds - t) * 10f);
            return Mathf.Clamp(steady + start + stop, 0f, 1.5f);
        }

        // 연출 잠금(Begin) 중 시점만 풀거나 다시 잠근다. 이동·E·일지·휴대폰은 그대로 잠김 (End에서 모두 풂)
        private void SetLookFree(bool free)
        {
            if (look != null) look.SetBlocked(this, !free);
        }

        // 화면 흔들림은 PlayerFeel이 카메라에 더한다 (걷는 흔들림과 같은 곳, 설정의 화면 흔들림을 끄면 안 흔듦)
        private void SetShake(float strength)
        {
            RideShake = strength;
            if (feel == null && player != null) feel = player.GetComponent<PlayerFeel>();
            if (feel != null) feel.Shake = strength;
        }

        // announce: 하행 연출의 문이면 움직이기 시작할 때 알린다 (문 소리). 퇴근 때는 정문 밖에 있을 수 있어 조용히 닫는다
        private IEnumerator WaitDoors(bool open, bool announce = false)
        {
            if (!HasDoors) yield break;

            if (announce && !(open ? doors.IsOpen : doors.IsClosed))
                SafeEvent.Raise(open ? DoorsOpening : DoorsClosing, this);
            float timeout = doors.moveSeconds + 0.5f;
            if (open) doors.Open();
            else doors.Close();

            // 문이 멈춰도 제한 시간이 지나면 연출을 계속한다.
            for (float elapsed = 0f; elapsed < timeout; elapsed += Time.deltaTime)
            {
                if (!HasDoors || (open ? doors.IsOpen : doors.IsClosed)) yield break;
                yield return null;
            }
        }

        // 판정 계산 중 예외가 나면 null — 어두워진 뒤 Apply가 다시 판정하고, 그때도 오류면 거기서 예외를 남긴다 (같은 오류를 두 번 남기지 않게 여기서는 경고만)
        private FloorJudgment JudgeNow()
        {
            try { return run.Judge(); }
            catch (Exception e)
            {
                Debug.LogWarning($"[Transition] 판정 고정 중 오류 — 어두워진 뒤 다시 판정: {e.Message}", this);
                return null;
            }
        }

        // 적용 중 예외가 나면 정상 도착으로 알리지 않고, 화면·문·잠금만 복구한다. 층 상태 복원은 보장하지 않는다.
        private DescendResult ApplyInTheDark(FloorJudgment judgment)
        {
            try
            {
                int attemptBefore = run.Attempt;
                run.Apply(judgment);
                return run.Attempt != attemptBefore ? DescendResult.Failed : DescendResult.Descended;
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                return DescendResult.Error;
            }
        }

        // 개발자 메뉴 F3처럼 엘리베이터 밖에서 실패가 나도 같은 깨어나기 연출
        private void OnFailed(int failedFloor)
        {
            if (IsBusy) return;   // 하행 연출 중의 실패는 DescendRoutine이 처리
            StartCoroutine(WakeFromOutside());
        }

        private IEnumerator WakeFromOutside()
        {
            Begin();
            if (fader != null) fader.SetAlpha(1f);
            yield return WakeUp();
            End();
        }

        // 검은 화면에서 시작해 깜빡이며 밝아지고, 시선이 아래에서 정면으로 올라온다
        private IEnumerator WakeUp()
        {
            SafeEvent.Raise(WakeStarted, this);
            if (look != null) look.SetPitch(wakeStartPitch);
            for (float t = 0f; t < wakeSeconds; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / wakeSeconds);
                if (look != null) look.SetPitch(Mathf.Lerp(wakeStartPitch, 0f, Mathf.SmoothStep(0f, 1f, k)));
                if (fader != null) fader.SetAlpha(BlinkAlpha(k));
                yield return null;
            }
            if (look != null) look.SetPitch(0f);
            if (fader != null) fader.SetAlpha(0f);
        }

        /// <summary>
        /// 깨어나기 진행도(0~1) → 화면 어두움: 조금 밝아짐(1→0.5) → 다시 감음(0.5→1) → 눈 뜸(1→0)
        /// </summary>
        public static float BlinkAlpha(float k)
        {
            k = Mathf.Clamp01(k);
            if (k < 0.3f) return Mathf.Lerp(1f, 0.5f, k / 0.3f);
            if (k < 0.45f) return Mathf.Lerp(0.5f, 1f, (k - 0.3f) / 0.15f);
            return Mathf.Lerp(1f, 0f, (k - 0.45f) / 0.55f);
        }

        private void Begin()
        {
            if (startFade != null)
            {
                StopCoroutine(startFade);   // 게임 시작 페이드와 겹치지 않게
                startFade = null;
            }
            IsBusy = true;
            Lock(true);
        }

        private void End()
        {
            Lock(false);
            IsBusy = false;
        }

        private void SetCaption(string text)
        {
            if (floorCaption != null) floorCaption.text = text;
        }

        private void Lock(bool locked)
        {
            if (control != null)
            {
                control.Lock(this, locked);
                return;
            }
            if (player != null) player.SetBlocked(this, locked);
            if (look != null) look.SetBlocked(this, locked);
            if (interactor != null) interactor.SetBlocked(this, locked);
            if (journal != null) journal.SetBlocked(this, locked);
        }
    }
}
