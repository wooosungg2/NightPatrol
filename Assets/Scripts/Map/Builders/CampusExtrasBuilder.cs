using UnityEngine;

namespace NightPatrol
{
	/// <summary>
	/// 바깥 땅 더하기 (12/12, 실제 공학관 사진 참고)
	/// - 1공 앞 나무 줄: 광장 건너편 벽돌 공학관 앞에 긴 화단 + 나무 (활엽수·침엽수 섞음, 유리탑 앞은 비움)
	/// - 3공학관: 2공 남쪽(뒤) 언덕 위. 2층 높이의 공터(아스팔트) + 맞은편에 3공 앞면(1공과 같은 벽돌 건물, 몸통은 OppositeBuilding이 붙임)
	///   2층 홀 남쪽 비상문(유리문)으로 나가면 바로 이 공터. 위층 홀 남쪽 창에서도 내려다보임
	/// 모두 Campus_Ground 아래(층마다 같이 내려감)라 정적이면 안 되고 충돌체도 없음.
	/// 생성기(Generate Floor)가 부르고, 이미 만든 씬은 메뉴 Night Patrol → 3공학관·나무 줄 만들기 로 이것만 다시 만든다.
	/// </summary>
	public static class CampusExtrasBuilder
	{
		public const string ThirdName = "Campus_3Gong";
		public const string TreeRowName = "Plaza_TreeRow";
		/// <summary>이 빌더가 만드는 묶음 이름들 (다시 만들 때 지움). 뒤의 둘은 12/12에 뺀 종합실험동·도서관 — 남아 있으면 지우려고 둠</summary>
		public static readonly string[] Roots = { "Campus_3Gong", "Plaza_TreeRow", "Campus_LabBuilding", "Campus_Library" };

		const float FloorH = 3.6f;           // 층 높이 (GroundLevelFollower와 같음)
		const float LotDepth = 17f;          // 2공 뒷벽 ~ 3공 앞면 (아래층은 안개가 짙어 멀면 안 보임: 안개 끝 약 25~30m)
		static readonly Color Asphalt = new Color(0.22f, 0.22f, 0.23f);
		static readonly Color Concrete = new Color(0.62f, 0.62f, 0.60f);
		static readonly Color Soil = new Color(0.20f, 0.17f, 0.12f);
		static readonly Color Paver = new Color(0.55f, 0.53f, 0.50f);
		static readonly Color SignBlue = new Color(0.12f, 0.22f, 0.55f);
		static readonly Color Lamp = new Color(1f, 0.85f, 0.6f);

