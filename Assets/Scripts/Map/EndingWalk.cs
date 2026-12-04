using System.Collections;
using NightPatrol.Player;
using NightPatrol.Run;
using UnityEngine;

namespace NightPatrol
{
	/// <summary>
	/// 1층 엔딩 연출: 2층에서 판정을 통과해 1층에 도착하면(클리어) 조작을 잠그고
	/// 엘리베이터에서 나와 → 동쪽으로 돌아 → 유리문을 열고 → 밖으로 걸어 나간 뒤 FloorTransition.EndShift() ("근무 종료").
	/// 1층 구간(GroundFloor_1F)에 붙고 생성기가 경로·문을 채운다. 1층에서만 켜지므로 다른 층에서는 동작하지 않음.
	/// 경로는 층 루트 기준 좌표 (이 오브젝트가 층 루트 원점에 있음).
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class EndingWalk : MonoBehaviour
	{
		[Tooltip("층 루트 기준 경유점 (엘리베이터 앞 → 출구 앞 → 바깥)")] [SerializeField] private Vector3[] path;
		[Tooltip("열고 지나갈 출구 문")] [SerializeField] private Door exitDoor;
		[Tooltip("이 거리 안으로 들어오면 문을 엶(m)")] [SerializeField] private float openDistance = 2.5f;
		internal const float DefaultWalkSpeed = 1.85f;
		[SerializeField] private float walkSpeed = DefaultWalkSpeed;
		[Tooltip("방향을 트는 빠르기 (도/초)")] [SerializeField] private float turnSpeed = 120f;
		[Tooltip("문이 열린 뒤·나가기 전 잠깐 멈춤(초)")] [SerializeField] private float pause = 0.6f;
		[Tooltip("시선 아래로 (도)")] [SerializeField] private float lookDown = 4f;
		[Tooltip("걷기 빠르기 (m/s). 0보다 크면 씬에 구워진 Walk Speed 대신 이 값. 정문 밖 자동 보행(FloorTransition Auto Walk Speed)과 같게 맞춤 (12/04 사용자)")]
		[SerializeField, Min(0f)] private float walkSpeedOverride = 1.6f;
		[Tooltip("멈춤(문 열릴 때·다 걸은 뒤) 배수 (Pause에 곱함)")]
		[SerializeField, Min(0f)] private float pauseScale = 0.4f;
		[Tooltip("1층에 엘리베이터를 타지 않고 도착하면(시연 PgDn은 엘리베이터 앞에서 엘리베이터를 보고 섬) 칸 안으로 옮겨 밖을 보게 함. 칸 기준 안쪽 거리 (m, 1.1 = 칸 가운데). 0이면 안 옮김")]
		[SerializeField, Min(0f)] private float carDepth = 1.1f;

		PatrolRun run;
		FloorTransition transition;
		Coroutine routine;
		public bool IsWalking => routine != null;

		public void Setup(Vector3[] points, Door door, float speed)
		{
			path = points; exitDoor = door; walkSpeed = Mathf.Max(0.3f, speed);
		}

		void OnEnable()
		{
			if (run == null) run = FindAnyObjectByType<PatrolRun>();
			if (transition == null) transition = FindAnyObjectByType<FloorTransition>();
			if (run != null && run.IsCleared && path != null && path.Length > 0) routine = StartCoroutine(Play());
		}

		void OnDisable()
		{
			if (routine != null) StopCoroutine(routine);
			routine = null;
			var pc = PlayerControl.Current;
			if (pc != null) pc.Lock(this, false);
		}

		IEnumerator Play()
		{
			// 도착 연출(엘리베이터 운행·문 열림)이 끝나기 전에 첫 지점(엘리베이터 밖) 쪽을 보게 한다.
			// 엘리베이터에 타면 보통 안쪽 벽을 보고 서 있어서, 그대로 걸으면 뒤로 180° 돈 뒤 복도에서 또 90°씩 돌아 '한 바퀴' 도는 것처럼 보임.
			// 12/02부터 층 이동에 검은 화면이 없어서(닫힌 칸 안에서 덜컹거리며 운행) 한 번에 돌리면 튀어 보이므로 turnSpeed로 천천히 돌아선다
			var early = PlayerControl.Current;
			Vector3 first = transform.TransformPoint(path[0]);
			// 시연 PgDn(FloorTransition.Skip)은 이 코루틴이 시작된 같은 프레임에 엘리베이터 앞으로 옮기므로 한 프레임 뒤에 본다 (화면은 아직 어두움)
			yield return null;
			PutInCar(early, first);
			while (transition != null && transition.IsBusy)
			{
				if (early != null) TurnToward(early.transform, first, turnSpeed * Time.deltaTime);
				yield return null;
			}
			if (early != null) FaceToward(early.transform, first);
			var pc = PlayerControl.Current;
			if (pc == null) yield break;
			pc.Lock(this, true);
			var cc = pc.GetComponent<CharacterController>();
			var look = pc.GetComponent<PlayerLook>();
			if (look != null) look.SetPitch(lookDown);
			yield return new WaitForSeconds(0.2f);
			float speedNow = walkSpeedOverride > 0f ? walkSpeedOverride : walkSpeed;

			bool opened = false;
			for (int i = 0; i < path.Length; i++)
			{
				Vector3 target = transform.TransformPoint(path[i]);
				while (true)
				{
					Vector3 pos = pc.transform.position;
					Vector3 to = target - pos; to.y = 0f;
					float dist = to.magnitude;
					if (dist < 0.08f) break;
					// 방향: 목표 쪽으로 천천히 돌고, 많이 틀어져 있으면 제자리에서 돌기만
					Quaternion want = Quaternion.LookRotation(to / dist, Vector3.up);
					pc.transform.rotation = Quaternion.RotateTowards(pc.transform.rotation, want, turnSpeed * Time.deltaTime);
					float angle = Quaternion.Angle(pc.transform.rotation, want);
					float speed = angle > 45f ? 0f : speedNow * (1f - angle / 90f);
					Vector3 step = to / dist * Mathf.Min(dist, speed * Time.deltaTime) + Vector3.down * 2f * Time.deltaTime;
					if (cc != null && cc.enabled) cc.Move(step); else pc.transform.position += new Vector3(step.x, 0f, step.z);

					if (!opened && exitDoor != null && Vector3.Distance(pc.transform.position, exitDoor.transform.position) < openDistance)
					{
						opened = true;
						exitDoor.SetLocked(false);
						exitDoor.TryOpen();
						yield return new WaitForSeconds(pause * pauseScale);
					}
					yield return null;
				}
			}
			yield return new WaitForSeconds(pause * pauseScale);
			if (transition != null && !transition.IsBusy) transition.EndShift();
			// 퇴근 연출(FloorTransition)이 자기 잠금으로 넘겨받는다. 정문 밖에서 휴대폰을 본 뒤 다시 걷게 하려면 이 잠금이 남아 있으면 안 됨 (12/04)
			pc.Lock(this, false);
			routine = null;
		}

		// 엘리베이터 칸 밖(엘리베이터 앞)에 서 있으면 칸 안 가운데로 옮기고 문 밖을 보게 한다. 이미 칸 안이면(엘리베이터를 타고 내려옴) 그대로.
		// 칸은 Elevator_Base 기준 로컬 +Z가 안쪽 (문 z 0.1, 칸 가운데 z 1.1, 뒷벽 z 2.1)
		void PutInCar(PlayerControl pc, Vector3 first)
		{
			if (pc == null || carDepth <= 0f) return;
			var doors = FindAnyObjectByType<ElevatorDoors>();
			if (doors == null) return;
			var car = doors.transform;
			Vector3 feet = pc.transform.position;
			if (car.InverseTransformPoint(feet).z > 0.3f) return;   // 이미 칸 안
			Vector3 inside = car.TransformPoint(new Vector3(0f, 0f, carDepth));
			inside.y = feet.y;
			Vector3 outward = -car.forward; outward.y = 0f;
			if (outward.sqrMagnitude < 0.01f) return;
			var rotation = Quaternion.LookRotation(outward.normalized, Vector3.up);
			var movement = pc.GetComponent<PlayerMovement>();
			if (movement != null) movement.Teleport(inside, rotation);
			else pc.transform.SetPositionAndRotation(inside, rotation);
		}

		static void TurnToward(Transform t, Vector3 target, float maxDegrees)
		{
			Vector3 to = target - t.position; to.y = 0f;
			if (to.sqrMagnitude < 0.01f) return;
			t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(to.normalized, Vector3.up), maxDegrees);
		}

		static void FaceToward(Transform t, Vector3 target)
		{
			Vector3 to = target - t.position; to.y = 0f;
			if (to.sqrMagnitude < 0.01f) return;
			t.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
		}
	}
}
