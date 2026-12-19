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
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Screens.Rotation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Multiplayer.MatchTypes.RankedPlay;
using osu.Game.Rulesets;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Card;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 舞台单曲卡片：复用 <see cref="EzQuickRotationRankedPlayCardContent"/> 的本地谱面视觉与预览轨，
    /// 补充曲序角标、缺曲标红降级视图以及已通关置灰不可重打状态层。
    /// </summary>
    internal sealed partial class CourseStageTrackCard : RankedPlayCard
    {
        public int TrackIndex { get; }

        public CourseTrackEntry TrackEntry { get; }

        public BeatmapInfo? LocalBeatmap { get; }

        public bool IsMissing => LocalBeatmap == null || LocalBeatmap.BeatmapSet == null;

        public bool IsCompleted { get; private set; }

        private readonly RulesetInfo? rulesetInfo;

        private Container completedOverlay = null!;
        private OsuSpriteText completedStatsText = null!;
        private Container activeBadge = null!;
        private Box orderBadgeBg = null!;
        private bool overlaysAttached;
        private (bool Completed, bool IsCurrent, CourseTrackResult? Result)? pendingTrackState;
        private EzLocalBeatmapPreviewTrack? previewTrack;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        public EzLocalBeatmapPreviewTrack? PreviewTrack => previewTrack;

        public CourseStageTrackCard(int trackIndex, CourseTrackEntry trackEntry, BeatmapInfo? localBeatmap, RulesetInfo? rulesetInfo)
            : base(new RankedPlayCardWithPlaylistItem(new RankedPlayCardItem { ID = Guid.NewGuid() })
            {
                DisplayOrder = trackIndex,
            })
        {
            TrackIndex = trackIndex;
            TrackEntry = trackEntry;
            LocalBeatmap = localBeatmap;
            this.rulesetInfo = rulesetInfo;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (!IsMissing && LocalBeatmap != null)
            {
                var effectiveRuleset = rulesetInfo ?? LocalBeatmap.Ruleset;
                APIBeatmap apiBeatmap = EzQuickRotationApiBeatmapFactory.Create(LocalBeatmap, effectiveRuleset);
                SetContent(new EzQuickRotationRankedPlayCardContent(apiBeatmap, LocalBeatmap));
                SongPreviewEnabled.Value = false;
                previewTrack = new EzLocalBeatmapPreviewTrack(beatmaps.GetWorkingBeatmap(LocalBeatmap));
                LoadSongPreview(apiBeatmap, previewTrack);
            }
            else
            {
                SetContent(new MissingTrackCardContent(TrackEntry));
                SongPreviewEnabled.Value = false;
            }

            CompleteCardReveal();
            attachStageOverlays();
            overlaysAttached = true;

            if (pendingTrackState is { } state)
            {
                pendingTrackState = null;
                applyTrackStateVisuals(state.Completed, state.IsCurrent, state.Result);
            }
        }

        private void attachStageOverlays()
        {
            AddInternal(new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Margin = new MarginPadding(5),
                Masking = true,
                CornerRadius = 4,
                Children = new Drawable[]
                {
                    orderBadgeBg = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = IsMissing ? Color4Extensions.FromHex(@"C81E2B") : Color4.Black.Opacity(0.72f),
                    },
                    new OsuSpriteText
                    {
                        Text = $"#{TrackIndex + 1}",
                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                        Colour = Color4.White,
                        Margin = new MarginPadding { Horizontal = 6, Vertical = 2 },
                    },
                },
            });

            AddInternal(activeBadge = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Margin = new MarginPadding(5),
                Masking = true,
                CornerRadius = 4,
                Alpha = 0,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"2563EB"),
                    },
                    new OsuSpriteText
                    {
                        Text = "NEXT",
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                        Colour = Color4.White,
                        Margin = new MarginPadding { Horizontal = 5, Vertical = 2 },
                    },
                },
            });

            AddInternal(completedOverlay = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = CORNER_RADIUS,
                Alpha = 0,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"181A20").Opacity(0.76f),
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Size = new Vector2(20),
                                Icon = FontAwesome.Solid.CheckCircle,
                                Colour = Color4Extensions.FromHex(@"9CA3AF"),
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                            },
                            new OsuSpriteText
                            {
                                Text = "已通关",
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                                Colour = Color4Extensions.FromHex(@"D1D5DB"),
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                            },
                            completedStatsText = new OsuSpriteText
                            {
                                Text = string.Empty,
                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                                Colour = Color4Extensions.FromHex(@"9CA3AF"),
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                            },
                        },
                    },
                },
            });
        }

        public void ApplyTrackState(bool completed, bool isCurrent, CourseTrackResult? result)
        {
            IsCompleted = completed;

            if (!overlaysAttached)
            {
                pendingTrackState = (completed, isCurrent, result);
                return;
            }

            pendingTrackState = null;
            applyTrackStateVisuals(completed, isCurrent, result);
        }

        private void applyTrackStateVisuals(bool completed, bool isCurrent, CourseTrackResult? result)
        {
            if (completed)
            {
                SongPreviewEnabled.Value = false;
                ShowSelectionOutline = false;
                activeBadge.FadeOut(100);
                completedStatsText.Text = result != null ? $"{result.Rank} · {result.Accuracy:P2}" : string.Empty;
                completedOverlay.FadeIn(160, Easing.OutQuint);
                orderBadgeBg.Colour = Color4Extensions.FromHex(@"4B5563");
                this.FadeColour(new Color4(0.62f, 0.62f, 0.62f, 1f), 160, Easing.OutQuint);
                return;
            }

            completedOverlay.FadeOut(120);
            this.FadeColour(Color4.White, 120, Easing.OutQuint);

            if (isCurrent)
            {
                ShowSelectionOutline = !IsMissing;
                activeBadge.FadeIn(150, Easing.OutQuint);
                orderBadgeBg.Colour = IsMissing
                    ? Color4Extensions.FromHex(@"C81E2B")
                    : Color4Extensions.FromHex(@"2563EB");
            }
            else
            {
                ShowSelectionOutline = false;
                activeBadge.FadeOut(100);
                orderBadgeBg.Colour = IsMissing
                    ? Color4Extensions.FromHex(@"C81E2B")
                    : Color4.Black.Opacity(0.72f);
            }
        }

        private sealed partial class MissingTrackCardContent : CompositeDrawable
        {
            private readonly CourseTrackEntry entry;

            public MissingTrackCardContent(CourseTrackEntry entry)
            {
                this.entry = entry;
                Size = RankedPlayCard.SIZE;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                string title = string.IsNullOrWhiteSpace(entry.Snapshot.Title) ? entry.BeatmapMd5 : entry.Snapshot.Title;
                string artist = string.IsNullOrWhiteSpace(entry.Snapshot.Artist) ? "未知曲师" : entry.Snapshot.Artist;
                string diff = string.IsNullOrWhiteSpace(entry.Snapshot.DifficultyName) ? string.Empty : $"[{entry.Snapshot.DifficultyName}]";

                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = CORNER_RADIUS,
                    BorderThickness = 2,
                    BorderColour = Color4Extensions.FromHex(@"E5484D"),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4Extensions.FromHex(@"2D1319"),
                        },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Direction = FillDirection.Vertical,
                            Padding = new MarginPadding(8),
                            Spacing = new Vector2(0, 6),
                            Children = new Drawable[]
                            {
                                new SpriteIcon
                                {
                                    Size = new Vector2(22),
                                    Icon = FontAwesome.Solid.ExclamationTriangle,
                                    Colour = Color4Extensions.FromHex(@"FF7B7F"),
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                },
                                new OsuSpriteText
                                {
                                    Text = "本地缺曲",
                                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                    Colour = Color4Extensions.FromHex(@"FF9B9E"),
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                },
                                new TruncatingSpriteText
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Text = title,
                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                    Colour = Color4.White,
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                },
                                new TruncatingSpriteText
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Text = diff,
                                    Font = OsuFont.GetFont(size: 10),
                                    Colour = Color4.White.Opacity(0.78f),
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                },
                                new TruncatingSpriteText
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Text = artist,
                                    Font = OsuFont.GetFont(size: 9),
                                    Colour = Color4.White.Opacity(0.62f),
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                },
                            },
                        },
                    },
                };
            }
        }
    }

    /// <summary>
    /// Course 舞台横排手牌容器：继承 <see cref="EzQuickRotationPlayerHandOfCards"/>，
    /// 按曲序从左向右展示并同步已通关置灰与当前待打曲目高亮。
    /// </summary>
    internal sealed partial class CourseStageHandOfCards : EzQuickRotationPlayerHandOfCards
    {
        public void ApplyProgress(int currentTrackIndex, IReadOnlyCollection<int> completedIndexes, IReadOnlyList<CourseTrackResult> trackResults, bool allCleared)
        {
            var resultsByOrder = new Dictionary<int, CourseTrackResult>(trackResults.Count);

            foreach (var r in trackResults)
                resultsByOrder[r.Order - 1] = r;

            foreach (var handCard in GetCardsInDisplayOrder())
            {
                if (handCard.Card is not CourseStageTrackCard trackCard)
                    continue;

                bool completed = completedIndexes.Contains(trackCard.TrackIndex);
                bool isCurrent = !allCleared && !completed && trackCard.TrackIndex == currentTrackIndex;
                resultsByOrder.TryGetValue(trackCard.TrackIndex, out var trackResult);

                trackCard.ApplyTrackState(completed, isCurrent, trackResult);

                if (handCard is PlayerHandCard playerHandCard)
                    playerHandCard.Selected = isCurrent;
            }
        }

        public CourseStageTrackCard? GetHoveredCard() =>
            Cards.FirstOrDefault(static c => c.CardHovered)?.Card as CourseStageTrackCard;

        public IEnumerable<CourseStageTrackCard> GetTrackCards() =>
            GetCardsInDisplayOrder().Select(static c => c.Card).OfType<CourseStageTrackCard>();
    }

    /// <summary>Course 专用异步加载壳层，与 <see cref="Gameplay.CoursePlayer"/> 成对使用。</summary>
    internal sealed partial class CoursePlayerLoader : PlayerLoader
    {
        public CoursePlayerLoader(Func<Player> createPlayer)
            : base(createPlayer)
        {
        }
    }
}
