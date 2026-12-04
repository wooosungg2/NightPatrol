using System.Collections.Generic;
using UnityEngine;

namespace NightPatrol.Exterior
{
    /// <summary>바깥벽 선 하나: X축을 따라(AlongX) 또는 Z축을 따라 From~To, Line = 벽 선의 나머지 좌표, Outward = 바깥 방향(+1/-1, 법선 축 기준)</summary>
    public struct FacadeRun
    {
        public bool AlongX;
        public float Line;
        public float From, To;
        public int Outward;

        public float Length => To - From;
        /// <summary>바깥 방향 (월드, 수평)</summary>
        public Vector3 Normal => AlongX ? new Vector3(0f, 0f, Outward) : new Vector3(Outward, 0f, 0f);
        /// <summary>벽 선을 따라가는 방향</summary>
        public Vector3 Tangent => AlongX ? Vector3.right : Vector3.forward;
        /// <summary>벽 선 위의 점 (t = From~To, 높이 y)</summary>
        public Vector3 Point(float t, float y) => AlongX ? new Vector3(t, y, Line) : new Vector3(Line, y, t);
    }

    /// <summary>
    /// 건물 바깥 그리기 도구 (아래층 외벽 LowerFloors, 시작 화면 건물 TitleBackdrop이 같이 씀).
    /// 바닥 판들의 XZ 사각형 → 바깥 윤곽선(FacadeRun), 상자·창 그림 판을 합친 메시, 생성기가 만든 재질 찾기
    /// </summary>
    public static class FacadeKit
    {
        /// <summary>층 높이 (m) — 생성기·GroundLevelFollower와 같은 값</summary>
        public const float FloorHeight = 3.6f;
        /// <summary>창 그림 한 칸의 폭 (m) — 생성기의 Facade·M_Gen_Facade(3m × 3.6m에 창 하나)와 같은 값</summary>
        public const float Bay = 3f;

