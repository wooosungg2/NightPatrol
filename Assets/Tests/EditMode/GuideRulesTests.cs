using NightPatrol.Guide;
using NUnit.Framework;

namespace NightPatrol.Tests
{
    // 12/02 첫 회차 안내 규칙: 반짝임 2~3번, 동작마다 처음 한 번, 처음 포착 때 잠깐 느려짐
    public class GuideRulesTests
    {
        [Test]
        public void Pulse_FlashesThreeTimes_ThenStays()
        {
            Assert.AreEqual(0f, GuideRules.Pulse(0f), 1e-4f);
            Assert.AreEqual(1f, GuideRules.Pulse(GuideRules.PulsePeriod * 0.5f), 1e-4f, "첫 번째 가장 밝을 때");
            Assert.AreEqual(1f, GuideRules.Pulse(GuideRules.PulsePeriod * 2.5f), 1e-4f, "세 번째 가장 밝을 때");
            Assert.AreEqual(0f, GuideRules.Pulse(GuideRules.PulsePeriod * GuideRules.PulseCount), 1e-4f, "세 번 뒤로는 그대로");
            Assert.AreEqual(0f, GuideRules.Pulse(10f));
            Assert.AreEqual(0f, GuideRules.Pulse(-1f));
            Assert.That(GuideRules.PulseCount, Is.InRange(2, 3), "사용자 12/02: 2~3번");
            Assert.That(1f / GuideRules.PulsePeriod, Is.LessThan(3f), "초당 3번보다 느리게 (광과민)");
        }

        // 12/02: 카메라 앱 아이콘 둘레·첫 이상현상 외곽선은 그 동작을 할 때까지 천천히 깜빡임
        [Test]
        public void Blink_SlowlyBetweenTheFloorAndFull()
        {
            Assert.AreEqual(1f, GuideRules.Blink(0f), 1e-4f, "처음이 가장 밝음");
            Assert.AreEqual(GuideRules.BlinkFloor, GuideRules.Blink(GuideRules.BlinkPeriod * 0.5f), 1e-4f, "반 주기에 가장 어두움");
            Assert.AreEqual(1f, GuideRules.Blink(GuideRules.BlinkPeriod * 3f), 1e-4f, "계속 깜빡임");
            for (float t = 0f; t < 3f; t += 0.07f)
                Assert.That(GuideRules.Blink(t), Is.InRange(GuideRules.BlinkFloor - 1e-4f, 1f + 1e-4f));
            Assert.Greater(GuideRules.BlinkFloor, 0f, "아주 꺼지지는 않음");
            Assert.That(1f / GuideRules.BlinkPeriod, Is.LessThan(3f), "초당 3번보다 느리게 (광과민)");
            Assert.AreEqual(1f, GuideRules.Blink(5f, 0f), "주기가 없으면 그대로");
        }

        [Test]
        public void Pick_ShowsOneStep_InPriorityOrder()
        {
            var facts = new GuideFacts { JournalPending = true, ElevatorReady = true, Spotted = true };
            Assert.AreEqual(GuideStep.Camera, GuideRules.Pick(facts), "포착이 엘리베이터·일지보다 먼저");
            facts.CameraOpen = true;
            Assert.AreEqual(GuideStep.Shutter, GuideRules.Pick(facts), "카메라를 든 동안은 촬영 안내만");
            facts.ShutterDone = true;
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(facts), "찍어 봤으면 카메라를 들어도 안내 없음");

