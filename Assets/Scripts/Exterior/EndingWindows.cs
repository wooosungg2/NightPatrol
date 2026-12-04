using System.Collections;
using System.Collections.Generic;
using NightPatrol.Run;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NightPatrol.Exterior
{
    /// <summary>
    /// 1층 엔딩의 건물 창 불빛과 밤하늘 (12/03 사용자: 정문 밖으로 멀리 나가 5시가 넘은 것을 보고, 불 꺼진 건물을 보려고 뒤돌면
    /// 해가 갑자기 없어지고(00시) 창에 불이 점점 켜진다). 퇴근 연출 FloorTransition이 부른다.
    /// 클리어(1층 도착) 때 Prepare: 생성기 1층 건물(Building_Mass)에 몇 칸 켜져 있던 창(WinLit)을 꺼서 건물을 다 어둡게 하고, 그때의 밤하늘·주변광을 기억하고,
    /// 외벽(Facade)마다 창 그림 판(WindowBand)·기둥(Pier)에서 칸(3m)·층(3.6m)을 읽어 모든 창 자리에 꺼 둔 불빛 판을 만든다.
    /// BeginDusk·Dusk(0~1): 정문 밖을 걷는 동안 한 걸음마다 새벽이 밤으로 돌아간다 (12/04 사용자) — 하늘이 어두워지고 해가 다시 지평선 아래로,
    /// 주변광은 기억한 밤으로, 안개는 짙고 어두운 밤 안개로. 1이 되면 Midnight.
    /// Midnight: 새벽 연출(DawnEnding)을 멈추고 하늘·주변광을 기억한 밤으로 되돌리고 새벽 해를 끈다.
    /// LightUp: 위층부터 층마다 소등 차단기 소리와 함께 그 층 창을 무작위 순서로 켜고, 정문 위 유리탑도 서서히 밝아진다
    /// (시작 화면 건물과 같은 형광등 빛, 몇 칸은 따뜻한 빛. 흰색보다 조금 밝게 내서 밤 안개 속에서 번져 보임). 충돌체·그림자 없음.
    /// 게임 씬(FloorGenerator_5F + PatrolRun)을 불러오면 스스로 붙는다
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndingWindows : MonoBehaviour
    {
        /// <summary>생성기 1층 건물 덩어리 (층 루트 기준 경로)</summary>
        public const string MassPath = "GroundFloor_1F/Building_Mass";
        /// <summary>창 그림의 창 크기 (m), 층 바닥에서 창 가운데까지, 불빛 판 두께 — 생성기가 몇 칸 켜 두는 WinLit과 같은 값</summary>
        public const float WindowWidth = 2.1f, WindowHeight = 1.5f, WindowCenterY = 1.8f, WindowDepth = 0.035f;
        /// <summary>새벽 연출 컴포넌트 이름 (송지우님 Look 어셈블리라 형식 대신 이름으로 찾음)</summary>
        public const string DawnTypeName = "DawnEnding";

        [Tooltip("형광등 빛 (시작 화면 건물과 같은 색)")]
        [SerializeField] private Color officeLight = new Color(0.86f, 0.93f, 1f);
        [Tooltip("따뜻한 빛 (시작 화면 건물과 같은 색)")]
        [SerializeField] private Color warmLight = new Color(1f, 0.82f, 0.55f);
        [Tooltip("따뜻한 빛 창 비율")]
        [SerializeField, Range(0f, 1f)] private float warmShare = 0.12f;
        [Tooltip("불빛 세기 (1 = 시작 화면과 비슷). 1보다 크면 HDR로 밝아 엔딩의 블룸(AtmosphereLook Ending Bloom)으로 번져 보임")]
        [SerializeField, Range(0f, 3f)] private float glow = 1.4f;
        [Tooltip("정문 위 유리탑(계단실)이 다 밝아졌을 때 세기")]
        [SerializeField, Range(0f, 2f)] private float towerGlow = 0.55f;
        [Tooltip("층마다 나는 차단기 소리 크기 (소등 LightsOut의 구역 소리·크기에 곱함). 0이면 소리 없음")]
        [SerializeField, Range(0f, 1f)] private float breakerVolume = 0.7f;
        [Tooltip("한 층에 주어진 시간 중 창이 켜지는 데 쓰는 몫 (나머지는 다음 층까지 쉼)")]
        [SerializeField, Range(0.1f, 1f)] private float floorSpread = 0.6f;
        [Tooltip("창 색·켜지는 순서 씨앗")]
        [SerializeField] private int seed = 7;
        [Header("밤으로 돌아가기 (12/04)")]
        [Tooltip("다 어두워졌을 때(자정) 안개 색")]
        [SerializeField] private Color nightMist = new Color(0.035f, 0.04f, 0.055f);
        [Tooltip("다 어두워졌을 때 안개 짙기 (지수², 0.028이면 20m 앞이 25%쯤·30m 앞이 반쯤 흐림)")]
        [SerializeField, Range(0f, 0.1f)] private float nightMistDensity = 0.028f;
        [Tooltip("어두워지는 동안 새벽 해가 내려가는 높이 (°, − = 지평선 아래)")]
        [SerializeField, Range(-30f, 0f)] private float sunsetElevation = -12f;

        private readonly List<List<GameObject>> rows = new List<List<GameObject>>();
        private readonly List<Renderer> hiddenLit = new List<Renderer>();
        private readonly List<Object> owned = new List<Object>();
        private PatrolRun run;
        private GameObject tower;
        private Material towerMaterial;
        private AudioSource breaker;
        private bool prepared, saved;
        // 클리어 때의 밤 (새벽 연출이 바꾸기 전)
        private Material nightSky;
        private Light nightSun;
        private AmbientMode ambientMode;
        private Color ambientSky, ambientEquator, ambientGround;
        private float ambientIntensity;
        // BeginDusk 전의 안개 (없어질 때 되돌림)
        private bool fog0;
        private FogMode fogMode0;
        private Color fogColor0;
        private float fogDensity0, fogStart0, fogEnd0;
        // BeginDusk 때의 새벽 (Dusk 0) — 하늘 복사본·해·주변광·안개
        private Material duskSky;
        private Color skyTint0, skyTint1;
        private float exposure0, exposure1, atmosphere0, atmosphere1;
        private Light duskSun;
        private float sunIntensity0, sunElevation0, sunAzimuth0;
        private AudioSource morning;
        private float morningVolume0;
        private Color ambientLight0, ambientSky0, ambientEquator0, ambientGround0;
        private float ambientIntensity0;
        private Color mistColor0;
        private float mistDensity0;
        private float nextGi;
        private static readonly int SkyTintId = Shader.PropertyToID("_SkyTint");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        private static readonly int AtmosphereId = Shader.PropertyToID("_AtmosphereThickness");

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>지금 게임 씬의 것 (없으면 null)</summary>
        public static EndingWindows Current { get; private set; }
        /// <summary>창 자리를 찾아 불빛 판을 만들었는지. false면 퇴근 연출은 정문 앞에서 휴대폰만 두 번 본다</summary>
        public bool Ready => WindowCount > 0;
        /// <summary>불빛 판 수 (모든 외벽·층)</summary>
        public int WindowCount { get; private set; }
        /// <summary>지금 켜진 불빛 판 수</summary>
        public int LitCount { get; private set; }
        /// <summary>층 수 (외벽 창 그림 판 높이에서)</summary>
        public int Floors => rows.Count;
        /// <summary>Prepare가 꺼 둔 생성기 불 켜진 창(WinLit) 수</summary>
        public int HiddenLitCount => hiddenLit.Count;
        /// <summary>정문 위 유리탑 불빛이 있는지</summary>
        public bool HasTower => tower != null;
        /// <summary>유리탑 불빛 밝기 (0~1)</summary>
        public float TowerLevel { get; private set; }
        /// <summary>Midnight를 불렀는지</summary>
        public bool IsMidnight { get; private set; }
        /// <summary>BeginDusk를 불렀는지 (정문 밖. 이 동안 안개를 매 프레임 이쪽 값으로 유지하고, AtmosphereLook은 블룸을 켬)</summary>
        public bool IsMisted { get; private set; }
        /// <summary>지금 어두움 (Dusk 값, 0 = 걷기 시작한 새벽, 1 = 밤)</summary>
        public float Darkness { get; private set; }

        /// <summary>그 층(1 = 1층)의 불빛 판 수</summary>
        public int WindowsOnFloor(int floor) => floor >= 1 && floor <= rows.Count ? rows[floor - 1].Count : 0;

        /// <summary>그 층(1 = 1층)에 켜진 불빛 판 수</summary>
        public int LitOnFloor(int floor)
        {
            if (floor < 1 || floor > rows.Count) return 0;
            int n = 0;
            foreach (var w in rows[floor - 1]) if (w != null && w.activeSelf) n++;
            return n;
        }

        private void OnEnable()
        {
            Current = this;
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            if (run != null) run.Cleared += OnCleared;
        }

        private void OnDisable()
        {
            if (run != null) run.Cleared -= OnCleared;
            if (Current == this) Current = null;
        }

        private void OnDestroy()
        {
            if (IsMisted)
            {
                RenderSettings.fog = fog0;
                RenderSettings.fogMode = fogMode0;
                RenderSettings.fogColor = fogColor0;
                RenderSettings.fogDensity = fogDensity0;
                RenderSettings.fogStartDistance = fogStart0;
                RenderSettings.fogEndDistance = fogEnd0;
            }
            foreach (var r in hiddenLit) if (r != null) r.enabled = true;
            hiddenLit.Clear();
            foreach (var o in owned) if (o != null) Destroy(o);
            owned.Clear();
        }

        private void OnCleared() => Prepare();

        /// <summary>
        /// 엔딩 준비 (클리어 때 스스로 부름, 두 번째부터는 그대로): 밤하늘·주변광 기억, 생성기 불 켜진 창 끄기, 모든 창 자리에 꺼 둔 불빛 판.
        /// 창 자리를 찾았으면 true (Ready)
        /// </summary>
        public bool Prepare()
        {
            if (prepared) return Ready;
            prepared = true;
            SaveNight();
            var root = GameObject.Find(LowerFloors.FloorRootName);
            var mass = root != null ? root.transform.Find(MassPath) : null;
            if (mass == null)
            {
                Debug.LogWarning($"[EndingWindows] {LowerFloors.FloorRootName}/{MassPath}를 못 찾아 엔딩 창 불빛 없이 진행", this);
                return false;
            }
            foreach (var r in mass.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.gameObject.name != "WinLit" || !r.enabled) continue;
                r.enabled = false;
                hiddenLit.Add(r);
            }
            Build(mass);
            if (!Ready) Debug.LogWarning("[EndingWindows] 외벽(Facade)의 창 그림 판을 못 찾아 엔딩 창 불빛 없이 진행", this);
            return Ready;
        }

        private void SaveNight()
        {
            nightSky = RenderSettings.skybox;
            nightSun = RenderSettings.sun;
            ambientMode = RenderSettings.ambientMode;
            ambientSky = RenderSettings.ambientSkyColor;
            ambientEquator = RenderSettings.ambientEquatorColor;
            ambientGround = RenderSettings.ambientGroundColor;
            ambientIntensity = RenderSettings.ambientIntensity;
            saved = true;
        }

        /// <summary>
        /// 해가 갑자기 없어진다 (00시): 새벽 연출을 멈추고, 그 해(빛·아침 소리)를 끄고, 하늘·주변광을 클리어 때의 밤으로 되돌린다.
        /// Prepare 전이면 해만 끈다
        /// </summary>
        public void Midnight()
        {
            StopDawn();
            var sun = RenderSettings.sun;
            if (sun != null && sun != nightSun)
            {
                sun.enabled = false;
                var morning = sun.GetComponent<AudioSource>();
                if (morning != null) morning.Stop();
            }
            if (saved)
            {
                RenderSettings.skybox = nightSky;
                RenderSettings.sun = nightSun;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientSkyColor = ambientSky;
                RenderSettings.ambientEquatorColor = ambientEquator;
                RenderSettings.ambientGroundColor = ambientGround;
                RenderSettings.ambientIntensity = ambientIntensity;
            }
            DynamicGI.UpdateEnvironment();
            IsMidnight = true;
            if (IsMisted)
            {
                Darkness = 1f;
                ApplyMist();
            }
        }

        /// <summary>
        /// 정문 밖을 걷기 시작할 때 (12/04): 지금의 새벽(하늘·해·주변광·안개)을 Dusk 0으로 기억하고 새벽 연출(DawnEnding)을 멈춘다.
        /// 하늘은 복사본을 써서 원본 재질은 안 바뀜. 안개는 지금과 비슷하게 보이는 지수²로 바꿔 그 뒤로 매 프레임 유지 (없어질 때 전의 안개로)
        /// </summary>
        public void BeginDusk()
        {
            if (IsMisted) return;
            fog0 = RenderSettings.fog;
            fogMode0 = RenderSettings.fogMode;
            fogColor0 = RenderSettings.fogColor;
            fogDensity0 = RenderSettings.fogDensity;
            fogStart0 = RenderSettings.fogStartDistance;
            fogEnd0 = RenderSettings.fogEndDistance;
            StopDawn();
            var sky = RenderSettings.skybox;
            if (sky != null)
            {
                duskSky = new Material(sky) { name = sky.name + " (dusk)" };
                owned.Add(duskSky);
                RenderSettings.skybox = duskSky;
                skyTint0 = GetColor(duskSky, SkyTintId, Color.gray);
                exposure0 = GetFloat(duskSky, ExposureId, 1f);
                atmosphere0 = GetFloat(duskSky, AtmosphereId, 1f);
                skyTint1 = saved && nightSky != null ? GetColor(nightSky, SkyTintId, skyTint0 * 0.2f) : skyTint0 * 0.2f;
                exposure1 = saved && nightSky != null ? GetFloat(nightSky, ExposureId, exposure0 * 0.15f) : exposure0 * 0.15f;
                atmosphere1 = saved && nightSky != null ? GetFloat(nightSky, AtmosphereId, atmosphere0) : atmosphere0;
            }
            var sun = RenderSettings.sun;
            duskSun = sun != null && sun != nightSun ? sun : null;
            if (duskSun != null)
            {
                sunIntensity0 = duskSun.intensity;
                Vector3 toSun = -duskSun.transform.forward;
                sunElevation0 = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
                sunAzimuth0 = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg;
                morning = duskSun.GetComponent<AudioSource>();
                morningVolume0 = morning != null ? morning.volume : 0f;
            }
            ambientLight0 = RenderSettings.ambientLight;
            ambientSky0 = RenderSettings.ambientSkyColor;
            ambientEquator0 = RenderSettings.ambientEquatorColor;
            ambientGround0 = RenderSettings.ambientGroundColor;
            ambientIntensity0 = RenderSettings.ambientIntensity;
            mistColor0 = RenderSettings.fog ? RenderSettings.fogColor : nightMist;
            mistDensity0 = RenderSettings.fog ? MatchingDensity(RenderSettings.fogMode, RenderSettings.fogDensity, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance) : 0f;
            IsMisted = true;
            Darkness = 0f;
            ApplyMist();
        }

        /// <summary>
        /// 새벽 → 밤 (t: 0 = BeginDusk 때, 1 = 밤). 하늘 색·노출이 밤하늘 쪽으로, 새벽 해는 약해지며 지평선 아래(Sunset Elevation)로, 아침 소리는 작아짐,
        /// 주변광은 기억한 밤으로, 안개는 짙고 어두운 밤 안개로. 1이 되면 Midnight (밤하늘 재질로, 해 끔). BeginDusk 전이면 먼저 부름
        /// </summary>
        public void Dusk(float t)
        {
            if (!IsMisted) BeginDusk();
            Darkness = Mathf.Clamp01(t);
            if (IsMidnight) return;
            if (Darkness >= 1f)
            {
                Midnight();
                return;
            }
            float k = Darkness;
            if (duskSky != null)
            {
                if (duskSky.HasProperty(SkyTintId)) duskSky.SetColor(SkyTintId, Color.Lerp(skyTint0, skyTint1, k));
                if (duskSky.HasProperty(ExposureId)) duskSky.SetFloat(ExposureId, Mathf.Lerp(exposure0, exposure1, k));
                if (duskSky.HasProperty(AtmosphereId)) duskSky.SetFloat(AtmosphereId, Mathf.Lerp(atmosphere0, atmosphere1, k));
            }
            if (duskSun != null)
            {
                duskSun.intensity = Mathf.Lerp(sunIntensity0, 0f, k);
                float elevation = Mathf.Lerp(sunElevation0, Mathf.Min(sunElevation0, sunsetElevation), k) * Mathf.Deg2Rad;
                float azimuth = sunAzimuth0 * Mathf.Deg2Rad;
                Vector3 toSun = new Vector3(Mathf.Sin(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Cos(azimuth) * Mathf.Cos(elevation));
                duskSun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
            }
            if (morning != null) morning.volume = morningVolume0 * (1f - k);
            if (saved)
            {
                RenderSettings.ambientLight = Color.Lerp(ambientLight0, ambientMode == AmbientMode.Flat ? ambientSky : ambientLight0, k);
                if (ambientMode != AmbientMode.Flat)
                {
                    RenderSettings.ambientSkyColor = Color.Lerp(ambientSky0, ambientSky, k);
                    RenderSettings.ambientEquatorColor = Color.Lerp(ambientEquator0, ambientEquator, k);
                    RenderSettings.ambientGroundColor = Color.Lerp(ambientGround0, ambientGround, k);
                    RenderSettings.ambientIntensity = Mathf.Lerp(ambientIntensity0, ambientIntensity, k);
                }
            }
            ApplyMist();
            if (Time.unscaledTime >= nextGi)
            {
                nextGi = Time.unscaledTime + 0.5f;
                DynamicGI.UpdateEnvironment();
            }
        }

        /// <summary>
        /// 지금 안개와 비슷하게 보이는 지수² 짙기: 지수²면 그대로, 선형이면 25m 앞 흐림이 같게, 지수면 같은 거리에서 같게
        /// </summary>
        public static float MatchingDensity(FogMode mode, float density, float start, float end)
        {
            const float at = 25f;
            float hidden;
            switch (mode)
            {
                case FogMode.ExponentialSquared: return density;
                case FogMode.Exponential: hidden = 1f - Mathf.Exp(-density * at); break;
                default: hidden = end > start ? Mathf.Clamp01((at - start) / (end - start)) : 1f; break;
            }
            hidden = Mathf.Clamp(hidden, 0f, 0.999f);
            return Mathf.Sqrt(-Mathf.Log(1f - hidden)) / at;
        }

        // 송지우님 DawnEnding이 아직 하늘을 바꾸고 있으면 멈춤 (Look 어셈블리라 이름으로 찾음, 파일은 그대로)
        private static void StopDawn()
        {
            foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
                if (b != null && b.GetType().Name == DawnTypeName) b.StopAllCoroutines();
        }

        private static Color GetColor(Material m, int id, Color fallback) => m != null && m.HasProperty(id) ? m.GetColor(id) : fallback;
        private static float GetFloat(Material m, int id, float fallback) => m != null && m.HasProperty(id) ? m.GetFloat(id) : fallback;

        private void ApplyMist()
        {
            float k = IsMidnight ? 1f : Darkness;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(mistColor0, nightMist, k);
            RenderSettings.fogDensity = Mathf.Lerp(mistDensity0, nightMistDensity, k);
        }

        private void LateUpdate()
        {
            if (IsMisted) ApplyMist();
        }

        /// <summary>
        /// 위층부터 창에 불을 켠다 (seconds 동안, 층마다 차단기 소리 한 번, 그 층 창은 무작위 순서로 이어서). 유리탑은 그동안 서서히 밝아짐.
        /// seconds가 0이면 한 번에 다 켬 (기다리지 않음)
        /// </summary>
        public IEnumerator LightUp(float seconds)
        {
            if (!Ready) yield break;
            seconds = Mathf.Max(0f, seconds);
            var rng = new System.Random(seed + 1);
            float perFloor = seconds / rows.Count, total = 0f;
            if (tower != null) tower.SetActive(true);
            SetTower(seconds > 0f ? 0f : 1f);
            for (int f = rows.Count - 1; f >= 0; f--)
            {
                var row = rows[f];
                Shuffle(row, rng);
                if (row.Count > 0) PlayBreaker();
                float spread = perFloor * floorSpread, t = 0f;
                int lit = 0;
                while (true)
                {
                    int want = spread <= 0f ? row.Count : Mathf.Min(row.Count, 1 + Mathf.FloorToInt((row.Count - 1) * Mathf.Clamp01(t / spread)));
                    for (; lit < want; lit++)
                    {
                        if (row[lit] == null || row[lit].activeSelf) continue;
                        row[lit].SetActive(true);
                        LitCount++;
                    }
                    if (t >= perFloor && lit >= row.Count) break;
                    yield return null;
                    t += Time.deltaTime;
                    total += Time.deltaTime;
                    SetTower(seconds > 0f ? total / seconds : 1f);
                }
            }
            SetTower(1f);
        }

        private void SetTower(float level)
        {
            TowerLevel = Mathf.Clamp01(level);
            if (towerMaterial == null) return;
            var c = officeLight * (towerGlow * glow * Mathf.SmoothStep(0f, 1f, TowerLevel));
            c.a = 1f;
            towerMaterial.SetColor(BaseColor, c);
            towerMaterial.color = c;
        }

        private static void Shuffle(List<GameObject> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        // 소등 LightsOut의 구역 소리 (불이 꺼질 때와 같은 차단기 소리). 멀리 있는 건물이라 화면 전체에서 들리게
        private void PlayBreaker()
        {
            var lights = LightsOut.Current != null ? LightsOut.Current : FindAnyObjectByType<LightsOut>();
            var clip = lights != null ? lights.ZoneClip : null;
            float volume = lights != null ? lights.ZoneVolume * breakerVolume : 0f;
            if (clip == null || volume <= 0f) return;
            if (breaker == null)
            {
                breaker = gameObject.AddComponent<AudioSource>();
                breaker.playOnAwake = false;
                breaker.spatialBlend = 0f;
            }
            breaker.pitch = Random.Range(0.92f, 1.08f);
            breaker.PlayOneShot(clip, volume);
        }

        // 외벽마다 칸·층의 창 자리 (생성기 Facade와 같은 규칙: 창 그림 판 = 칸 3m 배수 × 층, 창 가운데 = 칸 가운데·층 바닥 + 1.8m)
        private void Build(Transform mass)
        {
            float[] strength = { 0.7f, 0.95f, 1.2f, 1.1f };
            var shades = new Material[strength.Length];
            for (int i = 0; i < shades.Length; i++)
                shades[i] = Unlit($"EndingWindows_{i} (runtime)", (i == 3 ? warmLight : officeLight) * (strength[i] * glow));
            var parent = new GameObject("Windows").transform;
            parent.SetParent(transform, false);
            var rng = new System.Random(seed);
            foreach (Transform facade in mass)
            {
                if (facade.name == "GlassTower") BuildTower(facade, parent);
                if (facade.name != "Facade") continue;
                var band = facade.Find("WindowBand");
                if (band == null) continue;
                var p = band.localPosition;
                var s = new Vector3(Mathf.Abs(band.localScale.x), Mathf.Abs(band.localScale.y), Mathf.Abs(band.localScale.z));
                int bays = Mathf.RoundToInt(s.x / FacadeKit.Bay);
                if (bays < 1) continue;
                float xs = p.x - s.x * 0.5f;
                int floors = Mathf.Max(1, Mathf.RoundToInt((p.y + s.y * 0.5f) / FacadeKit.FloorHeight));
                // 바깥 방향: 기둥(없으면 받침)이 창 그림 판보다 튀어나온 쪽
                var side = facade.Find("Pier") != null ? facade.Find("Pier") : facade.Find("Base");
                float dz = side != null ? side.localPosition.z - p.z : 0f;
                float o = Mathf.Abs(dz) > 1e-4f ? Mathf.Sign(dz) : 1f;
                float zFace = p.z - o * s.z * 0.5f;
                while (rows.Count < floors) rows.Add(new List<GameObject>());
                var size = new Vector3(WindowWidth, WindowHeight, WindowDepth);
                for (int f = 0; f < floors; f++)
                    for (int i = 0; i < bays; i++)
                    {
                        var local = new Vector3(xs + (i + 0.5f) * FacadeKit.Bay, f * FacadeKit.FloorHeight + WindowCenterY, zFace + o * WindowDepth * 0.5f);
                        var shade = shades[rng.NextDouble() < warmShare ? 3 : rng.Next(3)];
                        rows[f].Add(Box($"Window_{f + 1}F", parent, facade, local, size, shade));
                        WindowCount++;
                    }
            }
        }

        // 정문 위 유리탑: 유리 판 바로 앞(창살 뒤)에 같은 크기 불빛 판
        private void BuildTower(Transform group, Transform parent)
        {
            if (tower != null) return;
            var glass = group.Find("Glass");
            if (glass == null) return;
            var mullion = group.Find("Mullion");
            float dz = mullion != null ? mullion.localPosition.z - glass.localPosition.z : 0f;
            float o = Mathf.Abs(dz) > 1e-4f ? Mathf.Sign(dz) : 1f;
            var s = new Vector3(Mathf.Abs(glass.localScale.x), Mathf.Abs(glass.localScale.y), Mathf.Abs(glass.localScale.z));
            towerMaterial = Unlit("EndingWindows_Tower (runtime)", Color.black);
            if (towerMaterial == null) return;
            var local = glass.localPosition + new Vector3(0f, 0f, o * (s.z * 0.5f + 0.005f));
            tower = Box("Tower", parent, group, local, new Vector3(s.x, s.y, 0.01f), towerMaterial);
        }

        // 꺼 둔 상자 하나 (충돌체·그림자 없음). local·size는 space 기준
        private static GameObject Box(string name, Transform parent, Transform space, Vector3 local, Vector3 size, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(space.TransformPoint(local), space.rotation);
            go.transform.localScale = Vector3.Scale(size, space.lossyScale);
            go.AddComponent<MeshFilter>().sharedMesh = FacadeKit.Cube;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        // 빛을 받지 않는 단색 (URP Unlit — 생성기 Glow 재질이 써서 빌드에 들어 있음). 없으면 URP Lit 단색
        private Material Unlit(string name, Color color)
        {
            color.a = 1f;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material m;
            if (shader != null)
            {
                m = new Material(shader) { name = name };
                if (m.HasProperty(BaseColor)) m.SetColor(BaseColor, color);
                m.color = color;
            }
            else m = FacadeKit.Solid(name, color);
            if (m != null) owned.Add(m);
            return m;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Current = null;

        // 게임 씬(층 루트 + 층 진행)을 불러오면 붙인다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindAnyObjectByType<EndingWindows>() != null || FindAnyObjectByType<PatrolRun>() == null) return;
            if (GameObject.Find(LowerFloors.FloorRootName) == null) return;
            var go = new GameObject("EndingWindows (runtime)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<EndingWindows>();
        }
    }
}
