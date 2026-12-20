// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Compact Ez V2 judgement distributor with a health curve, intended for the default results page.
    /// </summary>
    public partial class EzResultsV2JudgementDistribution : EzResultsV2AnalysisComponent
    {
        public EzResultsV2JudgementDistribution()
        {
            Width = 420;
            Height = 220;
        }

        protected override bool RequiresPlayableBeatmap => false;

        protected override void ApplySnapshot(EzResultsV2ScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            var bars = collectBars(snapshot.Score, snapshot.HitEvents);
            var health = snapshot.HealthGraph.Count > 0 ? snapshot.HealthGraph : EzResultsV2HealthSeries.Resolve(snapshot.Score);

            if (bars.Count == 0 && health.Count == 0)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            ReplaceContent(createPanel(bars, health.Count > 0 ? health : EzResultsV2HealthSeries.CreatePreview()));
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(createPanel(
            [
                (HitResult.Perfect, 320),
                (HitResult.Great, 80),
                (HitResult.Good, 24),
                (HitResult.Ok, 12),
                (HitResult.Meh, 6),
                (HitResult.Miss, 2),
            ], EzResultsV2HealthSeries.CreatePreview()));
        }

        private static List<(HitResult Result, int Count)> collectBars(IScoreInfo score, IReadOnlyList<HitEvent> hitEvents)
        {
            var displayed = score.GetStatisticsForDisplay()
                                 .Where(s => s.Result.IsBasic() || s.Count > 0)
                                 .Select(s => (s.Result, s.Count))
                                 .ToList();

            if (displayed.Any(item => item.Count > 0) || hitEvents.Count == 0)
                return displayed;

            return hitEvents.GroupBy(e => e.Result)
                            .Where(g => g.Key.IsBasic() || g.Key.IsHit())
                            .OrderBy(g => g.Key)
                            .Select(g => (g.Key, g.Count()))
                            .ToList();
        }

        private Drawable createPanel(IReadOnlyList<(HitResult Result, int Count)> bars, IReadOnlyList<HealthValue> health)
        {
            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = ShearedButton.CORNER_RADIUS,
                Shear = OsuGame.SHEAR,
                Children =
                [
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black,
                        Alpha = 0.45f,
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Padding = new MarginPadding(12),
                        Spacing = new Vector2(0, 8),
                        Children =
                        [
                            new JudgementBars(bars)
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 120,
                            },
                            new EzResultsV2HealthGraph.HealthCurve(health)
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 64,
                            },
                        ],
                    },
                ],
            };
        }

        private partial class JudgementBars : CompositeDrawable
        {
            private readonly IReadOnlyList<(HitResult Result, int Count)> bars;

            public JudgementBars(IReadOnlyList<(HitResult Result, int Count)> bars)
            {
                this.bars = bars;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                int max = Math.Max(1, bars.Count == 0 ? 1 : bars.Max(b => b.Count));
                var barCells = new List<Drawable>();
                var countCells = new List<Drawable>();

                foreach (var bar in bars)
                {
                    float ratio = bar.Count / (float)max;

                    barCells.Add(new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 4 },
                        Child = new Circle
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = 0.62f,
                            Height = Math.Max(0.06f, ratio),
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            Colour = colours.ForHitResult(bar.Result),
                        },
                    });

                    countCells.Add(new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Text = bar.Count.ToLocalisableString(@"N0"),
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                    });
                }

                if (barCells.Count == 0)
                {
                    barCells.Add(Empty());
                    countCells.Add(Empty());
                }

                InternalChild = new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    RowDimensions =
                    [
                        new Dimension(),
                        new Dimension(GridSizeMode.AutoSize),
                    ],
                    ColumnDimensions = Enumerable.Range(0, barCells.Count).Select(_ => new Dimension()).ToArray(),
                    Content = new[]
                    {
                        barCells.ToArray(),
                        countCells.ToArray(),
                    },
                };
            }
        }
    }
}