            facts = new GuideFacts { JournalPending = true };
            Assert.AreEqual(GuideStep.Journal, GuideRules.Pick(facts));
            facts.JournalDone = true;
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(facts));
        }

        // 12/02: 엘리베이터 안내는 한판에 처음 한 번 — 점검 사항을 다 처리하면 "엘리베이터로", 버튼을 보면 "E 길게", 탈 때까지
        [Test]
        public void Pick_Elevator_OnlyAfterTheTasks_ThenTheButtonStepOnceAimed()
        {
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(new GuideFacts { ElevatorAimed = true }),
                "점검 사항을 끝내기 전에는 버튼을 봐도 안내 없음");
            var facts = new GuideFacts { ElevatorReady = true, JournalPending = true };
            Assert.AreEqual(GuideStep.ElevatorReady, GuideRules.Pick(facts), "일지 안내보다 먼저");
            facts.ElevatorAimed = true;
            Assert.AreEqual(GuideStep.Elevator, GuideRules.Pick(facts), "버튼을 본 뒤로는 E 길게");
            facts.Spotted = true;
            Assert.AreEqual(GuideStep.Camera, GuideRules.Pick(facts), "처음 포착한 이상현상 안내가 먼저");
        }

        // 12/03 사용자: "엘리베이터로" 안내 뒤 근처에 가면 스위치 외곽선 + "엘리베이터에 탑승하기 전에 스위치를 눌러 불을 끄세요", 끄면 "E 길게"
        [Test]
        public void Pick_LightsOut_NearTheSwitch_BeforeTheHoldStep()
        {
            var facts = new GuideFacts { ElevatorReady = true, LightsPending = true };
            Assert.AreEqual(GuideStep.ElevatorReady, GuideRules.Pick(facts), "멀리 있으면 엘리베이터로");
            facts.ElevatorAimed = true;
            Assert.AreEqual(GuideStep.ElevatorReady, GuideRules.Pick(facts), "불을 끄기 전에는 버튼을 봐도 E 길게가 아님");
            facts.NearSwitch = true;
            Assert.AreEqual(GuideStep.LightsOut, GuideRules.Pick(facts), "스위치 근처: 소등 안내");
            facts.LightsPending = false;
            Assert.AreEqual(GuideStep.Elevator, GuideRules.Pick(facts), "끈 뒤: E 길게");
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(new GuideFacts { LightsPending = true, NearSwitch = true }),
                "점검 사항을 끝내기 전에는 스위치 근처여도 안내 없음");
            StringAssert.Contains("엘리베이터에 탑승하기 전에", GuideRules.Text(GuideStep.LightsOut, "Tab", "Q", "E"));
            StringAssert.Contains("스위치를 눌러 불을 끄세요", GuideRules.Text(GuideStep.LightsOut, "Tab", "Q", "E"));
        }

        [Test]
        public void Pick_SkipsWhatThePlayerAlreadyDid()
        {
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(new GuideFacts { Spotted = true, CameraDone = true }), "카메라를 열어 봤음");
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(new GuideFacts { Spotted = true, ShutterDone = true }), "찍어 봤음");
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(new GuideFacts { JournalPending = true, JournalDone = true }), "일지를 들어 봤음");
            Assert.AreEqual(GuideStep.None, GuideRules.Pick(new GuideFacts()), "아무 일도 없음");
        }

        [Test]
        public void Text_UsesTheCurrentKeys_OrDefaults()
        {
            StringAssert.Contains("<b>Tab</b>", GuideRules.Text(GuideStep.Journal, "Tab", "Q", "E"));
            StringAssert.Contains("<b>J</b>", GuideRules.Text(GuideStep.Journal, "J", "Q", "E"), "바꾼 키");
            StringAssert.Contains("<b>Tab</b>", GuideRules.Text(GuideStep.Journal, null, null, null), "키를 모르면 기본 키");
            StringAssert.Contains("<b>Q</b></color> 휴대폰 → 휠로 카메라", GuideRules.Text(GuideStep.Camera, "Tab", "Q", "E"), "키 이름은 강조 색");
            StringAssert.Contains("<b>E</b></color> 길게", GuideRules.Text(GuideStep.Elevator, "Tab", "Q", "-"), "키를 모르면(-) 기본 키");
            StringAssert.Contains("찍은 이상현상은 사라집니다", GuideRules.Text(GuideStep.Shutter, "Tab", "Q", "E"));
            StringAssert.Contains("엘리베이터로 돌아가 다음 층으로 내려가세요", GuideRules.Text(GuideStep.ElevatorReady, "Tab", "Q", "E"));
            Assert.AreEqual(string.Empty, GuideRules.Text(GuideStep.None, "Tab", "Q", "E"));
            foreach (var step in new[] { GuideStep.Journal, GuideStep.Elevator, GuideStep.Camera, GuideStep.Shutter, GuideStep.ElevatorReady, GuideStep.LightsOut })
                Assert.AreEqual(1, GuideRules.Text(step, "Tab", "Q", "E").Split('\n').Length - 1, $"{step}: 두 줄");
        }

        [Test]
        public void SlowStep_RestoresOnlyItsOwnSlowDown()
        {
            float slow = GuideRules.SlowScale;
            Assert.AreEqual(SlowAction.Wait, GuideRules.SlowStep(1f, 2f, slow), "시간 전");
            Assert.AreEqual(SlowAction.Restore, GuideRules.SlowStep(2f, 2f, slow));
            Assert.AreEqual(SlowAction.Wait, GuideRules.SlowStep(3f, 2f, 0f), "ESC 메뉴로 멈춘 동안은 기다림");
            Assert.AreEqual(SlowAction.Drop, GuideRules.SlowStep(3f, 2f, 1f), "다른 코드가 바꿨으면 손대지 않음");
            Assert.That(GuideRules.SlowScale, Is.InRange(0.1f, 0.9f));
        }
    }
}