		/// <summary>둘 다 만든다. 이미 있으면 지우고 다시. campusGround = 생성기의 Campus_Ground</summary>
		public static void Build(Transform generator, FloorLayoutData.FloorLayout layout, Transform campusGround)
		{
			if (generator == null || layout == null || campusGround == null) return;
			Remove(campusGround);
			var brick = FindChild(campusGround, "BrickBuilding");
			if (brick != null) TreeRow(brick);
			ThirdBuilding(layout, campusGround);
			foreach (var t in campusGround.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
		}

		public static void Remove(Transform campusGround)
		{
			if (campusGround == null) return;
			foreach (var name in Roots)
				for (var t = FindChild(campusGround, name); t != null; t = FindChild(campusGround, name))
					Object.DestroyImmediate(t.gameObject);
		}

		// ── 1공 앞 나무 줄 ──
		static void TreeRow(Transform brick)
		{
			var g = GroundExitBuilder.Group(brick.parent, TreeRowName);
			g.localPosition = brick.localPosition + new Vector3(0f, 0f, -3.2f);   // 앞면(-Z) 앞 3.2m
			g.localRotation = brick.localRotation;
			float w = 44f;
			Bed(g, Vector3.zero, w, 2.4f);
			var rng = new System.Random(3131);
			int i = 0;
			for (float x = -w * 0.5f + 1.6f; x <= w * 0.5f - 1.5f; x += 4.2f + (float)rng.NextDouble() * 0.8f, i++)
			{
				if (Mathf.Abs(x) < 3.2f) continue;                                       // 유리탑(입구) 앞은 비움
				bool pine = Mathf.Abs(x) > w * 0.5f - 7f && rng.NextDouble() < 0.7;      // 양 끝은 주로 침엽수 (사진)
				int variant = pine ? 4 + rng.Next(2) : rng.Next(4);
				Plant(g, new Vector3(x + (float)(rng.NextDouble() - 0.5) * 0.6f, 0.3f, (float)(rng.NextDouble() - 0.5) * 0.5f),
					0.85f + (float)rng.NextDouble() * 0.35f, variant);
			}
		}

		// ── 3공학관 + 공터 ──
		static void ThirdBuilding(FloorLayoutData.FloorLayout layout, Transform campusGround)
		{
			var hs = layout.hallSouth;
			if (hs.width <= 0.5f) return;
			float back = 0f, x0 = float.MaxValue, x1 = float.MinValue;
			foreach (var row in layout.rows) if (row.side == RowSide.MainSouth) back = Mathf.Max(back, row.depth);
			foreach (var c in layout.corridors) { x0 = Mathf.Min(x0, c.xMin); x1 = Mathf.Max(x1, c.xMax); }
			if (x0 > x1) { x0 = hs.xMin - 30f; x1 = hs.xMax + 30f; }
			float backZ = -back - 0.2f;                  // 2공 남쪽 줄 뒷벽 바깥면
			float hcx = hs.center.x;
			float y = FloorH;                            // 2층 바닥 높이 (언덕)
			float frontZ = backZ - LotDepth;             // 3공 앞면

			var g = GroundExitBuilder.Group(campusGround, ThirdName);

			// 땅: 공터 아래를 흙(콘크리트 옹벽)으로 채움 — 위층에서 내려다봐도 1층 높이가 비어 보이지 않게
			float lx0 = x0 - 8f, lx1 = x1;
			NoCol(Box(g, "Earth", new Vector3((lx0 + lx1) * 0.5f, (y - 0.3f) * 0.5f, (backZ + frontZ - 20f) * 0.5f), new Vector3(lx1 - lx0, y - 0.3f, backZ - frontZ + 20f), Concrete));
			NoCol(Box(g, "Asphalt", new Vector3((lx0 + lx1) * 0.5f, y - 0.15f, (backZ + frontZ) * 0.5f), new Vector3(lx1 - lx0, 0.3f, backZ - frontZ), Asphalt));
			// 홀 남쪽 오목한 자리 (비상문 앞): 문턱 높이 보도
			float rz0 = hs.yMin - 0.2f;
			if (rz0 > backZ)
				NoCol(Box(g, "Brick_Out", new Vector3(hcx, y - 0.05f, (rz0 + backZ) * 0.5f), new Vector3(hs.width, 0.1f, rz0 - backZ), Paver));
			// 2공 뒷벽을 따라 보도 띠
			NoCol(Box(g, "Brick_Strip", new Vector3((lx0 + lx1) * 0.5f, y + 0.005f, backZ - 1.5f), new Vector3(lx1 - lx0, 0.02f, 3f), Paver));

			// 공터: 낮은 돌 화단 (사진: 네모 화강석 화단·의자)
			var rng = new System.Random(3303);
			for (int i = 0; i < 6; i++)
			{
				float px = hcx - 22f + i * 9f + (float)(rng.NextDouble() - 0.5) * 1.5f;
				if (px < lx0 + 3f || px > lx1 - 3f) continue;
				float pz = backZ - 7.5f - (i % 2) * 3f;
				var p = GroundExitBuilder.Group(g, "Planter");
				p.localPosition = new Vector3(px, y, pz);
				NoCol(Box(p, "Box", new Vector3(0f, 0.22f, 0f), new Vector3(2.6f, 0.45f, 1.6f), Concrete));
				NoCol(Box(p, "Soil", new Vector3(0f, 0.43f, 0f), new Vector3(2.4f, 0.04f, 1.4f), Soil));
				if (i % 3 == 1) Plant(p, new Vector3(0f, 0.45f, 0f), 0.75f, rng.Next(4));
			}
			for (int i = 0; i < 4; i++)   // 화강석 긴 의자 (사진 앞쪽)
			{
				float bx = hcx - 15f + i * 10f;
				if (bx < lx0 + 2f || bx > lx1 - 2f) continue;
				NoCol(Box(g, "StoneBench", new Vector3(bx, y + 0.22f, backZ - 4f), new Vector3(2.2f, 0.45f, 0.55f), Concrete));
			}

			// 가로등 (밤: 실제 빛 3개)
			for (int i = 0; i < 3; i++)
			{
				float lx = hcx + (i - 1) * 14f + (i == 1 ? 5f : 0f);   // 가운데(보도) 위는 피함
				var lp = GroundExitBuilder.Group(g, "GlobeLamp");
				lp.localPosition = new Vector3(lx, y, backZ - 6f - (i % 2) * 5f);
				NoCol(Box(lp, "Post", new Vector3(0f, 1.8f, 0f), new Vector3(0.12f, 3.6f, 0.12f), new Color(0.35f, 0.36f, 0.38f)));
				var globe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
				globe.name = "Globe";
				globe.transform.SetParent(lp, false);
				globe.transform.localPosition = new Vector3(0f, 3.8f, 0f);
				globe.transform.localScale = Vector3.one * 0.45f;
				DoorBuilder.Paint(globe.GetComponent<Renderer>(), null, Lamp);
				NoCol(globe);
				var lgo = new GameObject("Light");
				lgo.transform.SetParent(lp, false);
				lgo.transform.localPosition = new Vector3(0f, 3.6f, 0f);
				var l = lgo.AddComponent<Light>();
				l.type = LightType.Point; l.range = 10f; l.intensity = 1.5f; l.color = Lamp; l.shadows = LightShadows.None;
			}

			// 3공 앞면: 1공과 같은 벽돌 건물 (이름 BrickBuilding → OppositeBuilding이 실행 중에 몸통을 붙임). 앞면이 2공(+Z)을 봄
			var b = GroundExitBuilder.Group(g, "BrickBuilding");
			b.localPosition = new Vector3(hcx, y, frontZ);                 // 유리탑(입구)이 2층 비상문과 일직선
			b.localRotation = Quaternion.Euler(0f, 180f, 0f);
			float fw = Mathf.Min(66f, lx1 - lx0 - 4f);
			Ground1FProps.BrickFacade(b, fw, 4f * FloorH, rng);
			// 밤: 3공 창 몇 칸에 불 (안개 속에서도 건물이 있는 게 보이게)
			for (int f = 0; f < 4; f++)
				for (int bay = 0; bay < (int)(fw / 3f); bay++)
				{
					float wx = -fw * 0.5f + 1.5f + bay * 3f;
					if (Mathf.Abs(wx) < 2.5f || rng.NextDouble() > 0.13) continue;
					var lit = NightExteriorBuilder.GlowMaterial(rng.NextDouble() < 0.6 ? new Color(0.8f, 0.9f, 1f) : new Color(1f, 0.85f, 0.6f), 0);
					NoCol(GroundExitBuilder.Box(b, "WinLit", new Vector3(wx, f * FloorH + 1.9f, -0.07f), new Vector3(1.9f, 1.4f, 0.02f), lit, Color.white));
				}
			// 3공 앞 나무 줄 + 파란 표지석 (사진)
			var treeRow = GroundExitBuilder.Group(g, "TreeRow_3Gong");
			treeRow.localPosition = new Vector3(hcx, y, frontZ + 3f);
			treeRow.localRotation = Quaternion.Euler(0f, 180f, 0f);
			Bed(treeRow, Vector3.zero, 50f, 2.4f);
			for (float x = -23f; x <= 23f; x += 4.6f)
			{
				if (Mathf.Abs(x) < 4.5f) continue;                                   // 입구 앞은 비움
				int variant = Mathf.Abs(x) > 17f ? 4 + rng.Next(2) : rng.Next(4);
				Plant(treeRow, new Vector3(x + (float)(rng.NextDouble() - 0.5) * 0.6f, 0.3f, 0f), 0.85f + (float)rng.NextDouble() * 0.3f, variant);
			}
			// 3공 입구: 유리탑 밑 유리문 + 불 켜진 로비 + 차양, 비상문에서 입구까지 곧은 보도
			NoCol(GroundExitBuilder.Box(b, "Lobby", new Vector3(0f, 1.5f, -0.18f), new Vector3(3.6f, 3f, 0.03f), NightExteriorBuilder.GlowMaterial(new Color(0.75f, 0.85f, 0.9f), 0), Color.white));
			for (int k = -1; k <= 1; k++)
				NoCol(Box(b, "DoorFrame", new Vector3(k * 0.9f, 1.25f, -0.21f), new Vector3(0.07f, 2.5f, 0.05f), new Color(0.35f, 0.36f, 0.38f)));
			NoCol(Box(b, "DoorFrame", new Vector3(0f, 2.5f, -0.21f), new Vector3(1.9f, 0.07f, 0.05f), new Color(0.35f, 0.36f, 0.38f)));
			NoCol(Box(b, "Canopy", new Vector3(0f, 3.2f, -1.1f), new Vector3(5f, 0.15f, 2f), Concrete));
			NoCol(Box(g, "Brick_Out", new Vector3(hcx, y + 0.008f, (backZ + frontZ) * 0.5f), new Vector3(3f, 0.02f, backZ - frontZ), Paver));
			var sign = GroundExitBuilder.Group(g, "Sign_3Gong");
			sign.localPosition = new Vector3(hcx - 7f, y, frontZ + 5.5f);
			sign.localRotation = Quaternion.Euler(0f, 180f, 0f);
			NoCol(Box(sign, "Plinth", new Vector3(0f, 0.3f, 0f), new Vector3(1.8f, 0.6f, 0.5f), Concrete));
			NoCol(Box(sign, "Face", new Vector3(0f, 0.75f, 0f), new Vector3(1.6f, 0.45f, 0.12f), SignBlue));
		}

		// 긴 화단: 낮은 콘크리트 테두리 + 흙. pos = 가운데 바닥
		static void Bed(Transform g, Vector3 pos, float w, float d)
		{
			NoCol(Box(g, "Box", pos + new Vector3(0f, 0.15f, 0f), new Vector3(w, 0.3f, d), Concrete));
			NoCol(Box(g, "Soil", pos + new Vector3(0f, 0.305f, 0f), new Vector3(w - 0.2f, 0.02f, d - 0.2f), Soil));
		}

		static void Plant(Transform parent, Vector3 pos, float scale, int variant)
		{
			var t = GroundExitBuilder.Group(parent, "Tree");
			t.localPosition = pos;
			NoCol(ProceduralTree.AddModel(t, scale, variant));
		}

		static GameObject Box(Transform p, string n, Vector3 c, Vector3 s, Color col) => GroundExitBuilder.Box(p, n, c, s, null, col);
		static void NoCol(GameObject go) => GroundExitBuilder.NoCol(go);

		static Transform FindChild(Transform root, string name)
		{
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
				if (t != root && t.name == name) return t;
			return null;
		}

#if UNITY_EDITOR
		/// <summary>생성기 없이 다시 만들 때: 생성기가 이름으로 넣는 텍스처 재질을 이 묶음에만 넣음</summary>
		public static void ApplyMaterials(Transform campusGround)
		{
			Material M(string n) => UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Generated/M_Gen_{n}.mat");
			var facade = M("Facade"); var brick = M("Brick"); var brickDark = M("BrickDark"); var concrete = M("Concrete");
			var asphalt = M("Asphalt"); var pavers = M("Pavers");
			foreach (var name in Roots)
			{
				var root = FindChild(campusGround, name);
				if (root == null) continue;
				foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
				{
					string nm = r.gameObject.name, pn = r.transform.parent != null ? r.transform.parent.name : "";
					Material m = null;
					if (nm == "WindowBand") m = facade;
					else if (nm == "Mass" && (pn == "BrickBuilding" || pn == "Building_Mass")) m = brick;
					else if (nm == "Pier") m = brickDark;
					else if (pn == "BrickBuilding" && (nm == "Base" || nm == "Cap")) m = concrete;
					else if (nm == "Asphalt") m = asphalt;
					else if (nm == "Brick_Strip" || nm == "Brick_Out") m = pavers;
					else if (nm == "Box" || nm == "Earth" || nm == "StoneBench" || nm == "Plinth" || (nm == "Mass" && pn == "LabBuilding") || nm == "Pilaster") m = concrete;
					if (m != null) r.sharedMaterial = m;
				}
			}
		}
#endif
	}
}
