// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Screens;
using osu.Framework.Allocation;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select;
using osu.Game.Tests.Beatmaps.IO;

namespace osu.Game.Tests.Visual.Navigation
{
    /// <summary>
    /// The Ez skin editor detaches song select's beatmap background. Closing the editor only restores
    /// the background of whichever screen is current then, so closing it on a results screen above song
    /// select used to leave song select showing the menu background after returning from results.
    /// </summary>
    public partial class TestSceneEzSkinEditorSongSelectBackground : OsuGameTestScene
    {
        private EzSkinEditorOverlay ezSkinEditor => Game.ChildrenOfType<EzSkinEditorOverlay>().Single();

        private BackgroundScreen? currentBackground => Game.ChildrenOfType<BackgroundScreenStack>().Single().CurrentScreen as BackgroundScreen;

        private SoloSongSelect songSelect = null!;

        private Ez2ConfigManager ezConfig => Game.Dependencies.Get<Ez2ConfigManager>();

        public override void TearDownSteps()
        {
            AddStep("reset editor state", () =>
            {
                var overlay = Game.ChildrenOfType<EzSkinEditorOverlay>().FirstOrDefault();
                if (overlay?.State.Value.ToString() == "Visible")
                    overlay.Hide();
                EzSkinEditorActiveState.SetActive(false);
                Game.Dependencies.Get<Ez2ConfigManager>().SetValue(Ez2Setting.SongSelectUseEzBackground, false);
            });
            base.TearDownSteps();
        }

        [Test]
        public void TestSongSelectBackgroundRestoredAfterClosingEditorOnResults()
        {
            prepareSongSelect();

            AddStep("push results above song select", () => songSelect.Push(EzResultsScreenFactory.Create(createScore(), useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV2)));
            AddUntilStep("results current", () => Game.ScreenStack.CurrentScreen is IResultsScreenV2);
            AddUntilStep("results shows beatmap background", () => currentBackground is BackgroundScreenBeatmap);

            openEditor();
            AddUntilStep("editor shows menu background", () => currentBackground is BackgroundScreenDefault);

            closeEditor();
            AddUntilStep("results remains current", () => Game.ScreenStack.CurrentScreen is IResultsScreenV2);

            AddStep("exit results", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("song select resumed", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddUntilStep("song select shows beatmap background", () => currentBackground is BackgroundScreenBeatmap);
        }

        [Test]
        public void TestSongSelectBackgroundRestoredAfterClosingEditorOnSongSelect()
        {
            prepareSongSelect();

            openEditor();
            AddUntilStep("editor shows menu background", () => currentBackground is BackgroundScreenDefault);

            closeEditor();
            AddUntilStep("song select remains current", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddUntilStep("song select shows beatmap background", () => currentBackground is BackgroundScreenBeatmap);
        }

        [Test]
        public void TestSongSelectKeepsSettingsChosenDefaultBackgroundOnResume()
        {
            AddStep("use Ez background for song select", () => ezConfig.SetValue(Ez2Setting.SongSelectUseEzBackground, true));
            prepareSongSelect(expectBeatmapBackground: false);

            AddStep("push results above song select", () => songSelect.Push(EzResultsScreenFactory.Create(createScore(), useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV2)));
            AddUntilStep("results current", () => Game.ScreenStack.CurrentScreen is IResultsScreenV2);

            AddStep("exit results", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("song select resumed", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddWaitStep("wait for background to settle", 5);
            AddAssert("song select still shows default background", () => currentBackground is BackgroundScreenDefault);
        }

        [Test]
        public void TestSongSelectKeepsSettingsChosenDefaultBackgroundAfterEditorClosedOnResults()
        {
            AddStep("use Ez background for song select", () => ezConfig.SetValue(Ez2Setting.SongSelectUseEzBackground, true));
            prepareSongSelect(expectBeatmapBackground: false);

            AddStep("push results above song select", () => songSelect.Push(EzResultsScreenFactory.Create(createScore(), useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV2)));
            AddUntilStep("results current", () => Game.ScreenStack.CurrentScreen is IResultsScreenV2);

            openEditor();
            closeEditor();
            AddUntilStep("results remains current", () => Game.ScreenStack.CurrentScreen is IResultsScreenV2);

            AddStep("exit results", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("song select resumed", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddWaitStep("wait for background to settle", 5);
            AddAssert("song select still shows default background", () => currentBackground is BackgroundScreenDefault);
        }

        private ScoreInfo createScore() => new ScoreInfo(Game.Beatmap.Value.BeatmapInfo, Game.Ruleset.Value)
        {
            TotalScore = 900000,
            Accuracy = 0.95,
            MaxCombo = 100,
            Rank = ScoreRank.A,
        };

        private void prepareSongSelect(bool expectBeatmapBackground = true)
        {
            AddStep("import beatmap", () => BeatmapImportHelper.LoadQuickOszIntoOsu(Game).WaitSafely());
            AddUntilStep("beatmap selected", () => !Game.Beatmap.IsDefault);
            PushAndConfirm(() => songSelect = new SoloSongSelect());

            if (expectBeatmapBackground)
                AddUntilStep("song select shows beatmap background", () => currentBackground is BackgroundScreenBeatmap);
            else
                AddUntilStep("song select shows default background", () => currentBackground is BackgroundScreenDefault);
        }

        private void openEditor()
        {
            AddUntilStep("Ez editor overlay available", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Any());
            AddStep("open Ez editor", () => ezSkinEditor.Toggle());
            AddUntilStep("editor workspace ready", () => ezSkinEditor.Workspace?.IsLoaded == true);
        }

        private void closeEditor()
        {
            AddStep("close Ez editor", () => ezSkinEditor.Toggle());
            AddUntilStep("Ez editor closed", () => !EzSkinEditorActiveState.Active);
        }
    }
}
