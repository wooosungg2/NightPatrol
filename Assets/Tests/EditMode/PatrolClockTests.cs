using NightPatrol.Run;
using NUnit.Framework;

namespace NightPatrol.Tests
{
    // 06_03 (재미 보강 기획 07 5.2): 시각 = 자정부터 근무 시간 + 실패마다 30분 ("졸았다"). 전화 상태 표시줄이 쓴다
    public class PatrolClockTests
    {
        [Test]
        public void Minutes_ArePlayTime_Plus30PerFailure()
        {
            Assert.AreEqual(0, PatrolRun.ClockMinutesOf(0f, 1));
            Assert.AreEqual(0, PatrolRun.ClockMinutesOf(59.9f, 1));
            Assert.AreEqual(1, PatrolRun.ClockMinutesOf(60f, 1));
            Assert.AreEqual(2, PatrolRun.ClockMinutesOf(125f, 1));
            Assert.AreEqual(62, PatrolRun.ClockMinutesOf(125f, 3), "2번 실패 = 60분");
            Assert.AreEqual(0, PatrolRun.ClockMinutesOf(-5f, 0), "음수·0회차는 0");
        }

        // 12/04 사용자 "1시간씩만 추가해 층 내려갈 때마다, 핸드폰 시간이 빨리 지나가게, 엔딩 때 시간이 05:32보다 크면 플레이 시간 기준":
        // 5층 00시에서 시작, 실제 1분 = 10분, 한 층 내려갈 때마다 +1시간, 1층(엔딩)은 05:32 — 그때까지 흐른 시각이 늦으면 그 시각
        [Test]
        public void Minutes_RunTenTimesFaster_AddAnHourPerFloor_AndAreAtLeast0532OnTheLastFloor()
        {
            const int lastFloor = 5 * 60 + 32;
            Assert.AreEqual(1, PatrolRun.ClockMinutesOf(6f, 1, 10f), "실제 6초 = 1분");
            Assert.AreEqual(25, PatrolRun.ClockMinutesOf(150f, 1, 10f, 0, false, 60, lastFloor), "5층 2분 30초 → 00:25");
            Assert.AreEqual(85, PatrolRun.ClockMinutesOf(150f, 1, 10f, 1, false, 60, lastFloor), "4층으로 내려오면 01:25");
            Assert.AreEqual(265, PatrolRun.ClockMinutesOf(510f, 1, 10f, 3, false, 60, lastFloor), "2층, 근무 8분 30초 → 04:25");
            Assert.AreEqual(lastFloor, PatrolRun.ClockMinutesOf(510f, 1, 10f, 4, true, 60, lastFloor), "1층: 흐른 시각(05:25)이 이르면 05:32");
            Assert.AreEqual(370, PatrolRun.ClockMinutesOf(780f, 1, 10f, 4, true, 60, lastFloor), "1층: 근무 13분이면 06:10 (플레이 시간 기준)");
            Assert.AreEqual(440, PatrolRun.ClockMinutesOf(1200f, 3, 10f, 3, false, 60, lastFloor), "1층 전에는 05:32를 넘어도 그대로 감 (근무 20분 → 200분 + 실패 2번 60분 + 2층 180분 = 07:20)");
            Assert.AreEqual(35, PatrolRun.ClockMinutesOf(30f, 2, 10f, 0, false, 60, lastFloor), "실패하면 5층(00시)으로 + 졸았던 30분");
            Assert.AreEqual("05:32", PatrolRun.ClockText(PatrolRun.ClockMinutesOf(0f, 1, 10f, 4, true, 60, lastFloor)));
        }

        [Test]
        public void Text_IsTwentyFourHour_AndWrapsAtMidnight()
        {
            Assert.AreEqual("00:00", PatrolRun.ClockText(0));
            Assert.AreEqual("00:31", PatrolRun.ClockText(31));
            Assert.AreEqual("01:02", PatrolRun.ClockText(62));
            Assert.AreEqual("00:05", PatrolRun.ClockText(1445));
            Assert.AreEqual("23:59", PatrolRun.ClockText(-1));
        }
    }
}
