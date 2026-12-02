using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using System.Collections;
using System.Globalization;
using System.Text;
using NightPatrol.Audio;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
#endif

namespace NightPatrol.Debugging
{
    /// <summary>
    /// 배경음 후보 듣기 (에디터 Play만): 프로젝트 폴더의 .ai/sounds/배경음-후보/ 파일을 게임 안 소리 지점(AmbienceSpots)에 바로 넣어 본다.
    /// F1 패널이 켜진 동안: F11 켜기 → 다음 종류, F12 고른 종류의 다음 후보 (마지막 다음은 끔), ] 크게 · [ 작게.
    /// 종류는 파일 이름 앞부분으로 나눈다 (창문비-, 유리지붕비-, 에어컨-). 후보마다 녹음 크기가 달라서 한 채널로 합치고 크기를 -20 dB에 맞춰 튼다.
    /// 게임 파일·씬은 바꾸지 않고, Play를 멈추면 끝난다.
    /// </summary>
    public sealed class AmbienceAudition : MonoBehaviour
    {
        /// <summary>파일 이름 앞부분 (AmbienceSpots.Kind 순서). "창문비-1-...ogg"처럼 뒤에 '-'</summary>
        public static readonly string[] Prefixes = { "창문비", "유리지붕비", "에어컨" };
        /// <summary>F1 패널에 쓰는 이름 (Prefixes 순서)</summary>
        public static readonly string[] KindNames = { "창문 비", "유리지붕 비", "에어컨" };
        /// <summary>불러올 수 있는 파일</summary>
        public static readonly string[] Extensions = { ".ogg", ".wav" };
        /// <summary>] · [ 한 번에 바뀌는 크기</summary>
        public const float VolumeStep = 0.05f;

        /// <summary>후보 폴더: 프로젝트 폴더/.ai/sounds/배경음-후보</summary>
        public static string Folder =>
            Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, ".ai", "sounds", "배경음-후보");

        /// <summary>파일 경로들을 종류별로 나눈다 (앞부분이 맞고 불러올 수 있는 것만, 이름 순)</summary>
        public static List<string>[] Group(IEnumerable<string> paths)
        {
            var groups = new List<string>[Prefixes.Length];
            for (int k = 0; k < groups.Length; k++) groups[k] = new List<string>();
            foreach (var path in paths)
            {
                string name = Path.GetFileName(path);
                if (Array.IndexOf(Extensions, Path.GetExtension(name).ToLowerInvariant()) < 0) continue;
                for (int k = 0; k < Prefixes.Length; k++)
                    if (name.StartsWith(Prefixes[k] + "-", StringComparison.Ordinal)) { groups[k].Add(path); break; }
            }
            foreach (var group in groups) group.Sort(StringComparer.Ordinal);
            return groups;
        }

        /// <summary>다음 후보 번호: 끔(-1) → 0 → … → 마지막 → 끔. 후보가 없으면 늘 끔</summary>
        public static int Next(int current, int count)
        {
            if (count <= 0) return -1;
            if (current < 0) return 0;
            return current + 1 < count ? current + 1 : -1;
        }

        /// <summary>후보마다 크기를 이 RMS(-20 dBFS)에 맞춰 튼다 — 녹음 크기가 달라서 큰 쪽이 더 좋게 들리지 않게</summary>
        public const float MatchRms = 0.1f;
        /// <summary>맞춘 뒤 가장 큰 순간이 넘지 않을 값</summary>
        public const float MatchCeiling = 0.98f;

        /// <summary>RMS를 matchRms에 맞추는 배율. 가장 큰 순간(peak)이 ceiling을 넘지 않게 줄이고, 소리가 없으면 1</summary>
        public static float MatchGain(float rms, float peak, float matchRms = MatchRms, float ceiling = MatchCeiling)
        {
            if (rms <= 1e-6f) return 1f;
            float gain = matchRms / rms;
            if (peak > 1e-6f) gain = Mathf.Min(gain, ceiling / peak);
            return Mathf.Clamp(gain, 0.05f, 40f);
        }

        /// <summary>선형 크기 → dBFS (0이면 -120)</summary>
        public static float Db(float linear) => linear > 1e-6f ? 20f * Mathf.Log10(linear) : -120f;

