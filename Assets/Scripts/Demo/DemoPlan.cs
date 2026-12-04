using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NightPatrol.Run;
using UnityEngine;

namespace NightPatrol.Demo
{
    /// <summary>시연 시나리오의 한 층: 켤 이상현상(오브젝트 이름, 찍는 순서)과 점검 사항(표 줄 번호 + 대상)</summary>
    [Serializable]
    public sealed class DemoFloor
    {
        [Tooltip("층 번호 (5, 4, 3, 2). 표에 없는 층은 평소처럼 무작위")]
        public int floor;
        [Tooltip("켤 이상현상 오브젝트 이름, 찍는 순서대로 (예: VendingMachineAnomaly, 강의실은 방 이름 504)")]
        public string[] anomalies = Array.Empty<string>();
        [Tooltip("점검 사항: 점검 항목 표의 줄 번호(1부터) + 그 줄에서 고를 대상 Id·패턴")]
        public DemoTask[] tasks = Array.Empty<DemoTask>();
        [Tooltip("일지 맨 위에 더 적을 강의실 확인: 방 이름 (예: 527 → 4층 일지에 \"427호 강의실 확인\"). " +
                 "그 방이 위 이상현상 목록에 있어야 하고, 그 방 이상현상이 찍히면 해결 (중간선)")]
        public string[] roomChecks = Array.Empty<string>();
    }

    /// <summary>시연 점검 사항 하나: 점검 항목 표의 줄 번호(1부터, 기획서 표와 같은 번호)와 그 줄에서 고를 대상</summary>
    [Serializable]
    public sealed class DemoTask
    {
        [Tooltip("점검 항목 표의 줄 번호 (1부터)")]
        public int row;
        [Tooltip("그 줄의 대상 중 고를 사물: 정확한 Id 또는 패턴 (예: StairE.Door.*). 비우면 그 줄의 대상 아무거나")]
        public string target;
    }

    /// <summary>
    /// 최종 발표 시연 시나리오의 전체 배치. 8분 30초 단축 동선은 Docs/시연_시나리오.md에 있다.
    /// 우는 아이·자판기는 AnomalyManager 규칙대로 4·3층에만 둔다. 권투 글러브는 12/03 오후 사용자 지시로 2층 (유연주님 AnomalyManager는 2층에서
    /// 뽑지 않지만 시연은 시스템이 직접 켜므로 켜짐, 최종 빌드는 그 규칙 그대로)
    /// </summary>
    public static class DemoPlan
    {
        /// <summary>5층에서 올려 둘 524호 블라인드 (창 다섯 중 가운데, 표 7번 줄 "{room} 블라인드 내리기")</summary>
        public const string Floor5Blind = "R24.Blind.03";
        /// <summary>5층에서 열어 둘 동쪽 복도 끝 513호 문 (표 8번 줄, 일지 "513호 출입문 잠금 확인")</summary>
        public const string Floor5OfficeDoor = "R13.Door.*";

        /// <summary>층별 기본 시나리오</summary>
        public static DemoFloor[] Default() => new[]
        {
            // 5층: 이상현상 없음. 엘리베이터 바로 옆 동쪽 계단실 방화문 + 동쪽 복도 끝 513호 문 + 북쪽 날개 524호 블라인드(창 다섯 중 가운데).
            // 12/03 사용자: 화장실 문 대신 524호까지 다녀오며 맵 전체를 한 번 보여 준다 (엘리베이터에서 약 80m). 12/03 오후 사용자: 513호 문도 (엘리베이터에서 동쪽 18m).
            // 점검 사항으로 뽑힌 문은 열린 채라 E로 닫고 한 번 더 E로 잠근다. 524호 문은 잠겨 있어 E로 열고 들어가고, 나올 때 닫고 잠가야
            // 엘리베이터 판정에 "미처리"가 남지 않는다. 일지 순서는 표 순서 (방화문 → 524호 블라인드 → 513호 출입문)
            Floor(5, Array.Empty<string>(), Task(1, "StairE.Door.*"), Task(7, Floor5Blind), Task(8, Floor5OfficeDoor)),
            // 4층: 동쪽 끝 창밖 브로콜리 → 엘리베이터 동쪽 517호(게임에서 417호) 문 → 북쪽 날개 527호(게임에서 427호) 강의실 꾸밈.
            // 12/03 오후 사용자: 자판기는 3층으로, 권투 글러브는 2층으로. 첫 이상현상(첫 회차 카메라 안내·외곽선)은 오래 보이는 브로콜리.
            // 12/02 사용자: 일지에 "427호 강의실 확인"을 적어 불빛이 새는 문 = 이상현상이 있는 방을 한 번 보여 준다 (2층 204호는 일지 없이 스스로 알아챔).
            // 강의실 이상현상은 03·04·27·28호에만 있음 (처음 말한 425호에는 없어서 사용자가 27호로 정함). 2층 504호와 다른 방
            Floor(4, new[] { "PlantReplaceAnomaly", "527" }, new[] { "527" }, Task(8, "R17.Door.*")),
            // 3층: 홀 남쪽 우는 아이 → 홀 북쪽 자판기 (12/03 오후 사용자: 4층에서 옮김. 송지우님 3층 정전 구역이라 어두운 쪽) → 복도 북쪽 안내판 →
            // 521호 모니터 글리치 → 502호 앞 복도 파란 소화전 벨. 521호 예외 지시 (교탁 모니터는 켜 둘 것).
            // 천장 의자는 씬에서 524호(북쪽 날개 끝, 약 90m)로 바뀌어 있어 시연 동선에서 뺌
            Floor(3, new[] { "CryingChild_Anomaly", "VendingMachineAnomaly", "SafetySignAnomaly", "GlitchMonitorAnomaly_01", "BellColorAnomaly" },
                Task(13, "R21.Monitor.31")),
            // 2층: 홀 북쪽 창 아래 분리수거함 권투 글러브 (12/03 오후 사용자: 4층에서 옮김, 고래를 찍으러 창에 다가가면 2m 안에서 튀어나와 알아챔) →
            // 창밖 고래 → 504호 강의실 꾸밈. 가는 길의 520호 문 (계란 프라이는 12/02 사용자 지시로 뺌)
            Floor(2, new[] { "BoxingGloveAnomaly", "WhaleAnomaly", "504" }, Task(9, "R20.Door.*")),
        };

