using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NightPatrol.Guide
{
    /// <summary>
    /// 첫 회차 안내 카드: 화면 위 가운데의 반투명 상자 + 두 줄 글. Play 때 코드로 만들어서 프리팹·씬을 바꾸지 않는다.
    /// 조준점·E 문구(가운데), 자막(아래), 휴대폰(왼손)과 겹치지 않는 자리. 클릭을 막지 않는다
    /// </summary>
    public sealed class GuideCard
    {
        private static readonly Color Background = new Color(0f, 0f, 0f, 0.62f);
        private static readonly Color PulseBackground = new Color(0.25f, 0.22f, 0.1f, 0.85f);
        private const float PulseScale = 0.05f;

        private readonly GameObject canvasObject;
        private readonly RectTransform panel;
        private readonly Image background;

        /// <summary>카드 글자</summary>
        public TMP_Text Label { get; }
        /// <summary>보이는지</summary>
        public bool IsVisible => panel.gameObject.activeSelf;

        private GuideCard(GameObject canvasObject, RectTransform panel, Image background, TMP_Text label)
        {
            this.canvasObject = canvasObject;
            this.panel = panel;
            this.background = background;
            Label = label;
        }

        /// <summary>parent 아래에 화면 덮개 캔버스와 카드를 만든다. font가 없으면 TMP 기본 글꼴(한글은 Noto Sans KR 대체 글꼴)</summary>
        public static GuideCard Create(Transform parent, TMP_FontAsset font, int sortingOrder = 30)
        {
            var canvasObject = new GameObject("GuideCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(parent, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panelObject = new GameObject("GuideCard", typeof(RectTransform), typeof(Image));
            var panel = panelObject.GetComponent<RectTransform>();
            panel.SetParent(canvasObject.transform, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.anchoredPosition = new Vector2(0f, -96f);
            panel.sizeDelta = new Vector2(980f, 112f);
            var background = panelObject.GetComponent<Image>();
            background.color = Background;
            background.raycastTarget = false;

            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            var textRect = textObject.GetComponent<RectTransform>();
            textRect.SetParent(panel, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(24f, 10f);
            textRect.offsetMax = new Vector2(-24f, -10f);
            var label = textObject.GetComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = 30f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.richText = true;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;

            panelObject.SetActive(false);
            return new GuideCard(canvasObject, panel, background, label);
        }

        public void Show(string text)
        {
            Label.text = text;
            panel.gameObject.SetActive(true);
            Pulse(0f);
        }

        public void Hide() => panel.gameObject.SetActive(false);

        /// <summary>반짝임 세기 0~1: 조금 커지고 바탕이 밝아진다</summary>
        public void Pulse(float strength)
        {
            strength = Mathf.Clamp01(strength);
            panel.localScale = Vector3.one * (1f + PulseScale * strength);
            background.color = Color.Lerp(Background, PulseBackground, strength);
        }

        public void Destroy()
        {
            if (canvasObject != null) Object.Destroy(canvasObject);
        }
    }
}
