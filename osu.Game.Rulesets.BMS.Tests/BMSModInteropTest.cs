// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Localisation;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Mods;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSModInteropTest
    {
        [Test]
        public void TestBmsModCompatibilityMatrix()
        {
            var ruleset = new BMSRuleset();

            Assert.That(modTypesFor(ruleset, ModType.DifficultyReduction), Is.EquivalentTo(new[]
            {
                typeof(BMSModEasy),
                typeof(BMSModNoFail),
                typeof(ManiaModHalfTime),
            }));

            Assert.That(modTypesFor(ruleset, ModType.DifficultyIncrease), Is.EquivalentTo(new[]
            {
                typeof(BMSModHardRock),
                typeof(BMSModSuddenDeath),
                typeof(ManiaModPerfect),
                typeof(ManiaModDoubleTime),
                typeof(ManiaModNightcore),
                typeof(ManiaModHidden),
                typeof(ManiaModFadeIn),
                typeof(ManiaModFlashlight),
            }));

            Assert.That(modTypesFor(ruleset, ModType.Automation), Is.EquivalentTo(new[] { typeof(BMSModAutoplay) }));
            Assert.That(modTypesFor(ruleset, ModType.Conversion), Is.EquivalentTo(new[]
            {
                typeof(BMSModRandom),
                typeof(BMSModMirror),
                typeof(BMSModScratchLaneRight),
            }));

            Assert.That(ModUtils.CheckModsBelongToRuleset(ruleset, Enum.GetValues<ModType>().SelectMany(ruleset.GetModsFor)), Is.True);
        }

        [Test]
        public void TestApplicableToBeatmapHookRunsAfterConversionHooks()
        {
            var source = createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0 },
                new BMSNote { StartTime = 2000, Column = 3 });
            var hooks = new List<string>();

            ManiaBeatmap playable = ManiaConvertedWorkingBeatmap.CreatePlayableFromSource(source, new BMSRuleset().RulesetInfo,
                new Mod[] { new TestAfterConversionMod(hooks), new TestAfterBeatmapMod(hooks) }, CancellationToken.None);

            Assert.That(hooks, Is.EqualTo(new[] { "after-conversion", "after-beatmap" }));
            Assert.That(columnsOf(playable), Is.EqualTo(new[] { 0, 3 }));
        }

        [Test]
        public void TestManiaBeatmapHookCanModifyConvertedBmsHost()
        {
            var source = createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0 },
                new BMSNote { StartTime = 2000, Column = 3 });

            ManiaBeatmap playable = ManiaConvertedWorkingBeatmap.CreatePlayableFromSource(source, new BMSRuleset().RulesetInfo,
                new Mod[] { new ManiaModMirror() }, CancellationToken.None);

            Assert.That(columnsOf(playable), Is.EqualTo(new[] { 3, 0 }));
        }

        [Test]
        public void TestBeatmapHookKeepsRemovedNoteSampleAtOriginalTime()
        {
            var source = createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0, Samples = { new HitSampleInfo("key-removed") } },
                new BMSNote { StartTime = 2000, Column = 1, Samples = { new HitSampleInfo("key-kept") } });

            ManiaBeatmap playable = ManiaConvertedWorkingBeatmap.CreatePlayableFromSource(source, new BMSRuleset().RulesetInfo,
                new Mod[] { new TestRemoveFirstNoteMod() }, CancellationToken.None);
            var detachedSample = ((IDetachedSampleHost)playable).DetachedSamples.Single();

            Assert.That(detachedSample.Time, Is.EqualTo(1000));
            Assert.That(detachedSample.Sample, Is.EqualTo(new HitSampleInfo("key-removed")));
        }

        [Test]
        public void TestBmsMirrorHasMatchingNativeAndConvertedHostBehavior()
        {
            IBeatmap native = convertNative(createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0, IsScratch = true },
                new BMSNote { StartTime = 2000, Column = 1 },
                new BMSNote { StartTime = 3000, Column = 2 },
                new BMSNote { StartTime = 4000, Column = 3 }));
            var mirror = new BMSModMirror();
            mirror.ApplyToBeatmap(native);

            BMSBeatmap convertedSource = createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0, IsScratch = true },
                new BMSNote { StartTime = 2000, Column = 1 },
                new BMSNote { StartTime = 3000, Column = 2 },
                new BMSNote { StartTime = 4000, Column = 3 });
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.CreatePlayableFromSource(convertedSource, new BMSRuleset().RulesetInfo,
                new Mod[] { new BMSModMirror() }, CancellationToken.None);

            Assert.That(native.HitObjects.Cast<BMSHitObject>().Select(h => h.Column), Is.EqualTo(new[] { 0, 3, 2, 1 }));
            Assert.That(columnsOf(converted), Is.EqualTo(new[] { 0, 3, 2, 1 }));
        }

        [Test]
        public void TestBmsRandomHasMatchingNativeAndConvertedHostBehavior()
        {
            IBeatmap native = convertNative(createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0, IsScratch = true },
                new BMSNote { StartTime = 2000, Column = 1 },
                new BMSNote { StartTime = 3000, Column = 2 },
                new BMSNote { StartTime = 4000, Column = 3 }));
            var nativeRandom = new BMSModRandom { Seed = { Value = 12345 } };
            nativeRandom.ApplyToBeatmap(native);

            BMSBeatmap convertedSource = createSourceBeatmap(4,
                new BMSNote { StartTime = 1000, Column = 0, IsScratch = true },
                new BMSNote { StartTime = 2000, Column = 1 },
                new BMSNote { StartTime = 3000, Column = 2 },
                new BMSNote { StartTime = 4000, Column = 3 });
            var convertedRandom = new BMSModRandom { Seed = { Value = 12345 } };
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.CreatePlayableFromSource(convertedSource, new BMSRuleset().RulesetInfo,
                new Mod[] { convertedRandom }, CancellationToken.None);

            int[] nativeColumns = native.HitObjects.Cast<BMSHitObject>().Select(h => h.Column).ToArray();
            int[] convertedColumns = columnsOf(converted);

            Assert.That(nativeColumns[0], Is.Zero, "the scratch lane must not move");
            Assert.That(convertedColumns, Is.EqualTo(nativeColumns));
        }

        [Test]
        public void TestScratchLaneRightSupportsNativeAndConvertedManiaHosts()
        {
            IBeatmap native = convertNative(createScratchBeatmap());
            new BMSModScratchLaneRight().ApplyToBeatmap(native);

            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.CreatePlayableFromSource(createScratchBeatmap(), new BMSRuleset().RulesetInfo,
                new Mod[] { new BMSModScratchLaneRight() }, CancellationToken.None);

            Assert.That(native.HitObjects.Cast<BMSHitObject>().Select(h => h.Column), Is.EqualTo(new[] { 7, 0, 7 }));
            Assert.That(columnsOf(converted), Is.EqualTo(new[] { 7, 0, 7 }));
        }

        private static Type[] modTypesFor(Ruleset ruleset, ModType type) => ruleset.GetModsFor(type).Select(mod => mod.GetType()).ToArray();

        private static int[] columnsOf(IBeatmap beatmap) => beatmap.HitObjects.OfType<ManiaHitObject>().Select(hitObject => hitObject.Column).ToArray();

        private static BMSBeatmap createScratchBeatmap() => createSourceBeatmap(8,
            new BMSNote { StartTime = 1000, Column = 0, IsScratch = true },
            new BMSNote { StartTime = 2000, Column = 1 },
            new BMSHoldNote { StartTime = 3000, Duration = 500, Column = 0, IsScratch = true });

        private static BMSBeatmap createSourceBeatmap(int totalColumns, params BMSHitObject[] hitObjects)
        {
            var beatmap = new BMSBeatmap { TotalColumns = totalColumns };
            beatmap.Difficulty.CircleSize = totalColumns;

            foreach (var hitObject in hitObjects)
                beatmap.HitObjects.Add(hitObject);

            return beatmap;
        }

        private static IBeatmap convertNative(BMSBeatmap source) => new BMSBeatmapConverter(source, new BMSRuleset()).Convert();

        private class TestAfterConversionMod : Mod, IApplicableAfterBeatmapConversion
        {
            private readonly List<string> hooks;

            public TestAfterConversionMod(List<string> hooks) => this.hooks = hooks;

            public override string Name => "Test after conversion";
            public override string Acronym => "TAC";
            public override LocalisableString Description => "Test conversion hook.";

            public void ApplyToBeatmap(IBeatmap beatmap) => hooks.Add("after-conversion");
        }

        private class TestAfterBeatmapMod : Mod, IApplicableToBeatmap
        {
            private readonly List<string> hooks;

            public TestAfterBeatmapMod(List<string> hooks) => this.hooks = hooks;

            public override string Name => "Test after beatmap";
            public override string Acronym => "TAB";
            public override LocalisableString Description => "Test final beatmap hook.";

            public void ApplyToBeatmap(IBeatmap beatmap) => hooks.Add("after-beatmap");
        }

        private class TestRemoveFirstNoteMod : Mod, IApplicableToBeatmap
        {
            public override string Name => "Test remove first note";
            public override string Acronym => "TRFN";
            public override LocalisableString Description => "Test detached sample capture for the final beatmap hook.";

            public void ApplyToBeatmap(IBeatmap beatmap) => ((ManiaBeatmap)beatmap).HitObjects.RemoveAt(0);
        }
    }
}