        // 계단실은 중간참 때문에 현재 높이의 바닥 판이 방의 절반밖에 덮지 않는다.
        // 천장으로 평면 윤곽을 보충하고, 바닥 위아래에 걸친 실제 계단창은 외벽에서 비울 수 있게 남긴다.
        internal static List<Bounds> StairWindows(Transform root, List<Rect> slabs, float floorY)
        {
            var windows = new List<Bounds>();
            if (root == null) return windows;
            foreach (Transform room in root)
            {
                var stairs = room.Find("Stairwell");
                if (stairs == null) continue;
                var ceiling = room.Find("Ceiling")?.GetComponent<MeshRenderer>();
                if (ceiling != null && slabs != null)
                {
                    var b = ceiling.bounds;
                    slabs.Add(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
                }
                var glass = stairs.Find("Window/Glass")?.GetComponent<MeshRenderer>();
                if (glass == null) continue;
                var opening = glass.bounds;
                opening.center -= Vector3.up * floorY;
                windows.Add(opening);
            }
            return windows;
        }

        // 아래층 외벽의 윗단 또는 현재 층 인방의 아랫단을 계단창에 맞춰 나눈다.
        internal static IEnumerable<(FacadeRun run, float limit)> SplitAtStairWindows(
            FacadeRun edge, IReadOnlyList<Bounds> windows, float height, bool below)
        {
            const float frame = 0.06f;
            // 유리는 벽 두께 가운데에 있고 외벽선에는 0.5m 윤곽 격자의 반 칸 오차가 있을 수 있다.
            const float halfCell = 0.25f;
            const float outerFaceTolerance = 0.45f;
            int along = edge.AlongX ? 0 : 2;
            int across = edge.AlongX ? 2 : 0;
            List<(float from, float to, float limit)> clips = null;
            if (windows != null)
            {
                foreach (var window in windows)
                {
                    if (window.size[across] >= window.size[along]) continue;
                    float faceDistance = (edge.Line - window.center[across]) * edge.Outward;
                    if (faceDistance < -window.extents[across] - halfCell ||
                        faceDistance > outerFaceTolerance + window.extents[across]) continue;

                    float from = Mathf.Max(edge.From, window.min[along] - frame);
                    float to = Mathf.Min(edge.To, window.max[along] + frame);
                    float limit = below ? window.min.y - frame : window.max.y + frame;
                    if (from >= to || (below ? limit >= height : limit <= height)) continue;
                    if (clips == null) clips = new List<(float, float, float)>();
                    clips.Add((from, to, limit));
                }
            }
            if (clips == null)
            {
                yield return (edge, height);
                yield break;
            }

            // 창이 겹치거나 외벽 끝에서 잘려도 같은 구간을 두 번 그리지 않는다.
            float cursor = edge.From;
            while (cursor < edge.To)
            {
                float end = edge.To;
                float limit = height;
                foreach (var clip in clips)
                {
                    if (clip.to <= cursor) continue;
                    if (clip.from > cursor) end = Mathf.Min(end, clip.from);
                    else
                    {
                        end = Mathf.Min(end, clip.to);
                        limit = below ? Mathf.Min(limit, clip.limit) : Mathf.Max(limit, clip.limit);
                    }
                }
                var slice = edge;
                slice.From = cursor;
                slice.To = end;
                yield return (slice, limit);
                cursor = end;
            }
        }

        /// <summary>
        /// 바닥 판 사각형들(x, z)의 바깥 윤곽선. cell 크기 격자에 칠하고, close칸만큼 메웠다 깎아(닫기) 문 자리·빠진 판 같은
        /// 작은 틈을 메운 뒤, 안과 밖이 바뀌는 칸 경계를 이어 선으로 만든다. minLength보다 짧은 선은 뺀다
        /// </summary>
        public static List<FacadeRun> OutlineRuns(IReadOnlyList<Rect> slabs, float cell = 0.5f, int close = 3, float minLength = 1.5f)
        {
            var runs = new List<FacadeRun>();
            if (slabs == null || slabs.Count == 0 || cell <= 0f) return runs;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (var r in slabs)
            {
                minX = Mathf.Min(minX, r.xMin); maxX = Mathf.Max(maxX, r.xMax);
                minZ = Mathf.Min(minZ, r.yMin); maxZ = Mathf.Max(maxZ, r.yMax);
            }
            int margin = Mathf.Max(0, close) + 2;
            float x0 = Mathf.Floor(minX / cell) * cell - margin * cell;
            float z0 = Mathf.Floor(minZ / cell) * cell - margin * cell;
            int nx = Mathf.CeilToInt((maxX - x0) / cell) + margin + 1;
            int nz = Mathf.CeilToInt((maxZ - z0) / cell) + margin + 1;
            if ((long)nx * nz > 4_000_000) return runs;   // 너무 큼 (잘못된 입력)

            var inside = new bool[nx, nz];
            foreach (var r in slabs)
            {
                int i0 = Mathf.Max(0, Mathf.CeilToInt((r.xMin - x0) / cell - 0.5f));
                int i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((r.xMax - x0) / cell - 0.5f));
                int j0 = Mathf.Max(0, Mathf.CeilToInt((r.yMin - z0) / cell - 0.5f));
                int j1 = Mathf.Min(nz - 1, Mathf.FloorToInt((r.yMax - z0) / cell - 0.5f));
                for (int i = i0; i <= i1; i++)
                    for (int j = j0; j <= j1; j++) inside[i, j] = true;
            }
            if (close > 0) inside = Erode(Dilate(inside, close), close);

            // 가로 경계 (z = z0 + j*cell, x를 따라)
            for (int j = 1; j < nz; j++)
            {
                int start = -1, outward = 0;
                for (int i = 0; i <= nx; i++)
                {
                    int o = 0;
                    if (i < nx)
                    {
                        bool below = inside[i, j - 1], above = inside[i, j];
                        if (below != above) o = below ? +1 : -1;
                    }
                    if (o != outward)
                    {
                        if (outward != 0) Add(runs, true, z0 + j * cell, x0 + start * cell, x0 + i * cell, outward, minLength);
                        start = i;
                        outward = o;
                    }
                }
            }
            // 세로 경계 (x = x0 + i*cell, z를 따라)
            for (int i = 1; i < nx; i++)
            {
                int start = -1, outward = 0;
                for (int j = 0; j <= nz; j++)
                {
                    int o = 0;
                    if (j < nz)
                    {
                        bool left = inside[i - 1, j], right = inside[i, j];
                        if (left != right) o = left ? +1 : -1;
                    }
                    if (o != outward)
                    {
                        if (outward != 0) Add(runs, false, x0 + i * cell, z0 + start * cell, z0 + j * cell, outward, minLength);
                        start = j;
                        outward = o;
                    }
                }
            }
            return runs;
        }

