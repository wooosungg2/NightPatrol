using System.Collections;
using System.Collections.Generic;
using NightPatrol.Exterior;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/03 엔딩: 불 꺼진 건물을 보려고 뒤돌면 해가 갑자기 없어지고(00시) 위층부터 창에 불이 켜진다.
    // 12/04: 정문 밖을 걸을 때마다 새벽이 밤으로 돌아가고(BeginDusk·Dusk), 다 어두워진 뒤 뒤돌면 불이 켜진다.
    // 창 자리는 생성기 1층 건물(Building_Mass)의 외벽(Facade)에서 읽는다 — 칸 3m, 층 3.6m, 창 가운데 = 층 바닥 + 1.8m
    public class EndingWindowsTests
    {
        // 송지우님 DawnEnding처럼 매 프레임 하늘·주변광을 바꾸고 해를 만든다 (EndingWindows는 형식 이름으로 찾아 멈춤)
        private sealed class DawnEnding : MonoBehaviour
        {
            public Material sky;
            public Light sun;
            public readonly Color warm = new Color(0.56f, 0.52f, 0.5f);

            private void Start() => StartCoroutine(Play());

            private IEnumerator Play()
            {
                var go = new GameObject("Dawn_Sun (runtime)");
                go.transform.SetParent(transform, false);
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
                go.AddComponent<AudioSource>();
                RenderSettings.sun = sun;
                while (true)
                {
                    RenderSettings.skybox = sky;
                    RenderSettings.ambientLight = warm;
                    yield return null;
                }
            }
        }

        private readonly List<GameObject> created = new List<GameObject>();
        private readonly List<Object> assets = new List<Object>();
        private Material skybox;
        private Light sun;
        private AmbientMode ambientMode;
        private Color ambientSky, ambientEquator, ambientGround;
        private float ambientIntensity;
        private bool fog;
        private FogMode fogMode;
        private Color fogColor;
        private float fogDensity, fogStart, fogEnd;

        [SetUp]
        public void SetUp()
        {
            skybox = RenderSettings.skybox;
            sun = RenderSettings.sun;
            ambientMode = RenderSettings.ambientMode;
            ambientSky = RenderSettings.ambientSkyColor;
            ambientEquator = RenderSettings.ambientEquatorColor;
            ambientGround = RenderSettings.ambientGroundColor;
            ambientIntensity = RenderSettings.ambientIntensity;
            fog = RenderSettings.fog;
            fogMode = RenderSettings.fogMode;
            fogColor = RenderSettings.fogColor;
            fogDensity = RenderSettings.fogDensity;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created)
                if (go != null) Object.DestroyImmediate(go);
            created.Clear();
            RenderSettings.skybox = skybox;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;
            RenderSettings.ambientIntensity = ambientIntensity;
            RenderSettings.fog = fog;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            foreach (var a in assets)
                if (a != null) Object.DestroyImmediate(a);
            assets.Clear();
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        /// <summary>
        /// 생성기 1층 건물 흉내: 층 루트/GroundFloor_1F/Building_Mass 아래 북쪽 외벽(x 0~9 칸 3개, 바깥 +Z, 면 z 10)·남쪽 외벽(칸 2개, 바깥 −Z, 면 z −5)·
        /// 정문 위 유리탑(창살이 +Z 쪽). 북쪽 1층 첫 칸에만 생성기가 켜 둔 창(WinLit). 높이는 생성기와 같이 꼭대기 18m = 5개 층
        /// </summary>
        internal static GameObject Building(out Renderer winLit)
        {
            var root = new GameObject(LowerFloors.FloorRootName);
            var ground = Child(root.transform, "GroundFloor_1F", Vector3.zero, Vector3.one);
            var mass = Child(ground, "Building_Mass", Vector3.zero, Vector3.one);
            winLit = Facade(mass, 3, 10f, +1f, true);
            Facade(mass, 2, -5f, -1f, false);
            var tower = Child(mass, "GlassTower", Vector3.zero, Vector3.one);
            Child(tower, "Glass", new Vector3(12f, 10.8f, 10.03f), new Vector3(4f, 14.4f, 0.04f));
            Child(tower, "Mullion", new Vector3(10f, 10.8f, 10.07f), new Vector3(0.06f, 14.4f, 0.06f));
            return root;
        }

        // 생성기 Facade와 같은 자리·크기: 받침, 창 그림 판(받침 위 ~ 17.7m, 벽면에서 2cm), 칸 경계마다 기둥
        private static Renderer Facade(Transform mass, int bays, float zFace, float outward, bool withLit)
        {
            var g = Child(mass, "Facade", Vector3.zero, Vector3.one);
            float w = bays * 3f, o = outward;
            Child(g, "Base", new Vector3(w * 0.5f, 0.5f, zFace + o * 0.04f), new Vector3(w, 1f, 0.08f));
            Child(g, "WindowBand", new Vector3(w * 0.5f, (1f + 17.7f) * 0.5f, zFace + o * 0.01f), new Vector3(w, 16.7f, 0.02f));
            for (int i = 0; i <= bays; i++)
                Child(g, "Pier", new Vector3(i * 3f, 9.35f, zFace + o * 0.06f), new Vector3(0.38f, 16.7f, 0.12f));
            if (!withLit) return null;
            var lit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lit.name = "WinLit";
            Object.DestroyImmediate(lit.GetComponent<Collider>());
            lit.transform.SetParent(g, false);
            lit.transform.localPosition = new Vector3(1.5f, 1.8f, zFace + o * 0.0175f);
            lit.transform.localScale = new Vector3(2.1f, 1.5f, 0.035f);
            return lit.GetComponent<Renderer>();
        }

        private static Transform Child(Transform parent, string name, Vector3 local, Vector3 scale)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            t.localScale = scale;
            return t;
        }

        private static MeshRenderer BoxAt(IEnumerable<MeshRenderer> boxes, Vector3 position)
        {
            foreach (var b in boxes)
                if ((b.transform.position - position).sqrMagnitude < 1e-6f) return b;
            return null;
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(target, value);

        private static void AssertColor(Color expected, Color actual, string message) =>
            Assert.That(Vector4.Distance(expected, actual), Is.LessThan(1e-3f), $"{message}: {actual}");

        private static IEnumerator RunThen(IEnumerator routine, System.Action done)
        {
            yield return routine;
            done();
        }

        [Test]
        public void Prepare_PutsAnOffWindowOnEveryBayAndFloor_AndDarkensTheLitOnes()
        {
            created.Add(Building(out var winLit));
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            Assert.IsTrue(windows.Prepare());
            Assert.AreEqual(5, windows.Floors, "창 그림 판 위 끝 17.7m = 5개 층");
            Assert.AreEqual((3 + 2) * 5, windows.WindowCount, "칸마다·층마다");
            Assert.AreEqual(5, windows.WindowsOnFloor(1));
            Assert.AreEqual(5, windows.WindowsOnFloor(5));
            Assert.AreEqual(0, windows.WindowsOnFloor(6));
            Assert.AreEqual(0, windows.LitCount);
            Assert.IsFalse(winLit.enabled, "생성기가 켜 둔 창도 꺼서 건물이 다 어두움");
            Assert.AreEqual(1, windows.HiddenLitCount);
            Assert.IsTrue(windows.HasTower);
            Assert.IsTrue(windows.Prepare(), "두 번째는 그대로");
            Assert.AreEqual(25, windows.WindowCount, "다시 만들지 않음");

            var boxes = windows.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(25 + 1, boxes.Length, "창 + 유리탑");
            foreach (var b in boxes)
            {
                Assert.IsFalse(b.gameObject.activeSelf, "처음엔 다 꺼 둠");
                Assert.IsNull(b.GetComponent<Collider>(), "충돌체 없음 (촬영 가림·이동에 안 걸림)");
                Assert.AreEqual(ShadowCastingMode.Off, b.shadowCastingMode);
            }
            var first = BoxAt(boxes, new Vector3(1.5f, 1.8f, 10.0175f));
            Assert.IsNotNull(first, "북쪽 1층 첫 칸 = 생성기 WinLit 자리");
            Assert.AreEqual(new Vector3(2.1f, 1.5f, 0.035f), first.transform.lossyScale, "창 그림의 창 크기");
            Assert.IsNotNull(BoxAt(boxes, new Vector3(7.5f, 4 * 3.6f + 1.8f, 10.0175f)), "북쪽 5층 셋째 칸");
            Assert.IsNotNull(BoxAt(boxes, new Vector3(4.5f, 1.8f, -5.0175f)), "남쪽은 바깥(−Z)으로 나옴");
            Assert.IsNotNull(BoxAt(boxes, new Vector3(12f, 10.8f, 10.055f)), "유리탑: 유리 판 바로 앞, 창살 뒤");
        }

        [Test]
        public void Prepare_WithoutTheBuilding_IsNotReady()
        {
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("엔딩 창 불빛 없이 진행"));
            Assert.IsFalse(windows.Prepare(), "건물이 없으면 퇴근 연출은 정문 앞에서 휴대폰만");
            Assert.IsFalse(windows.Ready);
            Assert.IsFalse(windows.LightUp(0f).MoveNext(), "켤 것이 없음");
        }

        [Test]
        public void LightUp_WithNoTime_LightsEveryWindowAndTheTowerAtOnce()
        {
            created.Add(Building(out _));
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            windows.Prepare();
            Assert.IsFalse(windows.LightUp(0f).MoveNext(), "기다리지 않음");
            Assert.AreEqual(windows.WindowCount, windows.LitCount);
            for (int f = 1; f <= windows.Floors; f++)
                Assert.AreEqual(windows.WindowsOnFloor(f), windows.LitOnFloor(f), $"{f}층");
            Assert.AreEqual(1f, windows.TowerLevel);
        }

        [UnityTest]
        public IEnumerator LightUp_StartsFromTheTopFloor_AndEndsWithEverythingOn()
        {
            created.Add(Building(out _));
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            windows.Prepare();
            bool done = false;
            windows.StartCoroutine(RunThen(windows.LightUp(1f), () => done = true));
            yield return null;
            Assert.Greater(windows.LitOnFloor(5), 0, "5층부터 (차단기 소리와 함께 첫 창은 바로)");
            Assert.AreEqual(0, windows.LitOnFloor(1), "1층은 마지막");
            Assert.Less(windows.LitCount, windows.WindowCount, "한 번에 다 켜지지 않음");
            Assert.Less(windows.TowerLevel, 1f, "유리탑은 서서히");
            float until = Time.realtimeSinceStartup + 5f;
            while (!done && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(done, "1초 남짓이면 끝남");
            Assert.AreEqual(windows.WindowCount, windows.LitCount, "다 켜짐");
            Assert.AreEqual(1f, windows.TowerLevel);
        }

        [UnityTest]
        public IEnumerator Midnight_StopsTheDawn_TurnsItsSunOff_AndBringsBackTheNightSky()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var night = new Material(shader) { name = "Night" };
            var dawnSky = new Material(shader) { name = "Dawn" };
            assets.Add(night);
            assets.Add(dawnSky);
            var dark = new Color(0.05f, 0.06f, 0.08f, 1f);
            RenderSettings.skybox = night;
            RenderSettings.sun = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = dark;

            created.Add(Building(out _));
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            windows.Prepare();   // 클리어 때: 밤을 기억
            var dawn = New("FloorGenerator").AddComponent<DawnEnding>();
            dawn.sky = dawnSky;
            yield return null;
            yield return null;
            Assert.AreEqual(dawnSky, RenderSettings.skybox, "새벽이 하늘을 바꾸는 중");
            Assert.AreEqual(dawn.sun, RenderSettings.sun);

            windows.Midnight();
            Assert.IsTrue(windows.IsMidnight);
            Assert.AreEqual(night, RenderSettings.skybox, "밤하늘로");
            Assert.IsNull(RenderSettings.sun, "클리어 때처럼 해 없음");
            Assert.IsFalse(dawn.sun.enabled, "새벽 해가 꺼짐");
            Assert.AreEqual(AmbientMode.Flat, RenderSettings.ambientMode);
            Assert.That(Vector4.Distance(dark, RenderSettings.ambientLight), Is.LessThan(1e-3f), "밤 주변광으로");
            yield return null;
            yield return null;
            Assert.AreEqual(night, RenderSettings.skybox, "새벽 연출이 멈춰 다시 바꾸지 않음");
            Assert.That(Vector4.Distance(dark, RenderSettings.ambientLight), Is.LessThan(1e-3f));
        }

        // 해 쪽 방향 (높이·방위 °)
        private static Vector3 SunDirection(float elevation, float azimuth)
        {
            float e = elevation * Mathf.Deg2Rad, a = azimuth * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }

        // 해 높이 (°, 빛이 오는 쪽)
        private static float Elevation(Light light) => Mathf.Asin(Mathf.Clamp(-light.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        // 12/04 사용자: 정문 밖을 한 걸음 걸을 때마다 새벽이 밤으로 돌아감 — 하늘(복사본) 색·노출이 밤하늘 쪽으로, 새벽 해는 약해지며 지평선 아래로,
        // 아침 소리는 작아지고, 주변광은 클리어 때의 밤으로, 안개는 지금 안개(복도 분위기)와 비슷한 지수²에서 짙고 어두운 밤 안개로.
        // 1이면 자정 (밤하늘 재질, 해 끔). 복도 분위기가 안개를 다시 써도 매 프레임 유지, 없어지면 전의 안개로
        [UnityTest]
        public IEnumerator Dusk_TurnsTheDawnBackToNight_StepByStep_AndHoldsTheNightMist()
        {
            var shader = Shader.Find("Skybox/Procedural");
            Assume.That(shader, Is.Not.Null, "기본 하늘 셰이더 (Floor5 NightSky와 같은 것)");
            var nightTint = new Color(0.05f, 0.07f, 0.13f, 1f);
            var dawnTint = new Color(0.42f, 0.46f, 0.58f, 1f);
            var night = new Material(shader) { name = "Night" };
            night.SetColor("_SkyTint", nightTint);
            night.SetFloat("_Exposure", 0.12f);
            night.SetFloat("_AtmosphereThickness", 0.35f);
            var dawnSky = new Material(shader) { name = "Dawn" };
            dawnSky.SetColor("_SkyTint", dawnTint);
            dawnSky.SetFloat("_Exposure", 0.42f);
            dawnSky.SetFloat("_AtmosphereThickness", 0.9f);
            assets.Add(night);
            assets.Add(dawnSky);
            var dark = new Color(0.3f, 0.31f, 0.34f, 1f);
            RenderSettings.skybox = night;
            RenderSettings.sun = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = dark;
            var hallFog = new Color(0.1f, 0.11f, 0.14f, 1f);   // 복도 분위기(AtmosphereLook)의 엔딩 안개: 선형 8~70m
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = hallFog;
            RenderSettings.fogStartDistance = 8f;
            RenderSettings.fogEndDistance = 70f;

            created.Add(Building(out _));
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            windows.Prepare();   // 클리어 때: 밤을 기억
            var nightMist = new Color(0.035f, 0.04f, 0.055f, 1f);
            SetField(windows, "nightMist", nightMist);
            SetField(windows, "nightMistDensity", 0.028f);
            SetField(windows, "sunsetElevation", -12f);
            var dawn = New("FloorGenerator").AddComponent<DawnEnding>();
            dawn.sky = dawnSky;
            yield return null;
            yield return null;
            Assert.AreEqual(dawnSky, RenderSettings.skybox, "새벽이 하늘을 바꾸는 중");
            dawn.sun.intensity = 0.35f;
            dawn.sun.transform.rotation = Quaternion.LookRotation(-SunDirection(3f, 40f), Vector3.up);   // 지평선 위 3°
            var morning = dawn.sun.GetComponent<AudioSource>();
            morning.volume = 0.5f;
            Assert.IsFalse(windows.IsMisted);

            windows.BeginDusk();   // 정문 밖을 걷기 시작
            Assert.IsTrue(windows.IsMisted);
            Assert.AreEqual(0f, windows.Darkness);
            var sky = RenderSettings.skybox;
            Assert.AreNotEqual(dawnSky, sky, "하늘은 복사본 (원본 재질은 안 바뀜)");
            Assert.AreEqual(0.42f, sky.GetFloat("_Exposure"), 1e-4f, "처음엔 지금 새벽 그대로");
            Assert.IsTrue(RenderSettings.fog);
            Assert.AreEqual(FogMode.ExponentialSquared, RenderSettings.fogMode, "지수²: 가까운 곳은 맑고 멀수록 짙게");
            AssertColor(hallFog, RenderSettings.fogColor, "지금 안개 색에서 시작");
            float mist0 = EndingWindows.MatchingDensity(FogMode.Linear, 0f, 8f, 70f);
            Assert.AreEqual(mist0, RenderSettings.fogDensity, 1e-5f, "지금 안개와 비슷하게 보이는 짙기에서 시작");
            yield return null;
            Assert.AreEqual(sky, RenderSettings.skybox, "새벽 연출이 멈춰 하늘을 다시 바꾸지 않음");

            windows.Dusk(0.5f);
            Assert.AreEqual(0.5f, windows.Darkness);
            Assert.IsFalse(windows.IsMidnight);
            Assert.AreEqual(Mathf.Lerp(0.42f, 0.12f, 0.5f), sky.GetFloat("_Exposure"), 1e-4f, "하늘이 밤하늘 쪽으로 반");
            AssertColor(Color.Lerp(dawnTint, nightTint, 0.5f), sky.GetColor("_SkyTint"), "하늘 색도 반");
            Assert.AreEqual(0.42f, dawnSky.GetFloat("_Exposure"), 1e-4f, "원본 새벽 하늘 재질은 그대로");
            Assert.AreEqual(0.175f, dawn.sun.intensity, 1e-4f, "해가 약해짐");
            Assert.AreEqual(Mathf.Lerp(3f, -12f, 0.5f), Elevation(dawn.sun), 0.05f, "해가 지평선 쪽으로 내려감");
            Assert.AreEqual(0.25f, morning.volume, 1e-4f, "아침 소리가 작아짐");
            AssertColor(Color.Lerp(dawn.warm, dark, 0.5f), RenderSettings.ambientLight, "주변광이 밤 쪽으로");
            AssertColor(Color.Lerp(hallFog, nightMist, 0.5f), RenderSettings.fogColor, "안개가 어두워짐");
            Assert.AreEqual(Mathf.Lerp(mist0, 0.028f, 0.5f), RenderSettings.fogDensity, 1e-5f, "안개가 짙어짐");

            windows.Dusk(1f);
            Assert.IsTrue(windows.IsMidnight, "다 어두워지면 자정");
            Assert.AreEqual(night, RenderSettings.skybox, "밤하늘 재질로");
            Assert.IsNull(RenderSettings.sun, "클리어 때처럼 해 없음");
            Assert.IsFalse(dawn.sun.enabled, "새벽 해가 꺼짐");
            AssertColor(dark, RenderSettings.ambientLight, "밤 주변광");
            AssertColor(nightMist, RenderSettings.fogColor, "어두운 밤 안개");
            Assert.AreEqual(0.028f, RenderSettings.fogDensity, 1e-5f);

            RenderSettings.fogMode = FogMode.Linear;   // 복도 분위기(AtmosphereLook)가 다시 써도
            RenderSettings.fogColor = Color.red;
            yield return null;
            Assert.AreEqual(FogMode.ExponentialSquared, RenderSettings.fogMode, "매 프레임 유지");
            AssertColor(nightMist, RenderSettings.fogColor, "매 프레임 유지");

            Object.DestroyImmediate(windows.gameObject);
            Assert.IsTrue(RenderSettings.fog, "없어지면 전의 안개로");
            Assert.AreEqual(FogMode.Linear, RenderSettings.fogMode);
            AssertColor(hallFog, RenderSettings.fogColor, "전의 안개 색");
        }

        // 지수² 안개(f = e^-(짙기·거리)²)로 바꿀 때 지금 안개와 25m 앞 흐림이 같은 짙기
        [Test]
        public void MatchingDensity_HidesAsMuchAt25Meters_AsTheFogItReplaces()
        {
            float Hidden(float density) => 1f - Mathf.Exp(-(density * 25f) * (density * 25f));
            Assert.AreEqual(0.03f, EndingWindows.MatchingDensity(FogMode.ExponentialSquared, 0.03f, 0f, 0f), 1e-6f, "지수²면 그대로");
            Assert.AreEqual((25f - 8f) / (70f - 8f), Hidden(EndingWindows.MatchingDensity(FogMode.Linear, 0f, 8f, 70f)), 1e-4f, "선형");
            Assert.AreEqual(1f - Mathf.Exp(-0.02f * 25f), Hidden(EndingWindows.MatchingDensity(FogMode.Exponential, 0.02f, 0f, 0f)), 1e-4f, "지수");
            Assert.AreEqual(0f, EndingWindows.MatchingDensity(FogMode.Linear, 0f, 30f, 70f), 1e-6f, "25m 안이 맑으면 0");
            Assert.That(EndingWindows.MatchingDensity(FogMode.Linear, 0f, 0f, 10f), Is.GreaterThan(0f).And.LessThan(1f), "25m 앞이 다 가려져도 끝이 있는 값");
        }

        // 12/04 사용자: 엔딩이 너무 밝음 → 창 불빛은 흰색 언저리(Glow 1.4): 밝은 칸만 엔딩 블룸(문턱 1.05)으로 안개 속에서 번지고 어두운 칸은 번지지 않음
        [Test]
        public void Windows_GlowAroundWhite_SoTheBrighterOnesBloomInTheMist()
        {
            created.Add(Building(out _));
            var windows = New("EndingWindows").AddComponent<EndingWindows>();
            windows.Prepare();
            int checkedWindows = 0, blooming = 0;
            foreach (var r in windows.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.gameObject.name == "Tower") continue;
                var c = r.sharedMaterial.color;
                float brightest = Mathf.Max(c.r, c.g, c.b);
                Assert.That(brightest, Is.InRange(0.9f, 2f), $"{r.gameObject.name}: {c}");
                if (brightest > 1.05f) blooming++;
                checkedWindows++;
            }
            Assert.AreEqual(windows.WindowCount, checkedWindows);
            Assert.Greater(blooming, 0, "밝은 칸은 번짐");
        }
    }
}