        /// <summary>그 층의 시나리오 (없으면 null)</summary>
        public static DemoFloor Find(IReadOnlyList<DemoFloor> floors, int floor)
        {
            if (floors == null) return null;
            foreach (var entry in floors)
                if (entry != null && entry.floor == floor) return entry;
            return null;
        }

        /// <summary>
        /// 시나리오 표의 문제 (Inspector에서 고친 표 확인·테스트용): 같은 층 두 번, 빈 이름, 같은 이상현상이 두 층에,
        /// 1 미만 줄 번호. 문제가 없으면 빈 목록
        /// </summary>
        public static List<string> Problems(IReadOnlyList<DemoFloor> floors)
        {
            var problems = new List<string>();
            if (floors == null) return problems;
            var seenFloors = new HashSet<int>();
            var seenAnomalies = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entry in floors)
            {
                if (entry == null) continue;
                if (!seenFloors.Add(entry.floor)) problems.Add($"{entry.floor}층이 두 번 있음");
                foreach (var name in entry.anomalies ?? Array.Empty<string>())
                {
                    if (string.IsNullOrWhiteSpace(name)) { problems.Add($"{entry.floor}층에 빈 이상현상 이름"); continue; }
                    if (seenAnomalies.TryGetValue(name, out int other) && other != entry.floor)
                        problems.Add($"{name}이(가) {other}층과 {entry.floor}층에 둘 다 있음 (찍으면 사라져서 두 번째 층에는 이미 꺼져 있을 수 있음)");
                    else seenAnomalies[name] = entry.floor;
                }
                foreach (var task in entry.tasks ?? Array.Empty<DemoTask>())
                    if (task == null || task.row < 1) problems.Add($"{entry.floor}층 점검 사항의 줄 번호가 1보다 작음");
                foreach (var room in entry.roomChecks ?? Array.Empty<string>())
                {
                    if (RoomArea(room) == null) problems.Add($"{entry.floor}층 강의실 확인 '{room}'이(가) 세 자리 방 이름이 아님 (예: 503)");
                    else if (Array.IndexOf(entry.anomalies ?? Array.Empty<string>(), room) < 0)
                        problems.Add($"{entry.floor}층 강의실 확인 {room}이(가) 그 층 이상현상 목록에 없음 (켜지지 않으면 일지에 안 적힘)");
                }
            }
            return problems;
        }

        /// <summary>강의실 확인 문구. {room} = 게임에서 보이는 방 번호 (4층에서 503 → 403호)</summary>
        public const string RoomCheckLabel = "{room} 강의실 확인";

        /// <summary>방 오브젝트 이름(503) → Id의 방 칸(R03). 세 자리 숫자가 아니면 null</summary>
        public static string RoomArea(string room)
        {
            if (room == null || room.Length != 3) return null;
            foreach (char c in room)
                if (c < '0' || c > '9') return null;
            return "R" + room.Substring(1);
        }

        /// <summary>그 층 일지에 적을 강의실 확인 문구 (table이 있으면 그 표의 방 이름 규칙, 없으면 층+번호호)</summary>
        public static string RoomCheckText(string room, int floor, TaskTable table = null)
        {
            string area = RoomArea(room);
            string name = area == null ? room : table != null ? table.RoomName(area, floor) : TaskIds.RoomName(area, floor);
            return TaskIds.Label(RoomCheckLabel, room, name, floor);
        }

        /// <summary>강의실 꾸밈의 종류 이름: 방마다 붙은 번호(_503)와 복사 번호((1))를 뗀다 (Alice_TeaParty_503 → Alice_TeaParty)</summary>
        public static string DecorationKind(string name) =>
            string.IsNullOrEmpty(name) ? string.Empty : Regex.Replace(name.Trim(), @"(_\d+)?(\s*\(\d+\))?$", string.Empty);

        private static DemoFloor Floor(int floor, string[] anomalies, params DemoTask[] tasks) =>
            Floor(floor, anomalies, Array.Empty<string>(), tasks);

        private static DemoFloor Floor(int floor, string[] anomalies, string[] roomChecks, params DemoTask[] tasks) =>
            new DemoFloor { floor = floor, anomalies = anomalies, tasks = tasks, roomChecks = roomChecks };

        private static DemoTask Task(int row, string target) => new DemoTask { row = row, target = target };
    }
}
