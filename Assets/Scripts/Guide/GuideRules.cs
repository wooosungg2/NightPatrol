using UnityEngine;

namespace NightPatrol.Guide
{
    /// <summary>첫 회차 안내의 단계 (한판에 동작마다 처음 한 번)</summary>
    public enum GuideStep
    {
        None,
        /// <summary>층 시작: 일지 키</summary>
        Journal,
        /// <summary>"엘리베이터로" 안내 뒤 버튼을 봄: E 길게, 내려갈 때 판정 — 엘리베이터를 탈 때까지 남음</summary>
        Elevator,
        /// <summary>찍을 수 있는 이상현상을 처음 화면 가운데에 둠: 휴대폰 → 카메라 (이때 잠깐 느려짐)</summary>
        Camera,
        /// <summary>카메라를 처음 엶: 조준 박스·클릭, 찍으면 사라짐</summary>
        Shutter,
        /// <summary>처음으로 점검 사항을 모두 처리하면 "엘리베이터로 내려가세요" — 버튼을 보면 Elevator로 바뀌고, 엘리베이터를 탈 때까지 남음</summary>
        ElevatorReady,
        /// <summary>
        /// 12/03: "엘리베이터로" 안내 뒤 엘리베이터 근처에 오면 문 옆 소등 스위치에 외곽선 + "엘리베이터에 탑승하기 전에 스위치를 눌러 불을 끄세요".
        /// 불을 끄면 바로 Elevator("E 길게")로
        /// </summary>
        LightsOut,
    }

    /// <summary>안내를 고를 때 보는 사실 (FirstRunGuide가 채움)</summary>
    public struct GuideFacts
    {
        public bool JournalDone;
        public bool CameraDone;
        public bool ShutterDone;
        /// <summary>층이 시작됐고 일지 안내를 아직 못 함 (무시하고 지나가면 다음 층 시작까지 false)</summary>
        public bool JournalPending;
        /// <summary>찍을 수 있는 이상현상을 화면 가운데에 둠 (셔터와 같은 판정)</summary>
        public bool Spotted;
        public bool CameraOpen;
        /// <summary>처음으로 점검 사항을 다 처리했고 아직 엘리베이터를 안 탐 (한판에 처음 한 번. 처음부터 할 일이 없던 층은 false)</summary>
        public bool ElevatorReady;
        /// <summary>그 뒤 엘리베이터 버튼을 본 적이 있음 → "E 길게" 안내로 바뀌어 탈 때까지</summary>
        public bool ElevatorAimed;
        /// <summary>엘리베이터 옆 소등 스위치가 있고 이 층 불을 아직 안 껐음</summary>
        public bool LightsPending;
        /// <summary>"엘리베이터로" 안내 뒤 소등 스위치 근처에 옴 (불을 끌 때까지 유지)</summary>
        public bool NearSwitch;
    }

    /// <summary>느려짐을 어떻게 할지</summary>
    public enum SlowAction { Wait, Restore, Drop }

    /// <summary>
    /// 첫 회차 안내 규칙 (순수 함수, EditMode 테스트용). 12/02 사용자 결정: 카메라 안내는 4층에서 처음 이상현상을 만났을 때,
    /// 그때 잠깐 느려짐, 반짝임 2~3번, 동작마다 처음 한 번 (한판 기준 — 실패해도 같은 판, 이미 해 본 동작은 생략)
    /// </summary>
    public static class GuideRules
    {
        /// <summary>안내가 뜰 때 반짝이는 횟수</summary>
        public const int PulseCount = 3;
        /// <summary>반짝임 한 번의 길이 (초). 초당 2.5번 — 광과민 기준(초당 3번)보다 느림</summary>
        public const float PulsePeriod = 0.4f;
        /// <summary>처음 이상현상을 포착했을 때 시간 배율</summary>
        public const float SlowScale = 0.3f;
        /// <summary>느려지는 시간 (실제 시간, 초)</summary>
        public const float SlowSeconds = 0.6f;
        /// <summary>키 이름 강조 색</summary>
        public const string KeyColor = "#FFD54A";
        /// <summary>KeyColor와 같은 색 (카메라 아이콘 테두리·첫 이상현상 외곽선)</summary>
        public static readonly Color HintColor = new Color(1f, 0.835f, 0.29f, 1f);
        /// <summary>아이콘 테두리·외곽선이 한 번 밝아졌다 돌아오는 시간 (초). 초당 1번 — 광과민 기준(초당 3번)보다 느림</summary>
        public const float BlinkPeriod = 1f;
        /// <summary>깜빡임이 가장 어두울 때 밝기 (아주 꺼지지는 않음)</summary>
        public const float BlinkFloor = 0.3f;

