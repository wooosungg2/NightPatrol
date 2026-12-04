using System.Collections;
using System.Reflection;
using NightPatrol.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 01_09: 걷던 중 조작이 잠기면 감속 시간에 걸쳐 멈춘다 (바로 서지도, 계속 가지도 않음)
    public class PlayerWalkSmoothingPlayTests
    {
        private GameObject body;
        private PlayerSettings settings;
        private InputActionAsset actions;
        private bool headBob;

        [SetUp]
        public void SetUp() => headBob = PlayerFeel.HeadBobEnabled;

        [TearDown]
        public void TearDown()
        {
            PlayerFeel.HeadBobEnabled = headBob;
            Time.captureDeltaTime = 0f;
            if (body != null) Object.DestroyImmediate(body);
            if (settings != null) Object.DestroyImmediate(settings);
            if (actions != null) Object.DestroyImmediate(actions);
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private static Vector2 WalkVelocity(PlayerMovement movement) =>
            (Vector2)typeof(PlayerMovement).GetField("walkVelocity", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(movement);

        [UnityTest]
        public IEnumerator WalkingWhenLocked_SlowsDownOverDecelerationTime()
        {
            settings = ScriptableObject.CreateInstance<PlayerSettings>();   // 기본값: 걷기 2.6m/s, 감속 0.1초
            actions = ScriptableObject.CreateInstance<InputActionAsset>();
            var move = actions.AddActionMap("Player").AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");

            body = new GameObject("Player");
            body.SetActive(false);
            var movement = body.AddComponent<PlayerMovement>();
            SetField(movement, "settings", settings);
            SetField(movement, "moveAction", InputActionReference.Create(move));
            body.SetActive(true);
            Assert.IsTrue(movement.enabled, "설정이 다 연결된 플레이어");

            Time.captureDeltaTime = 0.01f;   // 프레임마다 0.01초로 고정
            yield return null;
            Vector3 start = body.transform.position;
            SetField(movement, "walkVelocity", new Vector2(0f, settings.WalkSpeed));   // 앞으로 걷는 중
            movement.SetBlocked(this, true);

            for (int i = 0; i < 20; i++) yield return null;

            Vector3 moved = body.transform.position - start;
            float forward = Vector3.Dot(moved, body.transform.forward);
            Assert.AreEqual(Vector2.zero, WalkVelocity(movement), "감속 시간 뒤에는 멈춤");
            // 걷는 속도에서 감속 시간에 걸쳐 고르게 멈추면 속도 × 시간 ÷ 2만큼 더 감 (2.6m/s·0.1초 → 0.13m, 프레임 0.01초면 0.117m)
            float expected = settings.WalkSpeed * settings.DecelerationTime / 2f;
            Assert.That(forward, Is.GreaterThan(expected * 0.5f).And.LessThan(expected * 1.2f), $"미끄러진 거리 {forward:0.000}m");
        }

        // 11/27: 발소리는 PlayerSounds 한 곳에서 낸다. 걷는 느낌(PlayerFeel)이 있으면 그 걸음마다 (화면 흔들림과 같은 박자),
        // 걸은 거리로 따로 세지 않는다 (둘 다 세면 발소리가 두 번 남)
        [UnityTest]
        public IEnumerator Footsteps_FollowTheWalkingFeelSteps_NotTheirOwnDistance()
        {
            settings = ScriptableObject.CreateInstance<PlayerSettings>();
            body = new GameObject("Player");
            var sounds = body.AddComponent<NightPatrol.Audio.PlayerSounds>();
            var feel = body.AddComponent<PlayerFeel>();
            yield return null;   // PlayerSounds.Update가 걷는 느낌을 찾음

            for (int i = 0; i < 100; i++) feel.Tick(settings, settings.WalkSpeed, false, true, true, 0.01f);
            Assert.Greater(feel.Steps, 0);
            Assert.AreEqual(feel.Steps, sounds.StepsHeard, "걸음마다 한 번");

            body.transform.position += Vector3.forward * 5f * 0.18f;   // 걸은 거리만으로는 세지 않음
            yield return null;
            Assert.AreEqual(feel.Steps, sounds.StepsHeard);
        }

        // 12/03 엔딩: 연출이 몸을 직접 옮기는 동안(입력 없음, 몸 충돌체 꺼짐)에도 Cutscene Speed만큼 걸음·발소리, 0이면 입력대로
        [UnityTest]
        public IEnumerator CutsceneSpeed_StepsWithoutInput_EvenWithTheBodyColliderOff()
        {
            settings = ScriptableObject.CreateInstance<PlayerSettings>();
            actions = ScriptableObject.CreateInstance<InputActionAsset>();
            var move = actions.AddActionMap("Player").AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            body = new GameObject("Player");
            body.SetActive(false);
            var movement = body.AddComponent<PlayerMovement>();
            SetField(movement, "settings", settings);
            SetField(movement, "moveAction", InputActionReference.Create(move));
            var eye = new GameObject("Camera");
            eye.transform.SetParent(body.transform, false);
            eye.AddComponent<Camera>().enabled = false;
            body.SetActive(true);
            var feel = body.GetComponent<PlayerFeel>();
            Assert.IsNotNull(feel, "PlayerMovement가 붙임");
            body.GetComponent<CharacterController>().enabled = false;

            Time.captureDeltaTime = 0.01f;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(0, feel.Steps, "입력이 없으면 안 걸음");
            feel.CutsceneSpeed = settings.WalkSpeed;
            for (int i = 0; i < 100; i++) yield return null;   // 1초
            Assert.Greater(feel.Steps, 0, "연출 걷기에도 걸음 (발소리)");
            int steps = feel.Steps;
            feel.CutsceneSpeed = 0f;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(steps, feel.Steps, "0이면 입력대로 (멈춤)");
        }

        // 12/03 사용자: 엔딩에서 걸어갈 때 발소리·위아래 흔들림이 없었음. 송지우님 EndingWalk(엘리베이터 → 정문)는 조작을 잠그고
        // 몸을 직접 옮겨서 입력 빠르기가 0이었다 → 조작이 잠긴 채 연출이 몸을 옮기면 그 빠르기로 걸음(발소리)·흔들림.
        // 순간이동은 걸음이 아니고, 잠기지 않았으면 입력대로 (밖에서 옮겨져도 걸음 아님)
        [UnityTest]
        public IEnumerator LockedAndMovedByACutscene_StepsAndBobs_ButNotForTeleports()
        {
            PlayerFeel.HeadBobEnabled = true;   // 이 PC 설정에서 화면 흔들림을 껐어도
            settings = ScriptableObject.CreateInstance<PlayerSettings>();
            actions = ScriptableObject.CreateInstance<InputActionAsset>();
            var move = actions.AddActionMap("Player").AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            body = new GameObject("Player");
            body.SetActive(false);
            var movement = body.AddComponent<PlayerMovement>();
            SetField(movement, "settings", settings);
            SetField(movement, "moveAction", InputActionReference.Create(move));
            var eye = new GameObject("Camera");
            eye.transform.SetParent(body.transform, false);
            eye.AddComponent<Camera>().enabled = false;
            var sounds = body.AddComponent<NightPatrol.Audio.PlayerSounds>();
            body.SetActive(true);
            var feel = body.GetComponent<PlayerFeel>();
            body.GetComponent<CharacterController>().enabled = false;   // 연출처럼 몸을 직접 옮김
            Time.captureDeltaTime = 0.01f;
            yield return null;

            for (int i = 0; i < 50; i++)
            {
                body.transform.position += Vector3.forward * 0.013f;
                yield return null;
            }
            Assert.AreEqual(0, feel.Steps, "잠기지 않았으면 입력대로");

            movement.SetBlocked(this, true);
            float lowest = 0f;
            for (int i = 0; i < 200; i++)   // 2초, 엔딩 걷기 빠르기 1.3m/s
            {
                body.transform.position += Vector3.forward * PlayerFeel.CutsceneStrollSpeed * 0.01f;
                yield return null;
                lowest = Mathf.Min(lowest, feel.Offset.y);
            }
            Assert.AreEqual(PlayerFeel.CutsceneStrollSpeed, feel.CarriedSpeed, 0.01f);
            Assert.That(feel.Steps, Is.InRange(3, 5), "초당 2걸음");
            Assert.AreEqual(feel.Steps, sounds.StepsHeard, "걸음마다 발소리");
            Assert.Less(lowest, -settings.BobHeight * 0.8f, "평소 걷기만큼 위아래로");

            int steps = feel.Steps;
            body.transform.position += Vector3.forward * 30f;   // 순간이동
            yield return null;
            Assert.AreEqual(0f, feel.CarriedSpeed, "순간이동은 빠르기 0");
            Assert.AreEqual(steps, feel.Steps, "순간이동은 걸음이 아님");
        }
    }
}
