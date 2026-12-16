// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.Rulesets.Mania;

namespace osu.Game.Tests.EzOsuGame.Metrics
{
    /// <summary>
    /// One chart carries a star rating and pp per analysis system. The writer is the only way they are stored, and
    /// the official pair is mirrored onto the beatmap's own columns so upstream code keeps reading them.
    /// </summary>
    [TestFixture]
    public class EzRatingDataTest
    {
        [Test]
        public void Every_system_and_field_round_trips()
        {
            var data = new EzRatingData();
            int value = 1;

            foreach (var system in new[] { EzAnalysisSystem.Official, EzAnalysisSystem.SSR, EzAnalysisSystem.PPP, EzAnalysisSystem.Mina })
            {
                data.SetStar(system, value);
                Assert.That(data.GetStar(system), Is.EqualTo(value));
                ++value;

                data.SetPerformance(system, value);
                Assert.That(data.GetPerformance(system), Is.EqualTo(value));
                ++value;
            }
        }

        [Test]
        public void Absent_system_reads_as_negative_one()
        {
            var data = new EzRatingData();

            Assert.That(data.GetStar(EzAnalysisSystem.Mina), Is.EqualTo(-1));
            Assert.That(data.GetStar(EzAnalysisSystem.None), Is.EqualTo(-1));
        }

        [Test]
        public void KeyPattern_reads_the_sunny_star_and_pp()
        {
            var data = new EzRatingData { SunnySR = 8.5, SunnyPP = 400 };

            Assert.That(data.GetStar(EzAnalysisSystem.KeyPattern), Is.EqualTo(8.5));
            Assert.That(data.GetPerformance(EzAnalysisSystem.KeyPattern), Is.EqualTo(400));

            data.SetStar(EzAnalysisSystem.KeyPattern, 1);
            data.SetPerformance(EzAnalysisSystem.KeyPattern, 2);

            Assert.That(data.SunnySR, Is.EqualTo(8.5));
            Assert.That(data.SunnyPP, Is.EqualTo(400));
        }

        [Test]
        public void Official_write_mirrors_onto_the_beatmap_columns()        {
            var beatmap = maniaBeatmap();

            EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.Official, 4.5);
            EzRatingWriter.WritePP(beatmap, EzAnalysisSystem.Official, 120);

            Assert.That(beatmap.StarRating, Is.EqualTo(4.5));
            Assert.That(beatmap.PerformancePoints, Is.EqualTo(120));
            Assert.That(beatmap.EzRatingData.OfficialSR, Is.EqualTo(4.5));
            Assert.That(beatmap.EzRatingData.OfficialPP, Is.EqualTo(120));
        }

        [Test]
        public void Other_systems_do_not_touch_the_official_columns()
        {
            var beatmap = maniaBeatmap();
            beatmap.StarRating = 3;

            EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.SSR, 6);

            Assert.That(beatmap.StarRating, Is.EqualTo(3));
            Assert.That(beatmap.EzRatingData.SunnySR, Is.EqualTo(6));
        }

        [Test]
        public void Stored_official_rating_reads_from_the_beatmap_columns()
        {
            var beatmap = maniaBeatmap();
            beatmap.StarRating = 4.2;

            Assert.That(EzRulesetReadout.StoredStar(beatmap, EzAnalysisSystem.Official), Is.EqualTo(4.2));
        }

        [Test]
        public void Missing_rating_data_is_treated_as_uncomputed()
        {
            var beatmap = maniaBeatmap();
            beatmap.EzRatingData = null!;

            Assert.That(EzRulesetReadout.StoredStar(beatmap, EzAnalysisSystem.SSR), Is.EqualTo(-1));
            Assert.That(EzRulesetReadout.StoredPerformance(beatmap, EzAnalysisSystem.SSR), Is.EqualTo(-1));
            Assert.That(EzRulesetReadout.Read(beatmap, EzRulesetReadout.All(beatmap.Ruleset.OnlineID)[0]).IsEmpty, Is.True);
        }

        [Test]
        public void Mina_star_is_stored_on_the_star_scale()
        {
            // What the write path persists for the Mina system: the engine's headline converted once, so the stored
            // value is already a star and readers never scale it again.
            double overall = 27;

            Assert.That(EzMinaStarRatingScale.ToStarRating(overall), Is.EqualTo(6));
        }

        [Test]
        public void A_new_beatmap_starts_with_every_system_absent()
        {
            var beatmap = maniaBeatmap();

            foreach (var system in new[] { EzAnalysisSystem.Official, EzAnalysisSystem.SSR, EzAnalysisSystem.PPP, EzAnalysisSystem.Mina })
            {
                Assert.That(beatmap.EzRatingData.GetStar(system), Is.EqualTo(-1));
                Assert.That(beatmap.EzRatingData.GetPerformance(system), Is.EqualTo(-1));
            }
        }

        [Test]
        public void Clear_retires_both_halves_of_the_official_pair()
        {
            var beatmap = maniaBeatmap();
            EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.Official, 4.5);
            EzRatingWriter.WritePP(beatmap, EzAnalysisSystem.Official, 120);

            EzRatingWriter.Clear(beatmap, EzAnalysisSystem.Official);

            Assert.That(beatmap.StarRating, Is.EqualTo(-1));
            Assert.That(beatmap.PerformancePoints, Is.EqualTo(-1));
            Assert.That(beatmap.EzRatingData.OfficialSR, Is.EqualTo(-1));
            Assert.That(beatmap.EzRatingData.OfficialPP, Is.EqualTo(-1));
        }

        [Test]
        public void Clear_leaves_other_systems_alone()
        {
            var beatmap = maniaBeatmap();
            EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.SSR, 6);
            EzRatingWriter.WritePP(beatmap, EzAnalysisSystem.SSR, 300);
            EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.Official, 4.5);

            EzRatingWriter.Clear(beatmap, EzAnalysisSystem.Official);

            Assert.That(beatmap.EzRatingData.SunnySR, Is.EqualTo(6));
            Assert.That(beatmap.EzRatingData.SunnyPP, Is.EqualTo(300));
        }

        private static BeatmapInfo maniaBeatmap() => new BeatmapInfo
        {
            Ruleset = new ManiaRuleset().RulesetInfo,
            Difficulty = new BeatmapDifficulty { CircleSize = 4 },
            DifficultyName = "test",
        };    }
}
