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
			yield return new WaitForSeconds(0.4f);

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
					float speed = angle > 45f ? 0f : walkSpeed * (1f - angle / 90f);
					Vector3 step = to / dist * Mathf.Min(dist, speed * Time.deltaTime) + Vector3.down * 2f * Time.deltaTime;
					if (cc != null && cc.enabled) cc.Move(step); else pc.transform.position += new Vector3(step.x, 0f, step.z);

					if (!opened && exitDoor != null && Vector3.Distance(pc.transform.position, exitDoor.transform.position) < openDistance)
					{
						opened = true;
						exitDoor.SetLocked(false);
						exitDoor.TryOpen();
						yield return new WaitForSeconds(pause);
					}
					yield return null;
				}
			}
			yield return new WaitForSeconds(pause);
			if (transition != null && !transition.IsBusy) transition.EndShift();
			// 퇴근 연출(FloorTransition)이 자기 잠금으로 넘겨받는다. 정문 밖에서 휴대폰을 본 뒤 다시 걷게 하려면 이 잠금이 남아 있으면 안 됨 (12/04)
			pc.Lock(this, false);
			routine = null;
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
