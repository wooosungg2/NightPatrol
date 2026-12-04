using System.Collections.Generic;
using NightPatrol.Anomalies;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightPatrol.Photo
{
    /// <summary>
    /// 찍혀서 사라지는 이상현상의 모습 (12/02 사용자: 사라지는 모션이 잘 안 보이고 빛 알갱이가 너무 빨리 사라짐).
    /// 끄기 직전에 지금 찍히는 부품(PhotoSubjects.VisibleParts — 첫 이상현상 외곽선과 같은 부품)의 그림만 복사해 두고, 원본은 바로 끈다
    /// (기록·판정·점검은 그대로). 복사본은 살짝 부풀었다가 돌며 가운데 한 점으로 빨려 들어간다. 방을 채우는 큰 이상현상(강의실 꾸밈)은
    /// 돌거나 모이지 않고 제자리에서 줄어든다 — 방 안에 선 플레이어 쪽으로 물건이 휩쓸려 오지 않게.
    /// 복사본은 충돌체·이상현상·점검 사물이 없는 그림이라 촬영 판정·외곽선·점검에 안 걸린다.
    /// 빛 알갱이(송지우님 PhotoFlash)는 TryGetSpot으로 같은 가운데·크기·시간에 맞춘다.
    /// 12/03 사용자: 빛 알갱이가 다 모이기 전에 정상 모습(되돌아온 화분·안내판·벨 등)이 먼저 보이던 것 — 끈 직후 HoldBack으로
    /// 돌아온 정상 모습의 그림만 숨겼다가(충돌·조작·판정은 그대로), 다 모이는 순간(반짝) 다시 켠다.
    /// CameraApp이 끄기 직전에 Play, 끈 직후에 HoldBack을 부른다. Play 중에만 동작한다 (EditMode에서는 아무것도 안 함)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CaptureVanish : MonoBehaviour
    {
        /// <summary>빨려 들어가는 시간 (초, 게임 시간 — ESC 메뉴에서는 멈춤)</summary>
        public const float DefaultSeconds = 0.9f;
        /// <summary>이상현상 하나에서 복사하는 최대 부품 수</summary>
        public const int MaxParts = 400;
        /// <summary>빛 알갱이가 모이는 구의 반지름 범위 (m)</summary>
        public const float MinRadius = 0.35f;
        public const float MaxRadius = 2.5f;
        /// <summary>이 반지름(m, 바운드 대각선의 절반) 이하면 한 점으로 모이고, RoomRadius 이상이면 제자리에서 줄어든다</summary>
        public const float CompactRadius = 1.2f;
        public const float RoomRadius = 2.5f;
        /// <summary>한 점으로 모일 때 도는 각도 (도)</summary>
        public const float SpinDegrees = 150f;

        /// <summary>사라지는 자리: 부품 바운드의 가운데, 빛 알갱이 반지름, 시간, 시작 시각(Time.time), 복사한 부품 수</summary>
        public readonly struct Spot
        {
            public Spot(Vector3 center, float radius, float seconds, float started, int parts)
            {
                Center = center;
                Radius = radius;
                Seconds = seconds;
                Started = started;
                Parts = parts;
            }

            public Vector3 Center { get; }
            public float Radius { get; }
            public float Seconds { get; }
            public float Started { get; }
            public int Parts { get; }
        }

        private sealed class Part
        {
            public Transform Copy;
            public Vector3 Offset;
            public Quaternion Rotation;
            public Vector3 Scale;
            public Mesh OwnedMesh;
        }

        private sealed class Vanish
        {
            public Anomaly Source;
            public Vector3 Center, Shift;
            public float Seconds, Elapsed, Pull, Spin;
            public bool Checked;
            public readonly List<Part> Parts = new List<Part>();
            /// <summary>찍히던 부품 (복사하지 못한 것 포함)</summary>
            public readonly List<Renderer> Sources = new List<Renderer>();
            /// <summary>꺼지면서 모습이 바뀔 수 있는 렌더러와, 그중 끄기 전에 보이던 것</summary>
            public readonly List<Renderer> Watched = new List<Renderer>();
            public readonly HashSet<Renderer> ShownBefore = new HashSet<Renderer>();
            /// <summary>다 모일 때까지 숨긴 정상 모습</summary>
            public readonly List<Renderer> Held = new List<Renderer>();
        }

        private static CaptureVanish runner;
        private static readonly Dictionary<Anomaly, Spot> spots = new Dictionary<Anomaly, Spot>();
        private static readonly List<Renderer> renderers = new List<Renderer>();
        private static readonly List<Vector3> markers = new List<Vector3>();
        private readonly List<Vanish> running = new List<Vanish>();

        /// <summary>지금 사라지는 중인 이상현상 수</summary>
        public static int Running => runner != null ? runner.running.Count : 0;
        /// <summary>복사본을 담는 오브젝트 (사라지는 중이 아니면 null일 수 있음)</summary>
        public static Transform Host => runner != null ? runner.transform : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            runner = null;
            spots.Clear();
        }

        /// <summary>
        /// 찍힌 이상현상들의 지금 모습을 복사해 사라지는 모습을 시작한다 (끄기 직전에 부름). viewer = 찍은 카메라 위치 —
        /// 복사본을 그쪽으로 아주 조금 당겨, 같은 자리에 돌아오는 정상 모습(바뀐 안내판·모니터 등)과 겹쳐 깜빡이지 않게. 반환: 복사한 부품 수
        /// </summary>
        public static int Play(IReadOnlyList<Anomaly> anomalies, Vector3 viewer, float seconds = DefaultSeconds)
        {
            if (!Application.isPlaying || anomalies == null) return 0;
            spots.Clear();
            int total = 0;
            foreach (var anomaly in anomalies)
            {
                if (anomaly == null) continue;
                PhotoSubjects.VisibleParts(anomaly, renderers, markers);
                var vanish = new Vanish
                {
                    Source = anomaly,
                    Seconds = Mathf.Max(0.05f, seconds),
                };
                if (!CopyParts(vanish, out var bounds)) continue;
                float raw = bounds.extents.magnitude;
                vanish.Center = bounds.center;
                vanish.Pull = Pull(raw);
                vanish.Spin = SpinDegrees * vanish.Pull;
                Vector3 toViewer = viewer - bounds.center;
                float distance = toViewer.magnitude;
                vanish.Shift = distance > 0.001f ? toViewer / distance * Mathf.Max(0.01f, 0.004f * distance) : Vector3.zero;

                foreach (var part in vanish.Parts)
                    part.Offset = part.Copy.position - vanish.Center;
                // 끄기 전 모습: 끈 뒤에 새로 보이는 것(되돌아온 정상 물체)을 HoldBack이 찾게
                PhotoSubjects.ChangeableRenderers(anomaly, vanish.Watched);
                foreach (var renderer in vanish.Watched)
                    if (Shown(renderer)) vanish.ShownBefore.Add(renderer);
                spots[anomaly] = new Spot(vanish.Center, Mathf.Clamp(raw, MinRadius, MaxRadius), vanish.Seconds, Time.time, vanish.Parts.Count);
                Pose(vanish, 0f);
                Runner().running.Add(vanish);   // 복사한 부품이 없어도 (빛 알갱이만 모여도) 정상 모습은 다 모인 뒤에
                total += vanish.Parts.Count;
            }
            renderers.Clear();
            markers.Clear();
            return total;
        }

        /// <summary>
        /// 이상현상을 끈 직후에 부른다 (CameraApp: Play → Deactivate → HoldBack). 끄면서 돌아온 정상 모습 — 새로 보이게 된 렌더러와,
        /// 찍히던 부품 중 그대로 보이는 것(같은 렌더러가 정상 모습으로 바뀐 안내판·벨·모니터 화면 등) — 의 그림을
        /// 빨려 들어가기가 끝날 때까지 끈다. 끝나면(또는 StopAll) 숨긴 것만 다시 켠다. 이상현상마다 한 번. 반환: 숨긴 렌더러 수
        /// </summary>
        public static int HoldBack(IReadOnlyList<Anomaly> anomalies)
        {
            if (runner == null || anomalies == null) return 0;
            int total = 0;
            foreach (var vanish in runner.running)
            {
                if (vanish.Checked || vanish.Source == null || !Contains(anomalies, vanish.Source)) continue;
                vanish.Checked = true;
                PhotoSubjects.ChangeableRenderers(vanish.Source, vanish.Watched);   // 끄면서 새로 생긴 물체도
                foreach (var renderer in vanish.Watched)
                    if (Shown(renderer) && !vanish.ShownBefore.Contains(renderer)) Hold(vanish, renderer);
                foreach (var renderer in vanish.Sources)
                    if (Shown(renderer)) Hold(vanish, renderer);
                total += vanish.Held.Count;
            }
            return total;
        }

        /// <summary>방금 사라지기 시작한 이상현상의 자리 (그 시간이 지났거나 기록이 없으면 false)</summary>
        public static bool TryGetSpot(Anomaly anomaly, out Spot spot)
        {
            if (anomaly != null && spots.TryGetValue(anomaly, out spot) && Time.time - spot.Started <= spot.Seconds) return true;
            spot = default;
            return false;
        }

        /// <summary>사라지는 중인 복사본을 모두 바로 지우고, 숨겨 둔 정상 모습을 바로 켠다 (층이 다시 시작할 때 등)</summary>
        public static void StopAll()
        {
            if (runner == null) return;
            foreach (var vanish in runner.running) Finish(vanish);
            runner.running.Clear();
        }

        /// <summary>복사본 크기 배율 (u = 0~1): 처음에 살짝 부풀었다가(최대 약 1.07배) 끝으로 갈수록 빨리 줄어 0</summary>
        public static float Scale(float u)
        {
            u = Mathf.Clamp01(u);
            float swell = 1f + 0.08f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.25f));
            return (1f - Mathf.Pow(u, 2.4f)) * swell;
        }

        /// <summary>한 점으로 모이는 정도 0~1: 작은 물체(반지름 CompactRadius 이하) 1 = 가운데로 모이며 돎, 방 크기(RoomRadius 이상) 0 = 제자리에서 줄어듦</summary>
        public static float Pull(float radius) => Mathf.InverseLerp(RoomRadius, CompactRadius, radius);

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = running.Count - 1; i >= 0; i--)
            {
                var vanish = running[i];
                vanish.Elapsed += dt;
                float u = Mathf.Clamp01(vanish.Elapsed / vanish.Seconds);
                if (u >= 1f)
                {
                    Finish(vanish);
                    running.RemoveAt(i);
                    continue;
                }
                Pose(vanish, u);
            }
        }

        private void OnDestroy()
        {
            foreach (var vanish in running) Finish(vanish);
            running.Clear();
            if (runner == this) runner = null;
        }

        private static CaptureVanish Runner()
        {
            if (runner == null) runner = new GameObject("CaptureVanish (runtime)").AddComponent<CaptureVanish>();
            return runner;
        }

        // 작은 것은 가운데로 모이며 돌고, 방 크기는 제자리에서 줄어들며 가운데로 조금만 끌려감
        private static void Pose(Vanish vanish, float u)
        {
            float scale = Scale(u);
            float gather = Mathf.Lerp(1f - 0.25f * u * u, scale, vanish.Pull);
            var spin = Quaternion.AngleAxis(vanish.Spin * u * u, Vector3.up);
            foreach (var part in vanish.Parts)
            {
                if (part.Copy == null) continue;
                part.Copy.SetPositionAndRotation(vanish.Center + vanish.Shift + spin * (part.Offset * gather), spin * part.Rotation);
                part.Copy.localScale = part.Scale * scale;
            }
        }

        private static void Finish(Vanish vanish)
        {
            foreach (var part in vanish.Parts)
            {
                if (part.Copy != null) Destroy(part.Copy.gameObject);
                if (part.OwnedMesh != null) Destroy(part.OwnedMesh);
            }
            vanish.Parts.Clear();
            foreach (var renderer in vanish.Held)
                if (renderer != null) renderer.enabled = true;   // 다 모임: 정상 모습이 반짝과 함께 나타남
            vanish.Held.Clear();
        }

        private static void Hold(Vanish vanish, Renderer renderer)
        {
            renderer.enabled = false;
            vanish.Held.Add(renderer);
        }

        private static bool Shown(Renderer renderer) => renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy;

        private static bool Contains(IReadOnlyList<Anomaly> anomalies, Anomaly anomaly)
        {
            foreach (var item in anomalies)
                if (item == anomaly) return true;
            return false;
        }

        private static bool CopyParts(Vanish vanish, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                vanish.Sources.Add(renderer);
                var partBounds = renderer.bounds;
                if (vanish.Parts.Count < MaxParts)
                {
                    var part = Copy(renderer, Runner().transform);
                    if (part != null)
                    {
                        vanish.Parts.Add(part);
                        // 스킨의 애니메이션 전체 범위 대신 셔터를 누른 자세의 중심으로 모은다.
                        if (part.OwnedMesh != null) partBounds = part.Copy.GetComponent<MeshRenderer>().bounds;
                    }
                }
                if (any) bounds.Encapsulate(partBounds);
                else { bounds = partBounds; any = true; }
            }
            foreach (var point in markers)
            {
                if (any) bounds.Encapsulate(point);
                else { bounds = new Bounds(point, Vector3.zero); any = true; }
            }
            return any;
        }

        // 그림만 복사 (메시·스프라이트, 재질·색 블록·레이어). 정적 배치에 묶인 것은 합쳐진 메시라 뺀다
        private static Part Copy(Renderer source, Transform parent)
        {
            if (source == null || source.isPartOfStaticBatch) return null;
            Mesh owned = null;
            GameObject go;
            switch (source)
            {
                case MeshRenderer meshRenderer:
                {
                    var filter = meshRenderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) return null;
                    go = new GameObject(source.name + " (사라짐)");
                    go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    CopyLook(source, go.AddComponent<MeshRenderer>());
                    break;
                }
                case SkinnedMeshRenderer skinned:
                {
                    if (skinned.sharedMesh == null || !skinned.sharedMesh.isReadable) return null;
                    owned = new Mesh { name = skinned.sharedMesh.name + " (사라짐)" };
                    // 복제본 Transform에 원본 배율을 적용하므로 메시는 배율을 보정한 좌표로 받는다.
                    skinned.BakeMesh(owned, useScale: true);
                    owned.RecalculateBounds();
                    go = new GameObject(source.name + " (사라짐)");
                    go.AddComponent<MeshFilter>().sharedMesh = owned;
                    CopyLook(source, go.AddComponent<MeshRenderer>());
                    break;
                }
                case SpriteRenderer sprite:
                {
                    if (sprite.sprite == null) return null;
                    go = new GameObject(source.name + " (사라짐)");
                    var copy = go.AddComponent<SpriteRenderer>();
                    copy.sprite = sprite.sprite;
                    copy.color = sprite.color;
                    copy.flipX = sprite.flipX;
                    copy.flipY = sprite.flipY;
                    copy.drawMode = sprite.drawMode;
                    if (sprite.drawMode != SpriteDrawMode.Simple) copy.size = sprite.size;
                    CopyLook(source, copy);
                    break;
                }
                default:
                    return null;
            }
            go.layer = source.gameObject.layer;
            var t = source.transform;
            go.transform.SetParent(parent, false);   // 부모는 원점·회전 없음·크기 1
            go.transform.SetPositionAndRotation(t.position, t.rotation);
            go.transform.localScale = t.lossyScale;
            return new Part { Copy = go.transform, Rotation = t.rotation, Scale = t.lossyScale, OwnedMesh = owned };
        }

        private static void CopyLook(Renderer source, Renderer copy)
        {
            copy.sharedMaterials = source.sharedMaterials;
            copy.shadowCastingMode = ShadowCastingMode.Off;
            copy.receiveShadows = source.receiveShadows;
            copy.renderingLayerMask = source.renderingLayerMask;
            copy.sortingLayerID = source.sortingLayerID;
            copy.sortingOrder = source.sortingOrder;
            if (!source.HasPropertyBlock()) return;
            var block = new MaterialPropertyBlock();
            source.GetPropertyBlock(block);
            copy.SetPropertyBlock(block);
        }
    }
}
