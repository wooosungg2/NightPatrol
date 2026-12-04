using UnityEngine;

namespace NightPatrol.Demo
{
    /// <summary>
    /// 시연 빌드인지. 메뉴 Night Patrol → 시연 빌드가 정의 기호 NIGHTPATROL_DEMO를 넣어 빌드하면 켜진다 (최종 빌드·개발 빌드는 꺼짐).
    /// 에디터에서는 메뉴 Night Patrol → 시연 모드로 Play에 체크하면 Play가 시연 빌드처럼 돈다.
    /// 켜지면 층마다 정해 둔 이상현상·점검 사항과 비상 키(DemoScenario)가 붙고, 시작 화면 버전 글자 옆에 "시연 빌드"가 보인다
    /// </summary>
    public static class DemoBuild
    {
        /// <summary>시연 빌드의 정의 기호 (빌드 메뉴가 이 빌드에만 넣음)</summary>
        public const string Define = "NIGHTPATROL_DEMO";
        /// <summary>에디터의 "시연 모드로 Play" 체크 (EditorPrefs)</summary>
        public const string EditorPrefKey = "NightPatrol.DemoPlay";
        /// <summary>시작 화면 버전 글자 옆에 붙는 표시</summary>
        public const string Label = "시연 빌드";

        /// <summary>시연 빌드로 빌드되었는지 (정의 기호)</summary>
        public static readonly bool Built =
#if NIGHTPATROL_DEMO
            true;
#else
            false;
#endif

        /// <summary>테스트용 강제 값. null이면 빌드·에디터 설정을 따른다. Play를 시작할 때 비워진다</summary>
        public static bool? Override { get; set; }

        /// <summary>지금 시연 모드인지: 강제 값 → 시연 빌드 → (에디터) 시연 모드로 Play 체크</summary>
        public static bool IsOn
        {
            get
            {
                if (Override.HasValue) return Override.Value;
                if (Built) return true;
#if UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetBool(EditorPrefKey, false);
#else
                return false;
#endif
            }
        }

        // 도메인 리로드를 꺼도 지난 Play의 강제 값이 남지 않게
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Override = null;
    }
}
