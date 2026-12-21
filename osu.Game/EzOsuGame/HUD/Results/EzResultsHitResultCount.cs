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

                const int columns_per_row = 2;
                int rowCount = (groups.Count + columns_per_row - 1) / columns_per_row;
                var gridContent = new Drawable[rowCount][];

                for (int i = 0; i < rowCount; i++)
                {
                    gridContent[i] = new Drawable[columns_per_row];

                    for (int j = 0; j < columns_per_row; j++)
                    {
                        int index = i * columns_per_row + j;
                        gridContent[i][j] = index < groups.Count ? groups[index] : Empty();
                    }
                }

                InternalChild = new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    RowDimensions = Enumerable.Range(0, rowCount).Select(_ => new Dimension()).ToArray(),
                    ColumnDimensions = Enumerable.Range(0, columns_per_row).Select(_ => new Dimension()).ToArray(),
                    Content = gridContent,
                };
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
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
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