        /// <summary>계속 깜빡이는 밝기 BlinkFloor~1 (t초, 0초에 가장 밝음) — 그 동작을 할 때까지</summary>
        public static float Blink(float t, float period = BlinkPeriod)
        {
            if (period <= 0f) return 1f;
            float wave = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * t / period);
            return Mathf.Lerp(BlinkFloor, 1f, wave);
        }

        /// <summary>반짝임 세기 0~1 (안내가 뜬 뒤 t초): count번 부드럽게 밝아졌다 돌아오고, 그 뒤로는 0</summary>
        public static float Pulse(float t, int count = PulseCount, float period = PulsePeriod)
        {
            if (t < 0f || count <= 0 || period <= 0f || t >= count * period) return 0f;
            float k = (t % period) / period;
            return Mathf.Sin(k * Mathf.PI);
        }

        /// <summary>
        /// 지금 보여 줄 안내 하나: 카메라를 든 동안은 촬영 안내만, 그다음 포착한 이상현상 → 엘리베이터 (불을 안 껐으면 스위치 근처에서 소등,
        /// 껐으면 버튼을 봤을 때 "E 길게", 아니면 "엘리베이터로") → 일지 순. 이미 해 본 동작은 안내하지 않는다
        /// </summary>
        public static GuideStep Pick(GuideFacts facts)
        {
            if (facts.CameraOpen) return facts.ShutterDone ? GuideStep.None : GuideStep.Shutter;
            if (facts.Spotted && !facts.CameraDone && !facts.ShutterDone) return GuideStep.Camera;
            if (facts.ElevatorReady)
            {
                if (facts.LightsPending) return facts.NearSwitch ? GuideStep.LightsOut : GuideStep.ElevatorReady;
                return facts.ElevatorAimed ? GuideStep.Elevator : GuideStep.ElevatorReady;
            }
            if (facts.JournalPending && !facts.JournalDone) return GuideStep.Journal;
            return GuideStep.None;
        }

        /// <summary>안내 문구 (두 줄). 키 이름은 지금 설정된 키</summary>
        public static string Text(GuideStep step, string journalKey, string phoneKey, string interactKey)
        {
            switch (step)
            {
                case GuideStep.Journal:
                    return $"{Key(journalKey, "Tab")}  근무일지 보기\n이번 층 점검 사항이 적혀 있습니다";
                case GuideStep.Elevator:
                    return $"{Key(interactKey, "E")} 길게  엘리베이터로 내려가기\n점검과 촬영을 모두 마쳤는지는 내려갈 때 판정합니다";
                case GuideStep.Camera:
                    return $"이상한 것은 고치지 않고 사진으로 남깁니다\n{Key(phoneKey, "Q")} 휴대폰 → 휠로 카메라 → {Key("클릭", "클릭")}";
                case GuideStep.Shutter:
                    return $"조준 박스 안에 넣고 {Key("클릭", "클릭")}으로 촬영\n찍은 이상현상은 사라집니다";
                case GuideStep.ElevatorReady:
                    return "점검 사항을 모두 처리했습니다\n엘리베이터로 돌아가 다음 층으로 내려가세요";
                case GuideStep.LightsOut:
                    return "엘리베이터에 탑승하기 전에\n스위치를 눌러 불을 끄세요";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// 느려짐 처리: 정한 시간 전이면 기다림, ESC 메뉴(배율 0)면 닫힐 때까지 기다림 (메뉴가 느린 배율로 되돌려 놓음),
        /// 지금 배율이 건 배율 그대로면 되돌림, 다른 코드가 바꿨으면 손대지 않음
        /// </summary>
        public static SlowAction SlowStep(float now, float restoreAt, float timeScale, float slowScale = SlowScale)
        {
            if (now < restoreAt || timeScale == 0f) return SlowAction.Wait;
            return Mathf.Abs(timeScale - slowScale) < 0.001f ? SlowAction.Restore : SlowAction.Drop;
        }

        private static string Key(string name, string fallback) =>
            $"<color={KeyColor}><b>{(string.IsNullOrEmpty(name) || name == "-" ? fallback : name)}</b></color>";
    }
}
