using NightPatrol.Audio;
using NightPatrol.Debugging;
using NUnit.Framework;
using UnityEngine;

namespace NightPatrol.Tests
{
    // 공간 배경음 AmbienceSpots의 계산, 배경음 후보 듣기 AmbienceAudition의 파일 나누기·후보 돌리기
    public class AmbienceTests
    {
        [Test]
        public void WallSpots_SpreadAlongALongWindow_AndStepInsideTheBuilding()
        {
            var points = AmbienceSpots.WallSpots(new Vector2(0f, 0f), new Vector2(12f, 0f), new Vector2(0f, 2f), 6f, 0.6f);

            Assert.AreEqual(2, points.Count);
            Assert.AreEqual(3f, points[0].x, 1e-4f);
            Assert.AreEqual(9f, points[1].x, 1e-4f);
            foreach (var p in points) Assert.AreEqual(0.6f, p.y, 1e-4f, "안쪽으로 0.6m (방향 벡터 길이와 상관없이)");
        }

        [Test]
        public void WallSpots_AShortWindow_GetsOneSpotInTheMiddle()
        {
            var points = AmbienceSpots.WallSpots(new Vector2(4f, 1f), new Vector2(4f, 3f), Vector2.zero, 6f, 0.6f);

            Assert.AreEqual(1, points.Count);
            Assert.AreEqual(4f, points[0].x, 1e-4f);
            Assert.AreEqual(2f, points[0].y, 1e-4f);
        }

        [Test]
        public void Cutoff_IsOpenWhenClear_MuffledWhenBlocked_AndInBetweenWhileChanging()
        {
            Assert.AreEqual(AmbienceSpots.OpenCutoff, AmbienceSpots.Cutoff(0f, 900f), 0.5f);
            Assert.AreEqual(900f, AmbienceSpots.Cutoff(1f, 900f), 0.5f);
            float half = AmbienceSpots.Cutoff(0.5f, 900f);
            Assert.Greater(half, 900f);
            Assert.Less(half, AmbienceSpots.OpenCutoff);
        }

        [Test]
        public void Group_SortsCandidatesByNamePrefix_AndSkipsOtherFiles()
        {
            var groups = AmbienceAudition.Group(new[]
            {
                "c:/후보/창문비-2-b.ogg", "c:/후보/창문비-1-a.ogg", "c:/후보/유리지붕비-1-c.OGG",
                "c:/후보/에어컨-1-d.wav", "c:/후보/README.md", "c:/후보/에어컨-2-e.txt",
                "c:/후보/창문비.ogg", "c:/후보/창문비 2.ogg", "c:/후보/다른-1.ogg", "c:/후보/에어컨-3-f.mp3",
            });

            Assert.AreEqual(3, groups.Length);
            CollectionAssert.AreEqual(new[] { "c:/후보/창문비-1-a.ogg", "c:/후보/창문비-2-b.ogg" }, groups[0]);
            CollectionAssert.AreEqual(new[] { "c:/후보/유리지붕비-1-c.OGG" }, groups[1]);
            CollectionAssert.AreEqual(new[] { "c:/후보/에어컨-1-d.wav" }, groups[2]);
        }

        [Test]
        public void Next_GoesThroughEveryCandidate_ThenOff_ThenBackToTheFirst()
        {
            Assert.AreEqual(0, AmbienceAudition.Next(-1, 3));
            Assert.AreEqual(1, AmbienceAudition.Next(0, 3));
            Assert.AreEqual(2, AmbienceAudition.Next(1, 3));
            Assert.AreEqual(-1, AmbienceAudition.Next(2, 3), "마지막 다음은 끔");
            Assert.AreEqual(-1, AmbienceAudition.Next(-1, 0), "후보가 없으면 늘 끔");
        }

        [Test]
        public void MatchGain_BringsEveryCandidateToTheSameLevel_WithoutClipping()
        {
            Assert.AreEqual(10f, AmbienceAudition.MatchGain(0.01f, 0.05f), 1e-3f, "조용한 파일은 키움");
            Assert.AreEqual(0.5f, AmbienceAudition.MatchGain(0.2f, 0.9f), 1e-3f, "큰 파일은 줄임");
            Assert.AreEqual(0.98f / 0.5f, AmbienceAudition.MatchGain(0.01f, 0.5f), 1e-3f, "가장 큰 순간이 0.98을 넘지 않게");
            Assert.AreEqual(1f, AmbienceAudition.MatchGain(0f, 0f), "소리가 없으면 그대로");
        }

        [Test]
        public void Db_And_ToMono()
        {
            Assert.AreEqual(0f, AmbienceAudition.Db(1f), 1e-4f);
            Assert.AreEqual(-20f, AmbienceAudition.Db(0.1f), 1e-3f);
            Assert.AreEqual(-120f, AmbienceAudition.Db(0f));

            var mono = new float[2];
            AmbienceAudition.ToMono(new[] { 1f, -1f, 0.5f, 0.3f }, 2, 2, mono);
            Assert.AreEqual(0f, mono[0], 1e-5f);
            Assert.AreEqual(0.4f, mono[1], 1e-5f);
        }

        [Test]
        public void Matched_MakesAOneChannelCopyAtTheCommonLevel_AndReportsTheOriginalLevel()
        {
            const int frames = 1000;
            var stereo = AudioClip.Create("stereo", frames, 2, 44100, false);
            var data = new float[frames * 2];
            for (int i = 0; i < frames; i++) { data[i * 2] = 0.01f; data[i * 2 + 1] = 0.03f; }   // 한 채널로 0.02
            stereo.SetData(data, 0);
            AudioClip mono = null;
            try
            {
                mono = AmbienceAudition.Matched(stereo, out float originalDb);

                Assert.AreEqual(1, mono.channels);
                Assert.AreEqual(frames, mono.samples);
                Assert.AreEqual(44100, mono.frequency);
                Assert.AreEqual(AmbienceAudition.Db(0.02f), originalDb, 0.01f);
                var result = new float[frames];
                mono.GetData(result, 0);
                Assert.AreEqual(AmbienceAudition.MatchRms, result[0], 1e-4f, "0.02 → 0.1 (-20 dB)");
                Assert.AreEqual(AmbienceAudition.MatchRms, result[frames - 1], 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(stereo);
                if (mono != null) Object.DestroyImmediate(mono);
            }
        }

        [Test]
        public void Prefixes_MatchTheAmbienceKinds()
        {
            Assert.AreEqual(System.Enum.GetValues(typeof(AmbienceSpots.Kind)).Length, AmbienceAudition.Prefixes.Length);
            Assert.AreEqual(AmbienceAudition.Prefixes.Length, AmbienceAudition.KindNames.Length);
        }

        [Test]
        public void DevKeyHelp_ShowsTheAuditionKey_InTheEditor()
        {
            StringAssert.Contains("F11 배경음 후보", DevMenu.HelpText(true));
            StringAssert.Contains("F11 배경음 후보", DevMenu.HelpText(false));
            StringAssert.DoesNotContain("F6", DevMenu.HelpText(false), "PatrolRun이 없을 때 안내는 그대로");
        }
    }
}
