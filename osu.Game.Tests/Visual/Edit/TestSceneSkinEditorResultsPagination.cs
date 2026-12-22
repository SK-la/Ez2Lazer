// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select;
using osu.Game.Tests.Beatmaps.IO;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneSkinEditorResultsPagination : OsuGameTestScene
    {
        private SkinEditorOverlay officialEditor => Game.ChildrenOfType<SkinEditorOverlay>().Single();

        private EzSkinEditorOverlay ezEditor => Game.ChildrenOfType<EzSkinEditorOverlay>().Single();

        [Test]
        public void TestOfficialEditorHidesPaginationOnSongSelect()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select current", () => Game.ScreenStack.CurrentScreen is SoloSongSelect { IsLoaded: true });
            AddUntilStep("official editor overlay available", () => Game.ChildrenOfType<SkinEditorOverlay>().Any());
            AddStep("open official editor", () => officialEditor.Show());
            AddUntilStep("official editor visible", () => officialEditor.State.Value == Visibility.Visible);
            AddUntilStep("official editor loaded", () => officialEditor.ToolboxSkinEditor?.IsLoaded == true);
            AddAssert("pagination hidden on song select", () => paginationHidden(officialEditor.ToolboxSkinEditor!));
            AddStep("close official editor", () => officialEditor.Hide());
            AddUntilStep("official editor closed", () => officialEditor.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestOfficialEditorPaginationOnEzResultsV2()
        {
            EzSoloResultsScreenV2 results = null!;

            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select current", () => Game.ScreenStack.CurrentScreen is SoloSongSelect { IsLoaded: true });
            AddStep("push ez results", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
                score.Ruleset = score.BeatmapInfo.Ruleset;
                Game.ScreenStack.Push(results = new EzSoloResultsScreenV2(score));
            });
            AddUntilStep("ez results current", () => results.IsLoaded && Game.ScreenStack.CurrentScreen == results);
            AddUntilStep("ez results have two pages", () => results.SkinEditorPageCount >= 2);
            AddUntilStep("official editor overlay available", () => Game.ChildrenOfType<SkinEditorOverlay>().Any());
            AddStep("open official editor on results", () => officialEditor.Show());
            AddUntilStep("official editor visible on results", () => officialEditor.State.Value == Visibility.Visible);
            AddUntilStep("official editor loaded", () => officialEditor.ToolboxSkinEditor?.IsLoaded == true);
            AddUntilStep("pagination arrows visible", () => paginationVisible(officialEditor.ToolboxSkinEditor!));
            AddUntilStep("pagination arrows laid out", () => nextButton(officialEditor.ToolboxSkinEditor!)!.ScreenSpaceDrawQuad.Width > 0);
            dismissBlockingNotifications();
            AddAssert("previous disabled on first page", () => previousButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value == false
                                                              && nextButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value);
            AddAssert("starts on first page", () => results.SelectedEzPage.Value == 0);

            clickWhenHovered(() => nextButton(officialEditor.ToolboxSkinEditor!));
            AddUntilStep("second page selected", () => results.SelectedEzPage.Value == 1);
            AddAssert("next disabled on last page", () => nextButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value == false
                                                         && previousButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value);

            clickWhenHovered(() => previousButton(officialEditor.ToolboxSkinEditor!));
            AddUntilStep("first page restored", () => results.SelectedEzPage.Value == 0);
            AddAssert("previous disabled again", () => previousButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value == false
                                                       && nextButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value);

            AddStep("close official editor after paging", () => officialEditor.Hide());
            AddUntilStep("official editor closed after paging", () => officialEditor.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestOfficialEditorPaginationRestoresEzPagesFromRankingView()
        {
            EzSoloResultsScreenV2 results = null!;

            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select current", () => Game.ScreenStack.CurrentScreen is SoloSongSelect { IsLoaded: true });
            AddStep("push ez results", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
                score.Ruleset = score.BeatmapInfo.Ruleset;
                Game.ScreenStack.Push(results = new EzSoloResultsScreenV2(score));
            });
            AddUntilStep("ez results current", () => results.IsLoaded && Game.ScreenStack.CurrentScreen == results);
            AddUntilStep("ez results have two pages", () => results.SkinEditorPageCount >= 2);
            AddUntilStep("official editor overlay available", () => Game.ChildrenOfType<SkinEditorOverlay>().Any());
            AddStep("open official editor on results", () => officialEditor.Show());
            AddUntilStep("official editor visible on results", () => officialEditor.State.Value == Visibility.Visible);
            AddUntilStep("pagination arrows visible", () => paginationVisible(officialEditor.ToolboxSkinEditor!));
            dismissBlockingNotifications();

            AddStep("show ranking view", () => ((IResultsScreenV2)results).SetExtendedView(ExtendedResultsView.Ranking));
            AddAssert("ez pages hidden by ranking", () => !results.EzPagesVisible.Value
                                                         && results.ActiveExtendedView.Value == ExtendedResultsView.Ranking
                                                         && ((IResultsScreenV2)results).ActiveExtendedView.Value == ExtendedResultsView.Ranking);

            clickWhenHovered(() => nextButton(officialEditor.ToolboxSkinEditor!));
            AddUntilStep("second page selected", () => results.SelectedEzPage.Value == 1);
            AddAssert("ez pages restored on second page", () => results.EzPagesVisible.Value
                                                               && results.ActiveExtendedView.Value == null
                                                               && ((IResultsScreenV2)results).ActiveExtendedView.Value == ExtendedResultsView.MoreStatistics);
            AddAssert("next disabled on last page", () => nextButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value == false
                                                         && previousButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value);

            AddStep("close official editor after restoring pages", () => officialEditor.Hide());
            AddUntilStep("official editor closed after restoring pages", () => officialEditor.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestOfficialEditorPaginationOnSoloResultsV2()
        {
            SoloResultsScreenV2 results = null!;

            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select current", () => Game.ScreenStack.CurrentScreen is SoloSongSelect { IsLoaded: true });
            AddStep("push official results v2", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
                score.Ruleset = score.BeatmapInfo.Ruleset;
                Game.ScreenStack.Push(results = new SoloResultsScreenV2(score)
                {
                    IsLocalPlay = true,
                });
            });
            AddUntilStep("official results current", () => results.IsLoaded && Game.ScreenStack.CurrentScreen == results);
            AddUntilStep("official editor overlay available", () => Game.ChildrenOfType<SkinEditorOverlay>().Any());
            AddStep("open official editor", () => officialEditor.Show());
            AddUntilStep("official editor visible", () => officialEditor.State.Value == Visibility.Visible);
            AddUntilStep("pagination arrows visible", () => paginationVisible(officialEditor.ToolboxSkinEditor!));
            dismissBlockingNotifications();
            AddAssert("previous disabled on overview", () => previousButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value == false
                                                             && nextButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value);

            clickWhenHovered(() => nextButton(officialEditor.ToolboxSkinEditor!));
            AddUntilStep("more statistics shown", () => ((IResultsScreenV2)results).ActiveExtendedView.Value == ExtendedResultsView.MoreStatistics);
            AddAssert("next disabled on last page", () => nextButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value == false
                                                         && previousButton(officialEditor.ToolboxSkinEditor!)!.Enabled.Value);

            clickWhenHovered(() => previousButton(officialEditor.ToolboxSkinEditor!));
            AddUntilStep("overview restored", () => ((IResultsScreenV2)results).ActiveExtendedView.Value == null);

            AddStep("close official editor", () => officialEditor.Hide());
            AddUntilStep("official editor closed", () => officialEditor.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestEzEditorPaginationOnResultsAndHidesOnSongSelect()
        {
            AddStep("import editor beatmap", () => BeatmapImportHelper.LoadQuickOszIntoOsu(Game).WaitSafely());
            AddUntilStep("editor beatmap ready", () => !Game.Beatmap.IsDefault);
            AddUntilStep("ez editor overlay available", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Any());
            AddStep("open ez editor", () => ezEditor.Toggle());
            AddUntilStep("ez editor workspace ready", () => ezEditor.Workspace?.IsLoaded == true);
            AddUntilStep("gameplay current", () => Game.ScreenStack.CurrentScreen is Player);
            AddAssert("pagination hidden on gameplay", () => paginationHidden(ezEditor.Workspace!));
            AddStep("switch to song select scene", () => ezEditor.Workspace!.CurrentScene.Value = EzEditorSceneType.SongSelectHud);
            AddUntilStep("song select current", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddAssert("pagination hidden on song select", () => paginationHidden(ezEditor.Workspace!));

            AddStep("switch to results scene", () => ezEditor.Workspace!.CurrentScene.Value = EzEditorSceneType.ResultsHud);
            AddUntilStep("ez results current", () => Game.ScreenStack.CurrentScreen is EzSoloResultsScreenV2 { IsLoaded: true });
            AddUntilStep("ez results have two pages", () => ((EzSoloResultsScreenV2)Game.ScreenStack.CurrentScreen).SkinEditorPageCount >= 2);
            AddUntilStep("pagination arrows visible", () => paginationVisible(ezEditor.Workspace!));
            dismissBlockingNotifications();
            AddAssert("previous disabled on first page", () => previousButton(ezEditor.Workspace!)!.Enabled.Value == false
                                                              && nextButton(ezEditor.Workspace!)!.Enabled.Value);

            clickWhenHovered(() => nextButton(ezEditor.Workspace!));
            AddUntilStep("second page selected", () => ((EzSoloResultsScreenV2)Game.ScreenStack.CurrentScreen).SelectedEzPage.Value == 1);
            AddAssert("next disabled on last page", () => nextButton(ezEditor.Workspace!)!.Enabled.Value == false
                                                         && previousButton(ezEditor.Workspace!)!.Enabled.Value);

            clickWhenHovered(() => previousButton(ezEditor.Workspace!));
            AddUntilStep("first page restored", () => ((EzSoloResultsScreenV2)Game.ScreenStack.CurrentScreen).SelectedEzPage.Value == 0);

            AddStep("switch back to song select", () => ezEditor.Workspace!.CurrentScene.Value = EzEditorSceneType.SongSelectHud);
            AddUntilStep("song select current again", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddUntilStep("pagination hidden after leaving results", () => paginationHidden(ezEditor.Workspace!));

            AddStep("close ez editor", () => ezEditor.Toggle());
            AddUntilStep("ez editor closed", () => ezEditor.State.Value == Visibility.Hidden);
        }

        private void dismissBlockingNotifications()
        {
            AddStep("dismiss notifications", () =>
            {
                DismissAnyNotifications();

                foreach (var notification in Game.Notifications.AllNotifications.ToArray())
                    notification.Close(false);
            });
            AddUntilStep("notification toasts cleared", () => Game.Notifications.ToastCount == 0
                                                              && Game.Notifications.AllNotifications.All(notification => notification.WasClosed || !notification.IsPresent));
        }

        private void clickWhenHovered(System.Func<EzSceneBarButton?> getButton)
        {
            AddStep("move to page button", () => InputManager.MoveMouseTo(getButton()!));
            AddUntilStep("page button hovered", () => getButton() is { IsHovered: true });
            AddStep("click page button", () => InputManager.Click(MouseButton.Left));
        }

        private static bool paginationVisible(Drawable root)
        {
            var previous = previousButton(root);
            var next = nextButton(root);
            return previous is { IsPresent: true } && next is { IsPresent: true };
        }

        private static bool paginationHidden(Drawable root)
        {
            var previous = previousButton(root);
            var next = nextButton(root);
            return previous is not { IsPresent: true } && next is not { IsPresent: true };
        }

        private static EzSceneBarButton? previousButton(Drawable root)
            => root.ChildrenOfType<EzSceneBarButton>().FirstOrDefault(button => button.Name == SkinEditorPageNavigation.PREVIOUS_BUTTON_NAME);

        private static EzSceneBarButton? nextButton(Drawable root)
            => root.ChildrenOfType<EzSceneBarButton>().FirstOrDefault(button => button.Name == SkinEditorPageNavigation.NEXT_BUTTON_NAME);
    }
}