        private static void Add(List<FacadeRun> runs, bool alongX, float line, float from, float to, int outward, float minLength)
        {
            if (to - from < minLength) return;
            runs.Add(new FacadeRun { AlongX = alongX, Line = line, From = from, To = to, Outward = outward });
        }

        private static bool[,] Dilate(bool[,] grid, int r) => Morph(grid, r, true);
        private static bool[,] Erode(bool[,] grid, int r) => Morph(grid, r, false);

        // 정사각형 r칸: 팽창 = 주변에 하나라도 있으면, 침식 = 주변이 모두 있어야 (가로·세로를 따로 해서 빠르게)
        private static bool[,] Morph(bool[,] grid, int r, bool dilate)
        {
            int nx = grid.GetLength(0), nz = grid.GetLength(1);
            var pass = new bool[nx, nz];
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    bool v = !dilate;
                    for (int k = Mathf.Max(0, i - r); k <= Mathf.Min(nx - 1, i + r); k++)
                    {
                        if (dilate && grid[k, j]) { v = true; break; }
                        if (!dilate && !grid[k, j]) { v = false; break; }
                    }
                    if (!dilate && (i - r < 0 || i + r >= nx)) v = false;
                    pass[i, j] = v;
                }
            var result = new bool[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    bool v = !dilate;
                    for (int k = Mathf.Max(0, j - r); k <= Mathf.Min(nz - 1, j + r); k++)
                    {
                        if (dilate && pass[i, k]) { v = true; break; }
                        if (!dilate && !pass[i, k]) { v = false; break; }
                    }
                    if (!dilate && (j - r < 0 || j + r >= nz)) v = false;
                    result[i, j] = v;
                }
            return result;
        }

        // ── 메시 ──

        private static Mesh cube;

        /// <summary>유니티 기본 정육면체 메시 (한 번 만들어 두고 같이 씀)</summary>
        public static Mesh Cube
        {
            get
            {
                if (cube != null) return cube;
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(tmp);
                return cube;
            }
        }

