using System.Collections.Generic;
using UnityEngine;

namespace NightPatrol
{
	/// <summary>
	/// 바깥 나무 (광장 화단 등, 실제 공학관 앞 사진 참고). 로우폴리, 각진 면.
	/// - 0~3: 활엽수 (느티나무·단풍 느낌) 휜 줄기 + 가지 + 밝은 연두 잎 덩어리, 높이 약 5.5m
	/// - 4~5: 침엽수 (전나무·주목 느낌) 짧은 줄기 + 아래가 넓고 위로 좁아지는 짙은 잎 덩어리 층, 높이 약 7m
	/// 에디터에서는 Assets/Models/Generated/TreeV2_N.asset로 저장해 씬이 가볍게 참조하게 함. 기준점 = 줄기 밑동
	/// </summary>
	public static class ProceduralTree
	{
		public const int Variants = 6;
		public static bool IsConifer(int variant) => Mathf.Abs(variant) % Variants >= 4;
		const string MeshDir = "Assets/Models/Generated";

		static readonly Color Bark = new Color(0.22f, 0.17f, 0.12f);
		static readonly Color LeafDark = new Color(0.16f, 0.30f, 0.10f);
		static readonly Color LeafLight = new Color(0.26f, 0.42f, 0.15f);
		static readonly Color PineDark = new Color(0.04f, 0.11f, 0.07f);
		static readonly Color PineLight = new Color(0.07f, 0.16f, 0.09f);

		static readonly Mesh[] cache = new Mesh[Variants];

		/// <summary>parent 아래에 나무 모델 하나를 붙인다 (이름 TreeModel)</summary>
		public static GameObject AddModel(Transform parent, float scale, int variant)
		{
			var go = new GameObject("TreeModel", typeof(MeshFilter), typeof(MeshRenderer));
			go.transform.SetParent(parent, false);
			go.transform.localScale = Vector3.one * scale;
			go.transform.localRotation = Quaternion.Euler(0f, variant * 73f % 360f, 0f);
			go.isStatic = parent != null && parent.gameObject.isStatic;   // 바깥 땅(Campus_Ground) 아래는 층마다 움직이므로 정적이면 안 됨
			go.GetComponent<MeshFilter>().sharedMesh = GetMesh(variant);
			var r = go.GetComponent<MeshRenderer>();
			bool pine = IsConifer(variant);
			r.sharedMaterials = new[]
			{
				DoorBuilder.TintMaterial(Bark),
				DoorBuilder.TintMaterial(pine ? PineDark : LeafDark),
				DoorBuilder.TintMaterial(pine ? PineLight : LeafLight),
			};
			return go;
		}

		public static Mesh GetMesh(int variant)
		{
			variant = Mathf.Abs(variant) % Variants;
			if (cache[variant] != null) return cache[variant];
#if UNITY_EDITOR
			if (!Application.isPlaying)
			{
				string path = $"{MeshDir}/TreeV2_{variant}.asset";
				var existing = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(path);
				if (existing != null) return cache[variant] = existing;
				if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/Models")) UnityEditor.AssetDatabase.CreateFolder("Assets", "Models");
				if (!UnityEditor.AssetDatabase.IsValidFolder(MeshDir)) UnityEditor.AssetDatabase.CreateFolder("Assets/Models", "Generated");
				var m = Build(variant);
				UnityEditor.AssetDatabase.CreateAsset(m, path);
				return cache[variant] = m;
			}
#endif
			return cache[variant] = Build(variant);
		}

		// ── 메시 만들기 ──

		sealed class Parts
		{
			public readonly List<Vector3> v = new List<Vector3>();
			public readonly List<int>[] tri = { new List<int>(), new List<int>(), new List<int>() };   // 0 줄기, 1 짙은 잎, 2 밝은 잎
			// 면마다 꼭짓점을 따로 둬서 각진(로우폴리) 음영
			public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
			{
				int i = v.Count;
				v.Add(a); v.Add(b); v.Add(c);
				tri[sub].Add(i); tri[sub].Add(i + 1); tri[sub].Add(i + 2);
			}
		}

