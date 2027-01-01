// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Screens.Rotation;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;

namespace osu.Game.Tests.EzOsuGame.UserInterface
{
    [TestFixture]
    public class EzDualDifficultyDisplayTest
    {
        [Test]
        public void CardBadgeIcon_uses_moon_for_mania_with_ssr_support()
        {
            var beatmap = createManiaBeatmap(SunnySR: 5.2);

            Assert.That(EzQuickRotationCardDifficultyDisplay.ResolveBadgeIcon(beatmap), Is.EqualTo(FontAwesome.Solid.Moon));
        }

        [Test]
        public void CardBadgeIcon_uses_star_for_osu()
        {
            var beatmap = new BeatmapInfo { Ruleset = new OsuRuleset().RulesetInfo, StarRating = 4.5 };

            Assert.That(EzQuickRotationCardDifficultyDisplay.ResolveBadgeIcon(beatmap), Is.EqualTo(FontAwesome.Solid.Star));
        }

        [Test]
        public void CardBadgeRating_prefers_persisted_ssr_for_mania()
        {
            var beatmap = createManiaBeatmap(starRating: 3.1, SunnySR: 5.8);

            Assert.That(EzQuickRotationCardDifficultyDisplay.ResolveBadgeRating(beatmap), Is.EqualTo(5.8));
        }

        [Test]
        public void CardBadgeRating_falls_back_to_official_star_when_ssr_missing()
        {
            var beatmap = createManiaBeatmap(starRating: 3.1, SunnySR: -1);

            Assert.That(EzQuickRotationCardDifficultyDisplay.ResolveBadgeRating(beatmap), Is.EqualTo(3.1));
        }

        [Test]
        public void ShouldShowSunnySRDisplay_true_for_mania()
        {
            var beatmap = createManiaBeatmap();

            Assert.That(EzDualDifficultyDisplay.ShouldShowSunnySRDisplay(beatmap), Is.True);
        }

        [Test]
        public void ShouldShowSunnySRDisplay_true_for_osu_because_its_system_has_a_skill_vector()
        {
            // The pill is no longer gated on an analysis provider: osu reads out under PP+, which has a chart vector.
            var beatmap = new BeatmapInfo { Ruleset = new OsuRuleset().RulesetInfo };

            Assert.That(EzDualDifficultyDisplay.ShouldShowSunnySRDisplay(beatmap), Is.True);
        }

        private static BeatmapInfo createManiaBeatmap(double starRating = 0, double SunnySR = 4.2)
        {
            var beatmap = new BeatmapInfo
            {
                Ruleset = new ManiaRuleset().RulesetInfo,
                StarRating = starRating,
                EzRatingData =
                {
                    SunnySR = SunnySR,
                },
            };

            return beatmap;
        }
    }
}
