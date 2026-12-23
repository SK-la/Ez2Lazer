// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Numeric Total / Early / Late hit-result counts for the current Ez V2 results score.
    /// </summary>
    public partial class EzResultsHitResultCount : EzResultsAnalysisComponent
    {
        public EzResultsHitResultCount()
        {
            Width = 480;
            Height = 220;
        }

        protected override bool RequiresPlayableBeatmap => false;

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            if (snapshot.HitEvents.Count == 0)
            {
                ShowDataUnavailable();
                return;
            }

            ReplaceContent(new HitResultCountTable(snapshot.Score, snapshot.HitEvents, snapshot.JudgeMode)
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(new SimpleStatisticTable(3, new SimpleStatisticItem[]
            {
                new SimpleStatisticItem<string>("Total") { Value = "320" },
                new SimpleStatisticItem<string>("Total (Early)") { Value = "140" },
                new SimpleStatisticItem<string>("Total (Late)") { Value = "180" },
            })
            {
                RelativeSizeAxes = Axes.X,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
        }

        private partial class HitResultCountTable : CompositeDrawable
        {
            private readonly ScoreInfo score;
            private readonly IReadOnlyList<HitEvent> hitEvents;
            private readonly EzEnumJudgeMode? judgeMode;
            private readonly int columnCount;
            private readonly Ruleset ruleset;
            private Color4 totalColour = Color4Extensions.FromHex(@"ff8c00");

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            public HitResultCountTable(ScoreInfo score, IReadOnlyList<HitEvent> hitEvents, EzEnumJudgeMode? judgeMode = null)
            {
                this.score = score;
                this.hitEvents = hitEvents;
                this.judgeMode = judgeMode;
                columnCount = hitEvents.Where(e => e.HitObject is IHasColumn).Select(e => ((IHasColumn)e.HitObject).Column).DefaultIfEmpty(-1).Max() + 1;
                ruleset = score.Ruleset.CreateInstance();
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                totalColour = colours.Orange1;

                var groups = columnCount > 0
                    ? createColumnTables()
                    : new List<Drawable> { createStatisticGroup(calculateColumnStatistics(hitEvents)) };

                if (groups.Count == 0)
                    return;

                // 分组按自身内容尺寸排布，再整体缩放以放进组件范围，避免固定网格均分尺寸时分组互相重叠。
                columnGroups.AddRange(groups.Cast<FillFlowContainer>());

                InternalChild = layoutContainer = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Children = groups,
                };
            }

            private readonly List<FillFlowContainer> columnGroups = new List<FillFlowContainer>();
            private Container layoutContainer = null!;

            private const int groups_per_row = 2;
            private const float horizontal_group_spacing = 28;
            private const float vertical_group_spacing = 16;
            private const float name_value_gap = 12;
            private const float statistic_spacer_width = 30;

            protected override void Update()
            {
                base.Update();

                if (columnGroups.Count == 0 || DrawWidth <= 0 || DrawHeight <= 0)
                    return;

                updateGroupLayout();
            }

            private void updateGroupLayout()
            {
                float[] naturalWidths = new float[columnGroups.Count];
                float[] naturalHeights = new float[columnGroups.Count];

                for (int i = 0; i < columnGroups.Count; i++)
                {
                    var group = columnGroups[i];
                    var table = group.OfType<SimpleStatisticTable>().FirstOrDefault();

                    if (table == null)
                        return;

                    float tableWidth = measureTableWidth(table);

                    if (tableWidth <= 0)
                        return;

                    if (table.RelativeSizeAxes != Axes.None || Math.Abs(table.Width - tableWidth) > 0.5f)
                    {
                        table.RelativeSizeAxes = Axes.None;
                        table.Width = tableWidth;
                    }

                    naturalWidths[i] = Math.Max(tableWidth * table.Scale.X, group.OfType<OsuSpriteText>().Select(t => t.DrawWidth).DefaultIfEmpty(0).Max());
                    naturalHeights[i] = group.Children.Sum(c => c.DrawHeight * c.Scale.Y + c.Margin.Top + c.Margin.Bottom);
                }

                int perRow = Math.Min(groups_per_row, columnGroups.Count);
                int rowCount = (columnGroups.Count + perRow - 1) / perRow;

                float cellWidth = naturalWidths.Max();
                float[] rowHeights = new float[rowCount];

                for (int i = 0; i < columnGroups.Count; i++)
                    rowHeights[i / perRow] = Math.Max(rowHeights[i / perRow], naturalHeights[i]);

                float contentWidth = perRow * cellWidth + (perRow - 1) * horizontal_group_spacing;
                float contentHeight = rowHeights.Sum() + (rowCount - 1) * vertical_group_spacing;

                if (contentWidth <= 0 || contentHeight <= 0)
                    return;

                float scale = Math.Min(1, Math.Min(DrawWidth / contentWidth, DrawHeight / contentHeight));

                layoutContainer.Size = new Vector2(contentWidth, contentHeight);
                layoutContainer.Scale = new Vector2(scale);

                float rowY = 0;

                for (int row = 0; row < rowCount; row++)
                {
                    for (int col = 0; col < perRow; col++)
                    {
                        int index = row * perRow + col;

                        if (index >= columnGroups.Count)
                            break;

                        var group = columnGroups[index];
                        group.Anchor = Anchor.TopLeft;
                        group.Origin = Anchor.TopCentre;
                        group.X = col * (cellWidth + horizontal_group_spacing) + cellWidth / 2;
                        group.Y = rowY;
                    }

                    rowY += rowHeights[row] + vertical_group_spacing;
                }
            }

            /// <summary>
            /// Width the 3-column statistic table needs so that no name overlaps its value or the neighbouring statistic column.
            /// </summary>
            private static float measureTableWidth(SimpleStatisticTable table)
            {
                float widestItem = 0;

                foreach (var item in table.ChildrenOfType<SimpleStatisticItem>())
                {
                    var texts = item.ChildrenOfType<OsuSpriteText>().ToArray();

                    if (texts.Length < 2)
                        continue;

                    widestItem = Math.Max(widestItem, texts[0].DrawWidth + texts[1].DrawWidth + name_value_gap);
                }

                return widestItem <= 0 ? 0 : widestItem * 3 + statistic_spacer_width * 2;
            }

            private List<Drawable> createColumnTables()
            {
                var eventsByColumn = new List<HitEvent>?[columnCount];

                foreach (var hitEvent in hitEvents)
                {
                    if (hitEvent.HitObject is not IHasColumn hasColumn)
                        continue;

                    int col = hasColumn.Column;
                    var list = eventsByColumn[col];

                    if (list == null)
                    {
                        list = new List<HitEvent>(Math.Max(4, hitEvents.Count / Math.Max(1, columnCount)));
                        eventsByColumn[col] = list;
                    }

                    list.Add(hitEvent);
                }

                var tables = new List<Drawable>();

                for (int i = 0; i < columnCount; i++)
                {
                    var columnEvents = eventsByColumn[i];

                    if (columnEvents == null)
                        continue;

                    tables.Add(createStatisticGroup(calculateColumnStatistics(columnEvents), $"Column {i + 1}"));
                }

                return tables;
            }

            private FillFlowContainer createStatisticGroup(ColumnStatistics stats, string? title = null)
            {
                var groupContainer = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                };

                if (!string.IsNullOrEmpty(title))
                {
                    groupContainer.Add(new OsuSpriteText
                    {
                        Text = title,
                        Font = OsuFont.GetFont(size: StatisticItem.FONT_SIZE, weight: FontWeight.Bold),
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                    });
                }

                groupContainer.Add(createStatisticTable(stats));
                return groupContainer;
            }

            private static ColumnStatistics calculateColumnStatistics(IReadOnlyList<HitEvent> columnEvents)
            {
                var stats = new ColumnStatistics();

                foreach (var hitEvent in columnEvents)
                {
                    bool isLate = hitEvent.TimeOffset > 0;
                    var result = hitEvent.Result;

                    stats.Total.TryAdd(result, 0);
                    stats.Total[result] += 1;
                    stats.TotalAll++;

                    if (isLate)
                    {
                        stats.Late.TryAdd(result, 0);
                        stats.Late[result] += 1;
                        stats.TotalLateAll++;
                    }
                    else
                    {
                        stats.Early.TryAdd(result, 0);
                        stats.Early[result] += 1;
                        stats.TotalEarlyAll++;
                    }
                }

                return stats;
            }

            private SimpleStatisticTable createStatisticTable(ColumnStatistics stats)
            {
                var items = new List<SimpleStatisticItem<string>>
                {
                    makeSimpleStat(stats.TotalAll.ToString(), "Total", totalColour),
                    makeSimpleStat(stats.TotalEarlyAll.ToString(), "Total (Early)", ColourInfo.GradientVertical(Colour4.White, totalColour)),
                    makeSimpleStat(stats.TotalLateAll.ToString(), "Total (Late)", ColourInfo.GradientVertical(totalColour, Colour4.White)),
                };

                List<HitResult> results = ruleset.GetValidHitResults(score)
                                                 .Where(r => !r.ToString().Contains("Ignore"))
                                                 .Where(r => stats.Total.ContainsKey(r))
                                                 .OrderBy(r => r.GetIndexForOrderedDisplay())
                                                 .ToList();

                foreach (HitResult result in results)
                {
                    string name = (judgeMode is { } mode ? result.GetJudgeModeDisplayName(mode) : result.GetJudgeModeDisplayName()).ToString();

                    stats.Total.TryGetValue(result, out int total);
                    stats.Early.TryGetValue(result, out int early);
                    stats.Late.TryGetValue(result, out int late);

                    var colour = colours.ForHitResult(result);

                    items.Add(makeSimpleStat(total.ToString(), name, colour));
                    items.Add(makeSimpleStat(early.ToString(), name + " (Early)", ColourInfo.GradientVertical(Colour4.White, colour)));
                    items.Add(makeSimpleStat(late.ToString(), name + " (Late)", ColourInfo.GradientVertical(colour, Colour4.White)));
                }

                return new SimpleStatisticTable(3, items.ToArray())
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Scale = new Vector2(0.96f),
                };
            }

            private SimpleStatisticItem<string> makeSimpleStat(string display, string name, ColourInfo? colour = null)
            {
                var item = new SimpleStatisticItem<string>(name) { Value = display };
                item.Colour = colour ?? Colour4.White;
                return item;
            }

            private class ColumnStatistics
            {
                public readonly Dictionary<HitResult, int> Total = new Dictionary<HitResult, int>();
                public readonly Dictionary<HitResult, int> Early = new Dictionary<HitResult, int>();
                public readonly Dictionary<HitResult, int> Late = new Dictionary<HitResult, int>();

                public int TotalAll;
                public int TotalEarlyAll;
                public int TotalLateAll;
            }
        }
    }
}