		public static Mesh Build(int variant)
		{
			if (IsConifer(variant)) return BuildConifer(variant);
			var rnd = new System.Random(1234 + variant * 977);
			float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
			var p = new Parts();

			// 줄기: 살짝 기울고 휜 원뿔대
			float trunkH = R(2.8f, 3.4f);
			Vector3 lean = new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f));
			var spine = new List<Vector3>();
			int rings = 6;
			for (int i = 0; i <= rings; i++)
			{
				float t = i / (float)rings;
				spine.Add(new Vector3(lean.x * t * t, trunkH * t, lean.z * t * t));
			}
			Tube(p, 0, spine, 0.2f, 0.11f, 8);
			Vector3 top = spine[rings];

			// 가지: 줄기 위쪽에서 3~4개가 바깥·위로
			int branches = 3 + rnd.Next(2);
			var tips = new List<Vector3>();
			for (int b = 0; b < branches; b++)
			{
				float a = (b + R(-0.2f, 0.2f)) / branches * Mathf.PI * 2f;
				Vector3 start = Vector3.Lerp(spine[rings - 2], top, R(0f, 1f));
				Vector3 dir = new Vector3(Mathf.Cos(a), R(0.7f, 1.1f), Mathf.Sin(a)).normalized;
				float len = R(1.0f, 1.5f);
				Vector3 mid = start + dir * len * 0.55f + Vector3.up * 0.15f;
				Vector3 end = start + dir * len + Vector3.up * 0.25f;
				Tube(p, 0, new List<Vector3> { start, mid, end }, 0.08f, 0.03f, 6);
				tips.Add(end);
			}
			tips.Add(top + Vector3.up * 0.6f);

			// 잎 덩어리: 가지 끝 + 꼭대기 + 사이사이 (위가 넓은 우산 모양)
			var blobs = new List<(Vector3 c, float r)>();
			foreach (var t in tips) blobs.Add((t + Vector3.up * R(0.1f, 0.4f), R(0.95f, 1.3f)));
			for (int i = 0; i < 4; i++)
			{
				float a = R(0f, Mathf.PI * 2f), d = R(0.8f, 1.6f);
				blobs.Add((top + new Vector3(Mathf.Cos(a) * d, R(0.6f, 1.6f), Mathf.Sin(a) * d), R(0.75f, 1.1f)));
			}
			int k = 0;
			foreach (var (c, r) in blobs)
				Blob(p, (k++ % 3 == 0) ? 2 : 1, c, new Vector3(r * 1.2f, r * R(0.72f, 0.85f), r * 1.2f), rnd);   // 옆으로 넓게 퍼진 수관

