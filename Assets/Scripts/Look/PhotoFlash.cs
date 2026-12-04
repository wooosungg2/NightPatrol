using System.Collections;
using System.Collections.Generic;
using NightPatrol.Anomalies;
using NightPatrol.Phone;
using NightPatrol.Photo;
using UnityEngine;
using UnityEngine.UI;

namespace NightPatrol.Look
{
	/// <summary>
	/// 촬영 연출: 찍는 순간 화면이 하얗게 번쩍 + 플래시 빛, 이상현상이 찍혔으면 그 자리에서 빛 알갱이가 안쪽으로 빨려 들어감
	/// ('카메라에 가둔다'는 느낌).
	/// 12/02 통합(시스템 담당): 알갱이가 너무 빨리(0.45초) 작게 사라져 모양이 안 보이던 문제 — 이상현상 크기의 구에 알갱이가 떠올랐다가
	/// 점점 빨라지며 가운데로 모이고(0.9초) 끝에 반짝. 사라지는 이상현상의 복사본(시스템 CaptureVanish)과 같은 가운데·크기·시간에 맞춘다.
	/// CameraApp.Taken(찍음) · Captured(이상현상이 찍혀 사라짐)를 듣기만 하고 판정·사라지기는 건드리지 않는다.
	/// 사용법: Floor5 씬 아무 오브젝트에 붙이면 끝. 셰이더 칸은 자동으로 채워짐 (비면 ⋮ → Reset).
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class PhotoFlash : MonoBehaviour
	{
		[Header("화면 번쩍")]
		[SerializeField, Range(0f, 1f)] private float screenFlash = 0.75f;
		[SerializeField, Min(0.02f)] private float screenFlashSeconds = 0.28f;

		[Header("플래시 빛")]
		[SerializeField, Min(0f)] private float lightIntensity = 6f;
		[SerializeField, Min(0.5f)] private float lightRange = 12f;
		[SerializeField, Min(0.02f)] private float lightSeconds = 0.2f;
		[SerializeField] private Color lightColor = new Color(0.92f, 0.96f, 1f);

		[Header("가두기 (이상현상이 찍혔을 때)")]
		[SerializeField] private bool captureEffect = true;
		[SerializeField] private Color captureColor = new Color(0.75f, 0.9f, 1f, 0.9f);
		[Tooltip("반지름이 Capture Radius일 때의 알갱이 수 (큰 이상현상일수록 더 많음, 최대 4배)")]
		[SerializeField, Min(1)] private int captureParticles = 60;
		[Tooltip("사라지는 모습(CaptureVanish)이 없을 때의 구 반지름 (m). 있으면 그 이상현상 크기")]
		[SerializeField, Min(0.1f)] private float captureRadius = 0.7f;
		[Tooltip("사라지는 모습이 없을 때 빨려 들어가는 시간 (초). 있으면 그 시간 (CameraApp Vanish Seconds)")]
		[SerializeField, Min(0.1f)] private float captureSeconds = 0.9f;
		[Tooltip("알갱이 크기 (반지름 1m일 때, m). 반지름에 비례하고 ±35% 섞임")]
		[SerializeField, Min(0.01f)] private float captureSize = 0.12f;
		[SerializeField] private AudioClip captureClip;
		[SerializeField, Range(0f, 1f)] private float captureVolume = 0.6f;

		[Header("셰이더 (자동으로 채워짐)")]
		[SerializeField] private Shader particleShader;

		const string ParticleShaderName = "NightPatrol/RainParticle";

		CameraApp app;
		Image flashImage;
		Light flashLight;
		Material particleMat;
		Coroutine flashRoutine;
		float nextFind;

		void Reset() => FillShader();
		void OnValidate() => FillShader();

		void FillShader()
		{
#if UNITY_EDITOR
			if (particleShader == null) particleShader = Shader.Find(ParticleShaderName);
#endif
		}

		void Start()
		{
			if (particleShader == null) particleShader = Shader.Find(ParticleShaderName);
			if (particleShader != null)
			{
				particleMat = new Material(particleShader) { name = "M_CaptureSpark (runtime)" };
				particleMat.SetColor("_Color", new Color(1.6f, 1.6f, 1.6f, 1f));   // 어두운 복도에서도 보이게 밝게 (HDR이면 번짐)
				particleMat.SetFloat("_Round", 1f);
				particleMat.SetFloat("_Softness", 0.8f);
			}
			BuildOverlay();
		}

		void Update()
		{
			// 폰·카메라 앱이 늦게 생길 수 있어서 못 찾았으면 가끔 다시 찾음
			if (app != null || Time.unscaledTime < nextFind) return;
			nextFind = Time.unscaledTime + 1f;
			app = FindAnyObjectByType<CameraApp>(FindObjectsInactive.Include);
			if (app != null) { app.Taken += OnTaken; app.Captured += OnCaptured; }
		}

		void OnDestroy()
		{
			if (app != null) { app.Taken -= OnTaken; app.Captured -= OnCaptured; }
			if (particleMat != null) Destroy(particleMat);
		}

		// ── 찍음 ──

		void OnTaken(CameraApp.Picture picture, int anomalies)
		{
			if (flashRoutine != null) StopCoroutine(flashRoutine);
			flashRoutine = StartCoroutine(Flash());
		}

		IEnumerator Flash()
		{
			var cam = Camera.main;
			if (flashLight == null)
			{
				var go = new GameObject("PhotoFlash_Light (runtime)");
				go.transform.SetParent(transform, false);
				flashLight = go.AddComponent<Light>();
				flashLight.type = LightType.Point;
				flashLight.shadows = LightShadows.None;
			}
			flashLight.range = lightRange;
			flashLight.color = lightColor;
			if (cam != null) flashLight.transform.position = cam.transform.position + cam.transform.forward * 0.4f;
			flashLight.enabled = true;

			float total = Mathf.Max(screenFlashSeconds, lightSeconds);
			for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
			{
				float a = 1f - Mathf.Clamp01(t / screenFlashSeconds);
				float l = 1f - Mathf.Clamp01(t / lightSeconds);
				if (flashImage != null) flashImage.color = new Color(1f, 1f, 1f, screenFlash * a * a);
				flashLight.intensity = lightIntensity * l * l;
				yield return null;
			}
			if (flashImage != null) flashImage.color = new Color(1f, 1f, 1f, 0f);
			flashLight.enabled = false;
			flashRoutine = null;
		}

		void BuildOverlay()
		{
			var canvasGo = new GameObject("PhotoFlash_Overlay (runtime)");
			canvasGo.transform.SetParent(transform, false);
			var canvas = canvasGo.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = 31000;
			flashImage = new GameObject("Flash").AddComponent<Image>();
			flashImage.transform.SetParent(canvasGo.transform, false);
			flashImage.raycastTarget = false;
			flashImage.color = new Color(1f, 1f, 1f, 0f);
			var r = flashImage.rectTransform;
			r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
			r.offsetMin = r.offsetMax = Vector2.zero;
		}

		// ── 이상현상이 찍혀 사라짐 ──

		void OnCaptured(IReadOnlyList<Anomaly> captured)
		{
			if (!captureEffect || captured == null) return;
			foreach (var a in captured)
			{
				if (a == null) continue;
				// 사라지는 모습(CaptureVanish)이 있으면 그 가운데·크기·시간, 없으면 예전처럼 렌더러 가운데 + 정해 둔 반지름
				Vector3 at;
				float radius = captureRadius, life = captureSeconds;
				if (CaptureVanish.TryGetSpot(a, out var spot))
				{
					at = spot.Center;
					radius = spot.Radius;
					life = spot.Seconds;
				}
				else at = CenterOf(a);
				Implode(at, radius, life);
				// 빨려 들어가는 소리: 다 모이는 순간에 끝나게 늦춰 틈 (소리가 더 길면 바로). 찍은 사람 귀 가까이 (멀리 찍어도 작아지지 않게, 방향은 그쪽)
				if (captureClip != null) StartCoroutine(PlayCaptureSound(at, Mathf.Max(0f, life - captureClip.length)));
			}
		}

		/// <summary>이상현상이 있던 자리: 촬영 대상 → 렌더러들(꺼진 것 포함)의 가운데 → 오브젝트 위치</summary>
		static Vector3 CenterOf(Anomaly a)
		{
			var target = a.GetComponentInChildren<PhotoTarget>(true);
			if (target != null) return target.transform.position;
			var renderers = a.GetComponentsInChildren<Renderer>(true);
			if (renderers.Length == 0) return a.transform.position;
			Vector3 sum = Vector3.zero;
			int n = 0;
			foreach (var r in renderers)
			{
				if (r is ParticleSystemRenderer) continue;
				sum += r.transform.position;
				n++;
			}
			return n > 0 ? sum / n : a.transform.position;
		}

		void Implode(Vector3 at, float radius, float life)
		{
			radius = Mathf.Max(0.1f, radius);
			life = Mathf.Max(0.1f, life);
			var go = new GameObject("PhotoCapture_Implode (runtime)");
			go.SetActive(false);
			go.transform.position = at;
			var ps = go.AddComponent<ParticleSystem>();
			var psr = go.GetComponent<ParticleSystemRenderer>();

			// 큰 이상현상일수록 많이 (반지름 Capture Radius일 때 2배, 최대 4배)
			int count = Mathf.Clamp(Mathf.RoundToInt(captureParticles * 2f * Mathf.Sqrt(radius / Mathf.Max(0.1f, captureRadius))),
				captureParticles, captureParticles * 4);
			float size = Mathf.Clamp(captureSize * radius, 0.045f, 0.35f);
			var main = ps.main;
			main.playOnAwake = true;
			main.loop = false;
			main.duration = life;
			main.startLifetime = life;
			main.startSpeed = -radius / life;                           // 껍질에서 가운데로 (아래 속도 배율의 평균이 1이라 끝에 딱 가운데)
			main.startSize = new ParticleSystem.MinMaxCurve(size * 0.65f, size * 1.35f);
			main.startColor = captureColor;
			main.simulationSpace = ParticleSystemSimulationSpace.World;
			main.maxParticles = count;
			main.stopAction = ParticleSystemStopAction.Destroy;

			var emission = ps.emission;
			emission.rateOverTime = 0f;
			emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Min(count, short.MaxValue)) });

			var shape = ps.shape;
			shape.enabled = true;
			shape.shapeType = ParticleSystemShapeType.Sphere;
			shape.radius = radius;
			shape.radiusThickness = 0f;                                  // 껍질에서만

			// 처음엔 구 모양으로 떠 있다가 점점 빨라지며 빨려 들어감 (배율 2t — 평균 1)
			var velocity = ps.velocityOverLifetime;
			velocity.enabled = true;
			velocity.speedModifier = new ParticleSystem.MinMaxCurve(2f, AnimationCurve.Linear(0f, 0f, 1f, 1f));

			// 나타날 때 부드럽게, 모일 때까지 크게, 가운데에서 작아짐
			var color = ps.colorOverLifetime;
			color.enabled = true;
			var fade = new Gradient();
			fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
				new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 1f) });
			color.color = fade;
			var sizeOverLife = ps.sizeOverLifetime;
			sizeOverLife.enabled = true;
			sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
				new Keyframe(0f, 0.6f), new Keyframe(0.12f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0.2f)));

			psr.renderMode = ParticleSystemRenderMode.Billboard;
			psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			psr.maxParticleSize = 0.08f;                                 // 눈앞을 지나는 알갱이가 화면을 덮지 않게
			psr.sharedMaterial = particleMat;
			go.SetActive(true);

			// 가운데에서 점점 밝아지다가 다 모이면 반짝하고 꺼짐 (알갱이와 따로 — 알갱이가 사라져도 끝까지)
			var spark = new GameObject("PhotoCapture_Spark (runtime)").AddComponent<Light>();
			spark.transform.SetParent(transform, false);
			spark.transform.position = at;
			spark.type = LightType.Point;
			spark.shadows = LightShadows.None;
			spark.color = captureColor;
			spark.range = Mathf.Max(captureRadius, radius) * 3f;
			spark.intensity = 0f;
			StartCoroutine(Spark(spark, life));
		}

		IEnumerator PlayCaptureSound(Vector3 at, float delay)
		{
			if (delay > 0f) yield return new WaitForSeconds(delay);
			if (captureClip == null) yield break;
			var cam = Camera.main;
			Vector3 from = cam != null ? cam.transform.position + Vector3.ClampMagnitude(at - cam.transform.position, 1.5f) : at;
			AudioSource.PlayClipAtPoint(captureClip, from, captureVolume);
		}

		const float SparkPeak = 5f, SparkFade = 0.18f;

		static IEnumerator Spark(Light l, float life)
		{
			for (float t = 0f; t < life + SparkFade && l != null; t += Time.deltaTime)
			{
				float k = t < life ? t / life : 1f - (t - life) / SparkFade;
				l.intensity = SparkPeak * k * k;                             // 빨려 들어갈수록 밝아지고, 다 모이면 빠르게 꺼짐
				yield return null;
			}
			if (l != null) Destroy(l.gameObject);
		}
	}
}