        /// <summary>섞인 채널(interleaved)의 앞 frames개를 한 채널로 (평균)</summary>
        public static void ToMono(float[] interleaved, int channels, int frames, float[] mono)
        {
            channels = Mathf.Max(1, channels);
            for (int i = 0; i < frames; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++) sum += interleaved[i * channels + c];
                mono[i] = sum / channels;
            }
        }

        /// <summary>
        /// 한 채널로 합치고 크기를 MatchRms에 맞춘 새 파일 (원래 파일은 그대로 — 버리는 것은 부른 쪽).
        /// 위치에 따라 들리는 소리라 한 채널이 맞고(게임에서는 Force To Mono), 후보끼리 크기가 같아야 비교가 된다.
        /// originalDb = 원래 RMS (dBFS)
        /// </summary>
        internal static AudioClip Matched(AudioClip clip, out float originalDb)
        {
            const int Chunk = 48000;
            int frames = clip.samples, channels = Mathf.Max(1, clip.channels);
            var mono = AudioClip.Create(clip.name, Mathf.Max(1, frames), 1, clip.frequency, false);
            var buffer = new float[Chunk * channels];
            var part = new float[Chunk];
            double sum = 0;
            float peak = 0f;
            for (int offset = 0; offset < frames; offset += Chunk)
            {
                int n = Mathf.Min(Chunk, frames - offset);
                if (n < Chunk) { buffer = new float[n * channels]; part = new float[n]; }
                clip.GetData(buffer, offset);
                ToMono(buffer, channels, n, part);
                for (int i = 0; i < n; i++)
                {
                    float v = part[i];
                    sum += v * v;
                    if (Mathf.Abs(v) > peak) peak = Mathf.Abs(v);
                }
                mono.SetData(part, offset);
            }
            float rms = frames > 0 ? (float)Math.Sqrt(sum / frames) : 0f;
            originalDb = Db(rms);
            float gain = MatchGain(rms, peak);
            if (Mathf.Abs(gain - 1f) > 0.01f)
            {
                part = new float[Chunk];
                for (int offset = 0; offset < frames; offset += Chunk)
                {
                    int n = Mathf.Min(Chunk, frames - offset);
                    if (n < part.Length) part = new float[n];
                    mono.GetData(part, offset);
                    for (int i = 0; i < n; i++) part[i] *= gain;
                    mono.SetData(part, offset);
                }
            }
            return mono;
        }

