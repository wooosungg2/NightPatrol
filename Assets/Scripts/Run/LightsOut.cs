using System.Collections;
using System.Collections.Generic;
using NightPatrol.Exterior;
using NightPatrol.Interaction;
using NightPatrol.Journal;
using NightPatrol.Lighting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NightPatrol.Run
{
    /// <summary>
    /// 층 소등 스위치 (12/03 사용자: 시작 화면은 곳곳에 불이 남은 건물이고, 엘리베이터를 타기 전에 불을 끄는 스위치를 하나 둔다).
    /// 엘리베이터 문 옆, 호출 버튼(CallPanel) 반대편 벽에 스위치를 붙인다. 누르면 그 층 조명(송지우님 LightZone)이 먼 곳부터 차례로 꺼지고
    /// 엘리베이터 안에만 불이 남는다. 다시 누르면 꺼 둔 조명을 다시 켠다 (놓친 것이 생각났을 때).
    /// 엘리베이터는 막지 않는다 (12/03 사용자: 엘리베이터 소등 문구 대신 첫 회차 안내가 스위치에 외곽선을 띄워 가르침 — FirstRunGuide가 Pending을 봄).
    /// 일지 규정 맨 아래에 "층을 떠날 때 엘리베이터 옆 스위치로 소등할 것"을 더한다 (3·2층은 점검 사항이 개수로만 보여 규정 줄로).
    /// 층이 다시 시작되면(FloorReset) 조명은 LightZone이 다시 켜고 스위치도 처음으로. 1층 도착(클리어)은 층을 다시 시작하지 않으므로
    /// 꺼 둔 조명을 여기서 되돌리고 스위치를 숨긴다. 점검 판정과는 무관하다.
    /// PatrolSystems에 붙여 두면 소리를 연결할 수 있고, 없으면 게임 씬(층 진행 + 엘리베이터)을 불러올 때 스스로 붙는다 (소리 없음)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LightsOut : MonoBehaviour, IInteractable, IJournalModifier
    {
        [Tooltip("일지 규정 맨 아래에 소등 규정을 더함")]
        [SerializeField] private bool journalRule = true;
        [Tooltip("조명 구역 사이 간격 (초) — 먼 곳부터 차례로 꺼짐")]
        [SerializeField, Min(0f)] private float stepSeconds = 0.2f;
        [Tooltip("다 꺼지는 데 걸리는 최대 시간 (초). 구역이 많으면 간격을 줄임")]
        [SerializeField, Min(0f)] private float maxSeconds = 2.6f;

        [Header("스위치 자리 (엘리베이터 루트 기준, -Z = 홀 쪽)")]
        [Tooltip("호출 버튼(CallPanel)을 못 찾았을 때 쓰는 자리. 찾으면 그 반대편 같은 높이")]
        [SerializeField] private Vector3 fallbackOffset = new Vector3(-0.75f, 1.2f, -0.01f);

        [Header("엘리베이터 안 불 (층을 끈 동안만)")]
        [SerializeField] private Color carLightColor = new Color(1f, 0.93f, 0.82f);
        [SerializeField, Min(0f)] private float carLightIntensity = 1.4f;
        [SerializeField, Min(0.1f)] private float carLightRange = 4f;

        [Header("소리 (비면 조용함)")]
        [Tooltip("스위치를 누를 때 (Assets/Audio/Lights/switch_off_440499)")]
        [SerializeField] private AudioClip switchClip;
        [SerializeField, Range(0f, 1f)] private float switchVolume = 0.8f;
        [Tooltip("구역이 하나 꺼질 때마다 그 자리에서 (Assets/Audio/Lights/breaker_130152) — 먼 곳부터 다가옴")]
        [SerializeField] private AudioClip zoneClip;
        [SerializeField, Range(0f, 1f)] private float zoneVolume = 0.5f;
        [Tooltip("구역 소리가 이 거리(m) 안에서는 원래 크기")]
        [SerializeField, Min(0.1f)] private float zoneFullDistance = 3f;
        [Tooltip("구역 소리가 이 거리(m)부터 안 들림")]
        [SerializeField, Min(0.2f)] private float zoneSilentDistance = 45f;

        /// <summary>스위치 문구 (불이 켜져 있을 때)</summary>
        public const string OffPrompt = "E - 층 전체 소등";
        /// <summary>스위치 문구 (끈 뒤)</summary>
        public const string OnPrompt = "E - 층 전체 불 다시 켜기";
        /// <summary>일지 규정 본문 (앞에 "제N조. "가 붙음)</summary>
        public const string RuleBody = "층을 떠날 때 엘리베이터 옆 스위치로 소등할 것";
        /// <summary>스위치 판이 돌아가는 각도 (복도 벽 스위치와 같음)</summary>
        public const float RockerAngle = 12f;

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private readonly List<LightZone> turnedOff = new List<LightZone>();
        private readonly List<Object> owned = new List<Object>();
        private PatrolRun run;
        private JournalView journal;
        private Transform switchRoot;
        private Transform rocker;
        private Renderer lamp;
        private Material lampOn, lampOff;
        private Light carLight;
        private Coroutine sequence;
        private bool running;
        private bool built;

        /// <summary>씬의 소등 스위치 (없으면 null)</summary>
        public static LightsOut Current { get; private set; }
        /// <summary>이 층 불을 껐는지 (차례로 꺼지는 중도 포함). 층이 다시 시작되면 false</summary>
        public bool IsOut { get; private set; }
        /// <summary>먼 곳부터 차례로 끄는 중인지</summary>
        public bool IsRunning => running;
        /// <summary>벽에 붙인 스위치 (엘리베이터를 못 찾았으면 null)</summary>
        public Transform Switch => switchRoot;
        /// <summary>층을 끈 동안 켜지는 엘리베이터 안 불</summary>
        public Light CarLight => carLight;
        /// <summary>이번에 끈 조명 구역 (다시 켤 때·클리어 때 이것만 되돌림 — 정전 구역 등 원래 꺼져 있던 것은 그대로)</summary>
        public IReadOnlyList<LightZone> TurnedOff => turnedOff;
        /// <summary>구역이 꺼질 때 나는 차단기 소리와 크기 (1층 엔딩에서 창에 불이 다시 켜질 때도 같은 소리)</summary>
        public AudioClip ZoneClip => zoneClip;
        public float ZoneVolume => zoneVolume;
        /// <summary>이 층 불을 아직 안 껐는지 (스위치가 있고, 클리어 전이고, 아직 안 껐음). 엘리베이터는 막지 않음</summary>
        public bool NotOutYet =>
            isActiveAndEnabled && switchRoot != null && switchRoot.gameObject.activeInHierarchy &&
            run != null && !run.IsCleared && !IsOut;
        /// <summary>씬의 소등 스위치가 아직 안 꺼졌는지 (첫 회차 안내가 봄)</summary>
        public static bool Pending => Current != null && Current.NotOutYet;

        /// <summary>일지 규정 한 줄 (number = 조 번호)</summary>
        public static string RuleText(int number) => $"제{number}조. {RuleBody}";

        public string Prompt =>
            switchRoot == null || !switchRoot.gameObject.activeInHierarchy || run == null || run.IsCleared ? string.Empty
            : IsOut ? OnPrompt : OffPrompt;

        public void Interact(PlayerInteractor who) => Toggle();

        private void OnEnable()
        {
            Current = this;
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            if (run != null)
            {
                run.FloorReset += OnFloorReset;
                run.Cleared += OnCleared;
            }
            journal = FindAnyObjectByType<JournalView>(FindObjectsInactive.Include);
            if (journal != null) journal.AddModifier(this);
            if (switchRoot != null) switchRoot.gameObject.SetActive(run == null || !run.IsCleared);
        }

        private void OnDisable()
        {
            StopSequence();
            if (run != null)
            {
                run.FloorReset -= OnFloorReset;
                run.Cleared -= OnCleared;
            }
            if (journal != null) journal.RemoveModifier(this);
            journal = null;
            if (Current == this) Current = null;
            if (switchRoot != null) switchRoot.gameObject.SetActive(false);
            if (carLight != null) carLight.enabled = false;
        }

        private void Start()
        {
            EnsureBuilt();
            Sync();
            if (journal != null) journal.Refresh();   // 스위치를 붙였으니 규정 줄을 다시 적음
        }

        private void OnDestroy()
        {
            foreach (var o in owned) if (o != null) Destroy(o);
            owned.Clear();
        }

        /// <summary>켜져 있으면 끄고, 꺼 있으면 다시 켠다 (E)</summary>
        public void Toggle()
        {
            if (IsOut) TurnOn();
            else TurnOut();
        }

        /// <summary>이 층 조명을 먼 곳부터 차례로 끈다. 엘리베이터 안 불은 켬</summary>
        public void TurnOut()
        {
            EnsureBuilt();
            if (IsOut || switchRoot == null || (run != null && run.IsCleared)) return;
            IsOut = true;
            var order = FarToNear(LightZone.All, switchRoot.position);
            order.RemoveAll(z => z == null || !z.IsOn);
            PlayAt(switchClip, switchRoot.position, switchVolume, 1f, 8f);
            Sync();
            if (isActiveAndEnabled)
            {
                running = true;
                var routine = StartCoroutine(TurnOutRoutine(order));
                sequence = running ? routine : null;   // 구역이 하나뿐이면 기다림 없이 이미 끝남
            }
            else foreach (var zone in order) TurnOff(zone, false);
        }

        /// <summary>꺼 둔 조명을 다시 켠다 (끄는 중이면 멈추고)</summary>
        public void TurnOn()
        {
            if (!IsOut) return;
            Restore();
            if (switchRoot != null) PlayAt(switchClip, switchRoot.position, switchVolume, 1f, 8f);
            Sync();
        }

        private IEnumerator TurnOutRoutine(List<LightZone> order)
        {
            float step = StepSeconds(order.Count, stepSeconds, maxSeconds);
            for (int i = 0; i < order.Count; i++)
            {
                TurnOff(order[i], true);
                if (i < order.Count - 1 && step > 0f) yield return new WaitForSeconds(step);
            }
            running = false;
            sequence = null;
        }

        private void TurnOff(LightZone zone, bool withSound)
        {
            if (zone == null || !zone.IsOn) return;
            zone.SetOn(false);
            turnedOff.Add(zone);
            if (withSound) PlayAt(zoneClip, ZoneCenter(zone), zoneVolume, zoneFullDistance, zoneSilentDistance, Random.Range(0.92f, 1.08f));
        }

        /// <summary>
        /// 구역 사이 간격(초): 기본 step, 구역이 많아 다 꺼지는 데 max초를 넘으면 줄인다 (구역 하나면 0 — 기다릴 것 없음)
        /// </summary>
        public static float StepSeconds(int zones, float step, float max)
        {
            if (zones <= 1) return 0f;
            step = Mathf.Max(0f, step);
            return max > 0f ? Mathf.Min(step, max / (zones - 1)) : step;
        }

        /// <summary>조명 구역을 from에서 먼 것부터 (수평 거리) 늘어놓는다</summary>
        public static List<LightZone> FarToNear(IEnumerable<LightZone> zones, Vector3 from)
        {
            var list = new List<LightZone>();
            if (zones != null)
                foreach (var zone in zones)
                    if (zone != null) list.Add(zone);
            var distance = new Dictionary<LightZone, float>();
            foreach (var zone in list)
            {
                var d = ZoneCenter(zone) - from;
                d.y = 0f;
                distance[zone] = d.sqrMagnitude;
            }
            list.Sort((a, b) => distance[b].CompareTo(distance[a]));
            return list;
        }

        /// <summary>조명 구역의 가운데: 그 아래 등(Light)들의 가운데, 없으면 렌더러를 감싼 상자 가운데, 그것도 없으면 오브젝트 자리</summary>
        public static Vector3 ZoneCenter(LightZone zone)
        {
            if (zone == null) return Vector3.zero;
            var lights = zone.GetComponentsInChildren<Light>(true);
            if (lights.Length > 0)
            {
                var sum = Vector3.zero;
                foreach (var l in lights) sum += l.transform.position;
                return sum / lights.Length;
            }
            var renderers = zone.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                return bounds.center;
            }
            return zone.transform.position;
        }

        // 꺼 둔 것만 다시 켬 (정전 구역·복도 스위치로 원래 꺼 둔 것은 그대로)
        private void Restore()
        {
            StopSequence();
            foreach (var zone in turnedOff)
                if (zone != null) zone.SetOn(true);
            turnedOff.Clear();
            IsOut = false;
        }

        private void StopSequence()
        {
            if (sequence != null) StopCoroutine(sequence);
            sequence = null;
            running = false;
        }

        // 층이 다시 시작됨: 조명은 LightZone이 스스로 다시 켬 (startsOn) — 여기서는 기록만 비우고 스위치를 처음으로
        private void OnFloorReset(int floor)
        {
            StopSequence();
            turnedOff.Clear();
            IsOut = false;
            if (switchRoot != null) switchRoot.gameObject.SetActive(true);
            Sync();
        }

        // 1층 도착(엔딩): 층을 다시 시작하지 않으므로 2층에서 끈 조명을 여기서 되돌리고 스위치는 숨김
        private void OnCleared()
        {
            Restore();
            if (switchRoot != null) switchRoot.gameObject.SetActive(false);
            Sync();
        }

        // 스위치 판 기울기·표시등·엘리베이터 안 불을 지금 상태에 맞춤
        private void Sync()
        {
            if (rocker != null) rocker.localRotation = Quaternion.Euler(IsOut ? RockerAngle : -RockerAngle, 0f, 0f);
            if (lamp != null) lamp.sharedMaterial = IsOut ? lampOn : lampOff;
            if (carLight != null) carLight.enabled = IsOut && isActiveAndEnabled;
        }

        /// <summary>엘리베이터를 찾아 문 옆에 스위치를, 칸 안에 불을 붙인다 (한 번만). 엘리베이터가 없으면 아무것도 안 붙임</summary>
        public void EnsureBuilt()
        {
            if (built) return;
            built = true;
            var elevator = FindAnyObjectByType<Elevator>();
            if (elevator == null)
            {
                Debug.LogWarning("[LightsOut] 엘리베이터를 못 찾아 소등 스위치 없이 진행", this);
                return;
            }
            var car = elevator.transform.parent != null ? elevator.transform.parent : elevator.transform;
            var call = car.Find("CallPanel");
            var local = SwitchSpot(call != null ? call.localPosition : (Vector3?)null, fallbackOffset);

            switchRoot = new GameObject("LightsOutSwitch").transform;
            switchRoot.SetParent(transform, false);
            switchRoot.SetPositionAndRotation(car.TransformPoint(local), car.rotation * Quaternion.LookRotation(Vector3.back));   // 앞(+Z) = 홀 쪽

            var plate = Own(FacadeKit.Solid("LightsOut_Plate (runtime)", new Color(0.93f, 0.93f, 0.9f)));
            var key = Own(FacadeKit.Solid("LightsOut_Key (runtime)", new Color(0.85f, 0.84f, 0.8f)));
            lampOff = Own(FacadeKit.Solid("LightsOut_LampOff (runtime)", new Color(0.18f, 0.08f, 0.04f)));
            lampOn = Own(FacadeKit.Solid("LightsOut_LampOn (runtime)", new Color(1f, 0.45f, 0.12f)));
            if (lampOn != null)
            {
                lampOn.EnableKeyword("_EMISSION");
                if (lampOn.HasProperty(EmissionColor)) lampOn.SetColor(EmissionColor, new Color(1f, 0.42f, 0.1f) * 2.2f);
                lampOn.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            // 복도 벽 스위치보다 조금 큰 판 + 판 + 위에 작은 표시등 (꺼진 동안 주황 — 어둠에서 스위치를 찾게)
            Box(switchRoot, "Plate", new Vector3(0f, 0f, 0.006f), new Vector3(0.1f, 0.16f, 0.012f), plate, true);
            rocker = new GameObject("Rocker").transform;
            rocker.SetParent(switchRoot, false);
            rocker.localPosition = new Vector3(0f, -0.012f, 0.014f);
            Box(rocker, "Key", Vector3.zero, new Vector3(0.046f, 0.08f, 0.01f), key, false);
            lamp = Box(switchRoot, "Lamp", new Vector3(0f, 0.058f, 0.014f), new Vector3(0.014f, 0.014f, 0.006f), lampOff, false);

            var top = car.Find("CarLight");
            var lightAt = top != null ? top.position + Vector3.down * 0.25f : car.TransformPoint(new Vector3(0f, 2.3f, 1.1f));
            carLight = new GameObject("LightsOut_CarLight").AddComponent<Light>();
            carLight.transform.SetParent(transform, false);
            carLight.transform.position = lightAt;
            carLight.type = LightType.Point;
            carLight.color = carLightColor;
            carLight.intensity = carLightIntensity;
            carLight.range = carLightRange;
            carLight.shadows = LightShadows.None;
            carLight.enabled = false;
            switchRoot.gameObject.SetActive(run == null || !run.IsCleared);
        }

        /// <summary>
        /// 스위치 자리 (엘리베이터 루트 기준): 호출 버튼이 있으면 문을 사이에 두고 그 반대편(X 반대) 같은 높이, 벽면에서 홀 쪽으로 조금.
        /// 없으면 fallback
        /// </summary>
        public static Vector3 SwitchSpot(Vector3? callPanel, Vector3 fallback)
        {
            if (!callPanel.HasValue) return fallback;
            var c = callPanel.Value;
            return new Vector3(-c.x, c.y, c.z + 0.006f);
        }

        private Renderer Box(Transform parent, string name, Vector3 local, Vector3 size, Material material, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = FacadeKit.Cube;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (collider) go.AddComponent<BoxCollider>();   // 단위 상자 = 크기 그대로 (E 조준용)
            return r;
        }

        private Material Own(Material m)
        {
            if (m != null) owned.Add(m);
            return m;
        }

        // 한 번 나는 3D 소리 (거리에 따라 줄어듦, 끝나면 지움). 메뉴 일시정지·전체 소리 크기를 따름
        private void PlayAt(AudioClip clip, Vector3 at, float volume, float fullDistance, float silentDistance, float pitch = 1f)
        {
            if (clip == null || volume <= 0f) return;
            var go = new GameObject("LightsOut_Sound");
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = fullDistance;
            source.maxDistance = Mathf.Max(fullDistance + 0.1f, silentDistance);
            source.dopplerLevel = 0f;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume);
            Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
        }

        /// <summary>일지 수정자: 규정 맨 아래에 소등 규정 (스위치가 붙은 층에서만, 클리어 뒤에는 없음)</summary>
        public void ModifyJournal(JournalPage page)
        {
            if (!journalRule || page == null || page.Cleared || switchRoot == null) return;
            page.Rules.Add(RuleText(page.Rules.Count + 1));
        }

        // 도메인 리로드를 꺼도 지난 Play의 스위치가 남지 않게
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Current = null;

        // 게임 씬(층 진행 + 엘리베이터)을 불러오면 붙인다 (씬·프리팹에 이미 있으면 그대로)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindAnyObjectByType<LightsOut>(FindObjectsInactive.Include) != null) return;
            if (FindAnyObjectByType<PatrolRun>() == null || FindAnyObjectByType<Elevator>() == null) return;
            var go = new GameObject("LightsOut (runtime)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LightsOut>();
        }
    }
}
