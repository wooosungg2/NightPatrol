using System;
using System.Collections;
using NightPatrol.Audio;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Phone;
using NightPatrol.Player;
using TMPro;
using UnityEngine;

namespace NightPatrol.Run
{
    /// <summary>
    /// 층 이동 연출. 엘리베이터 E → 조작 잠금·판정 고정 → 문 닫힘 → 덜컹거리며 운행 (닫힌 칸 안이라 밖이 안 보이는 동안 판정 적용·층 바꾸기) →
    /// 도착(띵) → 문 열림 → 잠금 해제 (12/02 사용자: 검은 화면·"N층" 대신). 실패, 문이 없거나 안 닫힘, 판정 오류, Fade Between Floors를 켜면
    /// 예전처럼 화면 어두워짐 → (어두운 동안) 적용 → "N층" → 밝아짐. 실패하면 어두운 동안 시작 자리로 옮겨진 뒤 졸다 깨는 연출(기획서 3.3).
    /// 1층 도착(클리어) 뒤 퇴근(1층 자동 보행 끝 EndingWalk, 또는 엘리베이터를 한 번 더 탐): 휴대폰을 두 번 본다 —
    /// "05:42 · 1층" → 넣었다가 → "00:00 · 5층" → 엘리베이터 도착 소리(층 이동 때와 같은 "도착" 소리) → 어두워짐 → 처음으로 (12/03 엔딩).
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
        [Tooltip("퇴근 때 검은 화면 전에 휴대폰을 두 번 본다 (첫 시각·층 → 넣었다가 → 둘째 시각·층 → 도착 소리). 끄면 예전처럼 \"근무 종료\"")]
        [SerializeField] private bool phoneEnding = true;
        [Tooltip("처음 볼 때 시각 (분, 자정부터). 05:42 = 342")]
        [SerializeField, Min(0)] private int firstClockMinutes = 5 * 60 + 42;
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
        private PlayerLook look;
        private PlayerControl control;
        private PlayerInteractor interactor;
        private JournalHolder journal;
        private PatrolRun subscribedRun;
        private Coroutine startFade;
        private PlayerFeel feel;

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
        /// <summary>하행 연출 시작 (예: 문 닫히는 소리, 버튼음)</summary>
        public event Action DescendStarted;
        /// <summary>하행 성공 후 "N층"을 띄우기 직전, 도착한 층 번호 (예: "띵" 소리)</summary>
        public event Action<int> Arrived;
        /// <summary>졸다 깨는 연출 시작 (예: 숨 들이쉬는 소리)</summary>
        public event Action WakeStarted;

        /// <summary>엘리베이터 도착 소리 묶음 이름 (이 오브젝트의 SoundEmitter, 도착 순간에 울림). 엔딩 마지막에도 같은 소리</summary>
        public const string ArrivalCue = "도착";
        /// <summary>엘리베이터 하행 소리 묶음 이름 (하행 시작 순간에 울림, 도착하면 줄여 끔)</summary>
        public const string DescendCue = "하행";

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
        /// 퇴근 (1층 도착 뒤 엘리베이터가 부름): 잠금 → 문 닫힘 → 어두워짐 → "근무 종료" → 처음(5층 1회차)으로.
        /// 엔딩(기획서 1층 마지막 장면)이 정해지기 전의 임시 끝. 클리어 전·연출 중·이 컴포넌트가 꺼져 있으면 무시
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
            if (toNextFloor) SafeEvent.Raise(DescendStarted, this);   // 엘리베이터 소리는 내려갈 때만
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
            yield return WaitDoors(false);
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

        // 정문 밖에서 휴대폰을 두 번 본다: 첫 시각·층 → 넣음 → 둘째 시각·층 → 엘리베이터 도착 소리. 조작은 잠긴 채 (연출용 꺼내기)
        private IEnumerator PhoneEndingRoutine(PhoneHolder phone)
        {
            IsPhoneEnding = true;
            var screen = phone.GetComponentInChildren<PhoneScreen>(true);
            if (phone.IsInHand) phone.Stow();
            yield return new WaitForSeconds(phonePauseSeconds);
            ShowPhoneFace(screen, firstClockMinutes, firstFloor);
            phone.TakeOutForCutscene();
            yield return new WaitForSeconds(phoneLookSeconds);
            phone.Stow();
            yield return new WaitForSeconds(phoneAwaySeconds);
            ShowPhoneFace(screen, secondClockMinutes, secondFloor);
            phone.TakeOutForCutscene();
            yield return new WaitForSeconds(phoneLookSeconds);
            PlayCue(ArrivalCue);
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
            yield return WaitDoors(false);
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
                yield return WaitDoors(true);
            }
            End();
        }

        // 덜컹거리며 운행: 가운데쯤(문이 닫혀 밖이 안 보임) 판정을 적용해 층을 바꾸고, 다 내려오면 도착(띵) → 문 열림
        private IEnumerator RideRoutine(FloorJudgment judgment)
        {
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
            yield return WaitDoors(true);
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

        private IEnumerator WaitDoors(bool open)
        {
            if (!HasDoors) yield break;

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
