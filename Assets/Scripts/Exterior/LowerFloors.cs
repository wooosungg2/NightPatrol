using System.Collections.Generic;
using NightPatrol.Run;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightPatrol.Exterior
{
    /// <summary>
    /// 5~2층 창밖의 아래층 외벽 (12/03 사용자: 창밖을 보면 우리 건물 아래층이 없음).
    /// 게임은 한 층짜리 맵을 층마다 다시 쓰고 바깥 땅(GroundLevelFollower)만 층 높이만큼 내려가서, 지금 층 바닥과 땅 사이가 비어 있었다.
    /// 지금 층 바닥 판들의 윤곽선을 따라 땅까지 외벽을 채운다: 창 그림(생성기의 M_Gen_Facade, 3m × 3.6m에 창 하나),
    /// 바깥으로 튀어나온 층 사이 띠와 창턱(안에서 내려다볼 때 층마다 선이 보여 높이가 느껴지게), 칸마다 벽돌 기둥.
    /// 층에 맞춰 보이는 층 수만 바뀐다 (5층 4개 층 ~ 2층 1개 층, 1층·클리어는 숨김 — 1층은 생성기의 Building_Mass).
    /// 12/03 사용자 (창으로 옆에서 보면 뼈대만 있고 텅 빔): 창 그림 판이 뒤집혀 바깥에서 안 보이던 것을 고쳤고(FacadeKit),
    /// 선이 모서리에서 옆 선의 실제 면까지 이어지게 하고(모서리 틈), 짧은 꺾임도 벽으로 두고, 안쪽에 어두운 면을 덧대 어느 틈으로 봐도 속이 비어 보이지 않는다.
    /// 충돌체·그림자 없음 (촬영 가림·이동에 안 걸림). 게임 씬(FloorGenerator_5F + PatrolRun)을 불러오면 스스로 붙는다
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LowerFloors : MonoBehaviour
    {
        /// <summary>생성기 층 루트 이름</summary>
        public const string FloorRootName = "FloorGenerator_5F";
        /// <summary>아래층 최대 개수 (5층에서 4개)</summary>
        public const int MaxFloorsBelow = 4;
        /// <summary>이보다 짧은 윤곽선은 뺀다 (m). 격자 한 칸(0.5m)짜리 꺾임까지 벽으로 둬야 그 자리가 뚫려 보이지 않음</summary>
        public const float MinRunLength = 0.4f;

        [Tooltip("층 사이 띠가 벽에서 튀어나온 길이 (m)")]
        [SerializeField, Min(0f)] private float bandProtrude = 0.18f;
        [Tooltip("층 사이 띠 높이 (m)")]
        [SerializeField, Min(0.05f)] private float bandHeight = 0.3f;
        [Tooltip("창턱이 튀어나온 길이 (m)")]
        [SerializeField, Min(0f)] private float sillProtrude = 0.14f;
        [Tooltip("창턱 높이 — 그 층 바닥에서 (m)")]
        [SerializeField, Min(0f)] private float sillY = 0.95f;
        [Tooltip("층 사이 띠·창턱 색 (밤에도 선이 보이게 밝은 콘크리트)")]
        [SerializeField] private Color bandColor = new Color(0.80f, 0.79f, 0.76f);
        [Tooltip("벽돌 기둥 색")]
        [SerializeField] private Color pierColor = new Color(0.60f, 0.34f, 0.24f);
        [Tooltip("창 그림을 못 찾았을 때 벽 색")]
        [SerializeField] private Color wallColor = new Color(0.30f, 0.24f, 0.22f);
        [Tooltip("외벽 안쪽 면 색 (모서리·틈으로 들여다봐도 불 꺼진 실내처럼 어둡게)")]
        [SerializeField] private Color insideColor = new Color(0.05f, 0.05f, 0.055f);

        private readonly List<GameObject> floors = new List<GameObject>();
        private readonly List<Object> owned = new List<Object>();
        private PatrolRun run;
        private Transform root;
        private bool built;

        /// <summary>찾은 바깥 윤곽선 (진단·테스트용)</summary>
        public IReadOnlyList<FacadeRun> Runs { get; private set; } = new List<FacadeRun>();
        /// <summary>지금 보이는 아래층 수</summary>
        public int VisibleFloors { get; private set; }

        private void OnEnable()
        {
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            if (run == null) return;
            run.FloorStarted += OnFloorStarted;
            run.Cleared += OnCleared;
        }

        private void OnDisable()
        {
            if (run == null) return;
            run.FloorStarted -= OnFloorStarted;
            run.Cleared -= OnCleared;
        }

        private void Start() => Show(run != null && !run.IsCleared ? run.CurrentFloor : 1);

        private void OnDestroy()
        {
            foreach (var o in owned) if (o != null) Destroy(o);
            owned.Clear();
        }

        private void OnFloorStarted(int floor) => Show(floor);
        private void OnCleared() => Show(1);

        /// <summary>이 층에서 보이는 아래층 수만 켠다 (1층 = 0)</summary>
        public void Show(int floor)
        {
            EnsureBuilt();
            VisibleFloors = Mathf.Clamp(floor - 1, 0, floors.Count);
            for (int k = 0; k < floors.Count; k++)
                if (floors[k] != null) floors[k].SetActive(k < VisibleFloors);
        }

        private void EnsureBuilt()
        {
            if (built) return;
            built = true;
            var rootObject = GameObject.Find(FloorRootName);
            root = rootObject != null ? rootObject.transform : null;
            if (root == null) return;
            var slabs = Slabs(root);
            if (slabs.Count == 0)
            {
                Debug.LogWarning("[LowerFloors] 층 바닥 판을 못 찾아 아래층 외벽 없이 진행", this);
                return;
            }
            float floorY = root.position.y;
            Runs = FacadeKit.OutlineRuns(slabs, 0.5f, 3, MinRunLength);
            Build(floorY);
        }

        // 지금 층 바닥 판 (이름에 Floor, 얇고 높이 0 근처). 1층 구간·바깥 땅은 뺀다
        private static List<Rect> Slabs(Transform root)
        {
            var result = new List<Rect>();
            var ground = root.Find("GroundFloor_1F");
            var campus = root.Find("Campus_Ground");
            float y = root.position.y;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (r == null || !r.enabled || !r.gameObject.name.Contains("Floor")) continue;
                if ((ground != null && r.transform.IsChildOf(ground)) || (campus != null && r.transform.IsChildOf(campus))) continue;
                var b = r.bounds;
                if (b.size.y > 0.4f || b.max.y < y - 0.3f || b.max.y > y + 0.35f || b.size.x < 0.4f || b.size.z < 0.4f) continue;
                result.Add(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
            }
            return result;
        }

        private void Build(float floorY)
        {
            var facadeMaterial = FacadeKit.FindMaterial("WindowBand");
            var wall = facadeMaterial != null ? facadeMaterial : FacadeKit.Solid("LowerFloors_Wall (runtime)", wallColor);
            var band = FacadeKit.Solid("LowerFloors_Band (runtime)", bandColor, facadeMaterial);
            var pier = FacadeKit.Solid("LowerFloors_Pier (runtime)", pierColor, facadeMaterial);
            var inside = FacadeKit.Solid("LowerFloors_Inside (runtime)", insideColor, facadeMaterial);
            if (facadeMaterial == null) owned.Add(wall);
            owned.Add(band);
            owned.Add(pier);
            owned.Add(inside);

            // 한 층 틀 (y = -H ~ 0, 층 바닥 기준): 창 그림 판 + 안쪽 어두운 면 + 층 사이 띠·창턱 + 기둥. 아래층마다 같은 메시를 높이만 바꿔 쓴다
            const float H = FacadeKit.FloorHeight;
            var panels = new List<(FacadeRun, float, float, float)>();
            var bands = new List<(Vector3, Vector3)>();
            var piers = new List<(Vector3, Vector3)>();
            int mask = Physics.DefaultRaycastLayers & ~(1 << LayerMask.NameToLayer("FirstPerson"));
            var faces = new List<float>(Runs.Count);
            foreach (var r in Runs) faces.Add(FaceLine(r, floorY, mask));
            // 모서리에서 옆 선의 실제 면까지 (바깥 모서리의 틈을 메우고, 안쪽 모서리는 옆 면에서 멈춤)
            var spans = FacadeKit.Spans(Runs, faces);
            for (int i = 0; i < Runs.Count; i++)
            {
                var r = Runs[i];
                float face = faces[i];
                var n = r.Normal;
                var span = r;
                span.From = spans[i].from;
                span.To = spans[i].to;
                float mid = (span.From + span.To) * 0.5f;
                panels.Add((span, face + r.Outward * 0.005f, -H, 0f));
                var faceRun = r;
                faceRun.Line = face;
                // 층 사이 띠: 그 층 꼭대기(바로 위층 바닥 아래), 모서리에서 옆 띠와 겹치게 양 끝을 튀어나온 만큼 더 늘림
                var bandCenter = faceRun.Point(mid, -bandHeight * 0.5f) + n * (bandProtrude * 0.5f);
                bands.Add((bandCenter, Size(r, span.Length + bandProtrude * 2f, bandHeight, bandProtrude)));
                // 칸마다 창턱(칸 가운데)과 기둥(칸 경계, 월드 Bay 배수 — 창 그림과 맞음)
                float first = Mathf.Ceil(r.From / FacadeKit.Bay) * FacadeKit.Bay;
                for (float x = first; x <= r.To + 0.001f; x += FacadeKit.Bay)
                {
                    var p = faceRun.Point(x, (-H + 0f - bandHeight) * 0.5f) + n * 0.05f;
                    piers.Add((p, Size(r, 0.36f, H - bandHeight, 0.1f)));
                    float c = x + FacadeKit.Bay * 0.5f;
                    if (c + 1.0f > r.To) continue;
                    var s = faceRun.Point(c, -H + sillY) + n * (sillProtrude * 0.5f);
                    bands.Add((s, Size(r, 2.0f, 0.07f, sillProtrude)));
                }
            }
            var facadeMesh = FacadeKit.FacadeQuads("LowerFloors_Facade (runtime)", panels);
            var insideMesh = FacadeKit.FacadeQuads("LowerFloors_Inside (runtime)", panels, facingIn: true);
            var bandMesh = FacadeKit.CombineBoxes("LowerFloors_Bands (runtime)", bands);
            var pierMesh = FacadeKit.CombineBoxes("LowerFloors_Piers (runtime)", piers);
            owned.Add(facadeMesh);
            owned.Add(insideMesh);
            owned.Add(bandMesh);
            owned.Add(pierMesh);

            for (int k = 1; k <= MaxFloorsBelow; k++)
            {
                var floor = new GameObject($"Below_{k}");
                floor.transform.SetParent(transform, false);
                floor.transform.position = new Vector3(0f, floorY - (k - 1) * H, 0f);
                FacadeKit.Show(floor.transform, "Facade", facadeMesh, wall, baseMapOne: facadeMaterial != null);
                FacadeKit.Show(floor.transform, "Inside", insideMesh, inside);
                FacadeKit.Show(floor.transform, "Bands", bandMesh, band);
                FacadeKit.Show(floor.transform, "Piers", pierMesh, pier);
                floor.SetActive(false);
                floors.Add(floor);
            }
        }

        // 바깥벽의 실제 바깥면: 윤곽선 바깥 3m, 바닥 위 1.2m에서 안쪽으로 레이를 쏴 맞은 곳 (세 군데의 가운데 값). 못 맞히면 윤곽선 + 0.15m
        private static float FaceLine(FacadeRun r, float floorY, int mask)
        {
            var hits = new List<float>();
            var n = r.Normal;
            foreach (float k in new[] { 0.2f, 0.5f, 0.8f })
            {
                float t = Mathf.Lerp(r.From, r.To, k);
                var origin = r.Point(t, floorY + 1.2f) + n * 3f;
                if (!Physics.Raycast(origin, -n, out var hit, 3.6f, mask, QueryTriggerInteraction.Ignore)) continue;
                float at = r.AlongX ? hit.point.z : hit.point.x;
                if (Mathf.Abs(at - r.Line) <= 0.8f) hits.Add(at);
            }
            if (hits.Count == 0) return r.Line + r.Outward * 0.15f;
            hits.Sort();
            return hits[hits.Count / 2];
        }

        private static Vector3 Size(FacadeRun r, float along, float height, float depth) =>
            r.AlongX ? new Vector3(along, height, depth) : new Vector3(depth, height, along);

        // 게임 씬(층 루트 + 층 진행)을 불러오면 붙인다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindAnyObjectByType<LowerFloors>() != null || FindAnyObjectByType<PatrolRun>() == null) return;
            if (GameObject.Find(FloorRootName) == null) return;
            var go = new GameObject("LowerFloors (runtime)");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LowerFloors>();
        }
    }
}
