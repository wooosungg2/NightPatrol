using System.Collections.Generic;
using NightPatrol.Anomalies;
using NightPatrol.Journal;
using NightPatrol.Menu;
using NightPatrol.Run;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace NightPatrol.Demo
{
    /// <summary>
    /// 시연 빌드의 층별 고정 시나리오 (.ai/시연-시나리오.md). 층이 시작되면 AnomalyManager가 무작위로 켠 이상현상을 끄고(ClearAnomalies)
    /// 이 층에 정해 둔 것만 켠다(Activate). 점검 사항도 정해 둔 줄·대상으로 (FloorTasks.Plan). AnomalyManager는 고치지 않는다.
    /// 시스템이 켠 이상현상은 층이 다시 시작되면(ResetAfterFloorReset) 또는 1층에 도착하면(Deactivate) 시스템이 되돌린다.
    /// 비상 키: F4 지금 층 처음부터, PgDn 판정 없이 다음 층 — 둘 다 화면이 어두운 동안 엘리베이터 앞으로 옮긴다 (FloorTransition.Skip).
    /// 강의실 확인(roomChecks): 그 층 일지 맨 위에 "427호 강의실 확인"을 더 적고, 그 방 이상현상이 찍히면 중간선 (일지 수정자, 점검 판정은 그대로 —
    /// 안 찍고 내려가면 원래대로 "안 찍음"으로 실패). 강의실 꾸밈은 이번 판에 이미 보여 준 종류를 피한다 (4층·2층이 같은 꾸밈이 안 되게).
    /// 시연 모드(DemoBuild.IsOn)면 게임 씬을 불러올 때 스스로 붙는다. 씬에 직접 붙이면 층별 표를 Inspector에서 바꿀 수 있다
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DemoScenario : MonoBehaviour, ITaskPlan, IJournalModifier
    {
        [Tooltip("층별 시나리오: 켤 이상현상 이름(찍는 순서)과 점검 사항(표 줄 번호 + 대상). 표에 없는 층은 평소처럼 무작위")]
        [SerializeField] private DemoFloor[] floors = DemoPlan.Default();
        [Tooltip("비상 키 F4(지금 층 처음부터)·PgDn(다음 층)")]
        [SerializeField] private bool emergencyKeys = true;

        /// <summary>강의실 꾸밈을 다시 뽑는 최대 횟수 (이미 보여 준 종류일 때)</summary>
        public const int DecorationRetries = 8;

        private readonly List<Anomaly> active = new List<Anomaly>();
        private readonly HashSet<string> shownDecorations = new HashSet<string>(System.StringComparer.Ordinal);
        private PatrolRun run;
        private FloorTasks tasks;
        private JournalView journal;
        private FloorTransition transition;
        private PauseMenu menu;

        /// <summary>층별 시나리오</summary>
        public IReadOnlyList<DemoFloor> Floors => floors;
        /// <summary>이번 층에 이 시나리오가 켠 이상현상 (찍혀서 꺼진 것도 층이 끝날 때까지 남음)</summary>
        public IReadOnlyList<Anomaly> Active => active;

        private void Awake()
        {
            foreach (var problem in DemoPlan.Problems(floors)) Debug.LogWarning("[Demo] 시나리오 표: " + problem, this);
        }

        private void OnEnable()
        {
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            if (run != null)
            {
                run.FloorReset += OnFloorReset;
                run.AfterFloorStarted += Apply;
                run.Cleared += OnCleared;
            }
            tasks = FindAnyObjectByType<FloorTasks>();
            if (tasks != null) tasks.Plan = this;
            journal = FindAnyObjectByType<JournalView>(FindObjectsInactive.Include);
            if (journal != null) journal.AddModifier(this);
        }

        private void OnDisable()
        {
            if (run != null)
            {
                run.FloorReset -= OnFloorReset;
                run.AfterFloorStarted -= Apply;
                run.Cleared -= OnCleared;
            }
            if (tasks != null && ReferenceEquals(tasks.Plan, this)) tasks.Plan = null;
            if (journal != null) journal.RemoveModifier(this);
            run = null;
            tasks = null;
            journal = null;
        }

        private void Start()
        {
            transition = FindAnyObjectByType<FloorTransition>();
            menu = FindAnyObjectByType<PauseMenu>();
        }

        /// <summary>
        /// 이 층의 시나리오를 적용한다 (PatrolRun.AfterFloorStarted). 무작위로 켜진 이상현상을 끄고 정해 둔 것만 켠다.
        /// 표에 없는 층은 건드리지 않는다 (평소처럼 무작위)
        /// </summary>
        public void Apply(int floor)
        {
            var plan = DemoPlan.Find(floors, floor);
            if (plan == null) return;
            var manager = FindAnyObjectByType<AnomalyManager>();
            if (manager != null) manager.ClearAnomalies();
            Release(resetForFloor: true);

            var byName = AnomaliesByName();
            var names = new List<string>();
            foreach (var name in plan.anomalies ?? System.Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!byName.TryGetValue(name, out var anomaly))
                {
                    Debug.LogWarning($"[Demo] {floor}층: 이상현상 '{name}'을(를) 씬에서 못 찾음 (이름 확인, 꺼진 오브젝트는 못 켬)", this);
                    continue;
                }
                if (!anomaly.IsActive) anomaly.Activate();
                if (anomaly is ClassroomAnomalyController classroom) AvoidShownDecoration(classroom);
                if (!anomaly.IsActive)
                {
                    Debug.LogWarning($"[Demo] {floor}층: '{name}'이(가) 켜지지 않음", anomaly);
                    continue;
                }
                active.Add(anomaly);
                names.Add(name);
            }
            Debug.Log($"[Demo] {floor}층 시나리오: 이상현상 {names.Count}개" + (names.Count > 0 ? $" ({string.Join(", ", names)})" : ""), this);
        }

        // 강의실 꾸밈(7종 중 무작위)이 이번 판에 이미 보여 준 종류면 다시 뽑는다 — 4층 427호와 2층 204호가 같은 꾸밈이면 2층의 놀람이 줄어서.
        // 유연주님 ClassroomAnomalyController는 그대로 (끄고 다시 켜면 새로 뽑음). 다 보여 줬거나 횟수를 넘기면 그대로 둔다
        private void AvoidShownDecoration(ClassroomAnomalyController classroom)
        {
            for (int i = 0; i < DecorationRetries && classroom.IsActive && WasShown(classroom); i++)
            {
                classroom.Deactivate();
                classroom.Activate();
            }
            if (classroom.IsActive && classroom.ActiveClassroomAnomaly != null)
                shownDecorations.Add(DemoPlan.DecorationKind(classroom.ActiveClassroomAnomaly.name));
        }

        private bool WasShown(ClassroomAnomalyController classroom) =>
            classroom.ActiveClassroomAnomaly != null && shownDecorations.Contains(DemoPlan.DecorationKind(classroom.ActiveClassroomAnomaly.name));

        /// <summary>
        /// 일지 수정자: 이 층의 강의실 확인을 점검 사항 맨 위에 적고, 그 방 이상현상이 이번 층에 찍혔으면 해결로 표시한다.
        /// 그 방 이상현상이 켜지지 않았으면 적지 않는다 (확인할 것이 없음)
        /// </summary>
        public void ModifyJournal(JournalPage page)
        {
            if (page == null || page.Cleared || run == null) return;
            var plan = DemoPlan.Find(floors, run.CurrentFloor);
            if (plan?.roomChecks == null) return;
            int at = 0;
            foreach (var room in plan.roomChecks)
            {
                var anomaly = ActiveNamed(room);
                if (anomaly == null) continue;
                string label = DemoPlan.RoomCheckText(room, run.CurrentFloor, tasks != null ? tasks.Table : null);
                page.Tasks.Insert(Mathf.Min(at++, page.Tasks.Count), label);
                if (run.Photos.IsCaptured(anomaly)) page.Solved.Add(label);
            }
        }

        private Anomaly ActiveNamed(string name)
        {
            foreach (var anomaly in active)
                if (anomaly != null && anomaly.name == name) return anomaly;
            return null;
        }

        /// <summary>FloorTasks.Plan: 이 층에 정해 둔 점검 사항. 표에 없는 층은 false (무작위)</summary>
        public bool TryGetTasks(int floor, int attempt, List<PlannedTask> result)
        {
            var plan = DemoPlan.Find(floors, floor);
            if (plan == null) return false;
            foreach (var task in plan.tasks ?? System.Array.Empty<DemoTask>())
                if (task != null) result.Add(new PlannedTask(task.row, task.target));
            return true;
        }

        private void OnFloorReset(int floor) => Release(resetForFloor: true);

        // 1층 도착(클리어)에는 FloorReset이 오지 않는다 — 2층에서 비상 키로 넘겼으면 남은 이상현상이 엔딩에 보이지 않게
        private void OnCleared() => Release(resetForFloor: false);

        // 이 시나리오가 켠 것만 되돌린다. 층이 다시 시작될 때는 AnomalyManager와 같은 ResetAfterFloorReset
        private void Release(bool resetForFloor)
        {
            foreach (var anomaly in active)
            {
                if (anomaly == null) continue;
                try
                {
                    if (resetForFloor) anomaly.ResetAfterFloorReset();
                    else if (anomaly.IsActive) anomaly.Deactivate();
                }
                catch (System.Exception e)
                {
                    Debug.LogException(e, anomaly);
                }
            }
            active.Clear();
        }

        // 켜진 오브젝트의 이상현상만 (AnomalyManager 후보와 같은 조건). 같은 이름이면 먼저 찾은 것
        private static Dictionary<string, Anomaly> AnomaliesByName()
        {
            var result = new Dictionary<string, Anomaly>(System.StringComparer.Ordinal);
            foreach (var anomaly in FindObjectsByType<Anomaly>(FindObjectsInactive.Exclude))
                if (anomaly != null && anomaly.isActiveAndEnabled && !result.ContainsKey(anomaly.name))
                    result.Add(anomaly.name, anomaly);
            return result;
        }

        private void Update()
        {
            if (!emergencyKeys || transition == null || run == null || run.IsCleared) return;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if ((menu != null && menu.IsOpen) || transition.IsBusy || Time.timeScale == 0f) return;
            if (keyboard.f4Key.wasPressedThisFrame)
            {
                Debug.Log("[Demo] 비상 키 F4: 지금 층 처음부터", this);
                transition.Skip(false);
            }
            else if (keyboard.pageDownKey.wasPressedThisFrame)
            {
                Debug.Log("[Demo] 비상 키 PgDn: 다음 층으로", this);
                transition.Skip(true);
            }
        }

        // 시연 모드면 게임 씬(PatrolRun이 있는 씬)을 불러올 때 붙인다. 시작 화면 씬에는 붙지 않는다.
        // 씬이 불러와진 직후(Awake·OnEnable 뒤, Start 전)라 첫 층(5층) 점검 사항부터 시나리오대로 나온다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => SceneManager.sceneLoaded -= OnSceneLoaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!DemoBuild.IsOn || FindAnyObjectByType<DemoScenario>() != null) return;
            if (FindAnyObjectByType<PatrolRun>() == null) return;
            var go = new GameObject("DemoScenario (시연 빌드)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<DemoScenario>();
            Debug.Log("[Demo] 시연 모드: 층마다 정해 둔 이상현상·점검 사항, 비상 키 F4·PgDn", go);
        }
    }
}
