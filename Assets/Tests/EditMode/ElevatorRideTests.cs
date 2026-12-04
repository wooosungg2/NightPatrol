using NightPatrol.Player;
using NightPatrol.Run;
using NUnit.Framework;
using UnityEngine;

namespace NightPatrol.Tests
{
    // 12/02 층 이동: 검은 화면 대신 닫힌 칸 안에서 덜컹거리며 운행, 내려가기는 칸 안에서만
    public class ElevatorRideTests
    {
        [Test]
        public void RideEnvelope_JoltsAtStartAndStop_AndTremblesBetween()
        {
            const float seconds = 2.2f;
            Assert.AreEqual(0f, FloorTransition.RideEnvelope(-0.1f, seconds));
            Assert.AreEqual(0f, FloorTransition.RideEnvelope(seconds + 0.1f, seconds));
            Assert.AreEqual(0f, FloorTransition.RideEnvelope(0.5f, 0f), "운행 시간이 0이면 흔들림 없음");

            float start = FloorTransition.RideEnvelope(0f, seconds);
            float middle = FloorTransition.RideEnvelope(seconds * 0.5f, seconds);
            float stop = FloorTransition.RideEnvelope(seconds - 0.02f, seconds);
            Assert.Greater(start, middle, "출발할 때 덜컹");
            Assert.Greater(stop, middle, "멈출 때 덜컹");
            Assert.That(middle, Is.InRange(0.3f, 0.6f), "내려가는 동안 잔잔히");
            for (float t = 0f; t <= seconds; t += 0.05f)
                Assert.That(FloorTransition.RideEnvelope(t, seconds), Is.InRange(0f, 1.5f));
        }

        [Test]
        public void ShakeOffset_IsZeroWithoutStrength_AndStaysSmall()
        {
            Assert.AreEqual(Vector3.zero, PlayerFeel.ShakeOffset(1.3f, 0f));
            bool moved = false;
            var first = PlayerFeel.ShakeOffset(0f, 1f);
            for (float t = 0f; t < 2f; t += 0.03f)
            {
                var offset = PlayerFeel.ShakeOffset(t, 1f);
                Assert.LessOrEqual(Mathf.Abs(offset.x), PlayerFeel.ShakeAmplitude + 1e-5f);
                Assert.LessOrEqual(Mathf.Abs(offset.y), PlayerFeel.ShakeAmplitude * 1.5f + 1e-5f);
                Assert.AreEqual(0f, offset.z);
                if ((offset - first).sqrMagnitude > 1e-8f) moved = true;
            }
            Assert.IsTrue(moved, "시간에 따라 떨림");
            Assert.AreEqual(PlayerFeel.ShakeOffset(0.4f, 1f) * 0.5f, PlayerFeel.ShakeOffset(0.4f, 0.5f), "세기에 비례");
        }

        [Test]
        public void IsInsideCar_NeedsToBeAMarginInsideTheFloor()
        {
            var floor = new Bounds(new Vector3(10f, 0f, 5f), new Vector3(2f, 0.1f, 2f));   // x 9~11, z 4~6
            Assert.IsTrue(Elevator.IsInsideCar(floor, new Vector3(10f, 0f, 5f), 0.3f), "가운데");
            Assert.IsTrue(Elevator.IsInsideCar(floor, new Vector3(10f, 2f, 5f), 0.3f), "높이는 안 봄");
            Assert.IsFalse(Elevator.IsInsideCar(floor, new Vector3(10f, 0f, 4.1f), 0.3f), "문간에 걸쳐 섬");
            Assert.IsFalse(Elevator.IsInsideCar(floor, new Vector3(10f, 0f, 3f), 0.3f), "칸 밖 복도");
            Assert.IsTrue(Elevator.IsInsideCar(floor, new Vector3(10f, 0f, 4.1f), 0f), "여유 0이면 바닥 위면 됨");
        }
    }
}
