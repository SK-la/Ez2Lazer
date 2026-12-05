// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Tests.EzOsuGame.Analysis
{
    [TestFixture]
    public class EzSongSelectOfficialReadoutTest
    {
        private static BeatmapInfo maniaBeatmap(double starRating, double performancePoints) => new BeatmapInfo
        {
            ID = Guid.NewGuid(),
            Hash = Guid.NewGuid().ToString(),
            StarRating = starRating,
            PerformancePoints = performancePoints,
            Ruleset = new ManiaRuleset().RulesetInfo,
            DifficultyName = "test",
        };

        [Test]
        public void ShowsStoredBaseline_for_nomod_same_ruleset_even_when_pp_is_missing()
        {
            var beatmap = maniaBeatmap(6.5, -1);
            var selected = new ManiaRuleset().RulesetInfo;

            Assert.That(EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, selected, null), Is.True);
            Assert.That(EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, selected, Array.Empty<Mod>()), Is.True);
        }

        [Test]
        public void ShowsStoredBaseline_is_false_for_mods_or_another_ruleset()
        {
            var beatmap = maniaBeatmap(5, 180);
            IReadOnlyList<Mod> mods = new Mod[] { new OsuModHidden() };

            Assert.That(EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, beatmap.Ruleset, mods), Is.False);
            Assert.That(EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, new OsuRuleset().RulesetInfo, null), Is.False);
            Assert.That(EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, null, null), Is.False);
        }

        [Test]
        public void FromColumns_keeps_a_stored_pair_together()
        {
            var displayed = EzReadoutValues.Live(EzSongSelectOfficialReadout.FromColumns(6.5, 210));

            Assert.That(displayed.Star, Is.EqualTo(6.5));
            Assert.That(displayed.PerformancePoints, Is.EqualTo(210));
        }

        [Test]
        public void FromColumns_leaves_pp_empty_while_the_column_is_missing()
        {
            var displayed = EzReadoutValues.Live(EzSongSelectOfficialReadout.FromColumns(6.5, -1));

            Assert.That(displayed.Star, Is.EqualTo(6.5));
            Assert.That(displayed.PerformancePoints, Is.Null);
        }
    }
}