			return ToMesh(p, variant);
		}

		// 침엽수: 짧은 줄기 + 층마다 잎 덩어리 몇 개를 둘러 놓음 (아래 넓고 위 좁게, 층·덩어리마다 흔들어서 원뿔 쌓은 느낌이 안 나게)
		static Mesh BuildConifer(int variant)
		{
			var rnd = new System.Random(4321 + variant * 577);
			float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
			var p = new Parts();
			float H = R(6.3f, 7.6f);
			float lean = R(-0.15f, 0.15f);
			Tube(p, 0, new List<Vector3> { Vector3.zero, new Vector3(lean * 0.3f, H * 0.4f, 0f), new Vector3(lean, H * 0.85f, 0f) }, 0.17f, 0.05f, 7);

			int tiers = 11;
			for (int i = 0; i < tiers; i++)
			{
				float t = i / (float)(tiers - 1);
				float y = Mathf.Lerp(1.4f, H - 0.6f, t) + R(-0.1f, 0.1f);
				float w = Mathf.Lerp(1.5f, 0.45f, Mathf.Pow(t, 0.9f)) * R(0.88f, 1.12f);   // 이 높이의 잎 반지름
				Vector3 axis = new Vector3(lean * y / H, y, 0f);
				int n = t > 0.85f ? 1 : (t > 0.55f ? 3 : 4);
				float a0 = R(0f, Mathf.PI * 2f);
				for (int k = 0; k < n; k++)
				{
					float a = a0 + k / (float)n * Mathf.PI * 2f + R(-0.3f, 0.3f);
					float off = n == 1 ? 0f : w * R(0.35f, 0.5f);
					Vector3 c = axis + new Vector3(Mathf.Cos(a) * off, R(-0.1f, 0.15f), Mathf.Sin(a) * off);
					float br = n == 1 ? w : w * R(0.62f, 0.75f);
					Blob(p, ((i + k) % 3 == 0) ? 2 : 1, c, new Vector3(br, br * R(0.7f, 0.95f), br), rnd);
				}
			}
			Blob(p, 2, new Vector3(lean, H, 0f), new Vector3(0.22f, 0.45f, 0.22f), rnd);   // 뾰족한 끝
			return ToMesh(p, variant);
		}

		static Mesh ToMesh(Parts p, int variant)
		{
			var m = new Mesh { name = $"TreeV2_{variant}" };
			m.SetVertices(p.v);
			m.subMeshCount = 3;
			for (int s = 0; s < 3; s++) m.SetTriangles(p.tri[s], s);
			m.RecalculateNormals();
			m.RecalculateBounds();
			return m;
		}

		static void Tube(Parts p, int sub, List<Vector3> path, float r0, float r1, int seg)
		{
			for (int i = 0; i < path.Count - 1; i++)
			{
				float ta = i / (float)(path.Count - 1), tb = (i + 1) / (float)(path.Count - 1);
				float ra = Mathf.Lerp(r0, r1, ta), rb = Mathf.Lerp(r0, r1, tb);
				Vector3 a = path[i], b = path[i + 1];
				Vector3 up = (b - a).normalized;
				Vector3 side = Vector3.Cross(up, Mathf.Abs(up.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
				Vector3 side2 = Vector3.Cross(up, side);
				for (int s = 0; s < seg; s++)
				{
					float a0 = s / (float)seg * Mathf.PI * 2f, a1 = (s + 1) / (float)seg * Mathf.PI * 2f;
					Vector3 d0 = side * Mathf.Cos(a0) + side2 * Mathf.Sin(a0);
					Vector3 d1 = side * Mathf.Cos(a1) + side2 * Mathf.Sin(a1);
					Vector3 p00 = a + d0 * ra, p01 = a + d1 * ra, p10 = b + d0 * rb, p11 = b + d1 * rb;
					Outward(p, sub, p00, p10, p11, a + (b - a) * 0.5f);
					Outward(p, sub, p00, p11, p01, a + (b - a) * 0.5f);
				}
			}
		}

		// 바깥을 보게 감김 방향을 맞춰서 넣음 (Unity: 앞면 = 시계 방향)
		static void Outward(Parts p, int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
		{
			Vector3 n = Vector3.Cross(b - a, c - a);
			if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) { var t = b; b = c; c = t; }
			p.Tri(sub, a, b, c);
		}

		// 울퉁불퉁한 잎 덩어리: 정이십면체를 한 번 나누고 점마다 크기를 흔듦
		static void Blob(Parts p, int sub, Vector3 center, Vector3 radius, System.Random rnd)
		{
			float t = (1f + Mathf.Sqrt(5f)) / 2f;
			var verts = new List<Vector3>
			{
				new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
				new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
				new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
			};
			for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
			int[] faces =
			{
				0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
				3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
			};
			var mid = new Dictionary<long, int>();
			int Mid(int a, int b)
			{
				long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
				if (mid.TryGetValue(key, out int i)) return i;
				verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
				return mid[key] = verts.Count - 1;
			}
			var tris = new List<int>();
			for (int f = 0; f < faces.Length; f += 3)
			{
				int a = faces[f], b = faces[f + 1], c = faces[f + 2];
				int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
				tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
			}
			var world = new Vector3[verts.Count];
			for (int i = 0; i < verts.Count; i++)
			{
				float j = 0.82f + (float)rnd.NextDouble() * 0.36f;
				var d = verts[i] * j;
				world[i] = center + new Vector3(d.x * radius.x, d.y * radius.y, d.z * radius.z);
			}
			for (int i = 0; i < tris.Count; i += 3)
				Outward(p, sub, world[tris[i]], world[tris[i + 1]], world[tris[i + 2]], center);
		}
	}
}
