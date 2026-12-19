// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// 安全的 Course 封面背景图：根据已解析的 <see cref="BeatmapInfo"/> 读取磁盘背景，
    /// 对应谱面缺失或无背景时优雅降级为默认背景图。
    /// </summary>
    internal sealed partial class CourseCoverSprite : Sprite
    {
        private readonly BeatmapInfo? coverBeatmap;

        public CourseCoverSprite(BeatmapInfo? coverBeatmap)
        {
            this.coverBeatmap = coverBeatmap;
            RelativeSizeAxes = Axes.Both;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            FillMode = FillMode.Fill;
        }

        [BackgroundDependencyLoader]
        private void load(BeatmapManager beatmaps)
        {
            if (coverBeatmap != null)
            {
                try
                {
                    var working = beatmaps.GetWorkingBeatmap(coverBeatmap);
                    Texture = working.GetBackground() ?? beatmaps.DefaultBeatmap.GetBackground();
                    return;
                }
                catch
                {
                    // 封面谱面文件损坏或已移除时降级默认背景，不中断大厅渲染。
                }
            }

            Texture = beatmaps.DefaultBeatmap.GetBackground();
        }
    }

    /// <summary>
    /// Course 大厅中的类谱面卡片：展示名称、自选封面、曲目数、缺曲标红警告及编辑/历史操作。
    /// </summary>
    internal sealed partial class CourseDeckCard : OsuClickableContainer
    {
        private static readonly Color4 missing_border_colour = Color4Extensions.FromHex(@"E5484D");
        private static readonly Color4 normal_border_colour = Color4Extensions.FromHex(@"5E81F4");
        private static readonly Color4 hover_overlay_colour = Color4.White.Opacity(0.08f);

        private readonly CourseDefinition definition;
        private readonly BeatmapInfo? coverBeatmap;
        private readonly IReadOnlyList<CourseTrackEntry> missingTracks;
        private readonly int clearCount;
        private readonly Action<CourseDefinition> onLaunch;
        private readonly Action<CourseDefinition> onEdit;
        private readonly Action<CourseDefinition> onHistory;
        private readonly Action<CourseDefinition>? onDelete;

        private Box hoverBox = null!;
        private Container cardFrame = null!;

        public CourseDeckCard(
            CourseDefinition definition,
            BeatmapInfo? coverBeatmap,
            IReadOnlyList<CourseTrackEntry> missingTracks,
            int clearCount,
            Action<CourseDefinition> onLaunch,
            Action<CourseDefinition> onEdit,
            Action<CourseDefinition> onHistory,
            Action<CourseDefinition>? onDelete = null)
        {
            this.definition = definition;
            this.coverBeatmap = coverBeatmap;
            this.missingTracks = missingTracks;
            this.clearCount = clearCount;
            this.onLaunch = onLaunch;
            this.onEdit = onEdit;
            this.onHistory = onHistory;
            this.onDelete = onDelete;

            RelativeSizeAxes = Axes.X;
            Height = 132;
            Action = () => this.onLaunch(this.definition);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            bool hasMissing = missingTracks.Count > 0;
            string courseName = string.IsNullOrWhiteSpace(definition.Name) ? "未命名段位" : definition.Name;
            string subtitle = buildSubtitle();

            Child = cardFrame = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 10,
                BorderThickness = hasMissing ? 2.5f : 1.5f,
                BorderColour = hasMissing ? missing_border_colour : normal_border_colour.Opacity(0.45f),
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"161822"),
                    },
                    new CourseCoverSprite(coverBeatmap),
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ColourInfo.GradientHorizontal(
                            Color4.Black.Opacity(0.82f),
                            hasMissing ? missing_border_colour.Opacity(0.38f) : Color4.Black.Opacity(0.56f)),
                    },
                    hoverBox = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = hover_overlay_colour,
                        Alpha = 0,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 20, Vertical = 14 },
                        ColumnDimensions = new[]
                        {
                            new Dimension(GridSizeMode.Distributed),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        RowDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 6),
                                    Padding = new MarginPadding { Right = 16 },
                                    Children = new Drawable[]
                                    {
                                        new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(8, 4),
                                            Children = createTitleBadges(courseName, hasMissing),
                                        },
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = subtitle,
                                            Font = OsuFont.GetFont(size: 14),
                                            Colour = Color4.White.Opacity(0.84f),
                                        },
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = hasMissing
                                                ? $"缺失谱面：{CourseBeatmapLookup.FormatMissingTrackSummary(missingTracks)}"
                                                : buildTrackPreview(),
                                            Font = OsuFont.GetFont(size: 13),
                                            Colour = hasMissing ? Color4Extensions.FromHex(@"FF9B9E") : Color4.White.Opacity(0.66f),
                                        },
                                    },
                                },
                                new FillFlowContainer
                                {
                                    AutoSizeAxes = Axes.Both,
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(8, 0),
                                    Children = createActionButtons(hasMissing),
                                },
                            },
                        },
                    },
                },
            };
        }

        private Drawable[] createActionButtons(bool hasMissing)
        {
            var buttons = new List<Drawable>
            {
                new RoundedButton
                {
                    Width = 86,
                    Height = 36,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = "编辑",
                    BackgroundColour = Color4Extensions.FromHex(@"30384D"),
                    Action = () => onEdit(definition),
                },
                new RoundedButton
                {
                    Width = 96,
                    Height = 36,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = "历史成绩",
                    BackgroundColour = Color4Extensions.FromHex(@"2B4657"),
                    Action = () => onHistory(definition),
                },
            };

            if (onDelete != null)
            {
                buttons.Add(new RoundedButton
                {
                    Width = 76,
                    Height = 36,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = "删除",
                    BackgroundColour = Color4Extensions.FromHex(@"8B2635"),
                    Action = () => onDelete(definition),
                });
            }

            buttons.Add(new RoundedButton
            {
                Width = 96,
                Height = 36,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Text = hasMissing ? "缺曲阻断" : "进入舞台",
                BackgroundColour = hasMissing ? missing_border_colour.Darken(0.15f) : Color4Extensions.FromHex(@"4D6EF5"),
                Action = () => onLaunch(definition),
            });

            return buttons.ToArray();
        }

        private Drawable[] createTitleBadges(string courseName, bool hasMissing)
        {
            var items = new List<Drawable>
            {
                new TruncatingSpriteText
                {
                    MaxWidth = 460,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = courseName,
                    Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                createPill($"{definition.Tracks.Count} 曲", Color4Extensions.FromHex(@"2F436E")),
            };

            if (clearCount > 0)
                items.Add(createPill($"通关 {clearCount} 次", Color4Extensions.FromHex(@"235C41")));

            if (hasMissing)
                items.Add(createPill($"缺曲 {missingTracks.Count} 首", missing_border_colour));

            return items.ToArray();
        }

        private static Drawable createPill(string text, Color4 colour) => new Container
        {
            AutoSizeAxes = Axes.Both,
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Masking = true,
            CornerRadius = 5,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colour,
                },
                new OsuSpriteText
                {
                    Text = text,
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                    Colour = Color4.White,
                    Margin = new MarginPadding { Horizontal = 8, Vertical = 3 },
                },
            },
        };

        private string buildSubtitle()
        {
            if (!string.IsNullOrWhiteSpace(definition.Description))
                return definition.Description.Trim();

            if (definition.Tracks.Count == 0)
                return "空卡组（请点击编辑添加曲目）";

            double avgStar = 0;

            foreach (var track in definition.Tracks)
                avgStar += track.Snapshot.StarRating;

            avgStar /= definition.Tracks.Count;
            return $"平均难度 ★{avgStar:0.00} · 固定顺序连打（跨曲继承余血）";
        }

        private string buildTrackPreview()
        {
            if (definition.Tracks.Count == 0)
                return string.Empty;

            var preview = new List<string>(definition.Tracks.Count);

            for (int i = 0; i < definition.Tracks.Count; i++)
            {
                string title = string.IsNullOrWhiteSpace(definition.Tracks[i].Snapshot.Title)
                    ? definition.Tracks[i].BeatmapMd5
                    : definition.Tracks[i].Snapshot.Title;
                preview.Add($"{i + 1}. {title}");
            }

            return string.Join("  /  ", preview);
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverBox.FadeIn(120, Easing.OutQuint);
            if (missingTracks.Count == 0)
                cardFrame.BorderColour = normal_border_colour;
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverBox.FadeOut(150, Easing.OutQuint);
            if (missingTracks.Count == 0)
                cardFrame.BorderColour = normal_border_colour.Opacity(0.45f);
            base.OnHoverLost(e);
        }
    }
}
