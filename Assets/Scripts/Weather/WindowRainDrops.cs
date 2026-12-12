using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightPatrol.Weather
{
	/// <summary>
	/// 빗소리가 나는 창(복도 바깥 창·끝 통창·홀 창·강의실 창문)의 유리마다 흘러내리는 빗방울을 얹는다 (유리지붕과 같은 RainGlass 셰이더).
	/// 유리 판(이름 Glass) 바로 안쪽에 같은 크기 판을 하나 붙임 → 창이 열리고 닫히거나 층마다 숨겨져도 같이 따라감.
	/// 게임 씬을 불러오면 스스로 붙는다. 맵·씬 파일은 바꾸지 않음
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class WindowRainDrops : MonoBehaviour
	{
		const string GlassShaderName = "NightPatrol/RainGlass";
		public const string OverlayName = "RainDrops (runtime)";

		[SerializeField] private Color tint = new Color(0.78f, 0.85f, 0.88f, 0.04f);
		[SerializeField, Min(0.5f)] private float dropDensity = 6f;
		[SerializeField, Range(0.05f, 0.6f)] private float dropSize = 0.26f;
		[SerializeField, Min(0f)] private float flowSpeed = 0.5f;
		[SerializeField, Range(0f, 1f)] private float staticDrops = 0.6f;

		readonly Dictionary<Vector3Int, Material> mats = new Dictionary<Vector3Int, Material>();
		readonly List<GameObject> made = new List<GameObject>();
		Shader shader;

		public int Count => made.Count;

		void Start() => Build();

		void OnDestroy()
		{
			foreach (var go in made) if (go != null) Destroy(go);
			foreach (var m in mats.Values) if (m != null) Destroy(m);
		}

		public void Build()
		{
			shader = Shader.Find(GlassShaderName);
			if (shader == null) return;
			var gen = FindAnyObjectByType<FloorGenerator>(FindObjectsInactive.Include);
			if (gen == null) return;
			var root = gen.transform;

			// 복도 바깥 창 (도면의 창 벽): 바깥 방향을 도면에서 알 수 있음
			var layout = FloorLayoutData.GetLayout(gen.floorNumber);
			if (layout != null)
				foreach (var wall in layout.windowWalls)
				{
					var t = Find(root, wall.name);
					if (t == null) continue;
					Vector3 inward = root.TransformDirection(new Vector3(-wall.thick.x, 0f, -wall.thick.y)).normalized;
					foreach (var r in t.GetComponentsInChildren<Renderer>(true))
						if (r.name == "Glass") Overlay(r.transform, inward);
				}

			// 강의실 창문: 창 칸의 -Z가 안쪽
			foreach (var unit in root.GetComponentsInChildren<WindowUnit>(true))
			{
				Vector3 inward = -unit.transform.forward;
				foreach (var r in unit.GetComponentsInChildren<Renderer>(true))
					if (r.name == "Glass") Overlay(r.transform, inward);
			}
		}

		void Overlay(Transform glass, Vector3 inward)
		{
			if (glass.Find(OverlayName) != null) return;
			// 유리 상자에서 가장 얇은 축 = 판의 앞뒤 방향 (창 벽 유리는 로컬 X, 강의실 창은 로컬 Z가 얇음)
			Vector3 s = glass.localScale;
			int k = Mathf.Abs(s.x) <= Mathf.Abs(s.y) && Mathf.Abs(s.x) <= Mathf.Abs(s.z) ? 0 : (Mathf.Abs(s.y) <= Mathf.Abs(s.z) ? 1 : 2);
			if (k == 1) return;                                                        // 누운 유리(지붕)는 SkylightRain 몫
			Vector3 axis = k == 0 ? Vector3.right : Vector3.forward;
			float side = Vector3.Dot(glass.InverseTransformDirection(inward), axis) >= 0f ? 1f : -1f;

			var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
			q.name = OverlayName;
			var c = q.GetComponent<Collider>();
			if (c != null) Destroy(c);
			q.transform.SetParent(glass, false);
			// Quad는 -Z 쪽에서 보임 → 보이는 면이 안쪽(복도·강의실)을 향하게, 유리 면 바로 앞
			q.transform.localRotation = Quaternion.LookRotation(-side * axis, Vector3.up);
			q.transform.localPosition = axis * (side * 0.6f);
			q.transform.localScale = Vector3.one;
			var r = q.GetComponent<MeshRenderer>();
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.receiveShadows = false;
			r.sharedMaterial = GetMaterial(inward);
			made.Add(q);
		}

		// 같은 방향 창은 머티리얼 하나를 같이 씀 (무늬는 월드 좌표라 이어짐)
		Material GetMaterial(Vector3 inward)
		{
			Vector3 across = Vector3.Cross(Vector3.up, inward);
			if (across.sqrMagnitude < 1e-6f) across = Vector3.right;
			across.Normalize();
			var key = Vector3Int.RoundToInt(across * 20f);
			if (mats.TryGetValue(key, out var m) && m != null) return m;
			m = new Material(shader) { name = "M_WindowRainDrops (runtime)" };
			m.SetColor("_Tint", tint);
			m.SetFloat("_DropDensity", dropDensity);
			m.SetFloat("_DropSize", dropSize);
			m.SetFloat("_Speed", flowSpeed);
			m.SetFloat("_Static", staticDrops);
			m.SetVector("_Origin", Vector3.zero);
			m.SetVector("_Down", Vector3.down);
			m.SetVector("_Across", across);
			return mats[key] = m;
		}

		static Transform Find(Transform root, string name)
		{
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
				if (t.name == name) return t;
			return null;
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		static void Install()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			if (FindAnyObjectByType<WindowRainDrops>() != null) return;
			if (FindAnyObjectByType<FloorGenerator>(FindObjectsInactive.Include) == null) return;
			var go = new GameObject("WindowRainDrops (runtime)");
			SceneManager.MoveGameObjectToScene(go, scene);
			go.AddComponent<WindowRainDrops>();
		}
	}
}
