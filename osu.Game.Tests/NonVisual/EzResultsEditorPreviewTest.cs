// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsEditorPreviewTest
    {
        private static readonly Type[] results_components =
        [
            typeof(EzResultsScorePanelList),
            typeof(EzResultsV2MoreStatisticsView),
            typeof(EzResultsOffsetGraph),
            typeof(EzResultsScoreComparison),
            typeof(EzResultsRankHud),
            typeof(EzResultsJudgementDistribution),
            typeof(EzResultsTimingDistribution),
            typeof(EzResultsTimingStatistics),
            typeof(EzResultsHitResultCount),
            typeof(EzResultsColumnTimingGraphs),
            typeof(EzResultsAccuracyHeatmap),
            typeof(EzResultsPerformanceBreakdown),
            typeof(EzResultsHealthGraph),
            typeof(EzResultsSimpleStatistics),
        ];

        [Test]
        public void TestWhitelistedResultsComponentsHaveNonZeroDefaultBounds()
        {
            foreach (var type in results_components)
            {
                Assert.That(EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, type), Is.True, type.Name);
                Assert.That(typeof(ISerialisableDrawable).IsAssignableFrom(type), Is.True, type.Name);

                var component = (Drawable)Activator.CreateInstance(type)!;

                Assert.That(component.Width, Is.GreaterThan(0), type.Name);
                Assert.That(component.Height, Is.GreaterThan(0), type.Name);
            }
        }

        [Test]
        public void TestSyntheticPreviewScoreHasOffsetHitEventsAndHealthGraph()
        {
            assertPreviewScore(EzResultsEditorPreviewScore.CreateSynthetic(new OsuRuleset().RulesetInfo, new BeatmapInfo()));
            assertPreviewScore(EzResultsEditorPreviewScore.CreateSynthetic(new ManiaRuleset().RulesetInfo, new BeatmapInfo()));
        }

        [Test]
        public void TestEmptyWorkingBeatmapFallsBackToSyntheticPreviewScore()
        {
            var working = new FlatWorkingBeatmap(new Beatmap());
            var score = EzResultsEditorPreviewScore.Create(working, new OsuRuleset().RulesetInfo, Array.Empty<Mod>());

            assertPreviewScore(score);
        }

        [Test]
        public void TestPreviewBindingTogglesAndRestoresLayoutEditorPreview()
        {
            var score = TestResources.CreateTestScoreInfo();
            var screen = new EzSoloResultsScreenV2(score);
            var binding = new EzResultsEditorPreviewBinding();

            Assert.That(screen.IsLayoutEditorPreview, Is.False);

            binding.Bind(screen);
            Assert.That(screen.IsLayoutEditorPreview, Is.True);

            binding.Bind(screen);
            Assert.That(screen.IsLayoutEditorPreview, Is.True);

            binding.Release();
            Assert.That(screen.IsLayoutEditorPreview, Is.False);

            screen.IsLayoutEditorPreview = true;
            binding.Bind(screen);
            binding.Bind(null);
            Assert.That(screen.IsLayoutEditorPreview, Is.True);
        }

        [Test]
        public void TestPreviewStateNotifiesWhenLayoutEditorPreviewChanges()
        {
            var preview = new EzResultsV2PreviewState();
            int changes = 0;
            preview.Changed += () => changes++;

            preview.IsLayoutEditorPreview = true;
            preview.IsLayoutEditorPreview = true;
            preview.IsLayoutEditorPreview = false;

            Assert.That(changes, Is.EqualTo(2));
        }

        [Test]
        public void TestSyntheticBeatmapLeavesCallerBeatmapInfoUntouched()
        {
            var missing = new BeatmapInfo();
            missing.Difficulty = null!;
            missing.Metadata = null!;
            var missingRuleset = missing.Ruleset;

            var detached = EzResultsEditorPreviewScore.CreateSyntheticBeatmap(missing);

            Assert.That(missing.Difficulty, Is.Null);
            Assert.That(missing.Metadata, Is.Null);
            Assert.That(missing.Ruleset, Is.SameAs(missingRuleset));
            Assert.That(detached.BeatmapInfo.Ruleset, Is.Not.SameAs(missingRuleset));
            Assert.That(detached.BeatmapInfo.Ruleset.Equals(missingRuleset), Is.True);
            Assert.That(detached.BeatmapInfo, Is.Not.SameAs(missing));
            Assert.That(detached.HitObjects, Is.Not.Empty);
            Assert.That(detached.BeatmapInfo.Difficulty, Is.Not.Null);
            Assert.That(detached.BeatmapInfo.Metadata, Is.Not.Null);

            var difficulty = new BeatmapDifficulty { CircleSize = 6.5f };
            var metadata = new BeatmapMetadata { Title = "original" };
            var populated = new BeatmapInfo
            {
                Difficulty = difficulty,
                Metadata = metadata,
            };

            var copy = EzResultsEditorPreviewScore.CreateSyntheticBeatmap(populated);

            Assert.That(populated.Difficulty, Is.SameAs(difficulty));
            Assert.That(populated.Metadata, Is.SameAs(metadata));
            Assert.That(populated.Difficulty.CircleSize, Is.EqualTo(6.5f));
            Assert.That(populated.Metadata.Title, Is.EqualTo("original"));
            Assert.That(copy.BeatmapInfo, Is.Not.SameAs(populated));
            Assert.That(copy.BeatmapInfo.Difficulty, Is.Not.SameAs(difficulty));
            Assert.That(copy.BeatmapInfo.Metadata, Is.Not.SameAs(metadata));
            Assert.That(copy.Difficulty.CircleSize, Is.EqualTo(6.5f));

            var score = EzResultsEditorPreviewScore.Create(new EmptyPlayableWorkingBeatmap(missing), new OsuRuleset().RulesetInfo, Array.Empty<Mod>());

            Assert.That(missing.Difficulty, Is.Null);
            Assert.That(missing.Metadata, Is.Null);
            Assert.That(missing.Ruleset, Is.SameAs(missingRuleset));
            assertPreviewScore(score);

            var maniaRuleset = new ManiaRuleset().RulesetInfo;
            var maniaSource = new BeatmapInfo
            {
                Ruleset = maniaRuleset,
                Difficulty = new BeatmapDifficulty(),
                Metadata = new BeatmapMetadata { Title = "mania chart" },
                Hash = "mania-hash",
                Length = 12345,
                BPM = 180,
            };

            var maniaBeatmap = EzResultsEditorPreviewScore.CreateSyntheticBeatmap(maniaSource);

            Assert.That(maniaSource.Ruleset, Is.SameAs(maniaRuleset));
            Assert.That(maniaSource.Hash, Is.EqualTo("mania-hash"));
            Assert.That(maniaSource.Length, Is.EqualTo(12345));
            Assert.That(maniaSource.BPM, Is.EqualTo(180));
            Assert.That(maniaBeatmap.BeatmapInfo.Ruleset, Is.Not.SameAs(maniaRuleset));
            Assert.That(maniaBeatmap.BeatmapInfo.Ruleset.Equals(maniaRuleset), Is.True);
            Assert.That(maniaBeatmap.BeatmapInfo.Ruleset.ShortName, Is.EqualTo("mania"));
            Assert.That(maniaBeatmap.BeatmapInfo.Ruleset.InstantiationInfo, Is.EqualTo(maniaRuleset.InstantiationInfo));
            Assert.That(maniaBeatmap.BeatmapInfo.Hash, Is.EqualTo("mania-hash"));
            Assert.That(maniaBeatmap.BeatmapInfo.Length, Is.EqualTo(12345));
            Assert.That(maniaBeatmap.BeatmapInfo.BPM, Is.EqualTo(180));
        }

        [Test]
        public void TestEditorPreviewKeepsContentWhenSnapshotIsEmpty()
        {
            EzSkinEditorActiveState.SetActive(true);

            try
            {
                var score = new ScoreInfo(new BeatmapInfo(), new OsuRuleset().RulesetInfo);
                Type[] previewComponents =
                [
                    typeof(EzResultsSimpleStatistics),
                    typeof(EzResultsOffsetGraph),
                    typeof(EzResultsTimingStatistics),
                    typeof(EzResultsHealthGraph),
                    typeof(EzResultsHitResultCount),
                    typeof(EzResultsJudgementDistribution),
                    typeof(EzResultsTimingDistribution),
                    typeof(EzResultsAccuracyHeatmap),
                    typeof(EzResultsPerformanceBreakdown),
                    typeof(EzResultsColumnTimingGraphs),
                ];

                foreach (var type in previewComponents)
                {
                    var component = (EzResultsAnalysisComponent)Activator.CreateInstance(type)!;
                    invoke(component, "ShowPreviewFallback");
                    Assert.That(hasContent(component), Is.True, type.Name);

                    invoke(component, "ApplySnapshot", new EzResultsScoreSnapshot(
                        score,
                        null,
                        Array.Empty<HitEvent>(),
                        Array.Empty<HealthValue>(),
                        Array.Empty<StatisticItem>()), 0);

                    Assert.That(hasContent(component), Is.True, type.Name);
                }

                var simple = new EzResultsSimpleStatistics();
                invoke(simple, "ShowPreviewFallback");
                invoke(simple, "ApplySnapshot", new EzResultsScoreSnapshot(
                    score,
                    null,
                    Array.Empty<HitEvent>(),
                    Array.Empty<HealthValue>(),
                    Array.Empty<StatisticItem>()), 0);

                Assert.That(simple.ChildrenOfType<SimpleStatisticTable>().Any(), Is.True);
            }
            finally
            {
                EzSkinEditorActiveState.SetActive(false);
            }
        }

        [Test]
        public void TestSimpleStatisticsClearsEmptySnapshotOutsidePreview()
        {
            Assert.That(EzSkinEditorActiveState.Active, Is.False);

            var simple = new EzResultsSimpleStatistics();
            var score = new ScoreInfo(new BeatmapInfo(), new OsuRuleset().RulesetInfo);
            invoke(simple, "ShowPreviewFallback");
            invoke(simple, "ApplySnapshot", new EzResultsScoreSnapshot(
                score,
                null,
                Array.Empty<HitEvent>(),
                Array.Empty<HealthValue>(),
                Array.Empty<StatisticItem>()), 0);

            Assert.That(simple.ChildrenOfType<SimpleStatisticTable>().Any(), Is.False);
        }

        private static bool hasContent(Drawable component)
            => component.ChildrenOfType<Drawable>().Any(child => !ReferenceEquals(child, component));

        private static void invoke(object target, string name, params object?[] args)
        {
            var types = args.Select(arg => arg?.GetType() ?? typeof(object)).ToArray();

            for (Type? type = target.GetType(); type != null; type = type.BaseType)
            {
                var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, types, null);

                if (method == null)
                    continue;

                method.Invoke(target, args);
                return;
            }

            throw new MissingMethodException(target.GetType().FullName, name);
        }

        private sealed class EmptyPlayableWorkingBeatmap : WorkingBeatmap
        {
            public EmptyPlayableWorkingBeatmap(BeatmapInfo beatmapInfo)
                : base(beatmapInfo, null)
            {
            }

            public override IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods, CancellationToken cancellationToken)
                => new Beatmap();

            protected override IBeatmap GetBeatmap() => new Beatmap();

            public override Texture GetBackground() => null!;

            public override Stream GetStream(string storagePath) => null!;

            protected override Track GetBeatmapTrack() => null!;

            protected internal override ISkin GetSkin() => null!;
        }

        private static void assertPreviewScore(ScoreInfo score)
        {
            Assert.That(score.HitEvents, Is.Not.Empty);
            Assert.That(score.HitEvents.Any(hitEvent => hitEvent.TimeOffset != 0), Is.True);
            Assert.That(score.HitEvents.All(hitEvent => Math.Abs(hitEvent.TimeOffset) <= 20), Is.True);
            Assert.That(score.HitEvents.Select(hitEvent => hitEvent.TimeOffset).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(score.HitEvents.Any(hitEvent => hitEvent.Result != hitEvent.HitObject.Judgement.MaxResult), Is.True);
            Assert.That(score.HitEvents.CalculateUnstableRate()?.Result, Is.GreaterThan(0));
            Assert.That(score.HealthGraph, Is.Not.Empty);
            Assert.That(score.HealthGraph.Select(point => point.Health).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(score.Statistics.Count, Is.GreaterThan(0));
            Assert.That(score.MaximumStatistics.Count, Is.GreaterThan(0));
            Assert.That(score.Rank, Is.Not.EqualTo(default(ScoreRank)));
        }
    }
}
