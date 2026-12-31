// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using System.Text.Json;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SkillTag.KeyPattern;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Snapshot of non-upstream chart analysis metrics, skill axes, and KPS timeline
    /// displayed in the dedicated BMS song select.
    /// </summary>
    public sealed class BmsChartAnalysisSummary
    {
        public const string DASH = "-";
        private const int timeline_buckets = 32;

        public bool HasChart { get; }

        public double? SunnySR { get; }

        public double? Performance { get; }

        public double? AverageKps { get; }

        public double? MaxKps { get; }

        public string? PrimaryKeyPattern { get; }

        public IReadOnlyList<EzRadarAxisValue<string>> SkillAxes { get; }

        public IReadOnlyList<double> KpsTimeline { get; }

        public BmsChartAnalysisSummary(
            bool hasChart,
            double? sunnySR,
            double? performance,
            double? averageKps,
            double? maxKps,
            string? primaryKeyPattern,
            IReadOnlyList<EzRadarAxisValue<string>> skillAxes,
            IReadOnlyList<double> kpsTimeline)
        {
            HasChart = hasChart;
            SunnySR = sunnySR;
            Performance = performance;
            AverageKps = averageKps;
            MaxKps = maxKps;
            PrimaryKeyPattern = primaryKeyPattern;
            SkillAxes = skillAxes;
            KpsTimeline = kpsTimeline;
        }

        public static BmsChartAnalysisSummary NoChart() => new BmsChartAnalysisSummary(
            hasChart: false,
            sunnySR: null,
            performance: null,
            averageKps: null,
            maxKps: null,
            primaryKeyPattern: null,
            skillAxes: Array.Empty<EzRadarAxisValue<string>>(),
            kpsTimeline: Array.Empty<double>());

        public static BmsChartAnalysisSummary Unavailable(BmsAnalyticsRecord? cachedRecord = null) => new BmsChartAnalysisSummary(
            hasChart: true,
            sunnySR: cachedRecord?.SunnySR,
            performance: cachedRecord?.Pp,
            averageKps: cachedRecord?.AvgKps,
            maxKps: cachedRecord?.MaxKps,
            primaryKeyPattern: null,
            skillAxes: Array.Empty<EzRadarAxisValue<string>>(),
            kpsTimeline: parseTimeline(cachedRecord?.KpsListJson));

        public static BmsChartAnalysisSummary FromChartPath(
            string? chartPath,
            BmsAnalyticsRecord? cachedRecord = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(chartPath) || !File.Exists(chartPath))
                return Unavailable(cachedRecord);

            if (BmsChartFileParser.TryParse(chartPath, cancellationToken) is not BMSBeatmap bmsBeatmap)
                return Unavailable(cachedRecord);

            return FromBeatmap(bmsBeatmap, cachedRecord, cancellationToken);
        }

        public static BmsChartAnalysisSummary FromBeatmap(
            BMSBeatmap beatmap,
            BmsAnalyticsRecord? cachedRecord = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            var converter = new BMSBeatmapConverter(beatmap, new BMSRuleset());
            var playable = converter.Convert(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            EzColumnSkillRadar.Result? skill = EzColumnSkillRadar.TryFromPlayable(playable, cancellationToken);
            IReadOnlyList<EzRadarAxisValue<string>> axes = skill is { } resolved
                ? resolved.Radar.Axes
                : Array.Empty<EzRadarAxisValue<string>>();

            double? sunnySR = skill is { } s && double.IsFinite(s.SunnySR)
                ? s.SunnySR
                : cachedRecord?.SunnySR;

            string? primaryPattern = resolvePrimaryKeyPattern(playable, cancellationToken);

            IReadOnlyList<double> timeline = parseTimeline(cachedRecord?.KpsListJson);
            double? avgKps = cachedRecord?.AvgKps;
            double? maxKps = cachedRecord?.MaxKps;

            if (timeline.Count == 0 || avgKps == null || maxKps == null)
            {
                if (!double.IsFinite(playable.BeatmapInfo.BPM) || playable.BeatmapInfo.BPM <= 0)
                    playable.BeatmapInfo.BPM = playable.ControlPointInfo.TimingPoints.FirstOrDefault()?.BPM is double tpBpm && tpBpm > 0 ? tpBpm : 120;

                var kpsData = OptimizedBeatmapCalculator.GetAllDataOptimized(playable, onlyKps: true);
                avgKps ??= double.IsFinite(kpsData.averageKps) ? kpsData.averageKps : null;
                maxKps ??= double.IsFinite(kpsData.maxKps) ? kpsData.maxKps : null;

                if (timeline.Count == 0 && kpsData.kpsList.Count > 0)
                    timeline = OptimizedBeatmapCalculator.DownsampleToFixedCount(kpsData.kpsList, timeline_buckets);
            }
            else if (timeline.Count > timeline_buckets)
            {
                timeline = OptimizedBeatmapCalculator.DownsampleToFixedCount(new List<double>(timeline), timeline_buckets);
            }

            return new BmsChartAnalysisSummary(
                hasChart: true,
                sunnySR: sunnySR,
                performance: cachedRecord?.Pp,
                averageKps: avgKps,
                maxKps: maxKps,
                primaryKeyPattern: primaryPattern,
                skillAxes: axes,
                kpsTimeline: timeline);
        }

        private static string? resolvePrimaryKeyPattern(osu.Game.Beatmaps.IBeatmap playable, CancellationToken cancellationToken)
        {
            var chartInput = EzCSIEngine.FromPlayable(playable, cancellationToken);
            EzRadarChartData<string> radar = EzKeyPatternUnit.ComputeRadar(chartInput, cancellationToken);

            if (radar.Count == 0)
                return null;

            string? bestLabel = null;
            double bestValue = 0;

            for (int i = 0; i < radar.Count; i++)
            {
                var axis = radar[i];

                if (!EzKeyPatternAxisExtensions.TryParse(axis.Axis, out var patternAxis))
                    continue;

                if (double.IsFinite(axis.Value) && axis.Value > bestValue)
                {
                    bestValue = axis.Value;
                    bestLabel = patternAxis.DisplayName().ToString();
                }
            }

            return bestLabel;
        }

        private static IReadOnlyList<double> parseTimeline(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return Array.Empty<double>();

            try
            {
                return JsonSerializer.Deserialize<List<double>>(json) ?? (IReadOnlyList<double>)Array.Empty<double>();
            }
            catch
            {
                return Array.Empty<double>();
            }
        }
    }

    /// <summary>
    /// Compact HUD panel showing non-upstream analysis ratings (Sunny SR / PP / KeyPattern / KPS),
    /// per-axis skill bars, and a KPS timeline sparkline for the selected BMS chart.
    /// </summary>
    public partial class BmsChartAnalysisPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private const int max_axis_rows = 6;
        private const int timeline_bars = 32;

        private static readonly Colour4 panel_colour = new Colour4(0.03f, 0.055f, 0.07f, 0.86f);
        private static readonly Colour4 border_colour = new Colour4(0.26f, 0.56f, 0.64f, 0.82f);
        private static readonly Colour4 title_colour = new Colour4(0.50f, 0.88f, 0.96f, 1f);
        private static readonly Colour4 sr_colour = new Colour4(0.98f, 0.82f, 0.30f, 1f);
        private static readonly Colour4 pp_colour = new Colour4(0.52f, 0.92f, 0.68f, 1f);
        private static readonly Colour4 pattern_colour = new Colour4(0.86f, 0.64f, 0.98f, 1f);
        private static readonly Colour4 muted_colour = new Colour4(0.62f, 0.72f, 0.76f, 1f);
        private static readonly Colour4 bar_track_colour = new Colour4(0.10f, 0.16f, 0.20f, 0.95f);

        private static readonly Colour4[] axis_colours =
        {
            new Colour4(0.95f, 0.42f, 0.72f, 1f),
            new Colour4(0.98f, 0.66f, 0.28f, 1f),
            new Colour4(0.96f, 0.36f, 0.36f, 1f),
            new Colour4(0.32f, 0.86f, 0.92f, 1f),
            new Colour4(0.58f, 0.56f, 0.98f, 1f),
            new Colour4(0.54f, 0.92f, 0.42f, 1f),
        };

        private readonly OsuSpriteText srText;
        private readonly OsuSpriteText ppText;
        private readonly OsuSpriteText patternText;
        private readonly OsuSpriteText kpsText;
        private readonly OsuSpriteText[] axisLabels = new OsuSpriteText[max_axis_rows];
        private readonly Box[] axisFills = new Box[max_axis_rows];
        private readonly OsuSpriteText[] axisValues = new OsuSpriteText[max_axis_rows];
        private readonly Box[] timelineBarBoxes = new Box[timeline_bars];

        public BmsChartAnalysisPanel()
        {
            Size = new Vector2(BmsSongSelectShell.ANALYSIS_PANEL_WIDTH, BmsSongSelectShell.ANALYSIS_PANEL_HEIGHT);
            Masking = true;
            CornerRadius = 6;
            BorderThickness = 1.2f;
            BorderColour = border_colour;

            var axisRows = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 3),
            };

            for (int i = 0; i < max_axis_rows; i++)
            {
                var label = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.Bold),
                    Colour = axis_colours[i % axis_colours.Length],
                    Text = BmsChartAnalysisSummary.DASH,
                };
                var fill = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Width = 0f,
                    Colour = axis_colours[i % axis_colours.Length],
                };
                var value = new OsuSpriteText
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = BmsChartAnalysisSummary.DASH,
                };

                axisLabels[i] = label;
                axisFills[i] = fill;
                axisValues[i] = value;

                axisRows.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 13,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Y,
                            Width = 66,
                            Masking = true,
                            Child = label,
                        },
                        new Container
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            X = 70,
                            RelativeSizeAxes = Axes.X,
                            Width = 0.56f,
                            Height = 7,
                            Masking = true,
                            CornerRadius = 2,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = bar_track_colour,
                                },
                                fill,
                            },
                        },
                        value,
                    },
                });
            }

            var timelineContainer = new GridContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 28,
            };

            var barCells = new Drawable[timeline_bars];

            for (int i = 0; i < timeline_bars; i++)
            {
                var bar = new Box
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativeSizeAxes = Axes.Both,
                    Width = 0.78f,
                    Height = 0.05f,
                    Colour = title_colour,
                };
                timelineBarBoxes[i] = bar;
                barCells[i] = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = bar,
                };
            }

            timelineContainer.Content = new[] { barCells };

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Padding = new MarginPadding { Horizontal = 10, Vertical = 7 },
                    Spacing = new Vector2(0, 5),
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 14,
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                    Colour = title_colour,
                                    Text = "SKILL AXIS & TIMELINE",
                                },
                                patternText = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.Bold),
                                    Colour = pattern_colour,
                                    Text = string.Empty,
                                },
                            },
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 16,
                            Children = new Drawable[]
                            {
                                srText = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Font = OsuFont.GetFont(size: 11.5f, weight: FontWeight.Bold),
                                    Colour = sr_colour,
                                    Text = "SSR -",
                                },
                                ppText = new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Font = OsuFont.GetFont(size: 10.5f, weight: FontWeight.Bold),
                                    Colour = pp_colour,
                                    Text = "PP -",
                                },
                                kpsText = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.Bold),
                                    Colour = muted_colour,
                                    Text = "KPS -",
                                },
                            },
                        },
                        axisRows,
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 32,
                            Masking = true,
                            CornerRadius = 3,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = bar_track_colour,
                                },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Horizontal = 3, Vertical = 2 },
                                    Child = timelineContainer,
                                },
                            },
                        },
                    },
                },
            };

            SetSummary(BmsChartAnalysisSummary.NoChart());
        }

        public void SetSummary(BmsChartAnalysisSummary summary)
        {
            srText.Text = summary.SunnySR is double sr && double.IsFinite(sr) && sr > 0
                ? $"SSR {sr.ToString("0.00", CultureInfo.InvariantCulture)}"
                : "SSR -";

            ppText.Text = summary.Performance is double pp && double.IsFinite(pp) && pp > 0
                ? $"PP {pp.ToString("0", CultureInfo.InvariantCulture)}"
                : "PP -";

            patternText.Text = string.IsNullOrWhiteSpace(summary.PrimaryKeyPattern)
                ? string.Empty
                : summary.PrimaryKeyPattern;

            kpsText.Text = summary.AverageKps is double avg && double.IsFinite(avg) && avg > 0
                ? summary.MaxKps is double max && double.IsFinite(max) && max > 0
                    ? $"{avg.ToString("0.0", CultureInfo.InvariantCulture)}/{max.ToString("0.0", CultureInfo.InvariantCulture)} KPS"
                    : $"{avg.ToString("0.0", CultureInfo.InvariantCulture)} KPS"
                : "KPS -";

            double maxAxis = 0;

            for (int i = 0; i < summary.SkillAxes.Count && i < max_axis_rows; i++)
            {
                double val = summary.SkillAxes[i].Value;
                if (double.IsFinite(val) && val > maxAxis)
                    maxAxis = val;
            }

            if (maxAxis <= 0)
                maxAxis = 1;

            for (int i = 0; i < max_axis_rows; i++)
            {
                if (i < summary.SkillAxes.Count)
                {
                    var axis = summary.SkillAxes[i];
                    axisLabels[i].Text = axis.Axis;
                    axisValues[i].Text = double.IsFinite(axis.Value)
                        ? axis.Value.ToString(axis.Format, CultureInfo.InvariantCulture)
                        : BmsChartAnalysisSummary.DASH;
                    axisFills[i].Width = NormalizeRatio(axis.Value, maxAxis);
                }
                else
                {
                    axisLabels[i].Text = BmsChartAnalysisSummary.DASH;
                    axisValues[i].Text = BmsChartAnalysisSummary.DASH;
                    axisFills[i].Width = 0f;
                }
            }

            double peakKps = 0;

            for (int i = 0; i < summary.KpsTimeline.Count; i++)
            {
                double v = summary.KpsTimeline[i];
                if (double.IsFinite(v) && v > peakKps)
                    peakKps = v;
            }

            for (int i = 0; i < timeline_bars; i++)
            {
                if (summary.KpsTimeline.Count == 0 || peakKps <= 0)
                {
                    timelineBarBoxes[i].Height = 0.05f;
                    timelineBarBoxes[i].Alpha = 0.25f;
                    continue;
                }

                int sourceIdx = Math.Clamp((int)((double)i / timeline_bars * summary.KpsTimeline.Count), 0, summary.KpsTimeline.Count - 1);
                float ratio = NormalizeRatio(summary.KpsTimeline[sourceIdx], peakKps);
                timelineBarBoxes[i].Height = Math.Max(0.08f, ratio);
                timelineBarBoxes[i].Alpha = 0.85f;
            }
        }

        internal static float NormalizeRatio(double value, double max)
            => double.IsFinite(value) && double.IsFinite(max) && max > 0
                ? Math.Clamp((float)(value / max), 0f, 1f)
                : 0f;
    }
}
