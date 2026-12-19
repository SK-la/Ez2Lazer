// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Ranking;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 方案 B+ 总成绩页专用的保序成绩面板容器：严格按 <see cref="CourseTrackResult.Order"/>（1..N）
    /// 横向排列单张 <see cref="ScorePanel"/>，不复用会按分数重排/拉榜的 <c>ScorePanelList</c>。
    /// </summary>
    public partial class CourseScorePanelContainer : CompositeDrawable
    {
        private const float card_scale = 0.84f;
        private const float top_headroom = 56f;
        private const float score_panel_expanded_height = 586f;
        private const float slot_spacing = 18f;
        private const float scroll_horizontal_padding = 40f;

        private readonly IReadOnlyList<CourseTrackResult> orderedTracks;
        private readonly IReadOnlyDictionary<Guid, ScoreInfo> verifiedScores;
        private readonly IReadOnlyList<ScoreInfo?> verifiedScoresInTrackOrder;
        private readonly GameplayEnvironment? frozenEnvironment;
        private readonly int initialExpandedIndex;
        private readonly bool allowReplay;

        private readonly List<CourseTrackCardSlot> slots = new List<CourseTrackCardSlot>();

        private OsuScrollContainer scroll = null!;
        private FillFlowContainer<CourseTrackCardSlot> flow = null!;
        private CourseTrackCardSlot? expandedSlot;
        private bool syncingState;

        /// <summary>当前展开的单曲成绩（无展开项时为 <see langword="null"/>）。</summary>
        public CourseTrackResult? SelectedTrack => expandedSlot?.Track;

        /// <summary>当前展开的关系核验成绩（成绩不可用时为 <see langword="null"/>）。</summary>
        public ScoreInfo? SelectedScore => expandedSlot?.Score;

        /// <summary>Relation-verified scores aligned to the displayed track order; null entries are unavailable tracks.</summary>
        public IReadOnlyList<ScoreInfo?> VerifiedScoresInTrackOrder => verifiedScoresInTrackOrder;

        internal static string GetUnavailableMessage(CourseTrackResult track)
        {
            ArgumentNullException.ThrowIfNull(track);
            return string.IsNullOrWhiteSpace(track.InvalidReason)
                ? "成绩或关系不可用，已禁止回放"
                : $"成绩或关系不可用（{track.InvalidReason}），已禁止回放";
        }

        internal static string GetTrackHealthText(CourseTrackResult track, bool hasVerifiedScore)
        {
            ArgumentNullException.ThrowIfNull(track);
            return track.State == CourseTrackState.Passed && hasVerifiedScore
                ? $"{Math.Clamp(track.EndHealth, 0, 1) * 100:0.0}%"
                : "不可用";
        }

        /// <summary>展开态切换时触发（收起全部时参数为 <see langword="null"/>）。</summary>
        public event Action<CourseTrackResult?>? SelectedTrackChanged;

        /// <summary>
        /// 创建保序单曲面板容器。
        /// </summary>
        /// <param name="trackResults">通关单曲明细集合；构造时按 <see cref="CourseTrackResult.Order"/> 稳定升序排列。</param>
        /// <param name="frozenEnvironment">可选冻结游玩环境，供每张面板对齐判定/血槽显示。</param>
        /// <param name="initialExpandedIndex">初始展开的曲目索引（默认 0，即第 1 首；传负值表示初始全部收起）。</param>
        /// <param name="allowReplay">是否允许在卡片上显示回放入口；仅完整 Cleared 结果页可启用。</param>
        public CourseScorePanelContainer(
            IReadOnlyList<CourseTrackResult> trackResults,
            GameplayEnvironment? frozenEnvironment = null,
            int initialExpandedIndex = 0,
            IReadOnlyDictionary<Guid, ScoreInfo>? verifiedScores = null,
            bool allowReplay = false)
        {
            ArgumentNullException.ThrowIfNull(trackResults);

            orderedTracks = trackResults.OrderBy(t => t.Order).ToArray();
            this.verifiedScores = verifiedScores ?? new Dictionary<Guid, ScoreInfo>();
            verifiedScoresInTrackOrder = orderedTracks
                                         .Select(track => track.ScoreId.HasValue && this.verifiedScores.TryGetValue(track.ScoreId.Value, out var score)
                                             ? score
                                             : null)
                                         .ToArray();
            this.frozenEnvironment = frozenEnvironment;
            this.initialExpandedIndex = initialExpandedIndex;
            this.allowReplay = allowReplay;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader(true)]
        private void load(OsuGame? game)
        {
            InternalChild = scroll = new OsuScrollContainer(Direction.Horizontal)
            {
                RelativeSizeAxes = Axes.Both,
                ScrollbarVisible = true,
                Child = flow = new FillFlowContainer<CourseTrackCardSlot>
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Direction = FillDirection.Horizontal,
                    AutoSizeAxes = Axes.Both,
                    Spacing = new Vector2(slot_spacing, 0),
                    Padding = new MarginPadding { Horizontal = scroll_horizontal_padding, Vertical = 12 },
                },
            };

            if (orderedTracks.Count == 0)
            {
                AddInternal(new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = "暂无单曲成绩明细",
                    Font = OsuFont.GetFont(size: 18),
                    Colour = Color4Extensions.FromHex("#B8C0CC"),
                });
                return;
            }

            for (int i = 0; i < orderedTracks.Count; i++)
            {
                var track = orderedTracks[i];
                ScoreInfo? score = verifiedScoresInTrackOrder[i];
                bool startExpanded = i == initialExpandedIndex;

                var slot = new CourseTrackCardSlot(track, score, frozenEnvironment, i, startExpanded, game, allowReplay);
                slot.ExpandedChanged += onSlotExpandedChanged;

                slots.Add(slot);
                flow.Add(slot);

                if (startExpanded)
                    expandedSlot = slot;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (expandedSlot != null)
            {
                var target = expandedSlot;
                ScheduleAfterChildren(() => scroll.ScrollIntoView(target, animated: false, extraScroll: scroll_horizontal_padding));
            }
        }

        /// <summary>按 0 起索引切换展开的单曲卡片（越界或重复则忽略）。</summary>
        public void SelectTrackAt(int index)
        {
            if (index < 0 || index >= slots.Count)
                return;

            var target = slots[index];
            if (target == expandedSlot)
                return;

            target.SetExpanded(true);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (slots.Count == 0)
                return base.OnKeyDown(e);

            switch (e.Key)
            {
                case Key.Left:
                    moveSelection(-1);
                    return true;

                case Key.Right:
                    moveSelection(1);
                    return true;
            }

            return base.OnKeyDown(e);
        }

        private void moveSelection(int delta)
        {
            int currentIndex = expandedSlot != null ? slots.IndexOf(expandedSlot) : -1;
            int nextIndex = currentIndex < 0
                ? (delta > 0 ? 0 : slots.Count - 1)
                : Math.Clamp(currentIndex + delta, 0, slots.Count - 1);

            if (nextIndex != currentIndex)
                SelectTrackAt(nextIndex);
        }

        private void onSlotExpandedChanged(CourseTrackCardSlot slot, bool isExpanded)
        {
            if (syncingState)
                return;

            syncingState = true;

            try
            {
                if (isExpanded)
                {
                    if (expandedSlot != null && expandedSlot != slot)
                        expandedSlot.SetExpanded(false);

                    expandedSlot = slot;
                    ScheduleAfterChildren(() => scroll.ScrollIntoView(slot, animated: true, extraScroll: scroll_horizontal_padding));
                }
                else if (expandedSlot == slot)
                {
                    expandedSlot = null;
                }
            }
            finally
            {
                syncingState = false;
            }

            SelectedTrackChanged?.Invoke(expandedSlot?.Track);
        }

        internal static Color4 GetHealthColour(double health)
        {
            double clamped = Math.Clamp(health, 0, 1);

            if (clamped >= 0.6)
                return Color4Extensions.FromHex("#4ADE80");

            if (clamped >= 0.3)
                return Color4Extensions.FromHex("#FBBF24");

            return Color4Extensions.FromHex("#F87171");
        }

        private sealed partial class CourseTrackCardSlot : CompositeDrawable
        {
            public CourseTrackResult Track { get; }
            public ScoreInfo? Score { get; }

            public event Action<CourseTrackCardSlot, bool>? ExpandedChanged;

            private readonly ScorePanel? panel;
            private readonly Container panelHost;
            private readonly Box badgeBackground;

            public CourseTrackCardSlot(
                CourseTrackResult track,
                ScoreInfo? score,
                GameplayEnvironment? environment,
                int displayIndex,
                bool startExpanded,
                OsuGame? game,
                bool allowReplay)
            {
                Track = track;
                Score = score;

                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                AutoSizeAxes = Axes.Both;

                var initialState = startExpanded ? PanelState.Expanded : PanelState.Contracted;
                bool isTrackAvailable = track.State == CourseTrackState.Passed && score != null;
                var healthColour = GetHealthColour(isTrackAvailable ? track.EndHealth : 0);
                string healthText = CourseScorePanelContainer.GetTrackHealthText(track, score != null);
                int order = track.Order > 0 ? track.Order : displayIndex + 1;

                if (score != null)
                {
                    panel = new ScorePanel(score, isNewLocalScore: false)
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Scale = new Vector2(card_scale),
                        ScorePosition = { Value = order },
                        State = initialState,
                    };

                    panel.PostExpandAction = () => SetExpanded(false);
                    panel.StateChanged += onPanelStateChanged;
                }

                var cardChildren = new List<Drawable>
                {
                    new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        AutoSizeAxes = Axes.X,
                        Height = 28,
                        Masking = true,
                        CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                        Children = new Drawable[]
                        {
                            badgeBackground = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = getBadgeColour(startExpanded),
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(8, 0),
                                Padding = new MarginPadding { Horizontal = 12 },
                                Children = new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = $"#{order}",
                                        Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                                        Colour = Color4.White,
                                    },
                                    new Circle
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(7),
                                        Colour = healthColour,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = $"余血 {healthText}",
                                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                                        Colour = healthColour,
                                    },
                                },
                            },
                        },
                    },
                };

                if (allowReplay)
                {
                    bool replayAvailable = hasReplay(score, environment) && game != null;
                    cardChildren.Add(new RoundedButton
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Width = 112,
                        Height = 28,
                        Text = replayAvailable ? "观看回放" : "回放不可用",
                        Enabled = { Value = replayAvailable },
                        Action = replayAvailable
                            ? () => game!.PresentScore(score!, ScorePresentType.Gameplay, environment!, track.StartHealth)
                            : null,
                        BackgroundColour = Color4Extensions.FromHex("#244854"),
                    });
                }

                cardChildren.Add(panelHost = new Container
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Size = hostSizeFor(initialState),
                    Child = panel ?? createUnavailableDrawable(track),
                });

                InternalChild = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 8),
                    Children = cardChildren.ToArray(),
                };
            }

            public void SetExpanded(bool expanded)
            {
                if (panel != null)
                    panel.State = expanded ? PanelState.Expanded : PanelState.Contracted;
            }

            private static bool hasReplay(ScoreInfo? score, GameplayEnvironment? environment)
                => score != null && environment != null
                                  && score.Files.Any(file => file.Filename.EndsWith(".osr", StringComparison.OrdinalIgnoreCase)
                                                             || file.Filename.EndsWith(EzHighPrecisionReplayFrames.EXTENSION, StringComparison.OrdinalIgnoreCase));

            private static Drawable createUnavailableDrawable(CourseTrackResult track)
            {
                string title = string.IsNullOrWhiteSpace(track.Snapshot.Title) ? track.BeatmapMd5 : track.Snapshot.Title;

                return new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(ScorePanel.EXPANDED_WIDTH * card_scale, score_panel_expanded_height * card_scale),
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4Extensions.FromHex("#181E29").Opacity(0.96f),
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 12),
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Text = title,
                                    Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                    Colour = Color4.White,
                                },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Text = CourseScorePanelContainer.GetUnavailableMessage(track),
                                    Font = OsuFont.GetFont(size: 13),
                                    Colour = Color4Extensions.FromHex("#FBBF24"),
                                },
                            },
                        },
                    },
                };
            }

            private void onPanelStateChanged(PanelState newState)
            {
                bool isExpanded = newState == PanelState.Expanded;
                panelHost.ResizeTo(hostSizeFor(newState), ScorePanel.RESIZE_DURATION, Easing.OutQuint);
                badgeBackground.FadeColour(getBadgeColour(isExpanded), ScorePanel.RESIZE_DURATION, Easing.OutQuint);

                ExpandedChanged?.Invoke(this, isExpanded);
            }

            private static Vector2 hostSizeFor(PanelState state)
            {
                float rawWidth = state == PanelState.Expanded ? ScorePanel.EXPANDED_WIDTH : ScorePanel.CONTRACTED_WIDTH;
                float rawHeight = (state == PanelState.Expanded ? score_panel_expanded_height : ScorePanel.CONTRACTED_HEIGHT) + top_headroom;
                return new Vector2(rawWidth * card_scale, rawHeight * card_scale);
            }

            private static Color4 getBadgeColour(bool isExpanded) =>
                isExpanded
                    ? Color4Extensions.FromHex("#244854").Opacity(0.92f)
                    : Color4Extensions.FromHex("#1A1F28").Opacity(0.86f);
        }
    }
}
