using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightPatrol.Exterior
{
    /// <summary>
    /// 광장 건너편 벽돌 공학관에 몸통을 채운다 (12/03 사용자: 건물 안에서 창으로 옆쪽을 보면 겉면만 있고 텅 빔).
    /// 생성기(송지우님 Ground1FProps.BrickBuilding)는 1층 정문 밖에서 보이는 앞면 판(두께 30cm)만 만든다. 위층 창에서는 비스듬히 보이므로
    /// 앞면 뒤로 depth만큼 건물 덩어리와 옆면·뒷면 외벽(앞면과 같은 재질의 창 그림·벽돌 기둥·받침·위 띠, 모서리 기둥)을 실행 중에 붙인다.
    /// 앞면 묶음의 자식으로 붙어 바깥 땅과 같이 층마다 내려간다. 충돌체·그림자 없음. 생성기 파일·씬은 그대로이고, 게임 씬을 불러오면 스스로 붙는다
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OppositeBuilding : MonoBehaviour
    {
        /// <summary>생성기가 만드는 맞은편 건물 묶음 이름 (자식 Mass = 앞면 판)</summary>
        public const string TargetName = "BrickBuilding";
        /// <summary>붙인 몸통 오브젝트 이름 (맞은편 건물 묶음의 자식)</summary>
        public const string BodyName = "Body (runtime)";

        // 앞면(생성기)과 같은 치수: 받침 1m·8cm, 위 띠 30cm·12cm, 창 그림 판 3cm 앞, 벽돌 기둥 38cm·12cm
        private const float BaseHeight = 1f, BaseProtrude = 0.08f;
        private const float CapHeight = 0.3f, CapProtrude = 0.12f;
        private const float BandOffset = 0.03f;
        private const float PierWidth = 0.38f, PierProtrude = 0.12f;
        private const float CornerSize = 0.42f;
        private const float Inset = 0.1f;

        [Tooltip("앞면 뒤로 건물 깊이 (m). 3m 칸의 배수면 옆면 창·기둥이 고르게 섬")]
        [SerializeField, Min(3f)] private float depth = 15f;
        [Tooltip("지붕(몸통) 색 — 옆면·뒷면 외벽에 가려 위에서만 보임")]
        [SerializeField] private Color roofColor = new Color(0.14f, 0.13f, 0.13f);
        [Tooltip("앞면 재질을 못 찾았을 때: 창 그림 대신 벽 색")]
        [SerializeField] private Color wallColor = new Color(0.30f, 0.24f, 0.22f);
        [Tooltip("앞면 재질을 못 찾았을 때: 받침·위 띠 색")]
        [SerializeField] private Color bandColor = new Color(0.80f, 0.79f, 0.76f);
        [Tooltip("앞면 재질을 못 찾았을 때: 벽돌 기둥 색")]
        [SerializeField] private Color pierColor = new Color(0.60f, 0.34f, 0.24f);

        private readonly List<Transform> bodies = new List<Transform>();
        private readonly List<Object> owned = new List<Object>();

        /// <summary>붙인 몸통들 (맞은편 건물마다 하나)</summary>
        public IReadOnlyList<Transform> Bodies => bodies;
        /// <summary>앞면 뒤로 건물 깊이 (m)</summary>
        public float Depth => depth;

        private void Start() => Complete();

        private void OnDestroy()
        {
            foreach (var body in bodies)
                if (body != null) Destroy(body.gameObject);
            bodies.Clear();
            foreach (var o in owned)
                if (o != null) Destroy(o);
            owned.Clear();
        }

        /// <summary>씬의 맞은편 건물마다 몸통을 붙인다 (이미 붙은 건물은 건너뜀). 붙인 수</summary>
        public int Complete()
        {
            int count = 0;
            foreach (var building in FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (building == null || building.name != TargetName || building.Find(BodyName) != null) continue;
                var body = Build(building);
                if (body == null) continue;
                bodies.Add(body);
                count++;
            }
            return count;
        }

        // 앞면 판(Mass) 크기에서 몸통·옆면·뒷면을 만든다 (맞은편 건물 묶음 기준 좌표: 바닥 y = 0, 앞면이 -Z를 봄)
        private Transform Build(Transform building)
        {
            var mass = building.Find("Mass");
            if (mass == null) return null;
            Vector3 c = mass.localPosition, s = mass.localScale;
            float w = Mathf.Abs(s.x), h = Mathf.Abs(s.y), t = Mathf.Abs(s.z);
            if (w < 3f || h < 3f) return null;
            float x0 = c.x - w * 0.5f, x1 = c.x + w * 0.5f;
            float zFront = c.z - t * 0.5f, zSlab = c.z + t * 0.5f;
            float zBack = zFront + Mathf.Max(depth, t + 1f);

            var facade = MaterialOf(building, "WindowBand");
            var wall = facade != null ? facade : Own(FacadeKit.Solid("OppositeBuilding_Wall (runtime)", wallColor));
            var pier = MaterialOf(building, "Pier");
            if (pier == null) pier = Own(FacadeKit.Solid("OppositeBuilding_Pier (runtime)", pierColor, wall));
            var baseStone = MaterialOf(building, "Base");
            if (baseStone == null) baseStone = Own(FacadeKit.Solid("OppositeBuilding_Base (runtime)", bandColor, wall));
            var cap = MaterialOf(building, "Cap");
            if (cap == null) cap = baseStone;
            var roof = Own(FacadeKit.Solid("OppositeBuilding_Roof (runtime)", roofColor, wall));

            var sides = new[]
            {
                new FacadeRun { AlongX = false, Line = x0, From = zFront, To = zBack, Outward = -1 },   // 서쪽 옆면
                new FacadeRun { AlongX = false, Line = x1, From = zFront, To = zBack, Outward = +1 },   // 동쪽 옆면
                new FacadeRun { AlongX = true, Line = zBack, From = x0, To = x1, Outward = +1 },        // 뒷면
            };
            var panels = new List<(FacadeRun, float, float, float)>();
            var piers = new List<(Vector3, Vector3)>();
            var bases = new List<(Vector3, Vector3)>();
            var caps = new List<(Vector3, Vector3)>();
            foreach (var r in sides)
            {
                var n = r.Normal;
                float mid = (r.From + r.To) * 0.5f;
                panels.Add((r, r.Line + r.Outward * BandOffset, BaseHeight, h - CapHeight));
                bases.Add((r.Point(mid, BaseHeight * 0.5f) + n * (BaseProtrude * 0.5f), Size(r, r.Length + BaseProtrude * 2f, BaseHeight, BaseProtrude)));
                caps.Add((r.Point(mid, h - CapHeight * 0.5f) + n * (CapProtrude * 0.5f), Size(r, r.Length + CapProtrude * 2f, CapHeight, CapProtrude)));
                // 기둥은 3m 배수 자리 (창 그림 칸 경계와 같음), 모서리 기둥 근처는 뺌
                float first = Mathf.Ceil((r.From + 0.5f) / FacadeKit.Bay) * FacadeKit.Bay;
                for (float a = first; a < r.To - 0.5f; a += FacadeKit.Bay)
                    piers.Add((r.Point(a, h * 0.5f) + n * (PierProtrude * 0.5f), Size(r, PierWidth, h - 1f, PierProtrude)));
            }
            foreach (var (x, z) in new[] { (x0, zFront), (x1, zFront), (x0, zBack), (x1, zBack) })
                piers.Add((new Vector3(x, (h - CapHeight) * 0.5f, z), new Vector3(CornerSize, h - CapHeight, CornerSize)));
            float bodyTop = h - 0.05f;
            var core = new List<(Vector3, Vector3)>
            {
                (new Vector3((x0 + x1) * 0.5f, bodyTop * 0.5f, (zSlab + zBack - Inset) * 0.5f), new Vector3(w - Inset * 2f, bodyTop, zBack - Inset - zSlab)),
            };

            var body = new GameObject(BodyName).transform;
            body.SetParent(building, false);
            FacadeKit.Show(body, "Mass", Own(FacadeKit.CombineBoxes("OppositeBuilding_Mass (runtime)", core)), roof);
            FacadeKit.Show(body, "Facade", Own(FacadeKit.FacadeQuads("OppositeBuilding_Facade (runtime)", panels)), wall, baseMapOne: facade != null);
            FacadeKit.Show(body, "Piers", Own(FacadeKit.CombineBoxesMeters("OppositeBuilding_Piers (runtime)", piers)), pier, FacadeKit.MeterTiling(pier));
            FacadeKit.Show(body, "Base", Own(FacadeKit.CombineBoxesMeters("OppositeBuilding_Base (runtime)", bases)), baseStone, FacadeKit.MeterTiling(baseStone));
            FacadeKit.Show(body, "Cap", Own(FacadeKit.CombineBoxesMeters("OppositeBuilding_Cap (runtime)", caps)), cap, FacadeKit.MeterTiling(cap));
            return body;
        }

        private static Material MaterialOf(Transform building, string child)
        {
            var t = building.Find(child);
            var r = t != null ? t.GetComponent<MeshRenderer>() : null;
            return r != null ? r.sharedMaterial : null;
        }

        private T Own<T>(T o) where T : Object
        {
            if (o != null) owned.Add(o);
            return o;
        }

        private static Vector3 Size(FacadeRun r, float along, float height, float depthAcross) =>
            r.AlongX ? new Vector3(along, height, depthAcross) : new Vector3(depthAcross, height, along);

        // 맞은편 건물이 있는 씬을 불러오면 붙인다 (게임 씬 Floor5의 바깥 땅 Campus_Ground 아래)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindAnyObjectByType<OppositeBuilding>() != null) return;
            var target = GameObject.Find(TargetName);
            if (target == null || target.scene != scene) return;
            var go = new GameObject("OppositeBuilding (runtime)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<OppositeBuilding>();
        }
    }
}