#if UNITY_EDITOR
        /// <summary>지금 듣는 중인 것 (없으면 null)</summary>
        public static AmbienceAudition Active { get; private set; }

        private AmbienceSpots spots;
        private List<string>[] files;
        private int[] picked;
        private int[] tokens;
        private bool[] loading;
        private AudioClip[] loaded;
        private float[] levels;   // 원래 크기 (dBFS), 아직 모르면 NaN
        private int selected;
        private string tempFolder;

        /// <summary>DevMenu가 F1 패널이 켜진 동안 매 프레임 부른다</summary>
        public static void HandleKeys(Keyboard keyboard)
        {
            if (keyboard == null) return;
            if (keyboard.f11Key.wasPressedThisFrame)
            {
                if (Active == null) Begin();
                else Active.SelectNext();
            }
            if (Active == null) return;
            if (keyboard.f12Key.wasPressedThisFrame) Active.PickNext();
            if (keyboard.rightBracketKey.wasPressedThisFrame) Active.Nudge(VolumeStep);
            if (keyboard.leftBracketKey.wasPressedThisFrame) Active.Nudge(-VolumeStep);
        }

        /// <summary>F1 "배경음 후보" 구역</summary>
        internal string Text()
        {
            var text = new StringBuilder("F11 다음 종류 · F12 다음 후보 · ] 크게 · [ 작게 (Play를 멈추면 끝)\n후보마다 크기를 같게 맞춰서 틉니다 (-20 dB)");
            for (int k = 0; k < Prefixes.Length; k++)
            {
                var kind = (AmbienceSpots.Kind)k;
                string pick = files[k].Count == 0 ? "후보 없음"
                    : picked[k] < 0 ? "끔"
                    : $"{picked[k] + 1}/{files[k].Count} {Path.GetFileNameWithoutExtension(files[k][picked[k]])}";
                if (loading[k]) pick += " (불러오는 중)";
                else if (picked[k] >= 0 && !float.IsNaN(levels[k])) pick += $" (원래 {levels[k]:0} dB)";
                string line = $"{(k == selected ? "> " : "   ")}{KindNames[k]}: {pick} · 크기 " +
                              spots.GetVolume(kind).ToString("0.00", CultureInfo.InvariantCulture) +
                              $" · 지점 {spots.PresentCount(kind)} (막힘 {spots.BlockedCount(kind)})";
                text.Append('\n').Append(k == selected ? line : DevInfo.Paint(line, DevInfo.DimColor));
            }
            return text.ToString();
        }

        private static void Begin()
        {
            string folder = Folder;
            if (!Directory.Exists(folder))
            {
                Debug.Log($"[Dev] 배경음 후보 폴더가 없음: {folder}");
                return;
            }
            var spots = FindAnyObjectByType<AmbienceSpots>();
            if (spots == null) spots = new GameObject("Ambience (배경음 후보)").AddComponent<AmbienceSpots>();
            var audition = spots.gameObject.AddComponent<AmbienceAudition>();
            audition.Setup(spots, Group(Directory.GetFiles(folder)));
        }

        private void Setup(AmbienceSpots target, List<string>[] groups)
        {
            Active = this;
            spots = target;
            files = groups;
            int n = Prefixes.Length;
            picked = new int[n];
            tokens = new int[n];
            loading = new bool[n];
            loaded = new AudioClip[n];
            levels = new float[n];
            for (int k = 0; k < n; k++) levels[k] = float.NaN;
            tempFolder = Path.Combine(Application.temporaryCachePath, "ambience-audition");
            DevInfo.Register(this, "배경음 후보", Text, 220);
            for (int k = 0; k < n; k++)
            {
                picked[k] = Next(-1, files[k].Count);   // 처음엔 종류마다 1번
                StartCoroutine(Load(k));
            }
            Debug.Log($"[Dev] 배경음 후보 듣기 — 창문 비 {files[0].Count}개, 유리지붕 비 {files[1].Count}개, 에어컨 {files[2].Count}개", this);
        }

        private void SelectNext()
        {
            selected = (selected + 1) % Prefixes.Length;
            Debug.Log($"[Dev] 배경음 후보: {KindNames[selected]} 고름", this);
        }

        private void PickNext()
        {
            picked[selected] = Next(picked[selected], files[selected].Count);
            StartCoroutine(Load(selected));
        }

        private void Nudge(float delta)
        {
            var kind = (AmbienceSpots.Kind)selected;
            spots.SetVolume(kind, spots.GetVolume(kind) + delta);
        }

        // 고른 후보를 불러와 그 종류의 모든 지점에 넣는다. 그사이 다른 후보를 고르면 늦게 온 것은 버린다
        private IEnumerator Load(int k)
        {
            int token = ++tokens[k];
            if (picked[k] < 0)
            {
                loading[k] = false;
                Swap(k, null);
                yield break;
            }

            string source = files[k][picked[k]];
            string ext = Path.GetExtension(source).ToLowerInvariant();
            string temp;
            try
            {
                // UnityWebRequest가 한글 경로를 못 읽을 수 있어서 영문 경로로 복사해 읽는다
                Directory.CreateDirectory(tempFolder);
                temp = Path.Combine(tempFolder, $"{k}_{picked[k]}_{token}{ext}");
                File.Copy(source, temp, true);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Dev] 배경음 후보를 못 읽음: {source} — {e.Message}", this);
                yield break;
            }

            loading[k] = true;
            AudioClip clip = null;
            string error = null;
            using (var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(temp).AbsoluteUri, ext == ".wav" ? AudioType.WAV : AudioType.OGGVORBIS))
            {
                ((DownloadHandlerAudioClip)request.downloadHandler).compressed = false;   // 크기를 재고 맞추려면 풀어 둬야 함 (GetData)
                yield return request.SendWebRequest();
                if (token != tokens[k]) yield break;   // 그사이 다른 후보를 고름
                if (request.result == UnityWebRequest.Result.Success) clip = DownloadHandlerAudioClip.GetContent(request);
                else error = request.error;
            }
            loading[k] = false;
            TryDelete(temp);
            if (clip == null)
            {
                Debug.LogWarning($"[Dev] 배경음 후보를 못 불러옴: {Path.GetFileName(source)} — {error ?? "빈 파일"}", this);
                yield break;
            }
            var matched = Matched(clip, out float db);
            Destroy(clip);
            matched.name = Path.GetFileNameWithoutExtension(source);
            levels[k] = db;
            Swap(k, matched);
            Debug.Log($"[Dev] 배경음 후보: {KindNames[k]} ← {matched.name} ({matched.length:0}초, 원래 {db:0} dB → -20 dB)", this);
        }

        private void Swap(int k, AudioClip clip)
        {
            var old = loaded[k];
            loaded[k] = clip;
            if (spots != null) spots.SetClip((AmbienceSpots.Kind)k, clip);
            if (old != null && old != clip) Destroy(old);
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            DevInfo.Unregister(this);
            if (loaded != null)
                foreach (var clip in loaded)
                    if (clip != null) Destroy(clip);
            try
            {
                if (!string.IsNullOrEmpty(tempFolder) && Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
#endif
    }
}
