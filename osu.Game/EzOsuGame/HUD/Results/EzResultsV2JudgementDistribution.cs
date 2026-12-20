// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Compact Ez V2 judgement distribution bars for the current results score.
    /// </summary>
    public partial class EzResultsV2JudgementDistribution : EzResultsV2AnalysisComponent
    {
        private IReadOnlyList<(HitResult Result, int Count)> displayedBars = Array.Empty<(HitResult Result, int Count)>();

        public EzResultsV2JudgementDistribution()
        {
            Width = 420;
            Height = 160;
        }

        internal int GetDisplayedCount(HitResult result) => displayedBars.FirstOrDefault(bar => bar.Result == result).Count;

        protected override bool RequiresPlayableBeatmap => false;

        protected override void ApplySnapshot(EzResultsV2ScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            var bars = collectBars(snapshot.Score, snapshot.HitEvents);

            if (bars.Count == 0 || bars.All(bar => bar.Count == 0))
            {
                displayedBars = Array.Empty<(HitResult Result, int Count)>();
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            displayedBars = bars;
            ReplaceContent(createPanel(bars));
        }

        protected override void ShowPreviewFallback()
        {
            displayedBars =
            [
                (HitResult.Perfect, 320),
                (HitResult.Great, 80),
                (HitResult.Good, 24),
                (HitResult.Ok, 12),
                (HitResult.Meh, 6),
                (HitResult.Miss, 2),
            ];

            ReplaceContent(createPanel(displayedBars));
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

        private Drawable createPanel(IReadOnlyList<(HitResult Result, int Count)> bars)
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
                    new JudgementBars(bars)
                    {
                        RelativeSizeAxes = Axes.Both,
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
                Padding = new MarginPadding(12);
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                int max = Math.Max(1, bars.Count == 0 ? 1 : bars.Max(b => b.Count));
                var barCells = new List<Drawable>();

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
                }

                if (barCells.Count == 0)
                    barCells.Add(Empty());

                InternalChild = new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    ColumnDimensions = Enumerable.Range(0, barCells.Count).Select(_ => new Dimension()).ToArray(),
                    Content = new[]
                    {
                        barCells.ToArray(),
                    },
                };
            }
        }
    }
}
