using System.Collections;
using System.Collections.Generic;
using NightPatrol.Anomalies;
using NightPatrol.Patrol;
using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 12/02 통합: 평소 잠긴 강의실(503·504·527·528)은 이상현상이 생기면 문을 열 수 있다 (송지우님 RoomAnomalyAccess).
    // 찍으려고 연 문을 다시 잠그지 않으면 엘리베이터 판정에서 "미처리 1건"으로 실패하던 문제 —
    // 이상현상이 찍혀서 사라졌으면 그 방 문은 그 층 판정에서 빠진다 (휴대폰 촬영이 걸림을 푼 사물과 같은 ClearedByPhoto)
    public class RoomAnomalyDoorTests
    {
        private class FakeAnomaly : Anomaly
        {
            public override void Activate() => IsActive = true;
            public override void Deactivate() => IsActive = false;
        }

        private readonly List<GameObject> created = new List<GameObject>();
        private PatrolRun run;
        private Door door;
        private FakeAnomaly anomaly;

        // FloorGenerator_5F/503 아래 문 하나 + 이상현상 하나, 5층 시작
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            run = New("PatrolRun").AddComponent<PatrolRun>();
            var floor = New("FloorGenerator_5F");
            floor.SetActive(false);
            floor.AddComponent<RoomAnomalyAccess>();
            var room = new GameObject("503");
            room.transform.SetParent(floor.transform, false);
            var doorObject = new GameObject("R03.Door.01");
            doorObject.transform.SetParent(room.transform, false);
            door = doorObject.AddComponent<Door>();
            door.Id = "R03.Door.01";
            door.playerCanUnlock = false;   // 열쇠 없는 강의실
            var anomalyObject = new GameObject("503 Anomaly");
            anomalyObject.transform.SetParent(room.transform, false);
            anomaly = anomalyObject.AddComponent<FakeAnomaly>();
            floor.SetActive(true);
            yield return null;   // Start: 방·문·이상현상 연결, 5층 시작 (문은 잠김)
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created)
                if (go != null) Object.DestroyImmediate(go);
            created.Clear();
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        [UnityTest]
        public IEnumerator PhotographedRoomAnomaly_LeavesItsOpenedDoorOutOfTheJudgment()
        {
            Assert.IsTrue(door.IsLocked);
            Assert.IsFalse(door.playerCanUnlock);
            anomaly.Activate();
            yield return null;
            Assert.IsTrue(door.playerCanUnlock, "이상현상이 생기면 문을 열 수 있음");
            door.Interact(null);   // 잠금을 풀고 엶
            Assert.IsTrue(door.IsOpen);
            Assert.IsFalse(door.IsTaskClear, "연 문을 그대로 두면 미처리");

            run.Photos.Record(new List<Anomaly> { anomaly }, run.PlaySeconds);   // 찍힘 (CameraApp과 같은 순서)
            anomaly.Deactivate();                                                 // 사라짐
            yield return null;
            Assert.IsFalse(door.playerCanUnlock, "다시 열쇠 없음");
            Assert.IsTrue(door.IsOpen, "문 상태는 그대로 (플레이어가 안에 있을 수 있음)");
            Assert.IsTrue(door.IsTaskClear, "찍혀서 사라졌으면 이번 층 판정에서 빠짐");
            CollectionAssert.DoesNotContain(PatrolInspection.FindUnfinished(), door);

            run.RestartFloor();   // 층이 다시 시작되면 다시 판정 대상
            yield return null;
            Assert.IsFalse(door.ClearedByPhoto);
        }

        [UnityTest]
        public IEnumerator RoomAnomalyGoneWithoutAPhoto_TheOpenedDoorStillCounts()
        {
            anomaly.Activate();
            yield return null;
            door.Interact(null);
            Assert.IsTrue(door.IsOpen);

            anomaly.Deactivate();   // 찍지 않고 꺼짐 (층이 넘어감 등)
            yield return null;
            Assert.IsFalse(door.IsTaskClear, "찍힌 기록이 없으면 그대로 판정");
            CollectionAssert.Contains(PatrolInspection.FindUnfinished(), door);
        }
    }
}
