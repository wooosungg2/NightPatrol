using System.Collections.Generic;
using NightPatrol.Exterior;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NightPatrol.Title
{
    /// <summary>
    /// 시작 화면 배경 (12/03 사용자: 고정 그림 말고 실시간 3D, 광장 쪽 공중에서 건물을 보는 항공샷).
    /// 비 오는 밤의 2공학관 북쪽 면 — 12/03 사용자: 곳곳에 불이 남은 건물 (근무는 층마다 엘리베이터 옆 스위치로 불을 끄며 내려가는 일 — LightsOut).
    /// 처음엔 모든 창이었다가 "너무 과함, 듬성듬성하게"로 바꿈: 약 1/4, 방 하나(칸 2~3개)씩 묶여 켜지고 층마다 조금씩 다름 (PickLit).
    /// 창마다 형광등 밝기가 조금씩 다르고 몇 칸은 따뜻한 빛, 근무 시작 때 다가가는 5층 창은 늘 켜진 따뜻한 빛. litWindows를 끄면 예전처럼 그 창 하나만.
    /// 건물 외벽은 게임과 같은 창 그림·층 사이 띠·창턱·기둥(FacadeKit), 정문 유리탑과 아케이드, 젖은 광장, 가로등, 밤안개, 비.
    /// 메뉴가 시간을 멈춰도(Time.timeScale 0, 소리 일시정지) 비·빗소리·카메라 흐름은 실제 시간으로 계속된다.
    /// 근무 시작(TitleScreen.IsStarting)이면 카메라가 켜진 창 쪽으로 다가가고 빗소리가 먹먹해진다 (그동안 화면은 검게 덮임).
    /// 씬에 붙어 있으면 그 재질·빗소리를 쓰고, 없으면 시작 화면 씬을 불러올 때 스스로 붙어 단색으로 그린다
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TitleBackdrop : MonoBehaviour
    {
        [Header("재질·소리 (비면 단색·소리 없음)")]
        [Tooltip("창 그림 (Assets/Materials/Generated/M_Gen_Facade)")]
        [SerializeField] private Material facade;
        [Tooltip("띠·아케이드 (M_Gen_Concrete)")]
        [SerializeField] private Material concrete;
        [Tooltip("1층 받침 (M_Gen_Granite)")]
        [SerializeField] private Material granite;
        [Tooltip("광장 바닥 (M_Gen_Pavers) — 젖은 바닥처럼 매끈하게 복사해 씀")]
        [SerializeField] private Material pavers;
        [Tooltip("빗소리 (Assets/Audio/Ambience/rain_window_616530, 스테레오)")]
        [SerializeField] private AudioClip rainSound;
        [SerializeField, Range(0f, 1f)] private float rainVolume = 0.55f;

        [Header("구도 (광장 쪽 공중에서 북쪽 면을 봄)")]
        [SerializeField] private Vector3 cameraPosition = new Vector3(40f, 23f, -58f);
        [SerializeField] private Vector3 lookAt = new Vector3(34f, 10f, 4f);
        [SerializeField, Range(20f, 80f)] private float fieldOfView = 45f;
        [Tooltip("드론처럼 천천히 흐르는 정도 (0 = 멈춤)")]
        [SerializeField, Min(0f)] private float drift = 1f;
        [Tooltip("근무 시작 때 다가가는 창: 층·창 가운데 X (북쪽 면)")]
        [SerializeField, Range(1, 5)] private int litFloor = 5;
        // 12/03 사용자: 예전 값(litWindowX 49.5)은 시작 자리와 먼 서쪽(520호 근처)이라 엉뚱한 곳으로 다가가 보였음 → 이름을 바꿔 씬에 저장된 옛 값을 쓰지 않음
        [Tooltip("다가가는 창 가운데 X. 22.5 = 정문 유리탑 왼쪽 첫 칸 (근무를 시작하는 5층 엘리베이터 앞이 정문에서 동쪽, 화면 왼쪽으로 약 7m)")]
        [SerializeField] private float startWindowX = 22.5f;
        [Tooltip("따뜻한 창 불빛 (창 하나만 켤 때는 그 창)")]
        [SerializeField] private Color windowLight = new Color(1f, 0.82f, 0.55f);

        [Header("창 불빛 (12/03: 층마다 듬성듬성)")]
        [Tooltip("여러 창에 불을 켬. 끄면 예전처럼 다가가는 창 하나만")]
        [SerializeField] private bool litWindows = true;
        [Tooltip("켜진 창 비율 (대략, 0~1). 1이면 모든 창")]
        [SerializeField, Range(0f, 1f)] private float litShare = 0.25f;
        [Tooltip("옆 칸이 켜져 있으면 이어서 켜질 확률 — 클수록 방 하나(칸 여러 개)씩 묶여 켜짐")]
        [SerializeField, Range(0f, 0.95f)] private float litCluster = 0.6f;
        [Tooltip("층마다 켜진 비율이 달라지는 정도 (0 = 모든 층 같음, 0.5 = ±50%)")]
        [SerializeField, Range(0f, 1f)] private float floorSpread = 0.3f;
        [Tooltip("켜진 창 고르기 무작위 번호 (같으면 늘 같은 모습). 31 = 북쪽 면 층마다 한두 무리, 다가가는 5층 창은 홀로 (12/03 여러 번호 중 고름)")]
        [SerializeField] private int litSeed = 31;
        [Tooltip("형광등 창 불빛 색")]
        [SerializeField] private Color officeLight = new Color(0.86f, 0.93f, 1f);
        [Tooltip("창 불빛 세기 (1 = 기본). 세면 하얗게 날아감")]
        [SerializeField, Range(0f, 3f)] private float officeGlow = 1f;
        [Tooltip("따뜻한 빛 창의 비율 (0~1)")]
        [SerializeField, Range(0f, 1f)] private float warmShare = 0.12f;
        [Tooltip("정문 유리탑이 안에서 비치는 세기 (0 = 어두운 유리)")]
        [SerializeField, Range(0f, 1f)] private float towerGlow = 0.2f;

        [Header("밤")]
        [SerializeField] private Color sky = new Color(0.015f, 0.02f, 0.035f);
        [SerializeField] private Color fog = new Color(0.035f, 0.045f, 0.065f);
        [SerializeField, Min(0f)] private float fogDensity = 0.009f;
        [SerializeField] private Color ambient = new Color(0.12f, 0.13f, 0.17f);

        /// <summary>건물 크기 (m): 본관 72 × 16, 오른쪽 날개 14 × 22, 5층</summary>
        public static readonly Rect MainBlock = Rect.MinMaxRect(0f, 0f, 72f, 16f);
        public static readonly Rect Wing = Rect.MinMaxRect(58f, -22f, 72f, 0f);
        public const int Floors = 5;
        /// <summary>정문 유리탑 (북쪽 면 앞, 2층부터 꼭대기까지): X 범위와 앞으로 나온 깊이</summary>
        public const float TowerX0 = 26f, TowerX1 = 34f, TowerDepth = 1.6f;
        /// <summary>창 가운데 높이 (그 층 바닥에서, 창 그림 3m × 3.6m 칸의 2.1 × 1.5m 창)</summary>
        public const float WindowY = 1.75f;
        public static readonly Vector2 WindowSize = new Vector2(2.1f, 1.5f);

        private readonly List<Object> owned = new List<Object>();
        private List<FacadeRun> runs;
        private Camera view;
        private AudioSource rain;
        private AudioLowPassFilter muffle;
        private TitleScreen title;
        private float pushStart = -1f;
        private Vector3 pushFrom;
        private Quaternion pushRotation;
        private bool savedFog;
        private Color savedFogColor, savedAmbient;
        private float savedFogDensity;
        private FogMode savedFogMode;
        private UnityEngine.Rendering.AmbientMode savedAmbientMode;

        /// <summary>만든 배경을 담은 오브젝트 (진단·테스트용)</summary>
        public Transform Set { get; private set; }
        /// <summary>비 (실제 시간으로 내림)</summary>
        public ParticleSystem Rain { get; private set; }
        /// <summary>켜진 창 가운데 (북쪽 면 바로 앞)</summary>
        public Vector3 LitWindow => new Vector3(startWindowX, (litFloor - 1) * FacadeKit.FloorHeight + 1.75f, -0.05f);
        /// <summary>근무 시작으로 창 쪽에 다가가는 중인지</summary>
        public bool IsPushing => pushStart >= 0f;
        /// <summary>불을 켠 창 수 (듬성듬성이면 창 자리의 약 Lit Share, 하나만이면 1)</summary>
        public int LitWindowCount { get; private set; }

        private void Start()
        {
            title = FindAnyObjectByType<TitleScreen>();
            view = Camera.main;
            if (view == null) view = FindAnyObjectByType<Camera>();
            Build();
            SetUpCamera();
            HideFlatBackground();
            PlaceCamera(0f);
        }

        private void OnDestroy()
        {
            if (Set != null)
            {
                RenderSettings.fog = savedFog;
                RenderSettings.fogColor = savedFogColor;
                RenderSettings.fogDensity = savedFogDensity;
                RenderSettings.fogMode = savedFogMode;
                RenderSettings.ambientMode = savedAmbientMode;
                RenderSettings.ambientLight = savedAmbient;
            }
            foreach (var o in owned) if (o != null) Destroy(o);
            owned.Clear();
        }

        private void LateUpdate()
        {
            if (title != null && title.IsStarting && !IsPushing) Push();
            float t = Time.unscaledTime;
            if (IsPushing) PushStep(t);
            else PlaceCamera(t);
        }

        /// <summary>근무 시작: 켜진 창 쪽으로 다가가고 빗소리를 먹먹하게 (화면은 TitleScreen이 검게 덮음)</summary>
        public void Push()
        {
            if (IsPushing || view == null) return;
            pushStart = Time.unscaledTime;
            pushFrom = view.transform.position;
            pushRotation = view.transform.rotation;
        }

        private void PushStep(float now)
        {
            float u = Mathf.Clamp01((now - pushStart) / 0.7f);
            float e = u * u;   // 점점 빠르게
            var window = LitWindow;
            var stop = window + new Vector3(0f, 0f, -4f);
            view.transform.position = Vector3.Lerp(pushFrom, stop, e * 0.85f);
            view.transform.rotation = Quaternion.Slerp(pushRotation, Quaternion.LookRotation(window - view.transform.position), e);
            if (rain != null) rain.volume = rainVolume * (1f - 0.6f * u);
            if (muffle != null) muffle.cutoffFrequency = Mathf.Lerp(22000f, 700f, u);
        }

        // 드론처럼: 바라보는 점을 중심으로 몇 도 돌고, 높이가 살짝 오르내리고, 아주 천천히 다가갔다 물러남 (실제 시간)
        private void PlaceCamera(float t)
        {
            if (view == null) return;
            float yaw = drift * 3f * Mathf.Sin(t * 2f * Mathf.PI / 52f);
            float bob = drift * 0.45f * Mathf.Sin(t * 2f * Mathf.PI / 37f + 1.3f);
            float push = drift * 1.8f * Mathf.Sin(t * 2f * Mathf.PI / 67f + 0.4f);
            var offset = Quaternion.AngleAxis(yaw, Vector3.up) * (cameraPosition - lookAt);
            var pos = lookAt + offset + Vector3.up * bob;
            pos += (lookAt - pos).normalized * push;
            view.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
        }

        private void SetUpCamera()
        {
            if (view == null) return;
            view.cullingMask = 1;   // Default
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = sky;
            view.fieldOfView = fieldOfView;
            view.nearClipPlane = 0.3f;
            view.farClipPlane = 500f;
        }

        // 캔버스의 불투명 배경을 끄고, 왼쪽 메뉴 글자가 잘 읽히게 왼쪽만 어둡게 (오른쪽은 건물·켜진 창)
        private void HideFlatBackground()
        {
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                var background = canvas.transform.Find("Background");
                if (background == null) continue;
                int index = background.GetSiblingIndex();
                background.gameObject.SetActive(false);
                var shade = new GameObject("TitleBackdrop_Shade (runtime)", typeof(RectTransform)).AddComponent<RawImage>();
                shade.transform.SetParent(canvas.transform, false);
                shade.transform.SetSiblingIndex(index);
                shade.raycastTarget = false;
                var rect = shade.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = new Vector2(0.62f, 1f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "TitleBackdrop_Shade" };
                for (int i = 0; i < 64; i++)
                {
                    float k = i / 63f;
                    tex.SetPixel(i, 0, new Color(0f, 0f, 0f, Mathf.Lerp(0.78f, 0f, k * k * (3f - 2f * k))));
                }
                tex.Apply();
                owned.Add(tex);
                shade.texture = tex;
            }
        }

        private void Build()
        {
            savedFog = RenderSettings.fog;
            savedFogColor = RenderSettings.fogColor;
            savedFogDensity = RenderSettings.fogDensity;
            savedFogMode = RenderSettings.fogMode;
            savedAmbientMode = RenderSettings.ambientMode;
            savedAmbient = RenderSettings.ambientLight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;

            Set = new GameObject("TitleBackdrop_Set (runtime)").transform;
            Set.SetParent(transform, false);

            var wall = facade != null ? facade : Own(FacadeKit.Solid("Title_Wall", new Color(0.32f, 0.25f, 0.22f)));
            var band = concrete != null ? concrete : Own(FacadeKit.Solid("Title_Band", new Color(0.78f, 0.77f, 0.74f)));
            var baseStone = granite != null ? granite : Own(FacadeKit.Solid("Title_Base", new Color(0.55f, 0.55f, 0.53f)));
            var pier = Own(FacadeKit.Solid("Title_Pier", new Color(0.58f, 0.33f, 0.24f), wall));
            var mass = Own(FacadeKit.Solid("Title_Mass", new Color(0.10f, 0.09f, 0.09f), wall));
            var glass = Own(FacadeKit.Solid("Title_Glass", new Color(0.07f, 0.11f, 0.12f), wall));
            if (litWindows && towerGlow > 0f) Emissive(glass, officeLight * (towerGlow * officeGlow));   // 유리탑(계단실)도 안에서 불빛이 비침
            var frame = Own(FacadeKit.Solid("Title_Frame", new Color(0.45f, 0.47f, 0.48f), wall));
            var dark = Own(FacadeKit.Solid("Title_Dark", new Color(0.035f, 0.035f, 0.04f), wall));
            var ground = WetGround();

            BuildBuilding(wall, band, baseStone, pier, mass);
            BuildEntrance(band, glass, frame);
            BuildPlaza(ground, dark);
            BuildLights(dark);
            BuildRain();
            BuildDistant(mass);
        }

        private Material Own(Material m)
        {
            if (m != null) owned.Add(m);
            return m;
        }

        private Material WetGround()
        {
            var m = pavers != null ? new Material(pavers) { name = "Title_WetPavers" } : FacadeKit.Solid("Title_Ground", new Color(0.09f, 0.09f, 0.1f));
            if (m == null) return null;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.82f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * 0.55f);
            owned.Add(m);
            return m;
        }

        private void BuildBuilding(Material wall, Material band, Material baseStone, Material pier, Material mass)
        {
            const float H = FacadeKit.FloorHeight;
            float top = Floors * H;
            var masses = new List<(Vector3, Vector3)>();
            foreach (var r in new[] { MainBlock, Wing })
                masses.Add((new Vector3(r.center.x, top * 0.5f, r.center.y), new Vector3(r.width - 0.2f, top, r.height - 0.2f)));
            runs = FacadeKit.OutlineRuns(new[] { MainBlock, Wing }, 0.5f, 0, 1.5f);
            var panels = new List<(FacadeRun, float, float, float)>();
            var bands = new List<(Vector3, Vector3)>();
            var piers = new List<(Vector3, Vector3)>();
            var bases = new List<(Vector3, Vector3)>();
            foreach (var r in runs)
            {
                var n = r.Normal;
                float mid = (r.From + r.To) * 0.5f;
                panels.Add((r, r.Line + r.Outward * 0.005f, 0.9f, top));
                bases.Add((r.Point(mid, 0.45f) + n * 0.06f, Size(r, r.Length + 0.24f, 0.9f, 0.12f)));
                for (int f = 1; f <= Floors; f++)
                {
                    float y = f * H;
                    bands.Add((r.Point(mid, y - 0.15f) + n * 0.08f, Size(r, r.Length + 0.32f, 0.3f, 0.16f)));
                }
                bands.Add((r.Point(mid, top + 0.45f) + n * 0.1f, Size(r, r.Length + 0.4f, 0.9f, 0.2f)));   // 지붕 난간
                float first = Mathf.Ceil(r.From / FacadeKit.Bay) * FacadeKit.Bay;
                for (float x = first; x <= r.To + 0.001f; x += FacadeKit.Bay)
                {
                    piers.Add((r.Point(x, (0.9f + top) * 0.5f) + n * 0.05f, Size(r, 0.38f, top - 0.9f, 0.1f)));
                    float c = x + FacadeKit.Bay * 0.5f;
                    if (c + 1.0f > r.To) continue;
                    for (int f = 0; f < Floors; f++)
                        bands.Add((r.Point(c, f * H + 0.95f) + n * 0.07f, Size(r, 2.0f, 0.07f, 0.14f)));
                }
            }
            FacadeKit.Show(Set, "Mass", Own(FacadeKit.CombineBoxes("Title_Mass", masses)), mass);
            FacadeKit.Show(Set, "Facade", Own(FacadeKit.FacadeQuads("Title_Facade", panels)), wall, baseMapOne: facade != null);
            FacadeKit.Show(Set, "Bands", Own(FacadeKit.CombineBoxes("Title_Bands", bands)), band);
            FacadeKit.Show(Set, "Piers", Own(FacadeKit.CombineBoxes("Title_Piers", piers)), pier);
            FacadeKit.Show(Set, "Base", Own(FacadeKit.CombineBoxes("Title_Base", bases)), baseStone);
        }

        private Mesh Own(Mesh m)
        {
            if (m != null) owned.Add(m);
            return m;
        }

        // 정문: 꼭대기까지 짙은 유리탑 + 회색 격자, 그 아래 아케이드(엔딩이 끝나는 자리)
        private void BuildEntrance(Material band, Material glass, Material frame)
        {
            const float x0 = TowerX0, x1 = TowerX1, z = -TowerDepth;
            float top = Floors * FacadeKit.FloorHeight + 1.2f;
            var panes = new List<(Vector3, Vector3)> { (new Vector3((x0 + x1) * 0.5f, (3.6f + top) * 0.5f, z * 0.5f), new Vector3(x1 - x0, top - 3.6f, -z)) };
            var grid = new List<(Vector3, Vector3)>();
            for (float x = x0; x <= x1 + 0.01f; x += 1.2f) grid.Add((new Vector3(x, (3.6f + top) * 0.5f, z - 0.04f), new Vector3(0.08f, top - 3.6f, 0.08f)));
            for (float y = 3.6f; y <= top + 0.01f; y += 1.2f) grid.Add((new Vector3((x0 + x1) * 0.5f, y, z - 0.04f), new Vector3(x1 - x0, 0.08f, 0.08f)));
            var canopy = new List<(Vector3, Vector3)> { (new Vector3(30f, 3.55f, -4.3f), new Vector3(16f, 0.5f, 5.4f)) };
            foreach (float x in new[] { 23f, 28f, 32f, 37f }) canopy.Add((new Vector3(x, 1.65f, -6.6f), new Vector3(0.5f, 3.3f, 0.5f)));
            FacadeKit.Show(Set, "GlassTower", Own(FacadeKit.CombineBoxes("Title_GlassTower", panes)), glass);
            FacadeKit.Show(Set, "GlassGrid", Own(FacadeKit.CombineBoxes("Title_GlassGrid", grid)), frame);
            FacadeKit.Show(Set, "Arcade", Own(FacadeKit.CombineBoxes("Title_Arcade", canopy)), band);
        }

        private void BuildPlaza(Material ground, Material dark)
        {
            var plaza = new List<(Vector3, Vector3)> { (new Vector3(36f, -0.05f, -60f), new Vector3(320f, 0.1f, 320f)) };
            FacadeKit.Show(Set, "Plaza", Own(FacadeKit.CombineBoxes("Title_Plaza", plaza)), ground);
            // 가로등 기둥·머리
            var poles = new List<(Vector3, Vector3)>();
            foreach (var p in LampSpots) poles.Add((p + Vector3.up * 2.3f, new Vector3(0.14f, 4.6f, 0.14f)));
            FacadeKit.Show(Set, "LampPoles", Own(FacadeKit.CombineBoxes("Title_LampPoles", poles)), dark);
        }

        /// <summary>광장 가로등 자리 (바닥)</summary>
        public static readonly Vector3[] LampSpots =
        {
            new Vector3(14f, 0f, -16f), new Vector3(30f, 0f, -24f), new Vector3(48f, 0f, -20f), new Vector3(62f, 0f, -34f),
        };

        private void BuildLights(Material dark)
        {
            var heads = new List<(Vector3, Vector3)>();
            foreach (var p in LampSpots)
            {
                heads.Add((p + Vector3.up * 4.62f, new Vector3(0.55f, 0.14f, 0.32f)));
                Light(p + Vector3.up * 4.3f, new Color(1f, 0.78f, 0.5f), 3f, 16f);
            }
            var glow = Own(FacadeKit.Solid("Title_LampGlow", new Color(1f, 0.8f, 0.55f), dark));
            Emissive(glow, new Color(1f, 0.78f, 0.5f) * 1.3f);   // 더 세면 하얗게 날아감
            FacadeKit.Show(Set, "LampHeads", Own(FacadeKit.CombineBoxes("Title_LampHeads", heads)), glow);

            if (litWindows) BuildLitWindows(dark);
            else
            {
                // 켜진 창 하나 (5층): 따뜻한 빛 판 + 창 앞 작은 빛 (벽과 젖은 바닥에 번짐)
                var w = LitWindow;
                var pane = Own(FacadeKit.Solid("Title_LitWindow", windowLight, dark));
                Emissive(pane, windowLight * 1.4f);   // 따뜻한 색이 남게 (더 세면 하얗게 날아감)
                FacadeKit.Show(Set, "LitWindow", Own(FacadeKit.CombineBoxes("Title_LitWindow", new List<(Vector3, Vector3)> { (w, new Vector3(WindowSize.x, WindowSize.y, 0.04f)) })), pane);
                Light(w + new Vector3(0f, 0f, -0.9f), windowLight, 2.4f, 8f);
                LitWindowCount = 1;
            }
            // 아케이드 아래 희미한 등 (엔딩 자리)
            Light(new Vector3(26f, 3.1f, -4.2f), new Color(0.75f, 0.85f, 1f), 0.5f, 5f);
            Light(new Vector3(34f, 3.1f, -4.2f), new Color(0.75f, 0.85f, 1f), 0.5f, 5f);
            // 달빛
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.transform.SetParent(Set, false);
            moon.type = LightType.Directional;
            moon.color = new Color(0.6f, 0.7f, 0.95f);
            moon.intensity = 0.32f;   // 건물 창 그림이 보일 만큼
            moon.shadows = LightShadows.None;
            moon.transform.rotation = Quaternion.Euler(38f, 145f, 0f);
        }

        // 켜진 창 (12/03): 층마다 듬성듬성, 방 하나씩 묶여 (PickLit). 형광등 흰빛 세 단계 + 따뜻한 빛 몇 칸, 근무 시작 때 다가가는 5층 창은 따뜻한 빛.
        // 고정된 무작위라 실행할 때마다 같은 모습
        private void BuildLitWindows(Material dark)
        {
            var spots = WindowSpots(runs ?? FacadeKit.OutlineRuns(new[] { MainBlock, Wing }, 0.5f, 0, 1.5f));
            var lit = PickLit(spots, litShare, litCluster, floorSpread, litSeed, LitWindow, out int target);
            var groups = new List<(Vector3, Vector3)>[4];
            for (int i = 0; i < groups.Length; i++) groups[i] = new List<(Vector3, Vector3)>();
            var rng = new System.Random(litSeed + 1);
            int count = 0;
            for (int i = 0; i < spots.Count; i++)
            {
                if (!lit[i]) continue;
                groups[i == target || rng.NextDouble() < warmShare ? 3 : rng.Next(3)].Add(spots[i]);
                count++;
            }
            var parent = new GameObject("LitWindows").transform;
            parent.SetParent(Set, false);
            float[] strength = { 0.7f, 0.95f, 1.2f, 1.1f };
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i].Count == 0) continue;
                var color = i == 3 ? windowLight : officeLight;
                var pane = Own(FacadeKit.Solid($"Title_LitWindows_{i}", color, dark));
                Emissive(pane, color * (strength[i] * officeGlow));
                FacadeKit.Show(parent, $"LitWindows_{i}", Own(FacadeKit.CombineBoxes($"Title_LitWindows_{i}", groups[i])), pane);
            }
            LitWindowCount = count;
        }

        /// <summary>
        /// 모든 층·모든 칸의 창 자리 (켤 후보): 외벽 윤곽선마다 3m 칸 가운데, 층마다 바닥에서 WindowY (창 그림의 2.1 × 1.5m 창), 벽면 바로 앞.
        /// 끝에서 잘린 칸은 뺀다 (창턱과 같은 규칙). 정문 유리탑에 가려지는 자리(2층부터)도 뺀다.
        /// 면마다 층별로 칸 순서대로 늘어놓는다 (PickLit이 바로 앞 칸을 옆 칸으로 봄)
        /// </summary>
        public static List<(Vector3 center, Vector3 size)> WindowSpots(IReadOnlyList<FacadeRun> outline)
        {
            var list = new List<(Vector3, Vector3)>();
            if (outline == null) return list;
            const float H = FacadeKit.FloorHeight;
            foreach (var r in outline)
            {
                var n = r.Normal;
                float first = Mathf.Ceil(r.From / FacadeKit.Bay) * FacadeKit.Bay;
                for (int f = 0; f < Floors; f++)
                    for (float x = first; x <= r.To + 0.001f; x += FacadeKit.Bay)
                    {
                        float c = x + FacadeKit.Bay * 0.5f;
                        if (c + 1.0f > r.To) continue;
                        var center = r.Point(c, f * H + WindowY) + n * 0.05f;
                        if (f > 0 && BehindTower(center)) continue;
                        list.Add((center, Size(r, WindowSize.x, WindowSize.y, 0.04f)));
                    }
            }
            return list;
        }

        /// <summary>
        /// 켜진 창 고르기 (12/03 사용자: 모든 창은 과함, 듬성듬성하게). 층마다 칸 순서대로 걸으며 바로 옆 칸이 켜져 있으면 cluster 확률로
        /// 이어서 켜서 방 하나(칸 2~3개)씩 묶여 켜지고, 전체로는 대략 share만큼 (층마다 ±spread). 같은 seed면 늘 같은 모습.
        /// must에 가장 가까운 창(근무 시작 때 다가가는 5층 창)은 늘 켠다 — 그 번호가 mustIndex (창이 없으면 -1). share 1이면 모든 창
        /// </summary>
        public static bool[] PickLit(IReadOnlyList<(Vector3 center, Vector3 size)> spots, float share, float cluster, float spread, int seed,
            Vector3 must, out int mustIndex)
        {
            mustIndex = -1;
            int n = spots != null ? spots.Count : 0;
            var lit = new bool[n];
            if (n == 0) return lit;
            share = Mathf.Clamp01(share);
            cluster = Mathf.Clamp(cluster, 0f, 0.95f);
            var rng = new System.Random(seed);
            var floorShare = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                int floor = Mathf.FloorToInt(spots[i].center.y / FacadeKit.FloorHeight);
                if (!floorShare.TryGetValue(floor, out float p))
                {
                    float wobble = (float)(rng.NextDouble() * 2.0 - 1.0) * spread;
                    floorShare[floor] = p = share >= 1f ? 1f : Mathf.Clamp01(share * (1f + wobble));
                }
                // 옆 칸이 켜져 있으면 a, 꺼져 있으면 b — 길게 보면 켜진 비율이 b / (1 - a + b) = p
                float a = Mathf.Max(cluster, p);
                float b = p >= 1f ? 1f : Mathf.Min(1f, p * (1f - a) / (1f - p));
                bool besideLit = i > 0 && lit[i - 1] && Beside(spots[i - 1].center, spots[i].center);
                lit[i] = rng.NextDouble() < (besideLit ? a : b);
            }
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float d = (spots[i].center - must).sqrMagnitude;
                if (d < best) { best = d; mustIndex = i; }
            }
            lit[mustIndex] = true;
            return lit;
        }

        /// <summary>같은 층 바로 옆 칸인지 (칸 사이 3m)</summary>
        public static bool Beside(Vector3 a, Vector3 b)
        {
            if (Mathf.Abs(a.y - b.y) > 0.5f) return false;
            var d = b - a;
            d.y = 0f;
            return d.magnitude < FacadeKit.Bay * 1.5f;
        }

        /// <summary>정문 유리탑에 가려지는 자리인지 (북쪽 면 바로 앞, 탑 폭 + 창 반 폭 안, 2층부터)</summary>
        public static bool BehindTower(Vector3 p) =>
            p.y > FacadeKit.FloorHeight && p.z > -TowerDepth - 0.2f && p.z < 0.2f &&
            p.x > TowerX0 - WindowSize.x * 0.5f && p.x < TowerX1 + WindowSize.x * 0.5f;

        private Light Light(Vector3 at, Color color, float intensity, float range)
        {
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(Set, false);
            l.transform.position = at;
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        private static void Emissive(Material m, Color color)
        {
            if (m == null) return;
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        // 화면 앞을 지나는 비: 카메라 앞 상자에서 떨어지는 빗줄기 (메뉴가 시간을 멈춰도 실제 시간), 빗소리는 소리 일시정지와 상관없이
        private void BuildRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(view != null ? view.transform : Set, false);
            go.transform.localPosition = new Vector3(0f, 7f, 14f);
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.useUnscaledTime = true;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = 1.1f;
            main.startSpeed = 0f;
            main.startSize3D = false;
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.03f);
            main.startColor = new Color(0.72f, 0.78f, 0.88f, 0.2f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 4000;
            main.prewarm = true;
            var emission = ps.emission;
            emission.rateOverTime = 1500f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(34f, 1f, 30f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-17f);
            velocity.z = new ParticleSystem.MinMaxCurve(0.4f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.03f;
            renderer.lengthScale = 1f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var shader = Shader.Find("NightPatrol/RainParticle");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                var m = new Material(shader) { name = "Title_Rain" };
                if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
                if (m.HasProperty("_Round")) m.SetFloat("_Round", 0f);
                if (m.HasProperty("_AlongU")) m.SetFloat("_AlongU", 1f);
                owned.Add(m);
                renderer.sharedMaterial = m;
            }
            go.SetActive(true);
            Rain = ps;

            if (rainSound == null) return;
            rain = gameObject.AddComponent<AudioSource>();
            rain.clip = rainSound;
            rain.loop = true;
            rain.spatialBlend = 0f;
            rain.volume = rainVolume;
            rain.ignoreListenerPause = true;   // 메뉴가 소리를 멈춰도
            muffle = gameObject.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = 22000f;
            rain.Play();
        }

        // 안개 속 먼 건물 몇 채 (윤곽만)
        private void BuildDistant(Material mass)
        {
            var far = new List<(Vector3, Vector3)>
            {
                (new Vector3(-38f, 11f, 30f), new Vector3(30f, 22f, 18f)),
                (new Vector3(110f, 8f, 18f), new Vector3(36f, 16f, 22f)),
                (new Vector3(30f, 13f, 70f), new Vector3(60f, 26f, 20f)),
                (new Vector3(-30f, 7f, -70f), new Vector3(26f, 14f, 24f)),
            };
            FacadeKit.Show(Set, "Distant", Own(FacadeKit.CombineBoxes("Title_Distant", far)), mass);
        }

        private static Vector3 Size(FacadeRun r, float along, float height, float depth) =>
            r.AlongX ? new Vector3(along, height, depth) : new Vector3(depth, height, along);

        // 시작 화면 씬을 불러올 때 씬에 없으면 붙인다 (재질·빗소리 없이 단색)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindAnyObjectByType<TitleBackdrop>() != null || FindAnyObjectByType<TitleScreen>() == null) return;
            var go = new GameObject("TitleBackdrop (runtime)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<TitleBackdrop>();
        }
    }
}
