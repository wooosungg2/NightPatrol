using System.Collections;
using System.Collections.Generic;
using NightPatrol.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NightPatrol.Tests
{
    // 공간 배경음 AmbienceSpots — 벽 너머는 작고 먹먹하게, 창틀·손에 든 것은 안 막음, 꺼진 자리는 조용, 열린 창은 크게,
    // 파일은 그 종류 지점 모두에, 엔딩에 사라졌다 다시, 맵에서 창·유리지붕·에어컨 자리 찾기
    public class AmbienceSpotsTests
    {
        private const AmbienceSpots.Kind Window = AmbienceSpots.Kind.WindowRain;
        private const AmbienceSpots.Kind Skylight = AmbienceSpots.Kind.SkylightRain;
        private const AmbienceSpots.Kind AirCon = AmbienceSpots.Kind.AirCon;

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            // 소리 지점 묶음은 씬 맨 위에 따로 있다
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t != null && t.parent == null && t.name == "AmbienceSpots (runtime)") Object.DestroyImmediate(t.gameObject);
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        private AudioClip Clip() => Track(AudioClip.Create("rain", 44100, 1, 44100, false));

        private Transform Ear(Vector3 at)
        {
            var player = Track(new GameObject("Player"));
            var ear = new GameObject("Ear");
            ear.transform.SetParent(player.transform, false);
            ear.transform.position = at;
            ear.AddComponent<AudioListener>();
            return ear.transform;
        }

        // 시작 페이드(씬이 시작될 때 0에서 키움)는 기본 0초로 둬서 바로 원래 크기 — 페이드 자체는 아래 따로 확인
        private AmbienceSpots Spots(float startFadeSeconds = 0f)
        {
            var spots = Track(new GameObject("Ambience")).AddComponent<AmbienceSpots>();
            typeof(AmbienceSpots).GetField("startFadeSeconds", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(spots, startFadeSeconds);
            return spots;
        }

        private GameObject Box(Vector3 at, Vector3 size, Transform parent = null)
        {
            var box = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            if (parent != null) box.transform.SetParent(parent, true);
            box.transform.position = at;
            box.transform.localScale = size;
            return box;
        }

        // 콜라이더를 반영하고 바로 확인한 뒤, 막힘·트임이 다 넘어갈 때까지 (0.25초)
        private static IEnumerator Settle(AmbienceSpots spots)
        {
            Physics.SyncTransforms();
            spots.CheckNow();
            yield return new WaitForSeconds(0.4f);
        }

        [UnityTest]
        public IEnumerator AWallInBetween_MakesTheSpotQuieterAndMuffled_AndRemovingItClearsTheSound()
        {
            Ear(new Vector3(0f, 1f, 0f));
            var spots = Spots();
            spots.SetClip(Window, Clip());
            spots.AddSpot(Window, new Vector3(0f, 1f, 6f));
            var wall = Box(new Vector3(0f, 1f, 3f), new Vector3(4f, 4f, 0.2f));
            yield return Settle(spots);

            var source = spots.SourceOf(Window, 0);
            var filter = source.GetComponent<AudioLowPassFilter>();
            float full = spots.GetVolume(Window);
            Assert.AreEqual(1, spots.BlockedCount(Window));
            Assert.AreEqual(full * 0.35f, source.volume, 0.01f, "막히면 0.35배");
            Assert.AreEqual(900f, filter.cutoffFrequency, 1f, "막히면 먹먹하게");

            Object.DestroyImmediate(wall);
            yield return Settle(spots);

            Assert.AreEqual(0, spots.BlockedCount(Window));
            Assert.AreEqual(full, source.volume, 0.01f);
            Assert.AreEqual(AmbienceSpots.OpenCutoff, filter.cutoffFrequency, 1f);
        }

        // 12/02: 씬 시작 때 벽 너머 빗소리가 잠깐 크게 났다가 줄던 문제 — 첫 확인은 페이드 없이 바로 막힘으로
        [UnityTest]
        public IEnumerator ASpotBehindAWall_IsQuietFromItsFirstFrame()
        {
            Ear(new Vector3(0f, 1f, 0f));
            Box(new Vector3(0f, 1f, 3f), new Vector3(4f, 4f, 0.2f));
            Physics.SyncTransforms();
            var spots = Spots();
            spots.SetClip(Window, Clip());
            spots.AddSpot(Window, new Vector3(0f, 1f, 6f));
            yield return null;   // Start·첫 Update: 막힘 확인

            var source = spots.SourceOf(Window, 0);
            Assert.AreEqual(1f, spots.OcclusionOf(Window, 0), 1e-4f, "0.25초 동안 넘어가지 않고 바로 막힘");
            Assert.AreEqual(spots.GetVolume(Window) * 0.35f, source.volume, 0.01f);
            Assert.AreEqual(900f, source.GetComponent<AudioLowPassFilter>().cutoffFrequency, 1f);
        }

        // 12/02: 씬이 시작되면 소리를 0에서 키운다 (화면이 밝아지는 동안)
        [UnityTest]
        public IEnumerator AtSceneStart_TheSoundFadesInFromSilence()
        {
            Ear(Vector3.zero);
            var spots = Spots(startFadeSeconds: 0.5f);
            spots.SetClip(AirCon, Clip());
            spots.AddSpot(AirCon, new Vector3(0f, 1f, 1f));
            yield return null;

            var source = spots.SourceOf(AirCon, 0);
            float full = spots.GetVolume(AirCon);
            Assert.Less(source.volume, full * 0.5f, "시작하자마자 원래 크기가 아님");
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual(full, source.volume, 0.01f, "페이드가 끝나면 원래 크기");
            Assert.AreEqual(1f, spots.Master, 1e-4f);
        }

        [UnityTest]
        public IEnumerator TheWindowsOwnFrame_GlassRightAtTheSpot_AndWhatThePlayerHolds_DoNotBlock()
        {
            var ear = Ear(new Vector3(0f, 1f, 0f));
            Box(new Vector3(0f, 1f, 0.5f), new Vector3(0.3f, 0.3f, 0.1f), ear.parent);   // 손에 든 휴대폰
            var window = Track(new GameObject("Window_0")).transform;
            Box(new Vector3(0f, 1f, 4f), new Vector3(2f, 2f, 0.1f), window);             // 창틀 (지점에서 2m, 반경 밖)
            Box(new Vector3(0f, 1f, 5.7f), new Vector3(1f, 1f, 0.05f));                  // 지점 바로 앞 유리 (반경 안)
            var spots = Spots();
            spots.SetClip(Window, Clip());
            spots.AddSpot(Window, new Vector3(0f, 1f, 6f), window, window, 0.6f);
            yield return Settle(spots);

            Assert.AreEqual(0, spots.BlockedCount(Window));
            Assert.AreEqual(spots.GetVolume(Window), spots.SourceOf(Window, 0).volume, 0.01f);
        }

        [UnityTest]
        public IEnumerator ASpotWhosePlaceIsOff_IsSilent_UntilItComesBack()
        {
            Ear(Vector3.zero);
            var glassRoof = Track(new GameObject("Skylight"));
            var spots = Spots();
            spots.SetClip(Skylight, Clip());
            spots.AddSpot(Skylight, new Vector3(0f, 3f, 2f), glassRoof.transform, glassRoof.transform, 1.5f);
            glassRoof.SetActive(false);   // 아래층: 유리지붕이 꺼짐
            yield return null;

            var source = spots.SourceOf(Skylight, 0);
            Assert.AreEqual(0f, source.volume);
            Assert.AreEqual(0, spots.PresentCount(Skylight));
            Assert.AreEqual(1, spots.Count(Skylight));

            glassRoof.SetActive(true);
            yield return null;
            Assert.AreEqual(spots.GetVolume(Skylight), source.volume, 0.01f);
        }

        [UnityTest]
        public IEnumerator AnOpenWindow_IsLouder()
        {
            Ear(Vector3.zero);
            bool open = false;
            var spots = Spots();
            spots.SetClip(Window, Clip());
            spots.AddSpot(Window, new Vector3(0f, 1f, 3f), null, null, 0.6f, () => open);
            yield return null;

            var source = spots.SourceOf(Window, 0);
            float closed = source.volume;
            Assert.Greater(closed, 0f);
            open = true;
            yield return null;
            Assert.AreEqual(Mathf.Min(1f, closed * 1.8f), source.volume, 0.01f);
        }

        [UnityTest]
        public IEnumerator SetClip_GoesToEverySpotOfThatKind_AsA3DLoop_AndNullSilencesThem()
        {
            Ear(Vector3.zero);
            var spots = Spots();
            spots.AddSpot(Window, new Vector3(0f, 1f, 3f));
            spots.AddSpot(Window, new Vector3(5f, 1f, 3f));
            spots.AddSpot(AirCon, new Vector3(0f, 2.7f, -3f));
            var clip = Clip();
            spots.SetClip(Window, clip);
            yield return null;

            for (int i = 0; i < 2; i++)
            {
                var s = spots.SourceOf(Window, i);
                Assert.AreSame(clip, s.clip, $"창가 {i}번 지점");
                Assert.IsTrue(s.loop);
                Assert.AreEqual(1f, s.spatialBlend, "위치에 따라 들림");
                Assert.AreEqual(0f, s.dopplerLevel);
                Assert.AreEqual(AudioRolloffMode.Linear, s.rolloffMode);
                Assert.Greater(s.maxDistance, s.minDistance);
            }
            Assert.IsNull(spots.SourceOf(AirCon, 0).clip, "다른 종류는 그대로");

            spots.SetClip(Window, null);
            Assert.IsNull(spots.SourceOf(Window, 0).clip);
            Assert.IsFalse(spots.SourceOf(Window, 0).isPlaying);
        }

        [UnityTest]
        public IEnumerator FadeOut_SilencesEverything_AndFadeIn_BringsItBack()
        {
            Ear(Vector3.zero);
            var spots = Spots();
            spots.SetClip(AirCon, Clip());
            spots.AddSpot(AirCon, new Vector3(0f, 2.7f, 2f));
            yield return null;

            var source = spots.SourceOf(AirCon, 0);
            float full = source.volume;
            Assert.Greater(full, 0f);

            spots.FadeOut(0.2f);
            yield return new WaitForSeconds(0.35f);
            Assert.AreEqual(0f, source.volume, 1e-4f, "1층 엔딩: 사라짐");

            spots.FadeIn(0.2f);
            yield return new WaitForSeconds(0.35f);
            Assert.AreEqual(full, source.volume, 0.01f, "다시 시작한 층: 다시 들림");
        }

        [UnityTest]
        public IEnumerator Build_FindsTheMapsOutsideWindows_GlassRoof_AndClassroomAirCons()
        {
            Ear(Vector3.zero);
            var floor = Track(new GameObject("Floor"));
            var generator = floor.AddComponent<FloorGenerator>();
            var room = new GameObject("Room_501");
            room.transform.SetParent(floor.transform, false);
            var ac = new GameObject("AirCon");
            ac.transform.SetParent(room.transform, false);
            ac.transform.localPosition = new Vector3(2f, 2.7f, 4f);
            var sky = new GameObject("Skylight");
            sky.transform.SetParent(floor.transform, false);
            new GameObject("Roof_L").transform.SetParent(sky.transform, false);
            new GameObject("Roof_R").transform.SetParent(sky.transform, false);
            new GameObject("Skylight").transform.SetParent(floor.transform, false);   // 지붕 두 쪽이 없으면 유리지붕이 아님

            var spots = Spots();
            yield return null;   // Start에서 Build

            int windows = 0;
            foreach (var wall in FloorLayoutData.GetLayout(generator.floorNumber).windowWalls)
                windows += AmbienceSpots.WallSpots(wall.a, wall.b, -wall.thick, 6f, 0.6f).Count;
            Assert.Greater(windows, 0, "도면에 복도 바깥 창이 있음");
            Assert.AreEqual(windows, spots.Count(Window), "복도 바깥 창을 따라 (이 맵에는 강의실 창문이 없음)");
            Assert.AreEqual(1, spots.Count(Skylight));
            Assert.AreEqual(1, spots.Count(AirCon));
            Assert.Less(Vector3.Distance(ac.transform.position + Vector3.down * 0.15f, spots.SourceOf(AirCon, 0).transform.position), 1e-3f,
                "에어컨 바로 아래");

            spots.Build();
            Assert.AreEqual(1, spots.Count(AirCon), "다시 놓아도 겹치지 않음");
            Assert.AreEqual(windows, spots.Count(Window));

            sky.SetActive(false);
            Assert.AreEqual(0, spots.PresentCount(Skylight), "아래층에서 유리지붕이 꺼지면 그 소리도");
        }
    }
}
