using System.Collections.Generic;
using NightPatrol.Anomalies;
using NightPatrol.Phone;
using NightPatrol.Photo;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace NightPatrol.Guide
{
    /// <summary>
    /// 첫 회차 안내: 처음 포착한 이상현상 하나의 노란 외곽선 (12/02 사용자: 첫 이상현상을 만났을 때 외곽선, 처음에만).
    /// 카메라 앱을 들고 있으면 뷰파인더 위에, 아니면 화면(눈) 위에 천천히 깜빡인다. 원본 물체·뷰파인더 원본·찍은 사진에는 쓰지 않는다.
    /// 부품 고르기와 그리기는 개발용 F8 외곽선(PhotoDebugView)과 같은 방식 — 셔터 판정이 고른 부품의 렌더러만 마스크에 그리고 그 가장자리를 보인다.
    /// 마스크는 벽 뒤도 그린다 (안내 동안만 보여서, 눈을 돌렸다가 다시 찾을 때 도움이 됨). 그 카메라에 안 보이는 레이어(눈에는 CameraOnly)는 그리지 않는다.
    /// 무엇을 언제 보일지는 FirstRunGuide가 Target으로 정한다 (null이면 숨김). 개발 빌드가 아니어도 동작한다.
    /// 12/03: 이상현상이 아닌 물체(엘리베이터 옆 소등 스위치)는 Thing — 그 아래 보이는 렌더러 전부. Target이 켜져 있으면 Target이 먼저
    /// </summary>
    [DefaultExecutionOrder(10000)]   // 시선·머리 흔들림(PlayerFeel)이 카메라를 옮긴 뒤에 그린다
    public sealed class GuideOutline : MonoBehaviour
    {
        [Tooltip("화면 외곽선 마스크의 긴 변 최대 픽셀")]
        [SerializeField, Min(64)] private int eyeMaskSize = 960;
        [Tooltip("뷰파인더 외곽선 마스크 배율 (뷰파인더 360×240 기준)")]
        [SerializeField, Range(1, 4)] private int lensMaskScale = 2;
        [Tooltip("렌더러가 없는 부품(빛 등)을 대신 표시하는 마름모 크기 (마스크 픽셀)")]
        [SerializeField, Min(1f)] private float markerPixels = 10f;

        /// <summary>화면 위 외곽선 캔버스 순서 — 안내 카드(30) 아래</summary>
        public const int SortingOrder = 29;

        private static readonly int ViewProjection = Shader.PropertyToID("_PhotoDebugVP");
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");

        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly List<Vector3> markers = new List<Vector3>();
        private Material maskMaterial, outlineMaterial;
        private CommandBuffer commands;
        private Mesh diamond;
        private RenderTexture eyeMask, lensMask;
        private GameObject canvasObject;
        private RawImage eyeImage, lensImage;
        private RectTransform lensParent;
        private Object partsOf;
        private float nextRefresh;
        private bool unavailable;

        /// <summary>외곽선을 그릴 이상현상 (null이거나 꺼졌으면 숨김)</summary>
        public Anomaly Target { get; set; }
        /// <summary>이상현상이 아닌 물체 (그 아래 보이는 렌더러 전부, 꺼졌으면 숨김). Target이 켜져 있으면 Target</summary>
        public Transform Thing { get; set; }
        /// <summary>플레이어 눈 카메라 (화면 위 외곽선)</summary>
        public Camera Eye { get; set; }
        /// <summary>카메라 앱 (들고 있으면 뷰파인더 위 외곽선)</summary>
        public CameraApp App { get; set; }
        /// <summary>밝기 0~1 (깜빡임은 넣는 쪽이 정한다)</summary>
        public float Brightness { get; set; } = 1f;
        /// <summary>외곽선 색</summary>
        public Color LineColor { get; set; } = GuideRules.HintColor;
        /// <summary>화면(눈) 위 외곽선이 보이는지</summary>
        public bool IsEyeShown => eyeImage != null && eyeImage.gameObject.activeSelf;
        /// <summary>뷰파인더 위 외곽선이 보이는지</summary>
        public bool IsLensShown => lensImage != null && lensImage.gameObject.activeSelf;
        /// <summary>지금 그리는 부품 수 (렌더러 + 렌더러 없는 부품 표시)</summary>
        public int PartCount => renderers.Count + markers.Count;

        private void LateUpdate()
        {
            var target = Target != null && Target.IsActive ? Target : null;
            var thing = target == null && Thing != null && Thing.gameObject.activeInHierarchy ? Thing : null;
            if ((target == null && thing == null) || !EnsureResources())
            {
                HideAll();
                return;
            }
            float now = Time.unscaledTime;
            Object source = target != null ? target : thing;
            if (source != partsOf || now >= nextRefresh)
            {
                partsOf = source;
                nextRefresh = now + PhotoSubjects.RefreshSeconds;
                if (target != null) PhotoSubjects.VisibleParts(target, renderers, markers);
                else
                {
                    markers.Clear();
                    thing.GetComponentsInChildren(false, renderers);
                }
            }
            outlineMaterial.SetColor(OutlineColorId, LineColor);
            var tint = new Color(1f, 1f, 1f, Mathf.Clamp01(Brightness));

            // 카메라 앱을 든 동안은 휴대폰이 화면 가운데를 가리므로 뷰파인더 위에만
            bool aiming = App != null && App.isActiveAndEnabled && App.IsOpen && App.Phone != null && App.Phone.IsInHand
                && App.Screen != null && !App.Screen.IsCallShown;
            bool lens = aiming && !App.IsReviewing && App.Lens != null;
            BindLens();
            if (lensImage != null)
            {
                bool show = lens && PartCount > 0;
                if (lensImage.gameObject.activeSelf != show) lensImage.gameObject.SetActive(show);
                if (show)
                {
                    lensImage.color = tint;
                    RenderMask(App.Lens, ref lensMask, CameraApp.Width * lensMaskScale, CameraApp.Height * lensMaskScale, lensImage);
                }
            }

            var eye = Eye;
            bool eyeOn = !aiming && eye != null && eye.isActiveAndEnabled && PartCount > 0;
            if (eyeOn) EnsureEyeImage();
            if (eyeImage != null)
            {
                if (eyeImage.gameObject.activeSelf != eyeOn) eyeImage.gameObject.SetActive(eyeOn);
                if (eyeOn)
                {
                    eyeImage.color = tint;
                    float scale = Mathf.Min(1f, eyeMaskSize / (float)Mathf.Max(1, Mathf.Max(eye.pixelWidth, eye.pixelHeight)));
                    RenderMask(eye, ref eyeMask, Mathf.Max(1, Mathf.RoundToInt(eye.pixelWidth * scale)),
                        Mathf.Max(1, Mathf.RoundToInt(eye.pixelHeight * scale)), eyeImage);
                }
            }
        }

        private bool EnsureResources()
        {
            if (maskMaterial != null) return true;
            if (unavailable) return false;
            var maskShader = Resources.Load<Shader>("PhotoDebugMask");
            var outlineShader = Resources.Load<Shader>("PhotoDebugOutline");
            if (maskShader == null || outlineShader == null || !maskShader.isSupported || !outlineShader.isSupported)
            {
                unavailable = true;
                Debug.LogWarning("[Guide] 외곽선 셰이더를 불러올 수 없어 첫 이상현상 외곽선 없이 진행", this);
                return false;
            }
            maskMaterial = new Material(maskShader) { hideFlags = HideFlags.HideAndDontSave };
            outlineMaterial = new Material(outlineShader) { hideFlags = HideFlags.HideAndDontSave };
            commands = new CommandBuffer { name = "GuideOutlineMask" };
            diamond = new Mesh { name = "GuideOutlineDiamond", hideFlags = HideFlags.HideAndDontSave };
            diamond.vertices = new[] { Vector3.up, Vector3.right, Vector3.down, Vector3.left };
            diamond.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            diamond.RecalculateBounds();
            return true;
        }

        // 화면 덮개 캔버스 하나에 화면을 채우는 그림 하나 (처음 보일 때 만든다)
        private void EnsureEyeImage()
        {
            if (eyeImage != null) return;
            canvasObject = new GameObject("GuideOutlineCanvas", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var imageObject = new GameObject("EyeOutline", typeof(RectTransform), typeof(RawImage));
            var rect = imageObject.GetComponent<RectTransform>();
            rect.SetParent(canvasObject.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            eyeImage = imageObject.GetComponent<RawImage>();
            eyeImage.raycastTarget = false;
            eyeImage.material = outlineMaterial;
            imageObject.SetActive(false);
        }

        // 카메라 앱 화면은 처음 열 때 만들어진다 — 칸이 생기거나 바뀌면 그 위에 그림을 다시 단다
        private void BindLens()
        {
            var parent = App != null ? App.HintOverlay : null;
            if (parent == lensParent && (parent == null || lensImage != null)) return;
            if (lensImage != null) Destroy(lensImage.gameObject);
            lensImage = null;
            lensParent = parent;
            if (parent == null) return;
            var rect = PhoneUI.Fill(parent, "GuideOutline");
            lensImage = rect.gameObject.AddComponent<RawImage>();
            lensImage.raycastTarget = false;
            lensImage.material = outlineMaterial;
            rect.gameObject.SetActive(false);
        }

        private void RenderMask(Camera camera, ref RenderTexture mask, int width, int height, RawImage image)
        {
            if (mask == null || mask.width != width || mask.height != height)
            {
                ReleaseMask(ref mask);
                mask = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = "GuideOutlineMask", hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                };
                mask.Create();
            }
            image.texture = mask;
            // URP 카메라 전역 행렬을 바꾸지 않고 이 재질에만 전달한다
            maskMaterial.SetMatrix(ViewProjection, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix);
            commands.Clear();
            commands.SetRenderTarget(mask);
            commands.SetViewport(new Rect(0f, 0f, width, height));
            commands.ClearRenderTarget(false, true, Color.clear);
            int layers = camera.cullingMask;
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if ((layers & (1 << renderer.gameObject.layer)) == 0) continue;   // 그 카메라에 안 보이는 것 (눈에는 CameraOnly)
                int count = renderer.sharedMaterials.Length;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null) count = skin.sharedMesh.subMeshCount;
                else if (renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) count = filter.sharedMesh.subMeshCount;
                for (int submesh = 0; submesh < count; submesh++) commands.DrawRenderer(renderer, maskMaterial, submesh, 0);
            }
            foreach (var center in markers)
            {
                float depth = camera.WorldToViewportPoint(center).z;
                if (depth <= camera.nearClipPlane || depth >= camera.farClipPlane) continue;
                float worldHeight = 2f * (camera.orthographic ? 1f : depth) / Mathf.Abs(camera.projectionMatrix.m11);
                float radius = markerPixels * 0.5f * worldHeight / height;
                commands.DrawMesh(diamond, Matrix4x4.TRS(center, camera.transform.rotation, Vector3.one * radius), maskMaterial, 0, 0);
            }
            var previous = RenderTexture.active;
            try { Graphics.ExecuteCommandBuffer(commands); }
            finally { RenderTexture.active = previous; }
        }

        private void HideAll()
        {
            renderers.Clear();
            markers.Clear();
            partsOf = null;
            if (eyeImage != null && eyeImage.gameObject.activeSelf) eyeImage.gameObject.SetActive(false);
            if (lensImage != null && lensImage.gameObject.activeSelf) lensImage.gameObject.SetActive(false);
        }

        private void OnDisable() => HideAll();

        private static void ReleaseMask(ref RenderTexture mask)
        {
            if (mask != null)
            {
                mask.Release();
                Destroy(mask);
            }
            mask = null;
        }

        private void OnDestroy()
        {
            if (lensImage != null) Destroy(lensImage.gameObject);
            if (canvasObject != null) Destroy(canvasObject);
            ReleaseMask(ref eyeMask);
            ReleaseMask(ref lensMask);
            commands?.Release();
            if (maskMaterial != null) Destroy(maskMaterial);
            if (outlineMaterial != null) Destroy(outlineMaterial);
            if (diamond != null) Destroy(diamond);
        }
    }
}
