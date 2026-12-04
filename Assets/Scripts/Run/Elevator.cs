using NightPatrol.Interaction;
using NightPatrol.Player;
using UnityEngine;

namespace NightPatrol.Run
{
    /// <summary>
    /// 엘리베이터 버튼. E를 길게 누르면(실수로 한 번 눌러 실패하지 않게) 층 이동 연출(FloorTransition)이 있으면 연출과 함께,
    /// 없으면 바로 하행 판정. 1층 도착(클리어) 뒤에는 퇴근 (근무 종료 → 처음으로).
    /// 내려가기는 엘리베이터 칸 안에 들어와 있을 때만 (12/02: 층 이동에 검은 화면이 없어져서, 문간에 서서 누르면 칸 밖에 선 채 문이 닫힘).
    /// 칸 바닥은 같은 엘리베이터 오브젝트(버튼 판의 부모) 아래 "Floor". 못 찾으면 어디서나 눌림
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Elevator : MonoBehaviour, IHoldInteractable
    {
        [Tooltip("비어 있으면 씬에서 찾는다")]
        [SerializeField] private PatrolRun run;
        [Tooltip("비어 있으면 씬에서 찾는다. 없으면 연출 없이 바로 하행")]
        [SerializeField] private FloorTransition transition;
        [Tooltip("E를 누르고 있어야 하는 시간(초). 0이면 한 번 누르면 바로")]
        [SerializeField, Min(0f)] private float holdSeconds = 0.7f;
        [Tooltip("내려가기는 엘리베이터 칸 안에서만 (칸 바닥 = 부모 아래 Floor)")]
        [SerializeField] private bool requireInside = true;
        [Tooltip("칸 바닥 가장자리에서 이만큼(m) 안쪽에 서 있어야 안으로 침 (문간에 걸쳐 서 있지 않게)")]
        [SerializeField, Min(0f)] private float insideMargin = 0.3f;
        private Renderer carFloor;

        /// <summary>칸 밖에서 볼 때 문구 (키 없이)</summary>
        public const string OutsidePrompt = "엘리베이터 안으로 들어가기";

        // 조준하는 동안 매 프레임 읽히므로 글을 합치지 않고 고정 글을 돌려준다
        public string Prompt
        {
            get
            {
                if (run == null || (transition != null && transition.IsBusy)) return string.Empty;
                if (run.IsCleared) return holdSeconds > 0f ? "E 길게 - 퇴근하기" : "E - 퇴근하기";
                if (PlayerOutside()) return OutsidePrompt;
                return holdSeconds > 0f ? "E 길게 - 아래층으로" : "E - 아래층으로";
            }
        }

        public float HoldSeconds => holdSeconds;

        private void Awake()
        {
            if (run == null) run = UnityEngine.Object.FindAnyObjectByType<PatrolRun>();
            if (transition == null) transition = UnityEngine.Object.FindAnyObjectByType<FloorTransition>();
            var floor = transform.parent != null ? transform.parent.Find("Floor") : null;
            carFloor = floor != null ? floor.GetComponent<Renderer>() : null;
        }

        /// <summary>위치가 칸 바닥(월드 바운드) 안쪽 margin(m) 안인지 (높이는 안 봄)</summary>
        public static bool IsInsideCar(Bounds floor, Vector3 position, float margin) =>
            position.x > floor.min.x + margin && position.x < floor.max.x - margin &&
            position.z > floor.min.z + margin && position.z < floor.max.z - margin;

        // 칸 밖에 서 있는지. 칸 바닥을 못 찾았거나 플레이어가 없으면 밖이 아님 (예전처럼 어디서나)
        private bool PlayerOutside()
        {
            if (!requireInside || carFloor == null || PlayerControl.Current == null) return false;
            return !IsInsideCar(carFloor.bounds, PlayerControl.Current.transform.position, insideMargin);
        }

        /// <summary>하행, 1층 도착 뒤에는 퇴근 (길게 누르기가 끝났을 때 PlayerInteractor가 부름)</summary>
        public void Interact(PlayerInteractor who)
        {
            if (run == null) return;
            // 연출 컴포넌트가 꺼져 있으면(오브젝트 비활성 포함) 연출 없이 바로
            bool staged = transition != null && transition.isActiveAndEnabled;
            if (run.IsCleared)
            {
                if (staged) transition.EndShift();
                else GameRestart.Restart();
            }
            else if (PlayerOutside()) return;   // 칸 밖: 안으로 들어오라는 문구만
            else if (staged) transition.Descend();
            else run.TryDescend();
        }
    }
}
