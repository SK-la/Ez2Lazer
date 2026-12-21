// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Screens;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.EzOsuGame.HUD
{
    public enum EzNpsGraphType
    {
        [LocalisableDescription(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_GRAPH_TYPE_LINE))]
        Line,

        [LocalisableDescription(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_GRAPH_TYPE_BARS))]
        Bars,
    }

    /// <summary>
    /// Skinnable HUD timeline showing note density, release density, and relative scroll speed.
    /// </summary>
    public partial class EzHUDNpsProgress : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        private const float plot_top = 20f;
        private const float plot_bottom = 6f;
        private const float kps_gutter = 30f;
        private const float sv_gutter = 14f;
        private const float plot_inset = 1f;
        private const float sv_line_thickness = 1.5f;
        private const float sv_vertical_opacity = 0.20f;
        private const int bar_gap_pixels = 1;
        private const int target_bar_pitch = 4;
        private const int max_bar_count = 256;
        private const double neutral_sv_tolerance = 1e-6;
        private const double reference_bpm = 160;
        private const int kps_graph_points = 256;
        private const int line_graph_display_points = 128;
        private const int max_kps_buckets = 100_000;

        private static readonly Color4 grid_colour = Colour4.White.Opacity(0.24f);

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        [Resolved(CanBeNull = true)]
        private IBindable<WorkingBeatmap>? beatmap { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<IReadOnlyList<Mod>>? mods { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<RulesetInfo>? ruleset { get; set; }

        [Resolved(CanBeNull = true)]
        private MusicController? musicController { get; set; }

        [Resolved]
        private OsuColour osuColour { get; set; } = null!;

        private CancellationTokenSource? computationCancellationSource;
        private int computationGeneration;

        private double chartPlayableEndTime;
        private double kpsAnalysisSourceEndTime;
        private double liveNpsSourceLengthMs;
        private double currentProgress;
        private double lastDisplayDurationMs = -1;
        private double[] npsValues = Array.Empty<double>();
        private int displayedNps = -1;
        private string displayedTime = string.Empty;

        private readonly PlotLayer plot;
        private readonly EzDisplayKpsGraph lineGraph;
        private readonly ScrollVelocityLayer svLayer;
        private readonly BufferedContainer svVerticalBuffer;
        private readonly VerticalScrollVelocityLayer svVerticalLines;
        private readonly SeekLayer seekLayer;
        private readonly Box progressFill;
        private readonly Box playhead;
        private readonly OsuSpriteText npsText;
        private readonly OsuSpriteText timeText;
        private readonly FillFlowContainer legend;
        private readonly Box pressLegendSwatch;
        private readonly Box releaseLegendSwatch;
        private readonly Box svLegendSwatch;
        private readonly Drawable svLegendItem;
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
        private double kpsPressBucketWidthMs;
        private double kpsPressSourceLengthMs;
        private double kpsReleaseSourceLengthMs;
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

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_GRAPH_TYPE_LABEL), nameof(EzHUDStrings.NPS_GRAPH_TYPE_DESCRIPTION),
            SettingControlType = typeof(SettingsEnumDropdown<EzNpsGraphType>))]
        public Bindable<EzNpsGraphType> GraphType { get; } = new Bindable<EzNpsGraphType>(EzNpsGraphType.Bars);

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_SHOW_LABELS_LABEL), nameof(EzHUDStrings.NPS_SHOW_LABELS_DESCRIPTION))]
        public BindableBool ShowLabels { get; } = new BindableBool(true);

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_SHOW_SV_LABEL), nameof(EzHUDStrings.NPS_SHOW_SV_DESCRIPTION))]
        public BindableBool ShowSV { get; } = new BindableBool(true);

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_SHOW_DOTTED_GRID_LABEL), nameof(EzHUDStrings.NPS_SHOW_DOTTED_GRID_DESCRIPTION))]
        public BindableBool ShowDottedGrid { get; } = new BindableBool(true);

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_PRESS_COLOUR_LABEL), nameof(EzHUDStrings.NPS_PRESS_COLOUR_DESCRIPTION), SettingControlType = typeof(EzSettingsColour))]
        public BindableColour4 PressColour { get; } = new BindableColour4(Colour4.IndianRed.Opacity(0.78f));

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_RELEASE_COLOUR_LABEL), nameof(EzHUDStrings.NPS_RELEASE_COLOUR_DESCRIPTION), SettingControlType = typeof(EzSettingsColour))]
        public BindableColour4 ReleaseColour { get; } = new BindableColour4(Colour4.CornflowerBlue.Opacity(0.55f));

        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.NPS_SV_COLOUR_LABEL), nameof(EzHUDStrings.NPS_SV_COLOUR_DESCRIPTION), SettingControlType = typeof(EzSettingsColour))]
        public BindableColour4 SVColour { get; } = new BindableColour4(Colour4.Yellow);

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.UseRelativeSize))]
        public BindableBool UseRelativeSize { get; } = new BindableBool(false);

        internal double KpsCoverageLengthMs { get; private set; }

        internal double KpsBucketWidthMs { get; private set; }

        internal double TimelineLengthMs => displayDurationMs;
        internal bool HasLiveNpsData => npsValues.Length > 0;
        internal bool HasDottedGrid => gridLines.Count > 0;
        internal bool HasVisibleScrollVelocity => ShowSV.Value && hasNonNeutralScrollVelocity;

        public EzHUDNpsProgress()
        {
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            Position = new Vector2(20);
            Size = new Vector2(380, 100);

            progressFill = new Box
            {
                Name = "NPS progress fill",
                Colour = Colour4.FromHex("66ccff"),
                Alpha = 0.22f,
            };

            playhead = new Box
            {
                Name = "NPS playhead",
                Width = 2,
                Depth = -2,
                Alpha = 0,
            };

            lineGraph = new EzDisplayKpsGraph
            {
                Name = "NPS line graph",
                Alpha = 0,
                LineColour = Colour4.IndianRed,
                Blending = BlendingParameters.Mixture,
                MinValue = 0,
                HoverValueEnabled = false,
            };

            npsText = new OsuSpriteText
            {
                Name = "NPS readout",
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Colour = Colour4.White,
                X = 5,
                Y = 1,
                Font = OsuFont.UiDefault.With(size: 14),
                Text = EzHUDStrings.NPS_READOUT.Format("0"),
            };

            timeText = new OsuSpriteText
            {
                Name = "NPS time readout",
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Colour = Colour4.White,
                X = -5,
                Y = 1,
                Font = OsuFont.UiDefault.With(size: 14),
                Text = "0:00 / 0:00",
            };

            plot = new PlotLayer
            {
                Position = new Vector2(kps_gutter, plot_top),
            };

            svLayer = new ScrollVelocityLayer
            {
                Name = "SV overlay",
                Position = new Vector2(kps_gutter, plot_top),
                Depth = -0.5f,
            };

            svVerticalLines = new VerticalScrollVelocityLayer
            {
                Name = "SV vertical lines",
                RelativeSizeAxes = Axes.Both,
                Blending = new BlendingParameters
                {
                    Source = BlendingType.One,
                    Destination = BlendingType.One,
                    SourceAlpha = BlendingType.One,
                    DestinationAlpha = BlendingType.One,
                    RGBEquation = BlendingEquation.Max,
                    AlphaEquation = BlendingEquation.Max,
                },
            };

            svVerticalBuffer = new BufferedContainer(cachedFrameBuffer: true)
            {
                Name = "SV vertical line buffer",
                Position = new Vector2(kps_gutter, plot_top),
                Depth = -0.6f,
                Child = svVerticalLines,
            };

            seekLayer = new SeekLayer
            {
                Depth = -4,
                CanSeek = canSeek,
                SeekRequested = seekToProgress,
            };

            kpsBottomLabel = createAxisLabel("0", false);
            kpsMiddleLabel = createAxisLabel(string.Empty, false);
            kpsTopLabel = createAxisLabel(string.Empty, false);
            svBottomLabel = createAxisLabel("0", true);
            svMiddleLabel = createAxisLabel("1", true);
            svTopLabel = createAxisLabel("∞", true);

            AddInternal(plot);
            AddInternal(lineGraph);
            AddInternal(svLayer);
            AddInternal(svVerticalBuffer);
            progressFill.Depth = -1;
            AddInternal(progressFill);
            AddInternal(playhead);
            AddInternal(seekLayer);
            AddInternal(kpsBottomLabel);
            AddInternal(kpsMiddleLabel);
            AddInternal(kpsTopLabel);
            AddInternal(svBottomLabel);
            AddInternal(svMiddleLabel);
            AddInternal(svTopLabel);

            AddInternal(npsText);
            AddInternal(timeText);

            var pressLegend = createLegendItem(PressColour.Value, EzHUDStrings.NPS_TAP_LEGEND, false, "Tap legend");
            var releaseLegend = createLegendItem(ReleaseColour.Value, EzHUDStrings.NPS_RELEASE_LEGEND, false, "Release legend");
            var svLegend = createLegendItem(SVColour.Value, EzHUDStrings.NPS_SV_LEGEND, true, "SV legend");
            pressLegendSwatch = pressLegend.Swatch;
            releaseLegendSwatch = releaseLegend.Swatch;
            svLegendSwatch = svLegend.Swatch;

            legend = new FillFlowContainer
            {
                Name = "NPS legend",
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Y = 1f,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6f, 0f),
                Children = new[]
                {
                    pressLegend.Item,
                    releaseLegend.Item,
                    svLegendItem = svLegend.Item,
                }
            };
            AddInternal(legend);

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
                        Name = "NPS hover readout",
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

            progressFill.Colour = osuColour.Blue1;
            playhead.Colour = osuColour.Blue1;

            GraphType.BindValueChanged(_ => updateGraphType(), true);
            ShowLabels.BindValueChanged(_ => updateLabelVisibility(), true);
            ShowSV.BindValueChanged(_ => updateScrollVelocityVisibility(), true);
            ShowDottedGrid.BindValueChanged(_ => updateDottedGridVisibility(), true);
            PressColour.BindValueChanged(_ => updatePlotColours(), true);
            ReleaseColour.BindValueChanged(_ => updatePlotColours(), true);
            SVColour.BindValueChanged(_ => updatePlotColours(), true);

            float previousWidth = Width;
            UseRelativeSize.BindValueChanged(value => RelativeSizeAxes = value.NewValue ? Axes.X : Axes.None, true);

            if (!UseRelativeSize.Value)
                Width = previousWidth;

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

            Clear();
            npsValues = Array.Empty<double>();
            kpsAnalysisSourceEndTime = 0;
            chartPlayableEndTime = 0;
            updateLineGraph();

            computationCancellationSource = new CancellationTokenSource();
            var token = computationCancellationSource.Token;
            liveNpsSourceLengthMs = 0;
            var lookup = new EzAnalysisLookupCache(working.BeatmapInfo, selectedRuleset, selectedMods);
            Task<EzAnalysisResult> liveAnalysisTask = Task.Run(() => EzAnalysisComputation.Compute(working, lookup, token), token);

            _ = computeChartAsync(working, selectedRuleset, selectedMods, token, generation, liveAnalysisTask);
        }

        private async Task computeChartAsync(WorkingBeatmap working,
                                             RulesetInfo selectedRuleset,
                                             IReadOnlyList<Mod> selectedMods,
                                             CancellationToken token,
                                             int generation,
                                             Task<EzAnalysisResult> liveAnalysisTask)
        {
            (IReadOnlyList<EzScrollVelocitySegment> ScrollVelocity, double DomainLength, double PressSourceLength, KpsSeriesData KpsSeries) chartData;

            try
            {
                chartData = await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    IBeatmap map = EzPlayableBeatmapCache.GetShared(working, selectedRuleset, selectedMods, token);
                    token.ThrowIfCancellationRequested();

                    double rate = ModUtils.CalculateRateWithMods(selectedMods);
                    double maxEnd = 0;
                    double maxStart = 0;
                    int scanned = 0;

                    foreach (var hitObject in map.HitObjects)
                    {
                        if ((scanned++ & 0xFF) == 0)
                            token.ThrowIfCancellationRequested();

                        double endTime = hitObject.GetEndTime();

                        if (endTime > maxEnd)
                            maxEnd = endTime;

                        if (hitObject.StartTime > maxStart)
                            maxStart = hitObject.StartTime;
                    }

                    token.ThrowIfCancellationRequested();
                    double domainLength = Math.Max(0, maxEnd) / rate;
                    var scrollVelocity = EzScrollVelocitySeries.Build(map, domainLength, rate, token);
                    token.ThrowIfCancellationRequested();
                    KpsSeriesData kps = BuildKpsSeries(map, maxEnd, rate, token, includePress: false);
                    token.ThrowIfCancellationRequested();

                    return (scrollVelocity, domainLength, maxStart / rate, kps);
                }, token).ConfigureAwait(false);

                Schedule(() =>
                {
                    if (generation != computationGeneration || token.IsCancellationRequested)
                        return;

                    KpsCoverageLengthMs = chartData.DomainLength;
                    chartPlayableEndTime = chartData.DomainLength;
                    liveNpsSourceLengthMs = chartData.PressSourceLength;
                    SetScrollVelocity(chartData.ScrollVelocity, chartData.DomainLength);
                    setKps(null, 0, 0, chartData.KpsSeries.Release, chartData.KpsSeries.BucketWidthMs,
                        chartData.KpsSeries.DurationMs > 0 ? chartData.KpsSeries.DurationMs : chartData.DomainLength, chartData.DomainLength);
                });
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                _ = liveAnalysisTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                Schedule(() =>
                {
                    if (generation != computationGeneration || token.IsCancellationRequested)
                        return;

                    KpsCoverageLengthMs = 0;
                    Clear();
                });
                return;
            }

            try
            {
                EzAnalysisResult liveAnalysis = await liveAnalysisTask.ConfigureAwait(false);
                if (token.IsCancellationRequested)
                    return;

                Schedule(() =>
                {
                    if (generation == computationGeneration && !token.IsCancellationRequested)
                        applyAnalysis(liveAnalysis);
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                _ = liveAnalysisTask.Exception;
            }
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
            Name = rightSide ? "SV axis label" : "KPS axis label",
            Anchor = rightSide ? Anchor.TopRight : Anchor.TopLeft,
            Origin = Anchor.CentreRight,
            Text = text,
            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
            Colour = Colour4.White.Opacity(0.7f),
        };

        private static (Drawable Item, Box Swatch) createLegendItem(Color4 colour, LocalisableString text, bool line, string name)
        {
            var swatch = line
                ? new Box
                {
                    Name = $"{name} swatch",
                    Size = new Vector2(9f, 2f),
                    Margin = new MarginPadding { Top = 5f },
                    Colour = colour,
                }
                : new Box
                {
                    Name = $"{name} swatch",
                    Size = new Vector2(6f, 8f),
                    Margin = new MarginPadding { Top = 2f },
                    Colour = colour,
                };

            return (new FillFlowContainer
            {
                Name = name,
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
            }, swatch);
        }

        public void SetKps(IReadOnlyList<double>? pressValues, IReadOnlyList<double>? releaseValues, double bucketWidthMs, double sourceLengthMs, double baselineLengthMs)
            => setKps(pressValues, bucketWidthMs, sourceLengthMs, releaseValues, bucketWidthMs, sourceLengthMs, baselineLengthMs);

        private void setKps(IReadOnlyList<double>? pressValues,
                            double pressBucketWidthMs,
                            double pressSourceLengthMs,
                            IReadOnlyList<double>? releaseValues,
                            double releaseBucketWidthMs,
                            double releaseSourceLengthMs,
                            double baselineLengthMs)
        {
            kpsPressValues = copyKpsValues(pressValues);
            kpsReleaseValues = copyKpsValues(releaseValues);

            kpsPressBucketWidthMs = kpsPressValues != null && double.IsFinite(pressBucketWidthMs) && pressBucketWidthMs > 0 ? pressBucketWidthMs : 0;
            KpsBucketWidthMs = kpsReleaseValues != null && double.IsFinite(releaseBucketWidthMs) && releaseBucketWidthMs > 0 ? releaseBucketWidthMs : 0;
            kpsPressSourceLengthMs = kpsPressValues != null && double.IsFinite(pressSourceLengthMs) && pressSourceLengthMs > 0 ? pressSourceLengthMs : 0;
            kpsReleaseSourceLengthMs = kpsReleaseValues != null && double.IsFinite(releaseSourceLengthMs) && releaseSourceLengthMs > 0 ? releaseSourceLengthMs : 0;
            kpsSourceLengthMs = Math.Max(kpsPressSourceLengthMs, kpsReleaseSourceLengthMs);
            kpsBaselineLengthMs = double.IsFinite(baselineLengthMs) && baselineLengthMs > 0 ? baselineLengthMs : 0;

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
            updateScrollVelocityVisibility();
            geometryDirty = true;
        }

        public void Clear()
        {
            kpsPressValues = null;
            kpsReleaseValues = null;
            kpsPressBucketWidthMs = 0;
            KpsBucketWidthMs = 0;
            kpsPressSourceLengthMs = 0;
            kpsReleaseSourceLengthMs = 0;
            kpsSourceLengthMs = 0;
            kpsBaselineLengthMs = 0;
            svSegments = null;
            svLengthMs = 0;
            updateScrollVelocityVisibility();
            chartPlayableEndTime = 0;
            liveNpsSourceLengthMs = 0;
            npsValues = Array.Empty<double>();
            kpsAnalysisSourceEndTime = 0;
            lineGraph.SetPoints(Array.Empty<double>());
            hoverRoot.Alpha = 0;
            geometryDirty = true;
        }

        internal bool HasKpsData => (kpsPressValues is { Length: > 0 }) || (kpsReleaseValues is { Length: > 0 });
        internal bool HasScrollVelocityData => svSegments is { Count: > 0 };

        private bool hasNonNeutralScrollVelocity => svSegments?.Any(segment => double.IsFinite(segment.Ratio) && Math.Abs(segment.Ratio - 1) > neutral_sv_tolerance) == true;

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

        private void updatePlaybackProgress(double duration)
        {
            if (musicController?.TrackLoaded != true || duration <= 0)
            {
                currentProgress = 0;
                progressFill.Width = 0;
                playhead.Alpha = 0;
                updatePlaybackReadouts(0, 0, duration);
                return;
            }

            double currentTime = Math.Clamp(musicController.CurrentTrack.CurrentTime, 0, duration);
            currentProgress = currentTime / duration;

            float innerWidth = Math.Max(0, plotWidth - plot_inset * 2);
            float innerHeight = Math.Max(0, plotHeight - plot_inset * 2);
            float startX = kps_gutter + plot_inset;
            float startY = plot_top + plot_inset;

            progressFill.Position = new Vector2(startX, startY);
            progressFill.Size = new Vector2((float)(currentProgress * innerWidth), innerHeight);
            playhead.Position = new Vector2(startX + (float)(currentProgress * innerWidth) - playhead.Width / 2, startY);
            playhead.Height = innerHeight;
            playhead.Alpha = 1;

            updatePlaybackReadouts(currentProgress, currentTime, duration);
        }

        private void updatePlaybackReadouts(double progress, double currentTime, double duration)
        {
            currentProgress = progress;
            updateNpsText(getNpsAtProgress(progress));

            string formattedTime = $"{formatTime(currentTime)} / {formatTime(duration)}";
            if (formattedTime == displayedTime)
                return;

            displayedTime = formattedTime;
            timeText.Text = formattedTime;
        }

        private void updateNpsText(double value)
        {
            int rounded = Math.Max(0, (int)Math.Round(value));
            if (rounded == displayedNps)
                return;

            displayedNps = rounded;
            npsText.Text = EzHUDStrings.NPS_READOUT.Format(rounded.ToString("#,##0", CultureInfo.InvariantCulture));
        }

        private void applyAnalysis(EzAnalysisResult result)
        {
            npsValues = result.KpsList.ToArray();
            kpsAnalysisSourceEndTime = liveNpsSourceLengthMs;
            kpsPressValues = copyKpsValues(npsValues);
            kpsPressSourceLengthMs = liveNpsSourceLengthMs;
            kpsPressBucketWidthMs = npsValues.Length > 0 ? liveNpsSourceLengthMs / npsValues.Length : 0;
            kpsSourceLengthMs = Math.Max(kpsPressSourceLengthMs, kpsReleaseSourceLengthMs);
            updateLineGraph();
            updateNpsText(getNpsAtProgress(currentProgress));
            geometryDirty = true;
        }

        private void updateLineGraph()
        {
            lineGraph.SetPoints(npsValues, kpsAnalysisSourceEndTime, displayDurationMs, extendToBaseline: true);
            lineGraph.Position = plot.Position + new Vector2(plot_inset);
            lineGraph.Size = new Vector2(Math.Max(0, plotWidth - plot_inset * 2), Math.Max(0, plotHeight - plot_inset * 2));
            seekLayer.Position = lineGraph.Position;
            seekLayer.Size = lineGraph.Size;
        }

        private double getNpsAtProgress(double progress)
        {
            if (npsValues.Length == 0)
                return 0;

            double effectiveCount = npsValues.Length;
            double baselineLength = displayDurationMs;

            if (kpsAnalysisSourceEndTime > 0 && baselineLength > kpsAnalysisSourceEndTime)
            {
                double expandedCount = Math.Ceiling(npsValues.Length * baselineLength / kpsAnalysisSourceEndTime);
                effectiveCount = expandedCount > int.MaxValue ? int.MaxValue : Math.Max(npsValues.Length, (int)expandedCount);
            }

            int displayCount = (int)Math.Min(effectiveCount, line_graph_display_points);
            int displayIndex = displayCount <= 1
                ? 0
                : (int)Math.Round(Math.Clamp(progress, 0, 1) * (displayCount - 1));
            int sourceIndex = displayCount <= 1
                ? 0
                : (int)Math.Round(displayIndex / (double)(displayCount - 1) * (effectiveCount - 1));

            return sourceIndex < npsValues.Length ? npsValues[sourceIndex] : 0;
        }

        private void updateGraphType()
        {
            lineGraph.Alpha = GraphType.Value == EzNpsGraphType.Line ? 1 : 0;
            geometryDirty = true;
        }

        private void updateLabelVisibility()
        {
            float alpha = ShowLabels.Value ? 1 : 0;
            legend.Alpha = alpha;
            kpsBottomLabel.Alpha = alpha;
            kpsMiddleLabel.Alpha = alpha;
            kpsTopLabel.Alpha = alpha;
            updateScrollVelocityVisibility();
        }

        private void updateScrollVelocityVisibility()
        {
            bool visible = HasVisibleScrollVelocity;
            svLegendItem.Alpha = visible ? 1 : 0;
            float labelAlpha = visible && ShowLabels.Value ? 1 : 0;
            svBottomLabel.Alpha = labelAlpha;
            svMiddleLabel.Alpha = labelAlpha;
            svTopLabel.Alpha = labelAlpha;
            geometryDirty = true;
        }

        private void updateDottedGridVisibility() => geometryDirty = true;

        private void updatePlotColours()
        {
            pressLegendSwatch.Colour = PressColour.Value;
            releaseLegendSwatch.Colour = ReleaseColour.Value;
            svLegendSwatch.Colour = SVColour.Value;
            lineGraph.LineColour = PressColour.Value;
            geometryDirty = true;
        }

        private bool canSeek() => musicController?.TrackLoaded == true && musicController.AllowTrackControl.Value;

        private void seekToProgress(double progress)
        {
            if (!canSeek())
                return;

            var track = musicController!.CurrentTrack;
            double targetTime = Math.Clamp(progress, 0, 1) * displayDurationMs;
            track.Seek(Math.Clamp(targetTime, 0, track.Length));
        }

        private double displayDurationMs
        {
            get
            {
                double duration = Math.Max(kpsBaselineLengthMs, kpsSourceLengthMs);
                duration = Math.Max(duration, svLengthMs);
                duration = Math.Max(duration, chartPlayableEndTime);

                if (musicController?.TrackLoaded == true)
                    duration = Math.Max(duration, musicController.CurrentTrack.Length);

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
                svLayer.Size = expectedSize;
                svVerticalBuffer.Size = expectedSize;
                plotWidth = expectedWidth;
                plotHeight = expectedHeight;
                updateLineGraph();
                geometryDirty = true;
            }

            double duration = displayDurationMs;

            if (Math.Abs(duration - lastDisplayDurationMs) > 0.5)
            {
                lastDisplayDurationMs = duration;
                geometryDirty = true;
                updateLineGraph();
            }

            updatePlaybackProgress(duration);

            if (geometryDirty)
            {
                geometryDirty = false;
                rebuildGeometry();
            }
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

                if (ShowDottedGrid.Value)
                    addGridLines(innerWidth, innerHeight);
                if (GraphType.Value == EzNpsGraphType.Bars)
                    addBars(innerWidth, innerHeight);

                if (HasVisibleScrollVelocity)
                    svPointCount = buildScrollVelocityPoints(innerWidth, innerHeight);
            }

            buildScrollVelocityQuads(svPointCount);
            updateAxisLabels();
            plot.SetGeometry(pressBars, releaseBars, gridLines, PressColour.Value, ReleaseColour.Value, grid_colour);
            Color4 svColour = SVColour.Value;
            svLayer.SetGeometry(svHorizontalQuads, svColour);
            svVerticalLines.SetGeometry(svVerticalQuads, new Color4(svColour.R, svColour.G, svColour.B, 1));
            svVerticalBuffer.Alpha = sv_vertical_opacity * svColour.A;
            svVerticalBuffer.ForceRedraw();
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

            float maxValue = GraphType.Value == EzNpsGraphType.Line && npsValues.Length > 0
                ? (float)npsValues.Max()
                : barMaxValue;

            kpsTopLabel.Text = maxValue > 0 ? formatAxisValue(maxValue) : string.Empty;
            kpsMiddleLabel.Text = maxValue > 0 ? formatAxisValue(maxValue * 0.5f) : string.Empty;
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
            if ((kpsPressValues == null || kpsPressSourceLengthMs <= 0 || kpsPressBucketWidthMs <= 0)
                && (kpsReleaseValues == null || kpsReleaseSourceLengthMs <= 0 || KpsBucketWidthMs <= 0))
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
                float pressValue = getBarValue(kpsPressValues, kpsPressSourceLengthMs, kpsPressBucketWidthMs, i, barCount, barDomain);
                float releaseValue = getBarValue(kpsReleaseValues, kpsReleaseSourceLengthMs, KpsBucketWidthMs, i, barCount, barDomain);
                float maximum = Math.Max(pressValue, releaseValue);

                if (maximum > maxValue)
                    maxValue = maximum;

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

                (float pressHeight, float releaseHeight) = CalculateOverlayBarHeights(pressValue, releaseValue, maxValue, innerHeight);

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
                    float releaseTop = bottom - releaseHeight;

                    releaseBars.Add(new Quad(
                        new Vector2(x0, releaseTop),
                        new Vector2(x1, releaseTop),
                        new Vector2(x0, bottom),
                        new Vector2(x1, bottom)));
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

        internal static (float PressHeight, float ReleaseHeight) CalculateOverlayBarHeights(float pressValue, float releaseValue, float maxValue, float innerHeight)
        {
            if (maxValue <= 0 || innerHeight <= 0)
                return (0, 0);

            float pressHeight = pressValue > 0 ? Math.Max(1f, pressValue / maxValue * innerHeight) : 0;
            float releaseHeight = releaseValue > 0 ? Math.Max(1f, releaseValue / maxValue * innerHeight) : 0;
            return (Math.Min(pressHeight, innerHeight), Math.Min(releaseHeight, innerHeight));
        }

        private static float getBarValue(float[]? values, double sourceLengthMs, double bucketWidthMs, int barIndex, int barCount, double barDomain)
        {
            if (values == null || values.Length == 0 || sourceLengthMs <= 0 || bucketWidthMs <= 0 || barDomain <= 0)
                return 0;

            double t0 = (double)barIndex / barCount * barDomain;
            double t1 = (double)(barIndex + 1) / barCount * barDomain;

            if (t0 >= sourceLengthMs)
                return 0;

            if (t1 > sourceLengthMs)
                t1 = sourceLengthMs;

            if (t1 <= t0)
                return 0;

            int count = values.Length;
            int startIndex = Math.Clamp((int)Math.Floor(t0 / bucketWidthMs), 0, count - 1);
            int endIndex = Math.Clamp((int)Math.Ceiling(t1 / bucketWidthMs) - 1, startIndex, count - 1);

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
            if (!isMouseInsidePlot(e.ScreenSpaceMousePosition) || displayDurationMs <= 0 || (!HasKpsData && !HasVisibleScrollVelocity && !HasLiveNpsData))
                return base.OnHover(e);

            updateHover(e.ScreenSpaceMousePosition);
            hoverRoot.FadeIn(100, Easing.Out);
            return true;
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            if (IsHovered && hoverRoot.Alpha > 0)
            {
                if (!isMouseInsidePlot(e.ScreenSpaceMousePosition))
                {
                    hoverRoot.FadeOut(100, Easing.Out);
                    return true;
                }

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

        private void updateHover(Vector2 screenSpaceMousePosition)
        {
            double duration = displayDurationMs;

            if (duration <= 0)
                return;

            Vector2 plotLocal = plot.ToLocalSpace(screenSpaceMousePosition);
            float innerWidth = Math.Max(0, plotWidth - plot_inset * 2);
            float fraction = innerWidth > 0 ? Math.Clamp((plotLocal.X - plot_inset) / innerWidth, 0f, 1f) : 0f;
            double time = fraction * duration;

            string text = formatTime(time);

            if (GraphType.Value == EzNpsGraphType.Line)
            {
                if (HasLiveNpsData)
                    text += $"  {EzHUDStrings.NPS_READOUT.Format(formatAxisValue((float)getNpsAtProgress(fraction)))}";
            }
            else
            {
                (double tap, double release) = getBarValuesAt(fraction, duration);

                if (!double.IsNaN(tap))
                    text += $"  {EzHUDStrings.NPS_TOOLTIP_TAP.Format(formatAxisValue((float)tap))}";

                if (!double.IsNaN(release))
                    text += $"  {EzHUDStrings.NPS_TOOLTIP_RELEASE.Format(formatAxisValue((float)release))}";
            }

            double sv = HasVisibleScrollVelocity ? getSvAt(time) : double.NaN;
            if (!double.IsNaN(sv))
                text += $"  {EzHUDStrings.NPS_TOOLTIP_SV.Format(sv.ToString("0.##", CultureInfo.InvariantCulture))}";

            hoverText.Text = text;

            Vector2 localPosition = ToLocalSpace(screenSpaceMousePosition);
            hoverLabel.X = Math.Clamp(localPosition.X, 0f, DrawWidth);
            hoverLabel.Y = Math.Clamp(localPosition.Y - 5f, plot_top + 10f, DrawHeight - 2f);
        }

        private (double Tap, double Release) getBarValuesAt(float fraction, double barDomain)
        {
            if ((kpsPressValues == null || kpsPressValues.Length == 0) && (kpsReleaseValues == null || kpsReleaseValues.Length == 0))
                return (double.NaN, double.NaN);

            if (barDomain <= 0)
                return (double.NaN, double.NaN);

            float innerWidth = Math.Max(0, plotWidth - plot_inset * 2);
            int barCount = CalculateBarLayout(innerWidth).Count;
            int barIndex = Math.Clamp((int)Math.Floor(fraction * barCount), 0, barCount - 1);

            float press = getBarValue(kpsPressValues, kpsPressSourceLengthMs, kpsPressBucketWidthMs, barIndex, barCount, barDomain);
            float release = getBarValue(kpsReleaseValues, kpsReleaseSourceLengthMs, KpsBucketWidthMs, barIndex, barCount, barDomain);
            return (press, release);
        }

        private bool isMouseInsidePlot(Vector2 screenSpacePosition)
        {
            Vector2 local = plot.ToLocalSpace(screenSpacePosition);
            return local.X >= plot_inset && local.X <= plotWidth - plot_inset
                                         && local.Y >= plot_inset && local.Y <= plotHeight - plot_inset;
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

        internal static KpsSeriesData BuildKpsSeries(IBeatmap beatmap, double endTimeMs, double rate = 1, CancellationToken cancellationToken = default, bool includePress = true)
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

            var pressTimes = includePress ? new List<double>(hitObjects.Count) : null;
            var releaseTimes = new List<double>();

            for (int i = 0; i < hitObjects.Count; i++)
            {
                if ((i & 0xFF) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                pressTimes?.Add(hitObjects[i].StartTime);

                if (hitObjects[i] is IHasColumn && hitObjects[i] is IHasDuration duration && duration.EndTime > hitObjects[i].StartTime)
                    releaseTimes.Add(duration.EndTime);
            }

            pressTimes?.Sort();
            releaseTimes.Sort();

            var pressBuckets = new List<double>(pressTimes == null ? 0 : bucketCount);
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

                if (pressTimes != null)
                {
                    while (pressIndex < pressTimes.Count && pressTimes[pressIndex] < bucketStart)
                        pressIndex++;

                    int pressStart = pressIndex;

                    while (pressIndex < pressTimes.Count && pressTimes[pressIndex] <= bucketEnd)
                        pressIndex++;

                    pressBuckets.Add((pressIndex - pressStart) / bucketWidthSeconds * rate);
                }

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

            private Color4 pressBarColour;
            private Color4 releaseBarColour;
            private Color4 gridColour;
            private ulong geometryVersion;

            public void SetGeometry(List<Quad> pressBars,
                                    List<Quad> releaseBars,
                                    List<Quad> gridLines,
                                    Color4 pressBarColour,
                                    Color4 releaseBarColour,
                                    Color4 gridColour)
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

                this.pressBarColour = pressBarColour;
                this.releaseBarColour = releaseBarColour;
                this.gridColour = gridColour;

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

                private Color4 pressBarColour;
                private Color4 releaseBarColour;
                private Color4 gridColour;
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

                    pressBarColour = source.pressBarColour;
                    releaseBarColour = source.releaseBarColour;
                    gridColour = source.gridColour;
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

                    if (pressBarCount == 0 && releaseBarCount == 0 && gridCount == 0)
                        return;

                    float inheritedAlpha = DrawColourInfo.Colour.MaxAlpha;

                    if (inheritedAlpha <= 0.001f)
                        return;

                    renderer.PushLocalMatrix(DrawInfo.Matrix);

                    drawSolidQuads(renderer, pressBarQuads, pressBarCount, applyAlpha(pressBarColour, inheritedAlpha));
                    drawSolidQuads(renderer, releaseBarQuads, releaseBarCount, applyAlpha(releaseBarColour, inheritedAlpha));
                    drawSolidQuads(renderer, gridQuads, gridCount, applyAlpha(gridColour, inheritedAlpha));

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

        private partial class ScrollVelocityLayer : Drawable
        {
            private Quad[] horizontalQuads = Array.Empty<Quad>();
            private int horizontalQuadCount;
            private Color4 svColour;
            private ulong geometryVersion;

            public void SetGeometry(List<Quad> horizontal, Color4 colour)
            {
                copy(horizontal, ref horizontalQuads);
                horizontalQuadCount = horizontal.Count;
                svColour = colour;

                geometryVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new ScrollVelocityDrawNode(this);

            private static void copy(List<Quad> source, ref Quad[] destination)
            {
                if (destination.Length < source.Count)
                    Array.Resize(ref destination, source.Count);

                source.CopyTo(destination);
            }

            private class ScrollVelocityDrawNode : DrawNode
            {
                private readonly ScrollVelocityLayer source;
                private Quad[] horizontalQuads = Array.Empty<Quad>();
                private int horizontalQuadCount;
                private Color4 svColour;
                private ulong geometryVersion;

                public ScrollVelocityDrawNode(ScrollVelocityLayer source)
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
                    horizontalQuadCount = source.horizontalQuadCount;
                    copy(source.horizontalQuads, ref horizontalQuads, horizontalQuadCount);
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

                    if (horizontalQuadCount == 0)
                        return;

                    float inheritedAlpha = DrawColourInfo.Colour.MaxAlpha;

                    if (inheritedAlpha <= 0.001f)
                        return;

                    renderer.PushLocalMatrix(DrawInfo.Matrix);

                    EzSoftStroke.Draw(renderer, renderer.WhitePixel, horizontalQuads.AsSpan(0, horizontalQuadCount), applyAlpha(svColour, inheritedAlpha));

                    renderer.PopLocalMatrix();
                }

                private static Color4 applyAlpha(Color4 colour, float alpha)
                    => new Color4(colour.R, colour.G, colour.B, colour.A * alpha);
            }
        }

        private partial class VerticalScrollVelocityLayer : Drawable
        {
            private Quad[] quads = Array.Empty<Quad>();
            private int quadCount;
            private Color4 colour;
            private ulong geometryVersion;

            public void SetGeometry(List<Quad> quads, Color4 colour)
            {
                if (this.quads.Length < quads.Count)
                    Array.Resize(ref this.quads, quads.Count);

                quads.CopyTo(this.quads);
                quadCount = quads.Count;
                this.colour = colour;

                geometryVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new VerticalScrollVelocityDrawNode(this);

            private class VerticalScrollVelocityDrawNode : DrawNode
            {
                private readonly VerticalScrollVelocityLayer source;
                private Quad[] quads = Array.Empty<Quad>();
                private int quadCount;
                private Color4 colour;
                private ulong geometryVersion;

                public VerticalScrollVelocityDrawNode(VerticalScrollVelocityLayer source)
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
                    quadCount = source.quadCount;

                    if (quads.Length < quadCount)
                        Array.Resize(ref quads, quadCount);

                    Array.Copy(source.quads, quads, quadCount);
                    colour = source.colour;
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    if (quadCount == 0)
                        return;

                    renderer.PushLocalMatrix(DrawInfo.Matrix);
                    EzSoftStroke.Draw(renderer, renderer.WhitePixel, quads.AsSpan(0, quadCount), colour);
                    renderer.PopLocalMatrix();
                }
            }
        }

        private partial class SeekLayer : Drawable
        {
            private bool handleClick;

            public Func<bool>? CanSeek { get; set; }

            public Action<double>? SeekRequested { get; set; }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                handleClick = e.Button == MouseButton.Left && CanSeek?.Invoke() == true;
                return handleClick || base.OnMouseDown(e);
            }

            protected override bool OnDragStart(DragStartEvent e)
            {
                if (e.Button != MouseButton.Left || CanSeek?.Invoke() != true)
                    return false;

                Vector2 delta = e.MouseDownPosition - e.MousePosition;

                if (Math.Abs(delta.X) < Math.Abs(delta.Y))
                {
                    handleClick = false;
                    return false;
                }

                handleClick = false;
                seek(e.ScreenSpaceMousePosition);
                return true;
            }

            protected override void OnDrag(DragEvent e) => seek(e.ScreenSpaceMousePosition);

            protected override bool OnClick(ClickEvent e)
            {
                if (!handleClick || e.Button != MouseButton.Left)
                    return base.OnClick(e);

                handleClick = false;
                seek(e.ScreenSpaceMousePosition);
                return true;
            }

            private void seek(Vector2 screenSpacePosition)
            {
                if (DrawWidth <= 0 || CanSeek?.Invoke() != true)
                    return;

                double progress = Math.Clamp(ToLocalSpace(screenSpacePosition).X / DrawWidth, 0, 1);
                SeekRequested?.Invoke(progress);
            }
        }
    }
}
