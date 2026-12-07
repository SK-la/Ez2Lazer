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
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Identity;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Scoring;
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
        private const float slot_spacing = 18f;
        private const float scroll_horizontal_padding = 40f;

        private readonly IReadOnlyList<CourseTrackResult> orderedTracks;
        private readonly GameplayEnvironment? frozenEnvironment;
        private readonly APIUser? userOverride;
        private readonly CourseScoreInfoHydrator.BeatmapResolver? beatmapResolverOverride;
        private readonly int initialExpandedIndex;

        private readonly List<CourseTrackCardSlot> slots = new List<CourseTrackCardSlot>();

        private OsuScrollContainer scroll = null!;
        private FillFlowContainer<CourseTrackCardSlot> flow = null!;
        private CourseTrackCardSlot? expandedSlot;
        private bool syncingState;

        /// <summary>当前展开的单曲成绩（无展开项时为 <see langword="null"/>）。</summary>
        public CourseTrackResult? SelectedTrack => expandedSlot?.Track;

        /// <summary>展开态切换时触发（收起全部时参数为 <see langword="null"/>）。</summary>
        public event Action<CourseTrackResult?>? SelectedTrackChanged;

        /// <summary>
        /// 创建保序单曲面板容器。
        /// </summary>
        /// <param name="trackResults">通关单曲明细集合；构造时按 <see cref="CourseTrackResult.Order"/> 稳定升序排列。</param>
        /// <param name="frozenEnvironment">可选冻结游玩环境，供每张面板对齐判定/血槽显示。</param>
        /// <param name="user">可选成绩署名用户；未提供时按当前生效身份解析。</param>
        /// <param name="beatmapResolver">可选谱面 MD5 解析委托；未提供时自动按本地 <see cref="BeatmapManager"/> 查询。</param>
        /// <param name="initialExpandedIndex">初始展开的曲目索引（默认 0，即第 1 首；传负值表示初始全部收起）。</param>
        public CourseScorePanelContainer(
            IReadOnlyList<CourseTrackResult> trackResults,
            GameplayEnvironment? frozenEnvironment = null,
            APIUser? user = null,
            CourseScoreInfoHydrator.BeatmapResolver? beatmapResolver = null,
            int initialExpandedIndex = 0)
        {
            ArgumentNullException.ThrowIfNull(trackResults);

            orderedTracks = trackResults.OrderBy(t => t.Order).ToArray();
            this.frozenEnvironment = frozenEnvironment;
            userOverride = user;
            beatmapResolverOverride = beatmapResolver;
            this.initialExpandedIndex = initialExpandedIndex;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader(true)]
        private void load(BeatmapManager? beatmaps, Ez2ConfigManager? ezConfig, IAPIProvider? api)
        {
            CourseScoreInfoHydrator.BeatmapResolver? resolver = beatmapResolverOverride;
            if (resolver == null && beatmaps != null)
                resolver = md5 => string.IsNullOrEmpty(md5) ? null : beatmaps.QueryBeatmap(b => b.MD5Hash == md5);

            APIUser? effectiveUser = userOverride;
            if (effectiveUser == null && ezConfig != null && api != null)
                effectiveUser = EzLocalIdentity.CreateEffectiveUser(ezConfig, api);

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
                var hydratedScore = hydrateTrackScore(track, resolver, effectiveUser);
                bool startExpanded = i == initialExpandedIndex;

                var slot = new CourseTrackCardSlot(track, hydratedScore, i, startExpanded);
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

        private ScoreInfo hydrateTrackScore(
            CourseTrackResult track,
            CourseScoreInfoHydrator.BeatmapResolver? resolver,
            APIUser? user)
        {
            var score = CourseScoreInfoHydrator.Hydrate(track, resolver, user);

            if (frozenEnvironment != null)
            {
                score.JudgeMode = (int)frozenEnvironment.JudgeMode;
                score.HealthMode = (int)frozenEnvironment.HealthMode;
            }

            return score;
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

            public event Action<CourseTrackCardSlot, bool>? ExpandedChanged;

            private readonly ScorePanel panel;
            private readonly Container panelHost;
            private readonly Box badgeBackground;

            public CourseTrackCardSlot(CourseTrackResult track, ScoreInfo score, int displayIndex, bool startExpanded)
            {
                Track = track;

                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                AutoSizeAxes = Axes.Both;

                var initialState = startExpanded ? PanelState.Expanded : PanelState.Contracted;
                var healthColour = GetHealthColour(track.EndHealth);
                string healthText = $"{Math.Clamp(track.EndHealth, 0, 1) * 100:0.0}%";
                int order = track.Order > 0 ? track.Order : displayIndex + 1;

                panel = new ScorePanel(score, isNewLocalScore: false)
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Scale = new Vector2(card_scale),
                    DisplayIndex = displayIndex,
                    State = initialState,
                };

                panel.PostExpandAction = () => SetExpanded(false);
                panel.StateChanged += onPanelStateChanged;

                InternalChild = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 8),
                    Children = new Drawable[]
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
                        panelHost = new Container
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Size = hostSizeFor(initialState),
                            Child = panel,
                        },
                    },
                };
            }

            public void SetExpanded(bool expanded)
            {
                panel.State = expanded ? PanelState.Expanded : PanelState.Contracted;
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
                float rawHeight = (state == PanelState.Expanded ? ScorePanel.EXPANDED_HEIGHT : ScorePanel.CONTRACTED_HEIGHT) + top_headroom;
                return new Vector2(rawWidth * card_scale, rawHeight * card_scale);
            }

            private static Color4 getBadgeColour(bool isExpanded) =>
                isExpanded
                    ? Color4Extensions.FromHex("#244854").Opacity(0.92f)
                    : Color4Extensions.FromHex("#1A1F28").Opacity(0.86f);
        }
    }
}
