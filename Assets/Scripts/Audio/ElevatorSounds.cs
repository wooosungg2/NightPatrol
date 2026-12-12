using NightPatrol.Run;
using UnityEngine;

namespace NightPatrol.Audio
{
    /// <summary>
    /// 엘리베이터 소리. 층 이동 연출(FloorTransition)의 순간마다 같은 오브젝트의 SoundEmitter에서 이름이 정해진 소리 묶음을 낸다.
    /// 한 번 내려갈 때 순서: "문 닫힘" → (다 닫혀 칸이 출발하면) "하행" 덜크덩 → "도착" 띵 → "문 열림".
    /// 소리 파일과 음량은 그 SoundEmitter에서 바꾼다. Player 프리팹의 HUD에 붙는다 (화면 캔버스라 SoundEmitter는 Play 2D)
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SoundEmitter))]
    public sealed class ElevatorSounds : MonoBehaviour
    {
        /// <summary>하행 연출에서 문이 닫히기 시작할 때. 퇴근 때 멀리서 닫히는 문은 조용함</summary>
        public const string DoorCloseCue = "문 닫힘";
        /// <summary>문이 다 닫혀 칸이 출발할 때 (덜크덩). 도착하면 줄여 끈다</summary>
        public const string RideCue = "하행";
        /// <summary>도착했을 때 (띵). 1층 엔딩에서도 같은 소리 (Chime)</summary>
        public const string ArrivalCue = "도착";
        /// <summary>도착한 뒤 문이 열리기 시작할 때</summary>
        public const string DoorOpenCue = "문 열림";
        /// <summary>도착할 때 아직 나는 출발 소리를 줄여 끄는 시간(초) — 파일이 운행보다 길어도 띵과 겹치지 않게</summary>
        public const float ArrivalFadeSeconds = 0.35f;

        private SoundEmitter emitter;
        private FloorTransition transition;

        private void Awake()
        {
            emitter = GetComponent<SoundEmitter>();
            transition = GetComponent<FloorTransition>();
            if (transition == null) transition = FindAnyObjectByType<FloorTransition>();
        }

        private void OnEnable()
        {
            if (transition == null) return;
            transition.DoorsClosing += OnDoorsClosing;
            transition.RideStarted += OnRideStarted;
            transition.Arrived += OnArrived;
            transition.DoorsOpening += OnDoorsOpening;
        }

        private void OnDisable()
        {
            if (transition == null) return;
            transition.DoorsClosing -= OnDoorsClosing;
            transition.RideStarted -= OnRideStarted;
            transition.Arrived -= OnArrived;
            transition.DoorsOpening -= OnDoorsOpening;
        }

        /// <summary>도착 소리(띵)만 낸다 (1층 엔딩에서 FloorTransition이 부름)</summary>
        public void Chime() => emitter.Play(ArrivalCue);

        private void OnDoorsClosing() => emitter.Play(DoorCloseCue);
        private void OnRideStarted() => emitter.Play(RideCue);
        private void OnDoorsOpening() => emitter.Play(DoorOpenCue);

        private void OnArrived(int floor)
        {
            emitter.FadeOut(RideCue, ArrivalFadeSeconds);
            emitter.Play(ArrivalCue);
        }
    }
}
