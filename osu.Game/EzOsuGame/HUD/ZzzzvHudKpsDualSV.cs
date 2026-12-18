// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD
{
    /// <summary>
    /// Skinnable HUD timeline showing note density as stacked press/release bars and relative scroll speed as a step line.
    /// </summary>
    public partial class ZzzzvHudKpsDualSV : CompositeDrawable, ISerialisableDrawable
    {
        private const float plot_top = 15f;
        private const float plot_bottom = 6f;
        private const float kps_gutter = 30f;
        private const float sv_gutter = 14f;
        private const float plot_inset = 1f;
        private const float sv_line_thickness = 1.5f;
        private const float sv_vertical_alpha = 0.35f;
        private const int bar_gap_pixels = 1;
        private const int target_bar_pitch = 4;
        private const int max_bar_count = 256;
        private const double reference_bpm = 160;
        private const int kps_graph_points = 256;
        private const int max_kps_buckets = 100_000;

        private static readonly Color4 press_colour = Colour4.IndianRed.Opacity(0.78f);
        private static readonly Color4 release_colour = Colour4.CornflowerBlue;
        private static readonly Color4 sv_colour = Colour4.Yellow;
        private static readonly Color4 grid_colour = Colour4.White.Opacity(0.24f);

        public bool UsesFixedAnchor { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<WorkingBeatmap>? beatmap { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<IReadOnlyList<Mod>>? mods { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<RulesetInfo>? ruleset { get; set; }

        private CancellationTokenSource? computationCancellationSource;
        private int computationGeneration;

        private double lastKpsLengthMs;

        private readonly PlotLayer plot;
        private readonly OsuSpriteText kpsBottomLabel;
        private readonly OsuSpriteText kpsMiddleLabel;
        private readonly OsuSpriteText kpsTopLabel;
        private readonly OsuSpriteText svBottomLabel;
        private readonly OsuSpriteText svMiddleLabel;
        private readonly OsuSpriteText svTopLabel;

        private readonly Container hoverRoot;
        private readonly Container hoverLabel;
        private readonly OsuSpriteText hoverText;

        private float plotWidth;
        private float plotHeight;
        private float barMaxValue;

        private float[]? kpsPressValues;
        private float[]? kpsReleaseValues;
        private double kpsBucketWidthMs;
        private double kpsSourceLengthMs;
        private double kpsBaselineLengthMs;
        private IReadOnlyList<EzScrollVelocitySegment>? svSegments;
        private double svLengthMs;

        private readonly List<Quad> pressBars = new List<Quad>();
        private readonly List<Quad> releaseBars = new List<Quad>();
        private readonly List<Quad> gridLines = new List<Quad>();
        private readonly List<Quad> svHorizontalQuads = new List<Quad>();
        private readonly List<Quad> svVerticalQuads = new List<Quad>();
        private readonly List<float> barPressValues = new List<float>();
        private readonly List<float> barReleaseValues = new List<float>();
        private readonly Quad[] svSegmentBuffer = new Quad[2];
        private Vector2[] svPoints = Array.Empty<Vector2>();

        private bool geometryDirty = true;

        internal double KpsCoverageLengthMs => lastKpsLengthMs;
        internal double KpsBucketWidthMs => kpsBucketWidthMs;

        public ZzzzvHudKpsDualSV()
        {
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            Position = new Vector2(20);
            Size = new Vector2(380, 100);

            plot = new PlotLayer
            {
                Position = new Vector2(kps_gutter, plot_top),
            };

            kpsBottomLabel = createAxisLabel("0", false);
            kpsMiddleLabel = createAxisLabel(string.Empty, false);
            kpsTopLabel = createAxisLabel(string.Empty, false);
            svBottomLabel = createAxisLabel("0", true);
            svMiddleLabel = createAxisLabel("1", true);
            svTopLabel = createAxisLabel("∞", true);

            AddInternal(plot);
            AddInternal(kpsBottomLabel);
            AddInternal(kpsMiddleLabel);
            AddInternal(kpsTopLabel);
            AddInternal(svBottomLabel);
            AddInternal(svMiddleLabel);
            AddInternal(svTopLabel);

            AddInternal(new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(kps_gutter + 2f, 1f),
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(8f, 0f),
                Children = new Drawable[]
                {
                    createLegendItem(press_colour, "kps(tap)", false),
                    createLegendItem(release_colour, "kps(release)", false),
                    createLegendItem(sv_colour, "SV", true),
                }
            });

            hoverRoot = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Alpha = 0,
                Depth = float.MinValue,
            };

            AddInternal(hoverRoot);

            hoverRoot.Add(hoverLabel = new Container
            {
                AutoSizeAxes = Axes.Both,
                Origin = Anchor.BottomCentre,
                Y = -4,
                Masking = true,
                CornerRadius = 4,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black,
                        Alpha = 0.45f,
                    },
                    hoverText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Margin = new MarginPadding { Horizontal = 6, Vertical = 3 },
                        Colour = Colour4.White,
                    }
                }
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (beatmap != null)
                beatmap.BindValueChanged(_ => handleChartChanged(), true);
            else
                refreshChart();

            mods?.BindValueChanged(_ => handleChartChanged());
            ruleset?.BindValueChanged(_ => handleChartChanged());
        }

        private void handleChartChanged()
        {
            refreshChart();
        }

        private void refreshChart()
        {
            int generation = ++computationGeneration;
            computationCancellationSource?.Cancel();
            computationCancellationSource?.Dispose();
            computationCancellationSource = null;

            if (beatmap == null)
                return;

            var working = beatmap.Value;
            var selectedMods = mods?.Value ?? Array.Empty<Mod>();
            var selectedRuleset = ruleset?.Value ?? working.BeatmapInfo.Ruleset;
            computationCancellationSource = new CancellationTokenSource();
            var token = computationCancellationSource.Token;

            Task.Run(() =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    IBeatmap map = EzPlayableBeatmapCache.GetShared(working, selectedRuleset, selectedMods, token);
                    token.ThrowIfCancellationRequested();

                    double rate = ModUtils.CalculateRateWithMods(selectedMods);
                    double maxEnd = 0;
                    int scanned = 0;

                    foreach (var hitObject in map.HitObjects)
                    {
                        if ((scanned++ & 0xFF) == 0)
                            token.ThrowIfCancellationRequested();

                        double endTime = hitObject.GetEndTime();

                        if (endTime > maxEnd)
                            maxEnd = endTime;
                    }

                    token.ThrowIfCancellationRequested();
                    double domainLength = Math.Max(0, maxEnd) / rate;
                    var scrollVelocity = EzScrollVelocitySeries.Build(map, domainLength, rate, token);
                    token.ThrowIfCancellationRequested();
                    KpsSeriesData kps = BuildKpsSeries(map, maxEnd, rate, token);
                    token.ThrowIfCancellationRequested();

                    Schedule(() =>
                    {
                        if (generation != computationGeneration || token.IsCancellationRequested)
                            return;

                        lastKpsLengthMs = domainLength;
                        SetScrollVelocity(scrollVelocity, domainLength);
                        SetKps(kps.Press, kps.Release, kps.BucketWidthMs, kps.DurationMs > 0 ? kps.DurationMs : domainLength, domainLength);
                    });
                }
                catch (OperationCanceledException)
                {
                }
                catch
                {
                    Schedule(() =>
                    {
                        if (generation != computationGeneration || token.IsCancellationRequested)
                            return;

                        lastKpsLengthMs = 0;
                        Clear();
                    });
                }
            }, token);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                computationGeneration++;
                computationCancellationSource?.Cancel();
                computationCancellationSource?.Dispose();
                computationCancellationSource = null;
            }

            base.Dispose(isDisposing);
        }

        private static OsuSpriteText createAxisLabel(string text, bool rightSide) => new OsuSpriteText
        {
            Anchor = rightSide ? Anchor.TopRight : Anchor.TopLeft,
            Origin = Anchor.CentreRight,
            Text = text,
            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
            Colour = Colour4.White.Opacity(0.7f),
        };

        private static Drawable createLegendItem(Color4 colour, string text, bool line)
        {
            var swatch = line
                ? new Box
                {
                    Size = new Vector2(9f, 2f),
                    Margin = new MarginPadding { Top = 5f },
                    Colour = colour,
                }
                : new Box
                {
                    Size = new Vector2(6f, 8f),
                    Margin = new MarginPadding { Top = 2f },
                    Colour = colour,
                };

            return new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3f, 0f),
                Children = new Drawable[]
                {
                    swatch,
                    new OsuSpriteText
                    {
                        Text = text,
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = Colour4.White.Opacity(0.8f),
                    }
                }
            };
        }

        public void SetKps(IReadOnlyList<double>? pressValues, IReadOnlyList<double>? releaseValues, double bucketWidthMs, double sourceLengthMs, double baselineLengthMs)
        {
            kpsPressValues = copyKpsValues(pressValues);
            kpsReleaseValues = copyKpsValues(releaseValues);

            bool hasValues = kpsPressValues != null || kpsReleaseValues != null;
            kpsBucketWidthMs = hasValues && double.IsFinite(bucketWidthMs) && bucketWidthMs > 0 ? bucketWidthMs : 0;
            kpsSourceLengthMs = hasValues && double.IsFinite(sourceLengthMs) && sourceLengthMs > 0 ? sourceLengthMs : 0;
            kpsBaselineLengthMs = hasValues && double.IsFinite(baselineLengthMs) && baselineLengthMs > 0 ? baselineLengthMs : 0;

            geometryDirty = true;
        }

        private static float[]? copyKpsValues(IReadOnlyList<double>? values)
        {
            if (values == null || values.Count == 0)
                return null;

            float[] result = new float[values.Count];

            for (int i = 0; i < values.Count; i++)
                result[i] = (float)values[i];

            return result;
        }

        public void SetScrollVelocity(IReadOnlyList<EzScrollVelocitySegment>? segments, double lengthMs)
        {
            svSegments = segments;
            svLengthMs = double.IsFinite(lengthMs) && lengthMs > 0 ? lengthMs : 0;
            geometryDirty = true;
        }

        public void Clear()
        {
            kpsPressValues = null;
            kpsReleaseValues = null;
            kpsBucketWidthMs = 0;
            kpsSourceLengthMs = 0;
            kpsBaselineLengthMs = 0;
            svSegments = null;
            svLengthMs = 0;
            hoverRoot.Alpha = 0;
            geometryDirty = true;
        }

        private double displayDurationMs
        {
            get
            {
                double duration = Math.Max(kpsBaselineLengthMs, kpsSourceLengthMs);
                duration = Math.Max(duration, svLengthMs);

                if (svSegments is { Count: > 0 })
                    duration = Math.Max(duration, svSegments[^1].EndTimeMs);

                return duration;
            }
        }

        protected override void Update()
        {
            base.Update();

            float expectedWidth = Math.Max(0, DrawWidth - kps_gutter - sv_gutter);
            float expectedHeight = Math.Max(0, DrawHeight - plot_top - plot_bottom);
            var expectedSize = new Vector2(expectedWidth, expectedHeight);

            if (plot.Size != expectedSize)
            {
                plot.Size = expectedSize;
                plotWidth = expectedWidth;
                plotHeight = expectedHeight;
                geometryDirty = true;
            }

            if (!geometryDirty)
                return;

            geometryDirty = false;
            rebuildGeometry();
        }

        private void rebuildGeometry()
        {
            pressBars.Clear();
            releaseBars.Clear();
            gridLines.Clear();
            barPressValues.Clear();
            barReleaseValues.Clear();
            barMaxValue = 0;
            int svPointCount = 0;

            if (plotWidth > plot_inset * 2 && plotHeight > plot_inset * 2)
            {
                float innerWidth = plotWidth - plot_inset * 2;
                float innerHeight = plotHeight - plot_inset * 2;

                addGridLines(innerWidth, innerHeight);
                addBars(innerWidth, innerHeight);
                svPointCount = buildScrollVelocityPoints(innerWidth, innerHeight);
            }

            buildScrollVelocityQuads(svPointCount);
            updateAxisLabels();
            plot.SetGeometry(pressBars, releaseBars, gridLines, svHorizontalQuads, svVerticalQuads, press_colour, release_colour, grid_colour, sv_colour);
        }

        private void updateAxisLabels()
        {
            float topY = plot_top + plot_inset;
            float middleY = plot_top + plotHeight * 0.5f;
            float bottomY = plot_top + plotHeight - plot_inset;

            kpsTopLabel.Position = new Vector2(kps_gutter - 4f, topY);
            kpsMiddleLabel.Position = new Vector2(kps_gutter - 4f, middleY);
            kpsBottomLabel.Position = new Vector2(kps_gutter - 4f, bottomY);

            svTopLabel.Position = new Vector2(-3f, topY);
            svMiddleLabel.Position = new Vector2(-3f, middleY);
            svBottomLabel.Position = new Vector2(-3f, bottomY);

            kpsTopLabel.Text = barMaxValue > 0 ? formatAxisValue(barMaxValue) : string.Empty;
            kpsMiddleLabel.Text = barMaxValue > 0 ? formatAxisValue(barMaxValue * 0.5f) : string.Empty;
            kpsBottomLabel.Text = "0";
        }

        private static string formatAxisValue(float value) => value >= 100 ? value.ToString("0") : value >= 10 ? value.ToString("0.#") : value.ToString("0.##");

        private void addGridLines(float innerWidth, float innerHeight)
        {
            const float dash_length = 4f;
            const float dash_gap = 3f;
            const float line_thickness = 1f;

            float xStart = plot_inset;
            float xEnd = plot_inset + innerWidth;

            foreach (float y in new[] { plot_inset + innerHeight, plot_inset + innerHeight * 0.5f, plot_inset })
            {
                for (float x = xStart; x < xEnd; x += dash_length + dash_gap)
                {
                    float dashEnd = Math.Min(x + dash_length, xEnd);
                    gridLines.Add(new Quad(
                        new Vector2(x, y - line_thickness * 0.5f),
                        new Vector2(dashEnd, y - line_thickness * 0.5f),
                        new Vector2(x, y + line_thickness * 0.5f),
                        new Vector2(dashEnd, y + line_thickness * 0.5f)));
                }
            }
        }

        private void addBars(float innerWidth, float innerHeight)
        {
            if ((kpsPressValues == null && kpsReleaseValues == null) || kpsSourceLengthMs <= 0 || kpsBucketWidthMs <= 0)
                return;

            double barDomain = displayDurationMs;

            if (barDomain <= 0)
                return;

            var layout = CalculateBarLayout(innerWidth);
            int barCount = layout.Count;
            float barPitch = layout.BaseWidth + bar_gap_pixels;

            float maxValue = 0;

            for (int i = 0; i < barCount; i++)
            {
                float pressValue = getBarValue(kpsPressValues, i, barCount, barDomain);
                float releaseValue = getBarValue(kpsReleaseValues, i, barCount, barDomain);
                float total = pressValue + releaseValue;

                if (total > maxValue)
                    maxValue = total;

                barPressValues.Add(pressValue);
                barReleaseValues.Add(releaseValue);
            }

            if (maxValue <= 0)
                return;

            barMaxValue = maxValue;

            for (int i = 0; i < barCount; i++)
            {
                float pressValue = barPressValues[i];
                float releaseValue = barReleaseValues[i];

                if (pressValue <= 0 && releaseValue <= 0)
                    continue;

                float pressHeight = pressValue > 0 ? Math.Max(1f, pressValue / maxValue * innerHeight) : 0;
                float releaseHeight = releaseValue > 0 ? Math.Max(1f, releaseValue / maxValue * innerHeight) : 0;

                if (pressHeight + releaseHeight > innerHeight)
                {
                    float scale = innerHeight / (pressHeight + releaseHeight);
                    pressHeight *= scale;
                    releaseHeight *= scale;
                }

                int barWidth = layout.BaseWidth + (i < layout.ExtraCount ? 1 : 0);
                float x0 = plot_inset + i * barPitch + Math.Min(i, layout.ExtraCount);
                float x1 = x0 + barWidth;
                float bottom = plot_inset + innerHeight;
                float pressTop = bottom - pressHeight;

                if (pressHeight > 0)
                {
                    pressBars.Add(new Quad(
                        new Vector2(x0, pressTop),
                        new Vector2(x1, pressTop),
                        new Vector2(x0, bottom),
                        new Vector2(x1, bottom)));
                }

                if (releaseHeight > 0)
                {
                    float releaseTop = pressTop - releaseHeight;

                    releaseBars.Add(new Quad(
                        new Vector2(x0, releaseTop),
                        new Vector2(x1, releaseTop),
                        new Vector2(x0, pressTop),
                        new Vector2(x1, pressTop)));
                }
            }
        }

        internal static (int Count, int BaseWidth, int ExtraCount) CalculateBarLayout(float innerWidth)
        {
            if (innerWidth <= 0)
                return (1, 1, 0);

            int totalPixels = Math.Max(1, (int)MathF.Floor(innerWidth));
            int targetBarCount = Math.Clamp((int)MathF.Round(totalPixels / (float)target_bar_pitch), 1, max_bar_count);
            int maxBarCountByWidth = Math.Max(1, (totalPixels + bar_gap_pixels) / (bar_gap_pixels + 1));
            int barCount = Math.Min(targetBarCount, maxBarCountByWidth);
            int availableForBars = totalPixels - bar_gap_pixels * (barCount - 1);
            int baseWidth = Math.Max(1, availableForBars / barCount);
            int extraCount = availableForBars - baseWidth * barCount;
            return (barCount, baseWidth, extraCount);
        }

        private float getBarValue(float[]? values, int barIndex, int barCount, double barDomain)
        {
            if (values == null || values.Length == 0 || kpsSourceLengthMs <= 0 || kpsBucketWidthMs <= 0 || barDomain <= 0)
                return 0;

            double t0 = (double)barIndex / barCount * barDomain;
            double t1 = (double)(barIndex + 1) / barCount * barDomain;

            if (t0 >= kpsSourceLengthMs)
                return 0;

            if (t1 > kpsSourceLengthMs)
                t1 = kpsSourceLengthMs;

            if (t1 <= t0)
                return 0;

            int count = values.Length;
            int startIndex = Math.Clamp((int)Math.Floor(t0 / kpsBucketWidthMs), 0, count - 1);
            int endIndex = Math.Clamp((int)Math.Ceiling(t1 / kpsBucketWidthMs) - 1, startIndex, count - 1);

            float max = 0;

            for (int i = startIndex; i <= endIndex; i++)
            {
                if (values[i] > max)
                    max = values[i];
            }

            return max;
        }

        private int buildScrollVelocityPoints(float innerWidth, float innerHeight)
        {
            if (svSegments == null || svSegments.Count == 0)
                return 0;

            double duration = displayDurationMs;

            if (!double.IsFinite(duration) || duration <= 0)
                duration = svLengthMs > 0 ? svLengthMs : svSegments[^1].EndTimeMs;

            if (!double.IsFinite(duration) || duration <= 0)
                return 0;

            int pointCount = 0;

            foreach (var segment in svSegments)
            {
                double start = Math.Clamp(segment.StartTimeMs, 0, duration);
                double end = Math.Clamp(segment.EndTimeMs, 0, duration);

                if (end <= start)
                    continue;

                float x0 = plot_inset + (float)(start / duration) * innerWidth;
                float x1 = plot_inset + (float)(end / duration) * innerWidth;
                float y = plot_inset + (1f - (float)EzScrollVelocitySeries.MapToNormalizedY(segment.Ratio)) * innerHeight;

                if (pointCount == 0)
                {
                    addSvPoint(ref pointCount, new Vector2(x0, y));
                }
                else
                {
                    Vector2 last = svPoints[pointCount - 1];

                    if (x0 > last.X + 0.001f)
                        addSvPoint(ref pointCount, new Vector2(x0, last.Y));

                    addSvPoint(ref pointCount, new Vector2(x0, y));
                }

                addSvPoint(ref pointCount, new Vector2(x1, y));
            }

            return pointCount;
        }

        private void buildScrollVelocityQuads(int svPointCount)
        {
            svHorizontalQuads.Clear();
            svVerticalQuads.Clear();

            if (svPointCount < 2)
                return;

            for (int i = 0; i < svPointCount - 1; i++)
            {
                bool isVertical = MathF.Abs(svPoints[i].X - svPoints[i + 1].X) < 0.001f;
                int count = EzSoftStroke.BuildOpenQuads(svPoints.AsSpan(i, 2), sv_line_thickness, svSegmentBuffer);
                var target = isVertical ? svVerticalQuads : svHorizontalQuads;

                for (int j = 0; j < count; j++)
                    target.Add(svSegmentBuffer[j]);
            }
        }

        private void addSvPoint(ref int pointCount, Vector2 point)
        {
            if (svPoints.Length <= pointCount)
                Array.Resize(ref svPoints, Math.Max(16, svPoints.Length * 2));

            if (pointCount > 0 && (svPoints[pointCount - 1] - point).LengthSquared < 1e-6f)
                return;

            svPoints[pointCount++] = point;
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (displayDurationMs <= 0 || (!HasKpsData && !HasScrollVelocityData))
                return base.OnHover(e);

            updateHover(e.ScreenSpaceMousePosition);
            hoverRoot.FadeIn(100, Easing.Out);
            return true;
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            if (IsHovered && hoverRoot.Alpha > 0)
            {
                updateHover(e.ScreenSpaceMousePosition);
                return true;
            }

            return base.OnMouseMove(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverRoot.FadeOut(100, Easing.Out);
            base.OnHoverLost(e);
        }

        internal bool HasKpsData => (kpsPressValues != null && kpsPressValues.Length > 0) || (kpsReleaseValues != null && kpsReleaseValues.Length > 0);
        internal bool HasScrollVelocityData => svSegments != null && svSegments.Count > 0;

        internal bool HasReleaseKpsData
        {
            get
            {
                if (kpsReleaseValues == null)
                    return false;

                foreach (float value in kpsReleaseValues)
                {
                    if (value > 0)
                        return true;
                }

                return false;
            }
        }

        private void updateHover(Vector2 screenSpaceMousePosition)
        {
            double duration = displayDurationMs;

            if (duration <= 0)
                return;

            Vector2 plotLocal = plot.ToLocalSpace(screenSpaceMousePosition);
            float innerWidth = Math.Max(0, plotWidth - plot_inset * 2);
            float fraction = innerWidth > 0 ? Math.Clamp((plotLocal.X - plot_inset) / innerWidth, 0f, 1f) : 0f;
            double time = fraction * duration;

            string timeText = formatTime(time);
            string text = timeText;

            double kps = getBarKpsAt(fraction, duration);

            if (!double.IsNaN(kps))
                text += $"  KPS {formatAxisValue((float)kps)}";

            double sv = getSvAt(time);

            if (!double.IsNaN(sv))
                text += $"  SV {sv:0.##}";

            hoverText.Text = text;

            float chartX = kps_gutter + Math.Clamp(plotLocal.X, 0f, plotWidth);
            hoverLabel.X = Math.Clamp(chartX, 0f, Math.Max(0f, DrawWidth));
            hoverLabel.Y = -4f;
        }

        private double getBarKpsAt(float fraction, double barDomain)
        {
            if ((kpsPressValues == null || kpsPressValues.Length == 0) && (kpsReleaseValues == null || kpsReleaseValues.Length == 0))
                return double.NaN;

            if (barDomain <= 0)
                return double.NaN;

            float innerWidth = Math.Max(0, plotWidth - plot_inset * 2);
            int barCount = CalculateBarLayout(innerWidth).Count;
            int barIndex = Math.Clamp((int)Math.Floor(fraction * barCount), 0, barCount - 1);

            float press = getBarValue(kpsPressValues, barIndex, barCount, barDomain);
            float release = getBarValue(kpsReleaseValues, barIndex, barCount, barDomain);
            return press + release;
        }

        private double getSvAt(double time)
        {
            if (svSegments == null || svSegments.Count == 0)
                return double.NaN;

            int low = 0;
            int high = svSegments.Count - 1;

            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);

                if (svSegments[middle].StartTimeMs <= time)
                    low = middle + 1;
                else
                    high = middle - 1;
            }

            return svSegments[Math.Clamp(high, 0, svSegments.Count - 1)].Ratio;
        }

        private static string formatTime(double timeMs)
        {
            var time = TimeSpan.FromMilliseconds(Math.Max(0, timeMs));
            return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
        }

        internal static double NormalizeBpm(double bpm)
        {
            // 按倍率把 BPM 归一到最接近 160 的八度，避免低/高 BPM 谱面桶过粗或过密。
            if (!double.IsFinite(bpm) || bpm <= 0)
                return bpm;

            double ratio = bpm / reference_bpm;

            if (!double.IsFinite(ratio) || ratio <= 0)
                return bpm;

            double octave = Math.Round(-Math.Log2(ratio), MidpointRounding.AwayFromZero);
            double normalized = bpm * Math.Pow(2, octave);

            return double.IsFinite(normalized) && normalized > 0 ? normalized : bpm;
        }

        internal readonly record struct KpsSeriesData(List<double> Press, List<double> Release, double BucketWidthMs, double DurationMs);

        internal static KpsSeriesData BuildKpsSeries(IBeatmap beatmap, double endTimeMs, double rate = 1, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hitObjects = beatmap.HitObjects;

            if (hitObjects.Count == 0 || !double.IsFinite(endTimeMs) || endTimeMs <= 0)
                return new KpsSeriesData(new List<double>(), new List<double>(), 0, 0);

            if (!double.IsFinite(rate) || rate <= 0)
                rate = 1;

            double bpm = NormalizeBpm(beatmap.BeatmapInfo.BPM);
            double interval = double.IsFinite(bpm) && bpm > 0 ? 240000.0 / bpm : 2000.0;
            int bucketCount;

            if (endTimeMs / interval > max_kps_buckets)
            {
                bucketCount = max_kps_buckets;
                interval = endTimeMs / bucketCount;
            }
            else
            {
                bucketCount = Math.Max(1, (int)Math.Ceiling(endTimeMs / interval));
            }

            var pressTimes = new List<double>(hitObjects.Count);
            var releaseTimes = new List<double>();

            for (int i = 0; i < hitObjects.Count; i++)
            {
                if ((i & 0xFF) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                pressTimes.Add(hitObjects[i].StartTime);

                if (hitObjects[i] is IHasColumn && hitObjects[i] is IHasDuration duration && duration.EndTime > hitObjects[i].StartTime)
                    releaseTimes.Add(duration.EndTime);
            }

            pressTimes.Sort();
            releaseTimes.Sort();

            var pressBuckets = new List<double>(bucketCount);
            var releaseBuckets = new List<double>(bucketCount);
            double bucketWidthSeconds = interval / 1000.0;
            int pressIndex = 0;
            int releaseIndex = 0;

            // 所有桶统一为右闭区间：恰在桶边界的物件归入前一个桶。
            for (int i = 0; i < bucketCount; i++)
            {
                if ((i & 0xFF) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                double bucketStart = i * interval;
                double bucketEnd = Math.Min((i + 1) * interval, endTimeMs);

                while (pressIndex < pressTimes.Count && pressTimes[pressIndex] < bucketStart)
                    pressIndex++;

                int pressStart = pressIndex;

                while (pressIndex < pressTimes.Count && pressTimes[pressIndex] <= bucketEnd)
                    pressIndex++;

                pressBuckets.Add((pressIndex - pressStart) / bucketWidthSeconds * rate);

                while (releaseIndex < releaseTimes.Count && releaseTimes[releaseIndex] < bucketStart)
                    releaseIndex++;

                int releaseStart = releaseIndex;

                while (releaseIndex < releaseTimes.Count && releaseTimes[releaseIndex] <= bucketEnd)
                    releaseIndex++;

                releaseBuckets.Add((releaseIndex - releaseStart) / bucketWidthSeconds * rate);
            }

            bool downsampled = bucketCount > kps_graph_points;

            return new KpsSeriesData(
                downsampleToFixedCount(pressBuckets, endTimeMs, interval),
                downsampleToFixedCount(releaseBuckets, endTimeMs, interval),
                (downsampled ? endTimeMs / kps_graph_points : interval) / rate,
                endTimeMs / rate);
        }

        private static List<double> downsampleToFixedCount(List<double> source, double endTimeMs, double interval)
        {
            if (source.Count <= kps_graph_points)
                return source;

            var result = new List<double>(kps_graph_points);

            for (int i = 0; i < kps_graph_points; i++)
            {
                double t0 = i * endTimeMs / kps_graph_points;
                double t1 = (i + 1) * endTimeMs / kps_graph_points;
                int start = Math.Clamp((int)Math.Floor(t0 / interval), 0, source.Count - 1);
                int end = Math.Clamp((int)Math.Ceiling(t1 / interval) - 1, start, source.Count - 1);
                double max = source[start];

                for (int j = start + 1; j <= end; j++)
                {
                    if (source[j] > max)
                        max = source[j];
                }

                result.Add(max);
            }

            return result;
        }

        private partial class PlotLayer : Drawable
        {
            private Quad[] pressBarQuads = Array.Empty<Quad>();
            private int pressBarCount;
            private Quad[] releaseBarQuads = Array.Empty<Quad>();
            private int releaseBarCount;
            private Quad[] gridQuads = Array.Empty<Quad>();
            private int gridCount;
            private Quad[] svHorizontalQuads = Array.Empty<Quad>();
            private int svHorizontalQuadCount;
            private Quad[] svVerticalQuads = Array.Empty<Quad>();
            private int svVerticalQuadCount;

            private Color4 pressBarColour;
            private Color4 releaseBarColour;
            private Color4 gridColour;
            private Color4 svColour;
            private ulong geometryVersion;

            public void SetGeometry(List<Quad> pressBars, List<Quad> releaseBars, List<Quad> gridLines, List<Quad> svHorizontal, List<Quad> svVertical,
                                    Color4 pressBarColour, Color4 releaseBarColour, Color4 gridColour, Color4 svColour)
            {
                if (pressBarQuads.Length < pressBars.Count)
                    Array.Resize(ref pressBarQuads, pressBars.Count);

                pressBars.CopyTo(pressBarQuads);
                pressBarCount = pressBars.Count;

                if (releaseBarQuads.Length < releaseBars.Count)
                    Array.Resize(ref releaseBarQuads, releaseBars.Count);

                releaseBars.CopyTo(releaseBarQuads);
                releaseBarCount = releaseBars.Count;

                if (gridQuads.Length < gridLines.Count)
                    Array.Resize(ref gridQuads, gridLines.Count);

                gridLines.CopyTo(gridQuads);
                gridCount = gridLines.Count;

                if (svHorizontalQuads.Length < svHorizontal.Count)
                    Array.Resize(ref svHorizontalQuads, svHorizontal.Count);

                svHorizontal.CopyTo(svHorizontalQuads);
                svHorizontalQuadCount = svHorizontal.Count;

                if (svVerticalQuads.Length < svVertical.Count)
                    Array.Resize(ref svVerticalQuads, svVertical.Count);

                svVertical.CopyTo(svVerticalQuads);
                svVerticalQuadCount = svVertical.Count;

                this.pressBarColour = pressBarColour;
                this.releaseBarColour = releaseBarColour;
                this.gridColour = gridColour;
                this.svColour = svColour;

                geometryVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new PlotDrawNode(this);

            private class PlotDrawNode : DrawNode
            {
                private readonly PlotLayer source;
                private Quad[] pressBarQuads = Array.Empty<Quad>();
                private int pressBarCount;
                private Quad[] releaseBarQuads = Array.Empty<Quad>();
                private int releaseBarCount;
                private Quad[] gridQuads = Array.Empty<Quad>();
                private int gridCount;
                private Quad[] svHorizontalQuads = Array.Empty<Quad>();
                private int svHorizontalQuadCount;
                private Quad[] svVerticalQuads = Array.Empty<Quad>();
                private int svVerticalQuadCount;

                private Color4 pressBarColour;
                private Color4 releaseBarColour;
                private Color4 gridColour;
                private Color4 svColour;
                private ulong geometryVersion;

                public PlotDrawNode(PlotLayer source)
                    : base(source)
                {
                    this.source = source;
                }

                public override void ApplyState()
                {
                    base.ApplyState();

                    if (geometryVersion == source.geometryVersion)
                        return;

                    geometryVersion = source.geometryVersion;

                    pressBarCount = source.pressBarCount;
                    copy(source.pressBarQuads, ref pressBarQuads, pressBarCount);

                    releaseBarCount = source.releaseBarCount;
                    copy(source.releaseBarQuads, ref releaseBarQuads, releaseBarCount);

                    gridCount = source.gridCount;
                    copy(source.gridQuads, ref gridQuads, gridCount);

                    svHorizontalQuadCount = source.svHorizontalQuadCount;
                    copy(source.svHorizontalQuads, ref svHorizontalQuads, svHorizontalQuadCount);

                    svVerticalQuadCount = source.svVerticalQuadCount;
                    copy(source.svVerticalQuads, ref svVerticalQuads, svVerticalQuadCount);

                    pressBarColour = source.pressBarColour;
                    releaseBarColour = source.releaseBarColour;
                    gridColour = source.gridColour;
                    svColour = source.svColour;
                }

                private static void copy(Quad[] source, ref Quad[] destination, int count)
                {
                    if (destination.Length < count)
                        Array.Resize(ref destination, count);

                    Array.Copy(source, destination, count);
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    if (pressBarCount == 0 && releaseBarCount == 0 && gridCount == 0 && svHorizontalQuadCount == 0 && svVerticalQuadCount == 0)
                        return;

                    float inheritedAlpha = DrawColourInfo.Colour.MaxAlpha;

                    if (inheritedAlpha <= 0.001f)
                        return;

                    renderer.PushLocalMatrix(DrawInfo.Matrix);
                    drawSolidQuads(renderer, pressBarQuads, pressBarCount, applyAlpha(pressBarColour, inheritedAlpha));
                    drawSolidQuads(renderer, releaseBarQuads, releaseBarCount, applyAlpha(releaseBarColour, inheritedAlpha));
                    drawSolidQuads(renderer, gridQuads, gridCount, applyAlpha(gridColour, inheritedAlpha));

                    if (svVerticalQuadCount > 0)
                    {
                        EzSoftStroke.Draw(renderer, renderer.WhitePixel, svVerticalQuads.AsSpan(0, svVerticalQuadCount),
                            applyAlpha(svColour, inheritedAlpha * sv_vertical_alpha));
                    }

                    if (svHorizontalQuadCount > 0)
                        EzSoftStroke.Draw(renderer, renderer.WhitePixel, svHorizontalQuads.AsSpan(0, svHorizontalQuadCount), applyAlpha(svColour, inheritedAlpha));

                    renderer.PopLocalMatrix();
                }

                private static void drawSolidQuads(IRenderer renderer, Quad[] quads, int count, Color4 colour)
                {
                    var colourInfo = ColourInfo.SingleColour(colour);

                    for (int i = 0; i < count; i++)
                        renderer.DrawQuad(renderer.WhitePixel, quads[i], colourInfo);
                }

                private static Color4 applyAlpha(Color4 colour, float alpha)
                    => new Color4(colour.R, colour.G, colour.B, colour.A * alpha);
            }
        }
    }
}
