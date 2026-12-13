// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Online.Placeholders;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics.User;
using osuTK;
using Realms;

namespace osu.Game.Screens.Ranking.Statistics
{
    public partial class StatisticsPanel : VisibilityContainer
    {
        public const float SIDE_PADDING = 20;

        public readonly Bindable<ScoreInfo?> Score = new Bindable<ScoreInfo?>();

        /// <summary>
        /// The score which was achieved by the local user.
        /// If this is set to a non-null score, an <see cref="OverallRanking"/> component will be displayed showing changes to the local user's ranking and statistics
        /// when a statistics update related to this score is received from spectator server.
        /// </summary>
        public ScoreInfo? AchievedScore { get; init; }

        protected override bool StartHidden => true;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private ScoreManager scoreManager { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        protected IEzReplaySession ReplaySession { get; private set; } = null!;

        private readonly Container content;
        private readonly LoadingSpinner spinner;
        private readonly FillFlowContainer pageNavigation;
        private readonly IconButton previousPageButton;
        private readonly IconButton nextPageButton;
        private readonly OsuSpriteText pageLabel;

        private List<StatisticsPageContainer> pages = new List<StatisticsPageContainer>();
        private List<StatisticItemContainer>? itemsAwaitingPagination;
        private StatisticsPageContainer? pageAwaitingPagination;
        private ScoreInfo? scoreAwaitingPagination;
        private bool replayPromptAwaitingPagination;
        private int currentPage;

        public int CurrentPage => pages.Count == 0 ? 0 : currentPage + 1;

        public int PageCount => pages.Count;

        public IconButton PreviousPageButton => previousPageButton;

        public IconButton NextPageButton => nextPageButton;

        private bool wasOpened;
        private Sample? popInSample;
        private Sample? popOutSample;
        private CancellationTokenSource? loadCancellation;

        public StatisticsPanel()
        {
            previousPageButton = new IconButton
            {
                Icon = OsuIcon.Prev,
                TooltipText = new EzLocalizationManager.EzLocalisableString("上一页", "Previous page"),
                Action = () => changePage(-1),
            };

            nextPageButton = new IconButton
            {
                Icon = OsuIcon.Next,
                TooltipText = new EzLocalizationManager.EzLocalisableString("下一页", "Next page"),
                Action = () => changePage(1),
            };

            pageLabel = new OsuSpriteText
            {
                Font = OsuFont.Style.Caption1,
            };

            pageNavigation = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(8, 0),
                Children = new Drawable[]
                {
                    previousPageButton,
                    pageLabel,
                    nextPageButton,
                },
            };

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding
                {
                    Left = ScorePanel.EXPANDED_WIDTH + SIDE_PADDING * 2,
                    Right = SIDE_PADDING,
                },
                Children = new Drawable[]
                {
                    content = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Bottom = IconButton.DEFAULT_BUTTON_SIZE + 10 },
                        Masking = true,
                    },
                    pageNavigation,
                    spinner = new LoadingSpinner()
                }
            };
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            Score.BindValueChanged(populateStatistics, true);

            popInSample = audio.Samples.Get(@"Results/statistics-panel-pop-in");
            popOutSample = audio.Samples.Get(@"Results/statistics-panel-pop-out");
        }

        private void populateStatistics(ValueChangedEvent<ScoreInfo?> score)
        {
            loadCancellation?.Cancel();
            loadCancellation = null;
            itemsAwaitingPagination = null;
            pageAwaitingPagination = null;
            scoreAwaitingPagination = null;
            replayPromptAwaitingPagination = false;

            foreach (var child in content)
                child.FadeOut(150).Expire();

            pages.Clear();
            currentPage = 0;
            updatePageNavigation();

            spinner.Hide();

            var newScore = score.NewValue;

            if (newScore == null)
                return;

            spinner.Show();

            var localCancellationSource = loadCancellation = new CancellationTokenSource();

            var workingBeatmap = beatmapManager.GetWorkingBeatmap(newScore.BeatmapInfo);

            // Todo: The placement of this is temporary. Eventually we'll both generate the playable beatmap _and_ run through it in a background task to generate the hit events.
            Task.Run(async () =>
            {
                // 结算后加载一次分数，后台计算
                var playable = workingBeatmap.GetPlayableBeatmap(newScore.Ruleset, newScore.Mods);

                List<HitEvent>? generatedHitEvents = null;

                if (newScore.HitEvents.Count == 0)
                {
                    // Only attempt generation when we have a local replay.
                    var databasedScore = scoreManager.GetScore(newScore);

                    if (databasedScore != null)
                        generatedHitEvents = await ReplaySession.RunHitEventsAsync(databasedScore, playable, ReplayRunPurpose.ForStored, loadCancellation.Token).ConfigureAwait(true);

                    if (generatedHitEvents != null)
                        newScore.HitEvents = generatedHitEvents;
                }

                return playable;
            }, loadCancellation.Token).ContinueWith(task => Schedule(() =>
            {
                if (task.IsCanceled)
                    return;

                bool hitEventsAvailable = newScore.HitEvents.Count != 0;
                var statisticItems = CreateStatisticItems(newScore, task.GetResultSafely()).ToArray();
                bool anyRequiredHitEvents = false;
                var availableItems = new List<StatisticItem>();

                foreach (var item in statisticItems)
                {
                    if (!hitEventsAvailable && item.RequiresHitEvents)
                    {
                        anyRequiredHitEvents = true;
                        continue;
                    }

                    availableItems.Add(item);
                }

                var itemContainers = availableItems.Select(item => new StatisticItemContainer(item)
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                }).ToList();
                var measurementPage = createStatisticsPage(itemContainers);

                LoadComponentAsync(measurementPage, d =>
                {
                    if (Score.Value?.Equals(newScore) != true)
                        return;

                    content.Add(d);
                    pageAwaitingPagination = (StatisticsPageContainer)d;
                    itemsAwaitingPagination = itemContainers;
                    scoreAwaitingPagination = newScore;
                    replayPromptAwaitingPagination = anyRequiredHitEvents;
                }, localCancellationSource.Token);
            }), localCancellationSource.Token);
        }

        private static List<StatisticsPageContainer> createPages(IReadOnlyList<StatisticItemContainer> items, float pageHeight, ScoreInfo score, bool includeReplayPrompt)
        {
            var result = new List<StatisticsPageContainer>();
            var currentPageItems = new List<StatisticItemContainer>();
            var halfWidthRow = new List<StatisticItemContainer>();
            float currentPageHeight = 0;

            void addPage()
            {
                if (currentPageItems.Count == 0)
                    return;

                result.Add(createStatisticsPage(currentPageItems));
                currentPageItems.Clear();
                currentPageHeight = 0;
            }

            void addRow(IReadOnlyList<StatisticItemContainer> row)
            {
                float rowHeight = row.Max(item => item.DrawHeight);

                if (currentPageItems.Count > 0 && currentPageHeight + rowHeight > pageHeight)
                    addPage();

                currentPageItems.AddRange(row);
                currentPageHeight += rowHeight;
            }

            foreach (var item in items)
            {
                if (item.FullWidth)
                {
                    if (halfWidthRow.Count > 0)
                    {
                        addRow(halfWidthRow);
                        halfWidthRow.Clear();
                    }

                    addRow(new[] { item });
                    continue;
                }

                halfWidthRow.Add(item);

                if (halfWidthRow.Count == 2)
                {
                    addRow(halfWidthRow);
                    halfWidthRow.Clear();
                }
            }

            if (halfWidthRow.Count > 0)
                addRow(halfWidthRow);

            addPage();

            if (includeReplayPrompt)
            {
                result.Add(new StatisticsPageContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new MessagePlaceholder(new EzLocalizationManager.EzLocalisableString("观看回放后可查看更多分析。", "More statistics are available after watching a replay.")),
                            new ReplayDownloadButton(score)
                            {
                                Scale = new Vector2(1.5f),
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                            },
                        },
                    },
                });
            }

            return result;
        }

        private static StatisticsPageContainer createStatisticsPage(IReadOnlyList<StatisticItemContainer> items)
        {
            var itemFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Children = items,
            };

            return new StatisticsPageContainer
            {
                RelativeSizeAxes = Axes.Both,
                ItemFlow = itemFlow,
                Child = itemFlow,
            };
        }

        private void changePage(int offset)
        {
            int nextPage = currentPage + offset;

            if (nextPage < 0 || nextPage >= pages.Count)
                return;

            pages[currentPage].Active = false;
            pages[currentPage].FadeOut(120, Easing.OutQuint);

            currentPage = nextPage;
            pages[currentPage].Active = true;
            pages[currentPage].FadeIn(180, Easing.OutQuint);

            updatePageNavigation();
        }

        private void updatePageNavigation()
        {
            bool hasMultiplePages = pages.Count > 1;
            pageNavigation.Alpha = hasMultiplePages ? 1 : 0;
            pageLabel.Text = pages.Count == 0 ? string.Empty : $"{currentPage + 1} / {pages.Count}";
            previousPageButton.Enabled.Value = hasMultiplePages && currentPage > 0;
            nextPageButton.Enabled.Value = hasMultiplePages && currentPage < pages.Count - 1;

            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Alpha = i == currentPage ? 1 : 0;
                pages[i].Active = i == currentPage;
            }
        }

        private partial class StatisticsPageContainer : Container
        {
            public FillFlowContainer? ItemFlow { get; init; }

            public bool Active { get; set; }

            protected override bool ShouldBeConsideredForInput(Drawable child) => Active && base.ShouldBeConsideredForInput(child);
        }

        /// <summary>
        /// Creates the <see cref="StatisticItem"/>s to be displayed in this panel for a given <paramref name="newScore"/>.
        /// </summary>
        /// <param name="newScore">The score to create the rows for.</param>
        /// <param name="playableBeatmap">The beatmap on which the score was set.</param>
        protected virtual IEnumerable<StatisticItem> CreateStatisticItems(ScoreInfo newScore, IBeatmap playableBeatmap)
        {
            foreach (var statistic in newScore.Ruleset.CreateInstance().CreateStatisticsForScore(newScore, playableBeatmap))
                yield return statistic;

            if (AchievedScore != null
                && newScore.UserID > 1
                && newScore.UserID == AchievedScore.UserID
                && newScore.OnlineID > 0
                && newScore.OnlineID == AchievedScore.OnlineID)
            {
                yield return new StatisticItem("Overall Ranking", () => new OverallRanking(newScore)
                {
                    RelativeSizeAxes = Axes.X,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                });
            }

            if (newScore.BeatmapInfo!.OnlineID > 0
                && api.IsLoggedIn)
            {
                string? preventTaggingReason = null;

                // We may want to iterate on the following conditions further in the future

                var localUserScore = AchievedScore ?? realm.Run(r =>
                    r.GetAllLocalScoresForUser(api.LocalUser.Value.Id)
                     .Filter($@"{nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.ID)} == $0", newScore.BeatmapInfo.ID)
                     .AsEnumerable()
                     .OrderByDescending(score => score.Ruleset.MatchesOnlineID(newScore.BeatmapInfo.Ruleset))
                     .ThenByDescending(score => score.Rank)
                     .FirstOrDefault());

                if (localUserScore == null)
                    preventTaggingReason = "Play the beatmap to contribute to beatmap tags!";
                else if (localUserScore.Ruleset.OnlineID != newScore.BeatmapInfo!.Ruleset.OnlineID)
                    preventTaggingReason = "Play the beatmap in its original ruleset to contribute to beatmap tags!";
                else if (localUserScore.Rank < ScoreRank.C)
                    preventTaggingReason = "Set a better score to contribute to beatmap tags!";
                else if (localUserScore.Mods.Any(m => (m.Type == ModType.Conversion) && !(m is ModClassic)))
                    preventTaggingReason = "Play this beatmap without conversion mods to contribute to beatmap tags!";

                if (preventTaggingReason == null)
                {
                    yield return new StatisticItem("Beatmap tags", () => new UserTagControl(newScore.BeatmapInfo)
                    {
                        Writable = true,
                        RelativeSizeAxes = Axes.X,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    });
                }
                else
                {
                    yield return new StatisticItem("Beatmap tags", () => new Container
                    {
                        Children = new Drawable[]
                        {
                            new UserTagControl(newScore.BeatmapInfo)
                            {
                                Writable = false,
                                RelativeSizeAxes = Axes.X,
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                            },
                            new Container
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                AutoSizeAxes = Axes.Both,
                                Masking = true,
                                EdgeEffect = new EdgeEffectParameters
                                {
                                    Radius = 60,
                                    Roundness = 8,
                                    Colour = OsuColour.Gray(0.18f),
                                    Type = EdgeEffectType.Shadow,
                                },
                                Children = new Drawable[]
                                {
                                    new OsuTextFlowContainer(cp => cp.Font = OsuFont.GetFont(size: StatisticItem.FONT_SIZE, weight: FontWeight.SemiBold))
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Text = preventTaggingReason,
                                    },
                                }
                            },
                        },
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                    });
                }
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            ToggleVisibility();
            return true;
        }

        protected override void PopIn()
        {
            this.FadeIn(350, Easing.OutQuint);

            popInSample?.Play();
            wasOpened = true;
        }

        protected override void PopOut()
        {
            this.FadeOut(250, Easing.OutQuint);

            if (wasOpened)
            {
                popOutSample?.Play();
                this.HidePopover(); // targeted at the user tag control
            }
        }

        protected override void Update()
        {
            base.Update();

            if (pageAwaitingPagination == null)
                return;

            if (content.ChildSize.Y <= 0 || itemsAwaitingPagination!.Any(item => item.DrawHeight <= 0))
                return;

            finishPagination();
        }

        private void finishPagination()
        {
            var measurementPage = pageAwaitingPagination!;
            var items = itemsAwaitingPagination!;
            var score = scoreAwaitingPagination!;

            foreach (var item in items)
                measurementPage.ItemFlow!.Remove(item, false);

            content.Remove(measurementPage, false);

            pages = createPages(items, content.ChildSize.Y, score, replayPromptAwaitingPagination);

            foreach (var page in pages)
                content.Add(page);

            itemsAwaitingPagination = null;
            pageAwaitingPagination = null;
            scoreAwaitingPagination = null;
            replayPromptAwaitingPagination = false;

            currentPage = 0;
            updatePageNavigation();
            spinner.Hide();
        }

        protected override void Dispose(bool isDisposing)
        {
            loadCancellation?.Cancel();

            base.Dispose(isDisposing);
        }
    }
}