        /// <summary>상자들을 한 메시로 (center·size는 부모 기준). 비면 null</summary>
        public static Mesh CombineBoxes(string name, IReadOnlyList<(Vector3 center, Vector3 size)> boxes)
        {
            if (boxes == null || boxes.Count == 0) return null;
            var parts = new CombineInstance[boxes.Count];
            for (int i = 0; i < boxes.Count; i++)
                parts[i] = new CombineInstance { mesh = Cube, transform = Matrix4x4.TRS(boxes[i].center, Quaternion.identity, boxes[i].size) };
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts, true, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 바깥을 보는 창 그림 판들 (한 면짜리 사각형). 그림은 월드 좌표에 맞춰 칸(Bay)·층 높이마다 한 번 반복 —
        /// u = 벽을 따라간 좌표 / Bay, v = (y - 바닥) / 층 높이. 재질의 Tiling은 쓰지 않으므로 렌더러에 _BaseMap_ST (1,1,0,0).
        /// facingIn이면 같은 자리에서 안쪽을 보는 판 (속이 비어 보이지 않게 덧대는 안쪽 면)
        /// </summary>
        public static Mesh FacadeQuads(string name, IReadOnlyList<(FacadeRun run, float face, float y0, float y1)> panels, bool facingIn = false)
        {
            if (panels == null || panels.Count == 0) return null;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var (run, face, y0, y1) in panels)
            {
                var n = facingIn ? -run.Normal : run.Normal;
                var line = run;
                line.Line = face;
                int b = vertices.Count;
                vertices.Add(line.Point(run.From, y0));
                vertices.Add(line.Point(run.To, y0));
                vertices.Add(line.Point(run.To, y1));
                vertices.Add(line.Point(run.From, y1));
                for (int k = 0; k < 4; k++) normals.Add(n);
                float v0 = y0 / FloorHeight, v1 = y1 / FloorHeight;
                uvs.Add(new Vector2(run.From / Bay, v0));
                uvs.Add(new Vector2(run.To / Bay, v0));
                uvs.Add(new Vector2(run.To / Bay, v1));
                uvs.Add(new Vector2(run.From / Bay, v1));
                Quad(triangles, vertices, b, n);
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        // 사각형 b~b+3 (둘레 순서)을 법선 n 쪽에서 보이게 삼각형 둘로. 유니티는 보는 쪽에서 시계 방향인 면을 그림 =
        // 삼각형 (a, b, c)의 Cross(b - a, c - a)가 보는 쪽을 향함 (12/03: 반대로 감겨 바깥에서 창 그림이 안 보이던 것을 고침)
        private static void Quad(List<int> triangles, List<Vector3> vertices, int b, Vector3 n)
        {
            var cross = Vector3.Cross(vertices[b + 1] - vertices[b], vertices[b + 2] - vertices[b]);
            if (Vector3.Dot(cross, n) >= 0f) { triangles.Add(b); triangles.Add(b + 1); triangles.Add(b + 2); triangles.Add(b); triangles.Add(b + 2); triangles.Add(b + 3); }
            else { triangles.Add(b); triangles.Add(b + 2); triangles.Add(b + 1); triangles.Add(b); triangles.Add(b + 3); triangles.Add(b + 2); }
        }

        /// <summary>
        /// 선마다 창 그림 판을 그릴 구간 (from, to): 양 끝을 모서리에서 만나는 선의 실제 면(faces)까지 늘리거나 줄인다.
        /// 면이 윤곽선보다 바깥이면 바깥 모서리는 늘어나 모서리 틈이 메워지고, 안쪽 모서리는 옆 면에서 멈춘다. 만나는 선이 없는 끝은 pad만큼 늘림
        /// </summary>
        public static (float from, float to)[] Spans(IReadOnlyList<FacadeRun> runs, IReadOnlyList<float> faces, float pad = 0.3f, float eps = 0.01f)
        {
            if (runs == null) return new (float, float)[0];
            var spans = new (float from, float to)[runs.Count];
            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                float from = r.From - pad, to = r.To + pad;
                bool fromSet = false, toSet = false;
                for (int j = 0; j < runs.Count; j++)
                {
                    var o = runs[j];
                    if (o.AlongX == r.AlongX || faces == null || j >= faces.Count) continue;
                    // 모서리: o가 r의 끝을 지나는 수직선이고, r의 선이 o의 끝
                    if (Mathf.Abs(o.From - r.Line) > eps && Mathf.Abs(o.To - r.Line) > eps) continue;
                    if (!fromSet && Mathf.Abs(o.Line - r.From) <= eps) { from = faces[j]; fromSet = true; }
                    else if (!toSet && Mathf.Abs(o.Line - r.To) <= eps) { to = faces[j]; toSet = true; }
                }
                spans[i] = (from, to);
            }
            return spans;
        }

        /// <summary>
        /// 상자들을 한 메시로, UV는 면마다 미터 (±X면 = z·y, ±Y면 = x·z, ±Z면 = x·y). 렌더러 _BaseMap_ST에 재질의 Tiling(1m당 반복)을 주면
        /// 생성기 TextureTiler와 같은 크기로 그림이 반복된다 (CombineBoxes는 면마다 그림 한 장이 늘어남). 비면 null
        /// </summary>
        public static Mesh CombineBoxesMeters(string name, IReadOnlyList<(Vector3 center, Vector3 size)> boxes)
        {
            if (boxes == null || boxes.Count == 0) return null;
            var vertices = new List<Vector3>(boxes.Count * 24);
            var normals = new List<Vector3>(boxes.Count * 24);
            var uvs = new List<Vector2>(boxes.Count * 24);
            var triangles = new List<int>(boxes.Count * 36);
            foreach (var (center, size) in boxes)
            {
                var e = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;
                for (int axis = 0; axis < 3; axis++)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var n = Vector3.zero;
                        n[axis] = sign;
                        int ua = axis == 0 ? 2 : 0, va = axis == 1 ? 2 : 1;
                        var du = Vector3.zero;
                        du[ua] = e[ua];
                        var dv = Vector3.zero;
                        dv[va] = e[va];
                        var c = center + Vector3.Scale(n, e);
                        int b = vertices.Count;
                        foreach (var p in new[] { c - du - dv, c + du - dv, c + du + dv, c - du + dv })
                        {
                            vertices.Add(p);
                            normals.Add(n);
                            uvs.Add(new Vector2(p[ua], p[va]));
                        }
                        Quad(triangles, vertices, b, n);
                    }
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>메시 하나를 그리는 오브젝트 (충돌체·그림자 없음)</summary>
        public static MeshRenderer Show(Transform parent, string name, Mesh mesh, Material material, bool baseMapOne = false) =>
            Show(parent, name, mesh, material, baseMapOne ? new Vector4(1f, 1f, 0f, 0f) : (Vector4?)null);

        /// <summary>메시 하나를 그리는 오브젝트 (충돌체·그림자 없음). baseMapST가 있으면 렌더러에만 그림 반복·오프셋 (재질은 그대로)</summary>
        public static MeshRenderer Show(Transform parent, string name, Mesh mesh, Material material, Vector4? baseMapST)
        {
            if (mesh == null || material == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (baseMapST.HasValue)
            {
                var block = new MaterialPropertyBlock();
                block.SetVector(BaseMapST, baseMapST.Value);
                renderer.SetPropertyBlock(block);
            }
            return renderer;
        }

        /// <summary>재질의 Tiling(1m당 반복) — 미터 UV 메시의 _BaseMap_ST. 그림이 없는 재질은 (1,1,0,0)</summary>
        public static Vector4 MeterTiling(Material material)
        {
            if (material == null || !material.HasProperty(BaseMap) || material.GetTexture(BaseMap) == null) return new Vector4(1f, 1f, 0f, 0f);
            var s = material.GetTextureScale(BaseMap);
            return new Vector4(s.x, s.y, 0f, 0f);
        }

        private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        // ── 재질 ──

        /// <summary>씬에서 이름이 name인 렌더러(꺼진 것 포함)의 재질. under가 있으면 그 아래에서만. 없으면 null</summary>
        public static Material FindMaterial(string name, Transform under = null)
        {
            var renderers = under != null ? under.GetComponentsInChildren<MeshRenderer>(true)
                : Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
            foreach (var r in renderers)
                if (r != null && r.gameObject.name == name && r.sharedMaterial != null) return r.sharedMaterial;
            return null;
        }

        /// <summary>단색 재질 (template이 있으면 그 셰이더, 없으면 URP Lit). 실행 중에만 쓰고 버림</summary>
        public static Material Solid(string name, Color color, Material template = null)
        {
            var shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            var m = new Material(shader) { name = name };
            if (m.HasProperty(BaseColor)) m.SetColor(BaseColor, color);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            m.color = color;
            return m;
        }
    }
}
