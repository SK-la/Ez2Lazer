// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.WarmUp;
using osu.Game.Rulesets.BMS;
using osu.Game.Rulesets.Mania.EzMania.WarmUp;
using osu.Game.Rulesets.Mods;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsGameplayWarmUpSourceTest
    {
        [Test]
        public void TestBmsRulesetIsWarmUpSource()
        {
            Assert.That(new BMSRuleset(), Is.InstanceOf<IEzGameplayWarmUpSource>());
            Assert.That(new BMSNativeRuleset(), Is.InstanceOf<IEzGameplayWarmUpSource>());
        }

        [Test]
        public void TestWarmUpDrawableUsesChartColumnCount()
        {
            var ruleset = new BMSRuleset();
            var beatmapInfo = new BeatmapInfo
            {
                Ruleset = ruleset.RulesetInfo,
                Difficulty = new BeatmapDifficulty { CircleSize = 14 },
            };

            Drawable? drawable = ((IEzGameplayWarmUpSource)ruleset).CreateWarmUpDrawable(new StubSkin(), beatmapInfo, Array.Empty<Mod>());

            Assert.That(drawable, Is.InstanceOf<ManiaGameplayWarmUpDrawable>());
        }

        [Test]
        public void TestNativeRulesetAlsoCreatesWarmUpDrawable()
        {
            var ruleset = new BMSNativeRuleset();
            var beatmapInfo = new BeatmapInfo
            {
                Ruleset = ruleset.RulesetInfo,
                Difficulty = new BeatmapDifficulty { CircleSize = 8 },
            };

            Drawable? drawable = ((IEzGameplayWarmUpSource)ruleset).CreateWarmUpDrawable(new StubSkin(), beatmapInfo, Array.Empty<Mod>());

            Assert.That(drawable, Is.Not.Null);
        }

        private sealed class StubSkin : ISkin
        {
            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;

            public Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;

            public ISample? GetSample(ISampleInfo sampleInfo) => null;

            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
                where TLookup : notnull
                where TValue : notnull
                => null;
        }
    }
}
