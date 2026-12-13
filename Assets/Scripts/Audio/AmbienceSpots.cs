using System;
using System.Collections.Generic;
using NightPatrol.Photo;
using NightPatrol.Run;
using UnityEngine;

namespace NightPatrol.Audio
{
    /// <summary>
    /// 공간 배경음: 창가 빗소리·5층 유리지붕 빗소리·강의실 에어컨 소리를 그 자리에서 계속 낸다 (3D, 반복).
    /// Play가 시작되면 층 생성기(FloorGenerator)가 만든 맵을 읽어 소리 지점을 놓는다. 맵 코드·씬은 바꾸지 않고, 팀원이 붙일 것도 없다.
    /// - 창가 비: 복도 바깥 창(도면의 창문 벽)을 따라 몇 m마다, 강의실 창문(WindowUnit)마다. 강의실 창이 열려 있으면 더 크게
    /// - 발코니 비: 서쪽 발코니(Balcony_Floor) 위. 바깥이라 열린 창만큼 크게
    /// - 유리지붕 비: 유리지붕(Skylight)이 켜진 층(5층)에서만
    /// - 에어컨: 강의실 천장 에어컨(AirCon)마다
    /// 플레이어와 지점 사이를 벽·닫힌 문이 막으면 작고 먹먹하게 들린다 (0.2초마다 확인). 1층 도착(엔딩)에서 천천히 사라진다.
    /// 파일이 빈 종류는 조용하다. 전체 소리 크기와 일시정지는 ESC 메뉴를 따른다 (AudioListener).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbienceSpots : MonoBehaviour
    {
        public enum Kind { WindowRain, SkylightRain, AirCon }

        [Serializable]
        public sealed class Layer
        {
            [Tooltip("계속 반복할 소리 파일. 비어 있으면 이 종류는 조용함")]
            public AudioClip clip;
            [Tooltip("음량 (0~1). ESC 메뉴의 전체 소리 크기와 곱해진다")]
            [Range(0f, 1f)] public float volume = 0.5f;
            [Tooltip("이 거리(m) 안에서는 원래 크기")]
            [Min(0.1f)] public float fullVolumeDistance = 1.5f;
            [Tooltip("이 거리(m)부터 안 들림. 그 사이는 멀수록 작아짐")]
            [Min(0.2f)] public float silentDistance = 12f;
            [Tooltip("가까이 갔을 때 소리가 퍼지는 각도 (0 = 한 점에서, 180 = 넓게 감쌈)")]
            [Range(0f, 360f)] public float spread = 120f;
        }

        /// <summary>막히지 않았을 때 저음 통과 필터 값 (Hz, 거의 안 깎음)</summary>
        public const float OpenCutoff = 22000f;

        [Tooltip("창가 빗소리: 복도 바깥 창, 강의실 창문")]
        [SerializeField] private Layer windowRain = new Layer { volume = 0.5f, fullVolumeDistance = 1.5f, silentDistance = 12f, spread = 120f };
        [Tooltip("유리지붕 빗소리: 유리지붕이 있는 층(5층)만")]
        [SerializeField] private Layer skylightRain = new Layer { volume = 0.6f, fullVolumeDistance = 3f, silentDistance = 18f, spread = 160f };
        [Tooltip("강의실 천장 에어컨 소리")]
        [SerializeField] private Layer airCon = new Layer { volume = 0.5f, fullVolumeDistance = 2f, silentDistance = 10f, spread = 90f };

        [Header("창가")]
        [Tooltip("복도 바깥 창을 따라 이 간격(m)마다 소리 지점 하나 (짧은 창은 가운데 하나)")]
        [SerializeField, Min(1f)] private float windowSpacing = 6f;
        [Tooltip("강의실 창이 열려 있을 때 곱하는 크기")]
        [SerializeField, Min(1f)] private float openWindowBoost = 1.8f;

        [Header("가림 (벽·닫힌 문)")]
        [Tooltip("막혔을 때 크기 배율")]
        [SerializeField, Range(0f, 1f)] private float occludedVolume = 0.35f;
        [Tooltip("막혔을 때 이보다 높은 소리를 깎음 (Hz, 낮을수록 먹먹함)")]
        [SerializeField, Range(200f, 22000f)] private float occludedCutoff = 900f;
        [Tooltip("막혔는지 확인하는 간격 (초)")]
        [SerializeField, Min(0.05f)] private float checkInterval = 0.2f;
        [Tooltip("막힘·트임이 바뀔 때 넘어가는 시간 (초)")]
        [SerializeField, Min(0.01f)] private float occlusionFadeSeconds = 0.25f;

        [Header("시작·엔딩")]
        [Tooltip("씬이 시작될 때 소리를 0에서 키우는 시간 (초). 화면이 검은색에서 밝아지는 동안 — 시작하자마자 크게 났다가 줄지 않게")]
        [SerializeField, Min(0f)] private float startFadeSeconds = 1.5f;
        [Tooltip("1층 도착(엔딩)에서 사라지는 시간 (초)")]
        [SerializeField, Min(0f)] private float endingFadeSeconds = 6f;

        private sealed class Spot
        {
            public Kind Kind;
            public bool Auto;              // 맵에서 찾아 놓은 지점 (Build가 다시 놓음)
            public bool HasAnchor;
            public Transform Anchor;       // 꺼지면 조용 (유리지붕은 아래층에서 꺼짐)
            public Transform IgnoreRoot;   // 이 아래 콜라이더는 가림으로 안 침 (창틀·유리·에어컨 상자)
            public float IgnoreRadius;     // 지점에서 이 거리 안의 콜라이더도 안 침
            public Func<bool> IsOpen;      // 열려 있으면 더 크게 (강의실 창문)
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public bool Blocked;           // 마지막으로 확인한 막힘
            public bool Checked;           // 막힘을 한 번이라도 확인했는지 (첫 확인은 바로 적용)
            public float Occlusion;        // 0 = 트임, 1 = 막힘 (천천히 바뀜)
        }

        private readonly List<Spot> spots = new List<Spot>();
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private Transform spotRoot;
        private PatrolRun run;
        private AudioListener listener;
        private float master = 0f, masterTarget = 1f, masterSpeed = 1f;   // Start에서 0부터 키움
        private float nextCheck;
        private int mask = Physics.DefaultRaycastLayers;

        /// <summary>지점 수</summary>
        public int Count(Kind kind) => CountWhere(kind, s => true);
        /// <summary>지금 층에 있는(꺼지지 않은) 지점 수</summary>
        public int PresentCount(Kind kind) => CountWhere(kind, Present);
        /// <summary>지금 벽·닫힌 문에 막힌 지점 수 (마지막 확인 기준)</summary>
        public int BlockedCount(Kind kind) => CountWhere(kind, s => Present(s) && s.Blocked);

        public AudioClip GetClip(Kind kind) => LayerOf(kind).clip;
        public float GetVolume(Kind kind) => LayerOf(kind).volume;
        public void SetVolume(Kind kind, float volume) => LayerOf(kind).volume = Mathf.Clamp01(volume);

        /// <summary>이 종류의 소리 파일을 바꾼다 (모든 지점이 새 파일로, 지점마다 다른 위치부터). null이면 조용</summary>
        public void SetClip(Kind kind, AudioClip clip)
        {
            LayerOf(kind).clip = clip;
            foreach (var spot in spots)
                if (spot.Kind == kind) Apply(spot);
        }

        /// <summary>천천히 사라짐 (1층 도착 엔딩에서 저절로)</summary>
        public void FadeOut(float seconds)
        {
            masterTarget = 0f;
            masterSpeed = seconds > 0f ? 1f / seconds : float.PositiveInfinity;
        }

        /// <summary>다시 들림 (층이 다시 시작될 때 저절로)</summary>
        public void FadeIn(float seconds = 1f)
        {
            masterTarget = 1f;
            masterSpeed = seconds > 0f ? 1f / seconds : float.PositiveInfinity;
        }

        /// <summary>
        /// 층 생성기가 만든 맵에서 소리 지점을 다시 놓는다 (Play 시작 때 저절로). 손으로 더한 지점(AddSpot)은 그대로 둔다.
        /// 생성기가 없으면(테스트·시작 화면) 놓지 않는다.
        /// </summary>
        public void Build()
        {
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                if (!spots[i].Auto) continue;
                if (spots[i].Source != null) Destroy(spots[i].Source.gameObject);
                spots.RemoveAt(i);
            }

            var generator = FindAnyObjectByType<FloorGenerator>();
            if (generator == null) return;
            var root = generator.transform;

            // 복도 바깥 창: 도면 좌표 = 생성기 기준 (x, z), 창 높이 가운데, 복도 쪽으로 조금 들임
            var layout = FloorLayoutData.GetLayout(generator.floorNumber);
            if (layout != null)
                foreach (var wall in layout.windowWalls)
                {
                    float y = (wall.sill + wall.head) * 0.5f;
                    foreach (var p in WallSpots(wall.a, wall.b, -wall.thick, windowSpacing, 0.6f))
                        AddSpot(Kind.WindowRain, root.TransformPoint(new Vector3(p.x, y, p.y)), null, null, 0.9f, null, true);
                }

            // 강의실 창문: 창 가운데에서 창턱 쪽(안쪽, 창 칸의 -Z)으로 조금
            foreach (var unit in root.GetComponentsInChildren<WindowUnit>(true))
            {
                var window = unit;
                Vector3 at = Center(unit.transform) + unit.transform.TransformDirection(Vector3.back) * 0.4f;
                AddSpot(Kind.WindowRain, at, unit.transform, unit.transform, 0.9f, () => window != null && window.IsOpen, true);
            }

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                // 유리지붕: 지붕 두 쪽의 가운데 (Skylight 아래에 붙는 비·바닥 그림자 연출은 빼고 — 머리 위에서 들리게)
                if (t.name == "Skylight" && t.Find("Roof_L") != null && t.Find("Roof_R") != null)
                    AddSpot(Kind.SkylightRain, (Center(t.Find("Roof_L")) + Center(t.Find("Roof_R"))) * 0.5f, t, t, 1.5f, null, true);
                else if (t.name == "AirCon")
                    AddSpot(Kind.AirCon, t.position + Vector3.down * 0.15f, t, t, 0.6f, null, true);
                // 발코니: 바깥이라 비를 그대로 맞음 → 창가 비를 열린 창만큼 크게 (바닥 가운데, 귀 높이)
                else if (t.name == "Balcony_Floor")
                    AddSpot(Kind.WindowRain, Center(t) + Vector3.up * 1.4f, t, t, 1.2f, () => true, true);
            }
        }

        /// <summary>
        /// 소리 지점 하나를 더한다. anchor가 꺼져 있으면 조용하다. ignoreRoot 아래 콜라이더와 지점에서 ignoreRadius 안의 콜라이더는
        /// 가림으로 치지 않는다 (창틀·유리). isOpen이 true면 열린 창으로 보고 더 크게 낸다.
        /// </summary>
        public void AddSpot(Kind kind, Vector3 position, Transform anchor = null, Transform ignoreRoot = null,
                            float ignoreRadius = 0.6f, Func<bool> isOpen = null) =>
            AddSpot(kind, position, anchor, ignoreRoot, ignoreRadius, isOpen, false);

        private void AddSpot(Kind kind, Vector3 position, Transform anchor, Transform ignoreRoot, float ignoreRadius, Func<bool> isOpen, bool auto)
        {
            if (spotRoot == null)
            {
                // 씬 맨 위에 둔다 — 이 컴포넌트가 플레이어에 붙어 있어도 지점이 따라 움직이지 않게
                spotRoot = new GameObject("AmbienceSpots (runtime)").transform;
                spotRoot.gameObject.SetActive(isActiveAndEnabled);
            }
            var go = new GameObject($"{kind}_{Count(kind)}");
            go.transform.SetParent(spotRoot, false);
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
            source.priority = 200;   // 소리가 많을 때 먼저 빠짐 (발소리·사물 소리가 이김)
            source.volume = 0f;
            var filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = OpenCutoff;
            var spot = new Spot
            {
                Kind = kind, Auto = auto, HasAnchor = anchor != null, Anchor = anchor, IgnoreRoot = ignoreRoot,
                IgnoreRadius = Mathf.Max(0f, ignoreRadius), IsOpen = isOpen, Source = source, Filter = filter,
            };
            spots.Add(spot);
            Apply(spot);
            nextCheck = 0f;   // 새 지점은 바로 막힘을 확인
        }

        /// <summary>a→b 선(도면 x, z)을 따라 spacing(m)마다 지점 (짧으면 가운데 하나), inward 쪽으로 inset(m)만큼 들인다</summary>
        public static List<Vector2> WallSpots(Vector2 a, Vector2 b, Vector2 inward, float spacing, float inset)
        {
            var list = new List<Vector2>();
            int n = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b) / Mathf.Max(0.1f, spacing)));
            Vector2 offset = inward.sqrMagnitude > 1e-6f ? inward.normalized * inset : Vector2.zero;
            for (int i = 0; i < n; i++) list.Add(Vector2.Lerp(a, b, (i + 0.5f) / n) + offset);
            return list;
        }

        /// <summary>막힌 정도(0~1)에 따른 저음 통과 필터 값: 0 = OpenCutoff, 1 = blockedCutoff, 그 사이는 비율로</summary>
        public static float Cutoff(float occlusion, float blockedCutoff) =>
            OpenCutoff * Mathf.Pow(Mathf.Clamp(blockedCutoff, 10f, OpenCutoff) / OpenCutoff, Mathf.Clamp01(occlusion));

        private void Awake()
        {
            int cameraOnly = CameraOnlyLayer.Index;
            if (cameraOnly >= 0) mask &= ~(1 << cameraOnly);   // 휴대폰 카메라로만 보이는 것은 소리를 막지 않음
        }

        private void Start()
        {
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            if (run != null)
            {
                run.Cleared += OnCleared;
                run.FloorStarted += OnFloorStarted;
            }
            // 시작하자마자 원래 크기로 났다가 벽 너머 자리가 뒤늦게 작아지는 일이 없게: 0에서 키우고,
            // 틀기 전에 막힘을 먼저 확인한다 (첫 확인은 페이드 없이 바로)
            master = 0f;
            FadeIn(startFadeSeconds);
            Build();
            CheckNow();
            foreach (var spot in spots)
                if (spot.Source != null) ApplyLevel(spot);
        }

        private void OnEnable()
        {
            if (spotRoot == null) return;
            spotRoot.gameObject.SetActive(true);
            foreach (var spot in spots) Apply(spot);   // 꺼졌던 동안 멈춘 소리를 다시
        }

        private void OnDisable()
        {
            if (spotRoot != null) spotRoot.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (run != null)
            {
                run.Cleared -= OnCleared;
                run.FloorStarted -= OnFloorStarted;
            }
            if (spotRoot != null) Destroy(spotRoot.gameObject);
        }

        private void OnValidate()
        {
            // Play 중에 Inspector에서 크기·거리를 바꾸면 바로 들리게
            if (!Application.isPlaying) return;
            foreach (var spot in spots) Apply(spot);
        }

        private void OnCleared() => FadeOut(endingFadeSeconds);
        private void OnFloorStarted(int floor) => FadeIn();

        private void Update()
        {
            float dt = Time.deltaTime;
            master = Mathf.MoveTowards(master, masterTarget, float.IsInfinity(masterSpeed) ? 1f : dt * masterSpeed);

            if (Time.time >= nextCheck) CheckNow();

            float step = dt / occlusionFadeSeconds;
            foreach (var spot in spots)
            {
                if (spot.Source == null) continue;
                spot.Occlusion = Mathf.MoveTowards(spot.Occlusion, spot.Blocked ? 1f : 0f, step);
                ApplyLevel(spot);
            }
        }

        /// <summary>지금 들릴 만한 지점마다 플레이어와 사이가 막혔는지 확인한다 (Update에서 checkInterval마다)</summary>
        internal void CheckNow()
        {
            nextCheck = Time.time + checkInterval;
            if (listener == null || !listener.isActiveAndEnabled) listener = FindAnyObjectByType<AudioListener>();
            if (listener == null) return;
            Vector3 ear = listener.transform.position;
            var body = listener.GetComponentInParent<CharacterController>();
            Transform self = body != null ? body.transform : listener.transform.root;
            foreach (var spot in spots)
            {
                if (spot.Source == null || !Present(spot) || LayerOf(spot.Kind).clip == null) continue;
                float far = LayerOf(spot.Kind).silentDistance + 1f;
                if ((spot.Source.transform.position - ear).sqrMagnitude > far * far) continue;   // 어차피 안 들림
                bool blocked = Blocked(ear, spot, self);
                if (!spot.Checked)
                {
                    spot.Occlusion = blocked ? 1f : 0f;   // 처음 들릴 때부터 맞는 크기로 (벽 너머가 잠깐 크게 들리지 않게)
                    spot.Checked = true;
                }
                spot.Blocked = blocked;
            }
        }

        private bool Blocked(Vector3 ear, Spot spot, Transform self)
        {
            Vector3 d = spot.Source.transform.position - ear;
            float distance = d.magnitude;
            float length = distance - spot.IgnoreRadius;
            if (length <= 0.01f) return false;
            int n = Physics.RaycastNonAlloc(ear, d / distance, hits, length, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var t = hits[i].collider != null ? hits[i].collider.transform : null;
                if (t == null) continue;
                if (self != null && t.IsChildOf(self)) continue;                          // 플레이어 몸·손에 든 휴대폰·일지
                if (spot.IgnoreRoot != null && t.IsChildOf(spot.IgnoreRoot)) continue;    // 창틀·유리·에어컨 상자
                return true;
            }
            return false;
        }

        private void Apply(Spot spot)
        {
            var source = spot.Source;
            if (source == null) return;
            var layer = LayerOf(spot.Kind);
            source.minDistance = layer.fullVolumeDistance;
            source.maxDistance = Mathf.Max(layer.silentDistance, layer.fullVolumeDistance + 0.1f);
            source.spread = layer.spread;
            if (source.clip != layer.clip)
            {
                source.Stop();
                source.clip = layer.clip;
            }
            if (source.clip != null && !source.isPlaying && source.isActiveAndEnabled)
            {
                source.Play();
                // 같은 파일이 여러 곳에서 같은 순간을 내면 메아리처럼 겹쳐 들리므로 지점마다 다른 위치부터
                source.time = UnityEngine.Random.Range(0f, source.clip.length * 0.9f);
            }
            ApplyLevel(spot);
        }

        private void ApplyLevel(Spot spot)
        {
            var layer = LayerOf(spot.Kind);
            float open = spot.IsOpen != null && IsOpen(spot) ? openWindowBoost : 1f;
            float level = layer.volume * master * open * Mathf.Lerp(1f, occludedVolume, spot.Occlusion);
            spot.Source.volume = Present(spot) ? Mathf.Clamp01(level) : 0f;
            spot.Filter.cutoffFrequency = Cutoff(spot.Occlusion, occludedCutoff);
        }

        private static bool IsOpen(Spot spot)
        {
            try { return spot.IsOpen(); }
            catch (Exception) { return false; }
        }

        private static bool Present(Spot spot) => !spot.HasAnchor || (spot.Anchor != null && spot.Anchor.gameObject.activeInHierarchy);

        private int CountWhere(Kind kind, Func<Spot, bool> match)
        {
            int n = 0;
            foreach (var spot in spots)
                if (spot.Kind == kind && match(spot)) n++;
            return n;
        }

        private Layer LayerOf(Kind kind)
        {
            switch (kind)
            {
                case Kind.WindowRain: return windowRain;
                case Kind.SkylightRain: return skylightRain;
                default: return airCon;
            }
        }

        // 렌더러들의 가운데 (없으면 그 위치). 파티클은 뺀다 — 시작 전 바운드가 원점에 있어 가운데가 엉뚱한 데로 끌려감 (유리지붕 비)
        private static Vector3 Center(Transform t)
        {
            bool any = false;
            var bounds = new Bounds(t.position, Vector3.zero);
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds.center;
        }

        // 테스트·진단용
        internal AudioSource SourceOf(Kind kind, int index) => Nth(kind, index)?.Source;
        internal float OcclusionOf(Kind kind, int index) => Nth(kind, index)?.Occlusion ?? 0f;
        internal float Master => master;

        private Spot Nth(Kind kind, int index)
        {
            foreach (var spot in spots)
                if (spot.Kind == kind && index-- == 0) return spot;
            return null;
        }
    }
}
