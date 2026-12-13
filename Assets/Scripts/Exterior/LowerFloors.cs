using System.Collections.Generic;
using NightPatrol.Run;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightPatrol.Exterior
{
    /// <summary>
    /// 재사용하는 순찰 맵에 현재 층의 외장과 위아래층을 붙인다.
    /// 순찰 중에는 건물이 항상 다섯 층이며, 1층 엔딩에서는 씬의 실제 건물이 외관을 담당한다.
    /// 12/03 창밖 외벽 보강. 외장에는 충돌체와 투사 그림자가 없어 이동과 촬영 판정에 걸리지 않는다.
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
        [Tooltip("다음 층 바닥 아래로 보이는 콘크리트 처마의 돌출 길이 (m)")]
        [SerializeField, Min(0f)] private float overhangDepth = 0.48f;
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
        private readonly List<GameObject> upperFloors = new List<GameObject>();
        private readonly List<Object> owned = new List<Object>();
        private GameObject patrolFacade;
        private GameObject upperSlab, roofEdge;
        private (GameObject southWindow, GameObject emergencyDoor) southHall;
        private PatrolRun run;
        // 창이 없는 옆벽 (홀 남쪽·북쪽 창 앞 오목한 자리의 양옆 벽, 12/12 사용자: 실제로는 창 없는 평평한 벽돌 벽). 월드 XZ
        private readonly List<Rect> blankZones = new List<Rect>();
        // 홀 창 선 (월드 z)과 바깥 방향 (남쪽 -1, 북쪽 +1): 이 선 밖으로 튀어나온 두꺼운 칸막이 벽(Corridor_Wall_6 등)을 벽돌 덩어리로 감쌈
        private readonly List<(Rect zone, float line, int outward)> hallLines = new List<(Rect, float, int)>();
        private Transform root;
        private bool built;

        /// <summary>찾은 바깥 윤곽선 (진단·테스트용)</summary>
        public IReadOnlyList<FacadeRun> Runs { get; private set; } = new List<FacadeRun>();
        /// <summary>지금 보이는 아래층 수</summary>
        public int VisibleFloors { get; private set; }

        private void OnEnable()
        {
            run = PatrolRun.Current != null ? PatrolRun.Current : FindAnyObjectByType<PatrolRun>();
            if (built) Show(run != null && !run.IsCleared ? run.CurrentFloor : 1);
            if (run == null) return;
            run.FloorStarted += OnFloorStarted;
            run.Cleared += OnCleared;
        }

        private void OnDisable()
        {
            if (patrolFacade != null) patrolFacade.SetActive(false);
            foreach (var floor in floors) if (floor != null) floor.SetActive(false);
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

        /// <summary>순찰 층의 위아래를 채우고 1층 도착 시 순찰용 외관을 숨긴다.</summary>
        public void Show(int floor)
        {
            EnsureBuilt();
            VisibleFloors = Mathf.Clamp(floor - 1, 0, floors.Count);
            for (int k = 0; k < floors.Count; k++)
                if (floors[k] != null) floors[k].SetActive(k < VisibleFloors);
            if (patrolFacade == null) return;
            patrolFacade.SetActive(floor > 1);
            if (floor <= 1) return;
            int above = MaxFloorsBelow + 1 - floor;
            for (int k = 0; k < upperFloors.Count; k++)
                upperFloors[k].SetActive(k < above);
            upperSlab.SetActive(above > 0);
            roofEdge.SetActive(above <= 0);
            if (southHall.southWindow != null) southHall.southWindow.SetActive(floor != 2);
            if (southHall.emergencyDoor != null) southHall.emergencyDoor.SetActive(floor == 2);
        }

        private void EnsureBuilt()
        {
            if (built) return;
            built = true;
            var rootObject = GameObject.Find(FloorRootName);
            root = rootObject != null ? rootObject.transform : null;
            if (root == null) return;
            var slabs = Slabs(root);
            float floorY = root.position.y;
            var stairWindows = FacadeKit.StairWindows(root, slabs, floorY);
            if (slabs.Count == 0)
            {
                Debug.LogWarning("[LowerFloors] 층 바닥 판을 못 찾아 순찰 외벽 없이 진행", this);
                return;
            }
            Runs = FacadeKit.OutlineRuns(slabs, 0.5f, 3, MinRunLength);
            FindBlankZones();
            Build(floorY, stairWindows);
        }

        private void FindBlankZones()
        {
            blankZones.Clear();
            hallLines.Clear();
            var generator = root.GetComponent<FloorGenerator>();
            var layout = generator != null ? FloorLayoutData.GetLayout(generator.floorNumber) : null;
            if (layout == null) return;
            float backS = 0f, backN = 0f;
            foreach (var row in layout.rows)
            {
                if (row.side == RowSide.MainSouth) backS = Mathf.Max(backS, row.depth);
                if (row.side == RowSide.MainNorth) backN = Mathf.Max(backN, row.depth);
            }
            void Zone(float x0, float x1, float z0, float z1)
            {
                Vector3 a = root.TransformPoint(new Vector3(x0, 0f, z0)), b = root.TransformPoint(new Vector3(x1, 0f, z1));
                blankZones.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z)));
            }
            var hs = layout.hallSouth;
            if (hs.width > 0.5f)
            {
                Zone(hs.xMin - 1.5f, hs.xMax + 1.5f, -backS - 1f, hs.yMin + 0.3f);
                hallLines.Add((blankZones[blankZones.Count - 1], root.TransformPoint(new Vector3(0f, 0f, hs.yMin)).z, -1));
            }
            var hn = layout.hallNorth;
            if (hn.width > 0.5f)
            {
                Zone(hn.xMin - 1.5f, hn.xMax + 1.5f, hn.yMax - 0.3f, hn.yMin + backN + 1f);
                hallLines.Add((blankZones[blankZones.Count - 1], root.TransformPoint(new Vector3(0f, 0f, hn.yMax)).z, +1));
            }
        }

        /// <summary>
        /// 홀 창 선 밖으로 튀어나온 두꺼운 칸막이 벽 (예: 홀과 여자화장실 사이 Corridor_Wall_6, 두께 1.12m)의 바깥 부분을 감싸는 벽돌 덩어리.
        /// 바닥 윤곽에 안 들어가서 위아래층 외벽에는 없고 지금 층에만 회색 벽이 떠 보이므로, 모든 층에 같은 벽돌 덩어리를 둔다.
        /// y = 0 ~ 층 높이 (층 바닥 기준, offset만큼 올림)
        /// </summary>
        private List<(Vector3, Vector3)> FinBoxes(float floorY, float offset)
        {
            var boxes = new List<(Vector3, Vector3)>();
            if (root == null || hallLines.Count == 0) return boxes;
            foreach (Transform piece in root)
            {
                if (!Starts(piece.name, "Corridor_Wall_") || !piece.TryGetComponent<MeshRenderer>(out var r)) continue;
                var b = r.bounds;
                if (b.size.x < 0.5f || b.size.z < 1f) continue;
                foreach (var (zone, line, outward) in hallLines)
                {
                    if (b.center.x < zone.xMin || b.center.x > zone.xMax) continue;
                    float z0, z1;
                    if (outward < 0) { if (b.min.z > line - 0.5f) continue; z0 = b.min.z - 0.03f; z1 = Mathf.Min(b.max.z, line - 0.25f); }
                    else { if (b.max.z < line + 0.5f) continue; z0 = Mathf.Max(b.min.z, line + 0.25f); z1 = b.max.z + 0.03f; }
                    if (z1 <= z0) continue;
                    float x0 = b.min.x - 0.03f, x1 = b.max.x + 0.03f;
                    boxes.Add((new Vector3((x0 + x1) * 0.5f, offset + FacadeKit.FloorHeight * 0.5f, (z0 + z1) * 0.5f),
                               new Vector3(x1 - x0, FacadeKit.FloorHeight, z1 - z0)));
                }
            }
            return boxes;
        }

        private static bool Starts(string name, string prefix) => name.StartsWith(prefix, System.StringComparison.Ordinal);

        /// <summary>창·기둥 없이 평평한 벽돌만 두는 외벽 선인지 (오목한 자리의 옆벽)</summary>
        private bool Blank(FacadeRun r)
        {
            if (r.AlongX) return false;
            foreach (var z in blankZones)
                if (r.Line >= z.xMin && r.Line <= z.xMax && r.From >= z.yMin - 0.6f && r.To <= z.yMax + 0.6f) return true;
            return false;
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

        private void Build(float floorY, IReadOnlyList<Bounds> stairWindows)
        {
            var materialRoot = root.Find("GroundFloor_1F/Building_Mass") ?? root;
            var facade = FacadeKit.FindMaterial("WindowBand", materialRoot);
            var wall = facade != null ? facade : Own(FacadeKit.Solid("PatrolFacade_Wall", wallColor));
            var concrete = FacadeKit.FindMaterial("Cap", materialRoot) ?? Own(FacadeKit.Solid("PatrolFacade_Concrete", bandColor));
            var brick = FacadeKit.FindMaterial("Pier", materialRoot) ?? Own(FacadeKit.Solid("PatrolFacade_Brick", pierColor));
            var inside = Own(FacadeKit.Solid("PatrolFacade_Inside", insideColor));
            var generator = root.GetComponent<FloorGenerator>();
            float ceiling = generator != null ? generator.ceilingHeight : 3f;

            var faces = new List<float>(Runs.Count);
            int mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("FirstPerson");
            foreach (var edge in Runs) faces.Add(FaceLine(edge, floorY, ceiling, mask));
            var spans = FacadeKit.Spans(Runs, faces);
            var edges = new List<FacadeRun>(Runs.Count);
            for (int i = 0; i < Runs.Count; i++)
            {
                var edge = Runs[i];
                edge.From = spans[i].from;
                edge.To = spans[i].to;
                edge.Line = faces[i];
                if (edge.Length > 0f) edges.Add(edge);
            }

            // 메시의 XZ는 월드 좌표, Y는 순찰 층 바닥 기준이다.
            patrolFacade = Own(new GameObject("PatrolFacade (runtime)"));
            SceneManager.MoveGameObjectToScene(patrolFacade, gameObject.scene);
            patrolFacade.transform.position = new Vector3(0f, floorY, 0f);
            patrolFacade.SetActive(false);

            var finBoxesStorey = FinBoxes(floorY, -FacadeKit.FloorHeight);   // 층 복제본 기준 (-H ~ 0)
            var finStorey = finBoxesStorey.Count > 0 ? Own(FacadeKit.CombineBoxesMeters("PatrolFacade_WallFins", finBoxesStorey)) : null;
            var shell = MakeShell(edges, null);
            var nearest = stairWindows.Count == 0 ? shell : MakeShell(edges, stairWindows);
            GameObject Storey(Transform parent, string name, float top, bool nearestBelow = false)
            {
                var storey = new GameObject(name);
                storey.transform.SetParent(parent, false);
                storey.transform.position = new Vector3(0f, floorY + top, 0f);
                var meshes = nearestBelow ? nearest : shell;
                FacadeKit.Show(storey.transform, "Facade", meshes.facade, wall, baseMapOne: facade != null);
                FacadeKit.Show(storey.transform, "Inside", meshes.back, inside);
                FacadeKit.Show(storey.transform, "Bands", meshes.bands, concrete, FacadeKit.MeterTiling(concrete));
                FacadeKit.Show(storey.transform, "Piers", meshes.piers, brick, FacadeKit.MeterTiling(brick));
                if (finStorey != null) FacadeKit.Show(storey.transform, "WallFins", finStorey, brick, FacadeKit.MeterTiling(brick));
                storey.SetActive(false);
                return storey;
            }

            const float height = FacadeKit.FloorHeight;
            for (int k = 1; k <= MaxFloorsBelow; k++)
                floors.Add(Storey(transform, $"Below_{k}", -(k - 1) * height, k == 1));
            // 복제본의 원점은 꼭대기다. 바로 위층은 +H에서 시작해 +2H에서 끝난다.
            for (int k = 1; k < MaxFloorsBelow; k++)
                upperFloors.Add(Storey(patrolFacade.transform, $"Above_{k}", (k + 1) * height));

            // 창 없는 옆벽은 생성기 벽 조각과 상관없이 지금 층 높이 전체를 벽돌로 덮음 (흰 벽 재질이 드러나지 않게)
            var blankWalls = new List<(Vector3, Vector3)>();
            foreach (var edge in edges)
                if (Blank(edge)) AddBox(blankWalls, edge, edge.From, edge.To, 0f, FacadeKit.FloorHeight, 0f, 0.05f);
            var finNow = FinBoxes(floorY, 0f);
            if (finNow.Count > 0)
                FacadeKit.Show(patrolFacade.transform, "WallFinsHere", Own(FacadeKit.CombineBoxesMeters("PatrolFacade_WallFinsHere", finNow)),
                    brick, FacadeKit.MeterTiling(brick));
            if (blankWalls.Count > 0)
                FacadeKit.Show(patrolFacade.transform, "BlankSideWalls", Own(FacadeKit.CombineBoxesMeters("PatrolFacade_BlankSideWalls", blankWalls)),
                    brick, FacadeKit.MeterTiling(brick));
            PatrolWallCladding.BlankRun = Blank;
            southHall = PatrolWallCladding.Build(root, patrolFacade.transform, Runs, floorY, brick, concrete, facade, owned);
            PatrolWallCladding.BlankRun = null;
            upperSlab = MakeEave(edges, stairWindows, ceiling, true, concrete, brick);
            roofEdge = MakeEave(edges, stairWindows, ceiling, false, concrete, brick);
        }

        private (Mesh facade, Mesh back, Mesh bands, Mesh piers) MakeShell(
            IReadOnlyList<FacadeRun> edges, IReadOnlyList<Bounds> stairWindows)
        {
            const float bottom = -FacadeKit.FloorHeight;
            var panels = new List<(FacadeRun, float, float, float)>();
            var bands = new List<(Vector3, Vector3)>();
            var piers = new List<(Vector3, Vector3)>();
            foreach (var edge in edges)
            {
                if (Blank(edge))
                {
                    AddBox(piers, edge, edge.From, edge.To, bottom, 0f, 0f, 0.02f);   // 평평한 벽돌 판만
                    continue;
                }
                foreach (var (span, top) in FacadeKit.SplitAtStairWindows(edge, stairWindows, 0f, below: true))
                {
                    if (top <= bottom) continue;
                    panels.Add((span, span.Line + span.Outward * 0.005f, bottom, top));
                    var belt = ExtendCorners(span, edge, bandProtrude);
                    AddBox(bands, belt, belt.From, belt.To, -bandHeight, top, 0f, bandProtrude);
                    float first = Mathf.Floor(span.From / FacadeKit.Bay) * FacadeKit.Bay;
                    for (float bay = first; bay <= span.To + 0.18f; bay += FacadeKit.Bay)
                    {
                        AddBox(piers, span, bay - 0.18f, bay + 0.18f, bottom, Mathf.Min(-bandHeight, top), 0f, 0.1f);
                        float middle = bay + FacadeKit.Bay * 0.5f;
                        float sill = bottom + sillY;
                        AddBox(bands, span, middle - 1f, middle + 1f, sill - 0.035f, Mathf.Min(sill + 0.035f, top), 0f, sillProtrude);
                    }
                }
            }
            return (Own(FacadeKit.FacadeQuads("PatrolFacade_Storey", panels)),
                Own(FacadeKit.FacadeQuads("PatrolFacade_StoreyInside", panels, facingIn: true)),
                Own(FacadeKit.CombineBoxesMeters("PatrolFacade_Bands", bands)),
                Own(FacadeKit.CombineBoxesMeters("PatrolFacade_Piers", piers)));
        }

        private GameObject MakeEave(IReadOnlyList<FacadeRun> edges, IReadOnlyList<Bounds> windows,
            float ceiling, bool hasUpperFloor, Material concrete, Material brick)
        {
            var eave = new GameObject(hasUpperFloor ? "SlabAboveWindows" : "RoofEdge");
            eave.transform.SetParent(patrolFacade.transform, false);
            var ledges = new List<(Vector3, Vector3)>();
            var headers = new List<(Vector3, Vector3)>();
            foreach (var edge in edges)
            {
                if (Blank(edge))
                {
                    AddBox(headers, edge, edge.From, edge.To, ceiling, FacadeKit.FloorHeight, -0.12f, 0.02f);   // 처마 없이 벽돌로 이음
                    continue;
                }
                foreach (var (span, head) in FacadeKit.SplitAtStairWindows(edge, windows, ceiling + 0.02f, below: false))
                {
                    float depth = hasUpperFloor ? overhangDepth : bandProtrude;
                    float top = Mathf.Min(head + (hasUpperFloor ? 0.15f : 0.08f), FacadeKit.FloorHeight);
                    var ledge = ExtendCorners(span, edge, depth);
                    AddBox(ledges, ledge, ledge.From, ledge.To, head, top, -0.12f, depth);
                    if (hasUpperFloor)
                        AddBox(headers, span, span.From, span.To, top, FacadeKit.FloorHeight, -0.12f, 0.04f);
                }
            }
            FacadeKit.Show(eave.transform, "Concrete", Own(FacadeKit.CombineBoxesMeters("PatrolFacade_Edge", ledges)),
                concrete, FacadeKit.MeterTiling(concrete));
            FacadeKit.Show(eave.transform, "Brick", Own(FacadeKit.CombineBoxesMeters("PatrolFacade_Header", headers)),
                brick, FacadeKit.MeterTiling(brick));
            return eave;
        }

        // 창을 위해 자른 끝은 그대로 두고 건물 모서리에서만 옆 띠에 닿게 한다.
        private static FacadeRun ExtendCorners(FacadeRun span, FacadeRun edge, float depth)
        {
            if (span.From == edge.From) span.From -= depth;
            if (span.To == edge.To) span.To += depth;
            return span;
        }

        private static void AddBox(List<(Vector3, Vector3)> boxes, FacadeRun span, float from, float to,
            float bottom, float top, float inner, float outer)
        {
            from = Mathf.Max(span.From, from);
            to = Mathf.Min(span.To, to);
            if (to <= from || top <= bottom || outer <= inner) return;
            var center = span.Point((from + to) * 0.5f, (bottom + top) * 0.5f)
                + span.Normal * ((inner + outer) * 0.5f);
            boxes.Add((center, Size(span, to - from, top - bottom, outer - inner)));
        }

        private T Own<T>(T asset) where T : Object
        {
            if (asset != null) owned.Add(asset);
            return asset;
        }

        // 유리는 불투명 벽보다 안쪽에 있으므로 우선 창 위 벽면을 측정한다.
        private static float FaceLine(FacadeRun r, float floorY, float ceiling, int mask, float tolerance = 0.8f)
        {
            var hits = new List<float>();
            var n = r.Normal;
            foreach (float k in new[] { 0.2f, 0.5f, 0.8f })
            {
                float t = Mathf.Lerp(r.From, r.To, k);
                if (TryFace(t, ceiling - 0.04f, out float at) || TryFace(t, 1.2f, out at))
                    hits.Add(at);
            }
            if (hits.Count == 0) return r.Line + r.Outward * 0.15f;
            hits.Sort();
            return hits[hits.Count / 2];

            bool TryFace(float t, float height, out float at)
            {
                var origin = r.Point(t, floorY + height) + n * 3f;
                at = r.Line;
                if (!Physics.Raycast(origin, -n, out var hit, 3.8f, mask, QueryTriggerInteraction.Ignore)) return false;
                at = r.AlongX ? hit.point.z : hit.point.x;
                return Mathf.Abs(at - r.Line) <= tolerance;
            }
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

    /// <summary>생성기가 실제로 막아 둔 벽 조각의 바깥면에만 외장과 창턱을 덧댄다.</summary>
    internal static class PatrolWallCladding
    {
        /// <summary>창·기둥 없이 평평한 벽돌만 붙일 외벽 선 (LowerFloors가 Build 동안만 넣음)</summary>
        internal static System.Predicate<FacadeRun> BlankRun;

        private sealed class Pieces
        {
            public readonly List<(Vector3, Vector3)> brickwork = new List<(Vector3, Vector3)>();
            public readonly List<(Vector3, Vector3)> sills = new List<(Vector3, Vector3)>();
            public readonly List<(FacadeRun, float, float, float)> windows = new List<(FacadeRun, float, float, float)>();
        }

        // 메시의 XZ는 월드 좌표, Y는 층 바닥 기준이다. parent는 (0, floorY, 0)에 둔다.
        internal static (GameObject southWindow, GameObject emergencyDoor) Build(Transform root, Transform parent,
            IReadOnlyList<FacadeRun> runs, float floorY, Material brick, Material concrete, Material facade, List<Object> owned)
        {
            var common = new Pieces();
            var southWindow = new Pieces();
            var emergencyDoor = new Pieces();
            var generator = root.GetComponent<FloorGenerator>();
            var secondFloor = root.GetComponent<FloorVariants>()?.floorSets.Find(set => set != null && set.floor == 2);
            foreach (Transform group in root)
            {
                if (group.name == "GroundFloor_1F" || group.name == "Campus_Ground") continue;
                bool hiddenOnSecond = secondFloor != null ? secondFloor.hide.Contains(group.gameObject) : group.name == "Window_Hall_S";
                bool shownOnSecond = secondFloor != null ? secondFloor.show.Contains(group.gameObject) : group.name == "Floor2_EmergencyDoor";
                var target = hiddenOnSecond ? southWindow : shownOnSecond ? emergencyDoor : common;
                if (target == common && !group.gameObject.activeSelf) continue;
                if (Starts(group.name, "Corridor_Wall_") || Starts(group.name, "Balcony_Parapet_") || HasWallMaterial(group, generator))
                    AddWall(group, false, runs, floorY, target);

                bool windowGroup = Starts(group.name, "Window_") || group.Find("Glass") != null;
                foreach (Transform piece in group)
                {
                    if (piece.name == "Wall_Back_Windows" || piece.name == "Stairwell")
                    {
                        var back = piece.name == "Stairwell" ? piece.Find("Wall_Back") : piece;
                        if (back != null)
                            foreach (Transform wall in back) Collect(wall, false, runs, floorY, target, generator);
                    }
                    else Collect(piece, windowGroup, runs, floorY, target, generator);
                }
            }

            Draw(parent, common, brick, concrete, facade, owned);
            return (DrawVariant("SouthHallWindow", southWindow), DrawVariant("EmergencyDoor", emergencyDoor));

            GameObject DrawVariant(string name, Pieces pieces)
            {
                if (pieces.brickwork.Count == 0 && pieces.sills.Count == 0) return null;
                var group = new GameObject(name);
                group.transform.SetParent(parent, false);
                Draw(group.transform, pieces, brick, concrete, facade, owned);
                return group;
            }
        }

        private static bool Starts(string name, string prefix) => name.StartsWith(prefix, System.StringComparison.Ordinal);

        private static bool HasWallMaterial(Transform piece, FloorGenerator generator)
        {
            if (generator == null || !piece.TryGetComponent<MeshRenderer>(out var renderer)) return false;
            var material = renderer.sharedMaterial;
            if (material == null || (material != generator.corridorWallMaterial && material != generator.shellWallMaterial)) return false;
            var size = renderer.bounds.size;
            float thickness = Mathf.Min(size.x, size.z);
            // 생성기가 벽 재질을 창살에도 물려줄 수 있다. 이름을 모르는 조각은 두께가 있는 벽만 받는다.
            return thickness >= 0.12f && size.y > thickness && Mathf.Max(size.x, size.z) >= 0.35f;
        }

        private static void Collect(Transform piece, bool windowGroup, IReadOnlyList<FacadeRun> runs, float floorY, Pieces target, FloorGenerator generator)
        {
            string name = piece.name;
            // 교실의 Wall_Below_In은 실내 쪽 창턱 받침. 창틀·유리·난간·문짝도 외장 대상에서 빠진다.
            if (!piece.gameObject.activeSelf || Starts(name, "Wall_Below_In_")) return;
            bool sill = name == "Wall_Below" || Starts(name, "Wall_Below_") || (windowGroup && name == "Sill");
            if (sill || Starts(name, "Wall_") || name == "Wall" || name == "Lintel" || Starts(name, "Lintel_") || (windowGroup && name == "Head") || HasWallMaterial(piece, generator))
                AddWall(piece, sill, runs, floorY, target);
        }

        private static void AddWall(Transform piece, bool hasSill, IReadOnlyList<FacadeRun> runs, float floorY, Pieces target)
        {
            if (!piece.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) return;
            Bounds bounds = renderer.bounds;
            // 최초 층에서 꺼진 2층 문도 준비한다. 생성기의 벽 상자는 월드 축에 평행하다.
            if (!piece.gameObject.activeInHierarchy && piece.TryGetComponent<BoxCollider>(out var box))
            {
                Vector3 a = piece.TransformPoint(box.center - box.size * 0.5f);
                Vector3 b = piece.TransformPoint(box.center + box.size * 0.5f);
                bounds.SetMinMax(Vector3.Min(a, b), Vector3.Max(a, b));
            }
            // 계단참 벽은 반 층 아래까지 이어지지만 외장은 현재 층 바닥에서 끝난다.
            float bottom = Mathf.Max(0f, bounds.min.y - floorY);
            float top = Mathf.Min(FacadeKit.FloorHeight, bounds.max.y - floorY);
            if (top <= bottom) return;
            foreach (var run in runs)
            {
                int axis = run.AlongX ? 2 : 0;
                int along = run.AlongX ? 0 : 2;
                float thickness = bounds.size[axis];
                float face = bounds.center[axis] + run.Outward * bounds.extents[axis];
                // 격자 오차(최대 0.25m)와 벽 두께를 허용한다. 직각인 방 칸막이의 긴 면은 제외한다.
                if (thickness > Mathf.Max(0.25f, bounds.size[along]) || thickness > 1.6f) continue;
                float offset = (face - run.Line) * run.Outward;
                if (offset < -0.3f || offset > thickness + 0.3f) continue;
                float from = Mathf.Max(run.From, bounds.min[along]);
                float to = Mathf.Min(run.To, bounds.max[along]);
                if (to - from <= 0.01f) continue;

                var edge = run;
                edge.Line = face;
                float mid = (from + to) * 0.5f;
                if (BlankRun != null && BlankRun(run))
                {
                    AddBox(target.brickwork, edge, mid, to - from, bottom, top, 0.04f);   // 창·창턱·기둥 없이 평평하게
                    continue;
                }
                float cap = hasSill ? Mathf.Min(0.075f, top - bottom) : 0f;
                if (top - cap > bottom)
                    AddBox(target.brickwork, edge, mid, to - from, bottom, top - cap, 0.04f);
                if (hasSill)
                    AddBox(target.sills, edge, mid, to - from, top - cap, top, 0.24f);
                // facade_bay의 한 칸(3 × 3.6m)에서 창틀까지 담는 직사각형만 쓴다.
                // 같은 월드 UV를 써서 위아래층과 정렬하고, 실제 벽 하나에 온전히 들어가는 창만 붙인다.
                const float windowHalfWidth = 1.2f, windowBottom = 0.9f, windowTop = 2.7f;
                if (!hasSill && bottom <= windowBottom && top >= windowTop)
                {
                    float firstCenter = (Mathf.Ceil((from + windowHalfWidth) / FacadeKit.Bay - 0.5f) + 0.5f) * FacadeKit.Bay;
                    for (float center = firstCenter; center + windowHalfWidth <= to; center += FacadeKit.Bay)
                    {
                        var window = edge;
                        window.From = center - windowHalfWidth;
                        window.To = center + windowHalfWidth;
                        target.windows.Add((window, face + edge.Outward * 0.05f, windowBottom, windowTop));
                    }
                }
                // 홀 양옆의 긴 막힌 벽에도 위아래층과 같은 간격으로 벽돌 기둥을 돌출시킨다.
                if (top - bottom < 2.6f || to - from < FacadeKit.Bay) continue;
                const float width = 0.36f;
                float first = Mathf.Ceil((from + width * 0.5f) / FacadeKit.Bay) * FacadeKit.Bay;
                for (float bay = first; bay + width * 0.5f <= to; bay += FacadeKit.Bay)
                    AddBox(target.brickwork, edge, bay, width, bottom + 0.015f, top - 0.015f, 0.13f);
            }
        }

        private static void AddBox(List<(Vector3, Vector3)> boxes, FacadeRun edge, float mid, float length,
            float bottom, float top, float depth)
        {
            var center = edge.Point(mid, (bottom + top) * 0.5f) + edge.Normal * (depth * 0.5f - 0.004f);
            var size = edge.AlongX ? new Vector3(length, top - bottom, depth) : new Vector3(depth, top - bottom, length);
            boxes.Add((center, size));
        }

        private static void Draw(Transform parent, Pieces pieces, Material brick, Material concrete, Material facade, List<Object> owned)
        {
            Show("BrickCladding", pieces.brickwork, brick);
            Show("WindowSills", pieces.sills, concrete);
            if (facade != null && pieces.windows.Count > 0)
            {
                var windows = FacadeKit.FacadeQuads("ClosedWallWindows (runtime)", pieces.windows);
                owned.Add(windows);
                FacadeKit.Show(parent, "ClosedWallWindows", windows, facade, baseMapOne: true);
            }

            void Show(string name, List<(Vector3, Vector3)> boxes, Material material)
            {
                if (boxes.Count == 0 || material == null) return;
                var mesh = FacadeKit.CombineBoxesMeters(name + " (runtime)", boxes);
                owned.Add(mesh);
                FacadeKit.Show(parent, name, mesh, material, FacadeKit.MeterTiling(material));
            }
        }
    }
}
