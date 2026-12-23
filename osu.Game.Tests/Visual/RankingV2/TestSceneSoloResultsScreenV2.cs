// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Legacy;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using Realms;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneSoloResultsScreenV2 : ScreenTestScene
    {
        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        private int onlineScoreID = 1;
        private ScreenFooterContent? leasedFooterContent;
        private ResultsFooterPreviewHost previewHost = null!;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            realm.Run(r =>
            {
                var beatmapInfo = r.All<BeatmapInfo>()
                                   .Filter($"{nameof(BeatmapInfo.Ruleset)}.{nameof(RulesetInfo.OnlineID)} = $0 AND {nameof(BeatmapInfo.StatusInt)} = 1", 0)
                                   .FirstOrDefault();

                if (beatmapInfo != null)
                    Beatmap.Value = beatmaps.GetWorkingBeatmap(beatmapInfo);
            });
        }

        [Test]
        public void TestBasic()
        {
            AddStep("create screen", () =>
            {
                SoloResultsScreenV2 soloResults;
                SkinEditorOverlay skinEditor;

                skins.CurrentSkinInfo.SetDefault();

                LoadScreen(soloResults = new SoloResultsScreenV2(createTestScore())
                {
                    CanRetry = true,
                    AllowWatchingReplay = true,
                    IsLocalPlay = true,
                });
                // dodgy as hell but it's annoying to set this up otherwise.
                // TL;DR: the intention is to add the skin editor *outside* of the scaling container
                // but tricks like `base.Content.Add()` don't work here because that is *inside* the scaling container already
                // which makes the skin editor look broken
                ((Container)ScalingContainer.Parent!).Add(skinEditor = new SkinEditorOverlay(ScalingContainer));
                skinEditor.SetTarget(soloResults);

                soloResults.StartAnimating();
            });
        }

        [Test]
        public void TestStates()
        {
            SoloResultsScreenV2 soloResults = null!;
            SkinEditorOverlay skinEditor = null!;

            AddStep("create screen", () =>
            {
                var score = createTestScore();
                LoadScreen(soloResults = new SoloResultsScreenV2(score)
                {
                    CanRetry = true,
                    AllowWatchingReplay = true,
                    IsLocalPlay = true,
                });
                // dodgy as hell but it's annoying to set this up otherwise.
                // TL;DR: the intention is to add the skin editor *outside* of the scaling container
                // but tricks like `base.Content.Add()` don't work here because that is *inside* the scaling container already
                // which makes the skin editor look broken
                ((Container)ScalingContainer.Parent!).Add(skinEditor = new SkinEditorOverlay(ScalingContainer));
                skinEditor.SetTarget(soloResults);
            });
            AddStep("set argon skin", () => skins.CurrentSkinInfo.SetDefault());
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("set retro skin", () => skins.CurrentSkinInfo.Value = skins.RetroSkin.SkinInfo);
            AddStep("start animating", () => soloResults.StartAnimating());
            AddStep("finish animating", () => soloResults.FinishAnimating());
            AddToggleStep("toggle skin editor", b => skinEditor.State.Value = b ? Visibility.Visible : Visibility.Hidden);
        }

        [Test]
        public void TestEzV2FooterAndMoreStatisticsPage()
        {
            EzSoloResultsScreenV2 ezResults = null!;

            AddStep("load Ez V2 results", () => LoadScreen(ezResults = new EzSoloResultsScreenV2(createTestScore())));
            AddUntilStep("pinned Argon footer loaded", () => ezResults.ChildrenOfType<ArgonResultsFooter>().Any(footer => footer.IsLoaded));
            AddAssert("footer content leased", () => ezResults.FooterContent.Value != null);
            AddAssert("footer is parented to the screen", () => ezResults.ChildrenOfType<ArgonResultsFooter>().Any(footer => footer.Parent == ezResults));
            AddStep("open more statistics page", () => ((IResultsScreenV2)ezResults).SetExtendedView(ExtendedResultsView.MoreStatistics));
            AddAssert("more statistics selects page two", () =>
                ezResults.SelectedEzPage.Value == 1
                && ((IResultsScreenV2)ezResults).ActiveExtendedView.Value == ExtendedResultsView.MoreStatistics);
            AddStep("return to results overview", () => ((IResultsScreenV2)ezResults).SetExtendedView(null));
            AddAssert("overview is restored", () =>
                ezResults.SelectedEzPage.Value == 0
                && ((IResultsScreenV2)ezResults).ActiveExtendedView.Value == null);
            AddAssert("v1 footer buttons restored", () =>
                !ScreenFooter.ChildrenOfType<ReplayDownloadButton>().Any()
                && !ScreenFooter.ChildrenOfType<ResultsScreenFooterButton>().Any());
            AddUntilStep("watch replay button moved to the right side", () =>
            {
                var watch = ScreenFooter.ChildrenOfType<ShearedButtonWithIcon>()
                                        .FirstOrDefault(button => button.Text == ResultsScreenStrings.WatchReplayFooterButtonText);
                if (watch?.IsLoaded != true || !ScreenFooter.BackButton.IsLoaded)
                    return false;

                var footerQuad = ScreenFooter.ScreenSpaceDrawQuad.AABBFloat;
                var watchQuad = watch.ScreenSpaceDrawQuad.AABBFloat;
                return watchQuad.Centre.X > footerQuad.Centre.X
                       && watchQuad.Right <= footerQuad.Right + 0.5f;
            });
            AddAssert("ez footer buttons stay aligned on screen", () =>
            {
                var left = ScreenFooter.ChildrenOfType<ShearedButtonWithIcon>()
                                       .FirstOrDefault(button => button.Text == ResultsScreenStrings.WatchReplayFooterButtonText);
                if (left?.IsLoaded != true || !ScreenFooter.BackButton.IsLoaded)
                    return false;

                var leftQuad = left.ScreenSpaceDrawQuad.AABBFloat;
                var backQuad = ScreenFooter.BackButton.ScreenSpaceDrawQuad.AABBFloat;
                var viewportQuad = ScalingContainer.ScreenSpaceDrawQuad.AABBFloat;
                const float tolerance = 0.5f;

                var footerQuad = ScreenFooter.ScreenSpaceDrawQuad.AABBFloat;

                return Math.Abs(leftQuad.Top - backQuad.Top) <= tolerance
                       && Math.Abs(leftQuad.Bottom - backQuad.Bottom) <= tolerance
                       && Math.Abs(leftQuad.Height - backQuad.Height) <= tolerance
                       && Math.Abs(leftQuad.Top - footerQuad.Top) <= tolerance
                       && Math.Abs(leftQuad.Bottom - footerQuad.Bottom) <= tolerance
                       && Math.Abs(backQuad.Top - footerQuad.Top) <= tolerance
                       && Math.Abs(backQuad.Bottom - footerQuad.Bottom) <= tolerance
                       && leftQuad.Bottom <= viewportQuad.Bottom + tolerance
                       && backQuad.Bottom <= viewportQuad.Bottom + tolerance;
            });
            AddAssert("argon results footer matches footer bar height", () =>
            {
                var argonFooter = ezResults.ChildrenOfType<ArgonResultsFooter>().FirstOrDefault(footer => footer.Parent == ezResults);
                return argonFooter?.IsLoaded == true
                       && Precision.AlmostEquals(argonFooter.DrawHeight, ScreenFooter.HEIGHT);
            });
            AddAssert("background dim covers results and footer strip", () =>
            {
                var dim = ezResults.ChildrenOfType<Box>().SingleOrDefault(box => box.Name == "EzResultsV2BackgroundDim");
                return dim != null
                       && dim.Alpha >= 0.4f
                       && dim.DrawHeight + 1f >= ezResults.DrawHeight + ScreenFooter.HEIGHT
                       && dim.ScreenSpaceDrawQuad.AABBFloat.Bottom + 1f >= ScreenFooter.ScreenSpaceDrawQuad.AABBFloat.Bottom;
            });
        }

        [Test]
        public void TestEzV2PlayAgainMovesToRightSide()
        {
            EzSoloResultsScreenV2 ezResults = null!;

            AddStep("load Ez V2 results with retry", () => LoadScreen(ezResults = new EzSoloResultsScreenV2(createTestScore())
            {
                CanRetry = true,
                AllowWatchingReplay = true,
                IsLocalPlay = true,
            }));
            AddUntilStep("watch replay and play again on the right", () =>
            {
                var watch = ScreenFooter.ChildrenOfType<ShearedButtonWithIcon>()
                                        .FirstOrDefault(button => button.Text == ResultsScreenStrings.WatchReplayFooterButtonText);
                var again = ScreenFooter.ChildrenOfType<ShearedButtonWithIcon>()
                                        .FirstOrDefault(button => button.Text == ResultsScreenStrings.PlayAgainFooterButtonText);
                if (watch?.IsLoaded != true || again?.IsLoaded != true)
                    return false;

                var footerQuad = ScreenFooter.ScreenSpaceDrawQuad.AABBFloat;
                var watchQuad = watch.ScreenSpaceDrawQuad.AABBFloat;
                var againQuad = again.ScreenSpaceDrawQuad.AABBFloat;
                return watchQuad.Centre.X > footerQuad.Centre.X
                       && againQuad.Centre.X > watchQuad.Centre.X
                       && againQuad.Right <= footerQuad.Right + 0.5f;
            });
            AddAssert("no left retry button remains", () => !ScreenFooter.ChildrenOfType<RetryButton>().Any());
        }

        [Test]
        public void TestEzV2SkinEditorKeepsFooterVisible()
        {
            EzSoloResultsScreenV2 ezResults = null!;
            SkinEditorOverlay skinEditor = null!;

            AddStep("load Ez V2 results", () =>
            {
                skins.CurrentSkinInfo.SetDefault();
                LoadScreen(ezResults = new EzSoloResultsScreenV2(createTestScore())
                {
                    CanRetry = true,
                    AllowWatchingReplay = true,
                    IsLocalPlay = true,
                });
                ((Container)ScalingContainer.Parent!).Add(skinEditor = new SkinEditorOverlay(ScalingContainer));
                skinEditor.SetTarget(ezResults);
            });
            AddUntilStep("footer leased", () => ezResults.FooterContent.Disabled && ScreenFooter.State.Value == Visibility.Visible);
            AddStep("open skin editor", () => skinEditor.State.Value = Visibility.Visible);
            AddUntilStep("footer stays visible in editor", () => ezResults.FooterContent.Disabled && ScreenFooter.State.Value == Visibility.Visible);
            AddUntilStep("editor ready for preview footer", () => skinEditor.ToolboxSkinEditor?.IsLoaded == true);
            AddStep("load toolbox-style preview footer", () =>
            {
                leasedFooterContent = ezResults.FooterContent.Value;
                previewHost = new ResultsFooterPreviewHost(ezResults, skinEditor.ToolboxSkinEditor!);
                ((Container)ScalingContainer.Parent!).Add(previewHost);
            });
            AddUntilStep("preview footer loaded", () => previewHost.Preview.IsLoaded);
            AddAssert("preview footer does not steal live lease", () =>
                ezResults.FooterContent.Disabled
                && ReferenceEquals(ezResults.FooterContent.Value, leasedFooterContent)
                && previewHost.Preview.FindClosestParent<EzSoloResultsScreenV2>() == null
                && ScreenFooter.State.Value == Visibility.Visible);
            AddStep("close skin editor", () => skinEditor.State.Value = Visibility.Hidden);
            AddUntilStep("footer stays visible after exit", () => ezResults.FooterContent.Disabled && ScreenFooter.State.Value == Visibility.Visible);
        }

        [Test]
        public void TestWatchReplayButtonAvailability()
        {
            SoloResultsScreenV2 soloResults = null!;

            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo);
            AddStep("create screen", () =>
            {
                var score = createTestScore();
                LoadScreen(soloResults = new SoloResultsScreenV2(score)
                {
                    CanRetry = true,
                    AllowWatchingReplay = true,
                    IsLocalPlay = true,
                });
            });
            AddUntilStep("legacy watch replay button visible", () => soloResults.ChildrenOfType<LegacyRankingWatchReplayButton>().SingleOrDefault()?.Alpha, () => Is.EqualTo(1));

            AddStep("scroll to more statistics", () => soloResults.SetExtendedView(ExtendedResultsView.MoreStatistics));
            AddUntilStep("watch replay button present and enabled", () => this.ChildrenOfType<ShearedButtonWithIcon>().Any(b => b.Text == ResultsScreenStrings.WatchReplayFooterButtonText && b.Enabled.Value));
            AddUntilStep("watch replay aligns with footer buttons on screen", () =>
            {
                var button = this.ChildrenOfType<ShearedButtonWithIcon>().SingleOrDefault(b => b.Text == ResultsScreenStrings.WatchReplayFooterButtonText);
                if (button?.IsLoaded != true || !ScreenFooter.BackButton.IsLoaded)
                    return false;

                var watchQuad = button.ScreenSpaceDrawQuad.AABBFloat;
                var backQuad = ScreenFooter.BackButton.ScreenSpaceDrawQuad.AABBFloat;
                var viewportQuad = ScalingContainer.ScreenSpaceDrawQuad.AABBFloat;
                const float tolerance = 0.5f;

                var footerQuad = ScreenFooter.ScreenSpaceDrawQuad.AABBFloat;

                return Precision.AlmostEquals(button.DrawHeight, ScreenFooter.HEIGHT)
                       && button.Shear == OsuGame.SHEAR
                       && Math.Abs(watchQuad.Top - backQuad.Top) <= tolerance
                       && Math.Abs(watchQuad.Bottom - backQuad.Bottom) <= tolerance
                       && Math.Abs(watchQuad.Height - backQuad.Height) <= tolerance
                       && Math.Abs(watchQuad.Top - footerQuad.Top) <= tolerance
                       && Math.Abs(watchQuad.Bottom - footerQuad.Bottom) <= tolerance
                       && watchQuad.Top + tolerance >= viewportQuad.Top
                       && watchQuad.Bottom <= viewportQuad.Bottom + tolerance
                       && backQuad.Bottom <= viewportQuad.Bottom + tolerance;
            });

            AddStep("scroll back up", () => soloResults.SetExtendedView(null));
            AddAssert("legacy watch replay button visible", () => soloResults.ChildrenOfType<LegacyRankingWatchReplayButton>().Single().Alpha, () => Is.EqualTo(1));
        }

        private IScoreInfo createTestScore()
        {
            var rulesetInfo = rulesets.GetRuleset(RNG.Next(0, 4));
            var rulesetInstance = rulesetInfo!.CreateInstance();
            var score = TestResources.CreateTestScoreInfo(rulesetInfo);

            score.OnlineID = onlineScoreID++;
            score.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();
            score.Accuracy = RNG.NextDouble(0.7, 1);
            score.Rank = rulesetInstance.CreateScoreProcessor().RankFromScore(score.Accuracy, score.Statistics);
            score.PP = 138.4234;

            score.Statistics[HitResult.Miss] = RNG.NextBool() ? 2 : 0;
            score.TotalScore = RNG.Next(0, 1_200_001);

            score.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            score.MaxCombo = RNG.NextBool() ? score.GetMaximumAchievableCombo() : 999;

            score.HasOnlineReplay = true;

            for (int i = 0; i < 500; ++i)
                score.HealthGraph.Add(new HealthValue(1500 * i, RNG.NextDouble()));

            return score;
        }

        private partial class ResultsFooterPreviewHost : Container
        {
            public ArgonResultsFooter Preview { get; } = new ArgonResultsFooter();

            private readonly EzSoloResultsScreenV2 donor;
            private readonly SkinEditor editor;

            public ResultsFooterPreviewHost(EzSoloResultsScreenV2 donor, SkinEditor editor)
            {
                this.donor = donor;
                this.editor = editor;
                AutoSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                LoadComponent(Preview);
                Child = Preview;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var dependencies = new DependencyContainer(donor.Dependencies);
                dependencies.CacheAs(editor);
                return dependencies;
            }
        }
    }
}
