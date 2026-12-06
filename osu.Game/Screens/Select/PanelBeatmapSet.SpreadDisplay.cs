// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmapSet
    {
        public partial class SpreadDisplay : OsuAnimatedButton
        {
            internal double MaxUpdateSubtreeMsForTest { get; private set; }
            internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }
            internal double MaxBeatmapSetUpdateMsForTest { get; private set; }
            internal long MaxBeatmapSetUpdateAtTimestampForTest { get; private set; }
            internal double MaxSpreadFlowUpdateSubtreeMsForTest => flow.MaxUpdateSubtreeMsForTest;
            internal long MaxSpreadFlowUpdateSubtreeAtTimestampForTest => flow.MaxUpdateSubtreeAtTimestampForTest;

            internal bool IsInitialSpreadContentReady => isInitialSpreadContentReady;

            internal bool InitialContentReadyForTest
                => isInitialSpreadContentReady
                   && flow.Count == initialContentDrawableCountForTest;

            internal int InitialContentDrawableCountForTest => flow.Count;
            internal int InitialContentRulesetIconCountForTest => flow.Count(drawable => drawable is SpriteIcon);
            internal int InitialContentDifficultyMarkerCountForTest => flow.Count(drawable => drawable is Circle);

            public Bindable<BeatmapSetInfo?> BeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

            public IBindable<HashSet<BeatmapInfo>?> VisibleBeatmaps { get; } = new Bindable<HashSet<BeatmapInfo>?>();

            public BindableBool Expanded { get; } = new BindableBool();

            protected override Colour4 DimColour => Colour4.White;

            private readonly IBindable<BeatmapSetInfo?> scopedBeatmapSet = new Bindable<BeatmapSetInfo?>();
            private readonly Bindable<bool> showConvertedBeatmaps = new Bindable<bool>();

            private const double transition_duration = 200;

            [Resolved]
            private ISongSelect? songSelect { get; set; }

            [Resolved]
            private Bindable<RulesetInfo> ruleset { get; set; } = null!;

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            [Resolved]
            private RulesetStore rulesets { get; set; } = null!;

            private MeasuredFlowContainer flow = null!;
            private SpriteIcon icon = null!;
            private bool initialContentAwaitingUpdate;
            private bool isInitialSpreadContentReady;
            private int initialContentDrawableCountForTest;
            private int contentGeneration;
            private bool initialContentPopulationScheduled;

            public SpreadDisplay()
            {
                AutoSizeAxes = Axes.X;
                Height = 14;
                Content.CornerRadius = CORNER_RADIUS / 2;
            }

            internal void ResetPerformanceMeasurementsForTest()
            {
                MaxUpdateSubtreeMsForTest = 0;
                MaxUpdateSubtreeAtTimestampForTest = 0;
                MaxBeatmapSetUpdateMsForTest = 0;
                MaxBeatmapSetUpdateAtTimestampForTest = 0;
                flow.ResetMeasurementForTest();
            }

            public override bool UpdateSubTree()
            {
                long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                bool updated = base.UpdateSubTree();

                if (initialContentAwaitingUpdate
                    && !initialContentPopulationScheduled
                    && (flow.Count == 0 || flow.All(drawable => drawable.IsLoaded)))
                {
                    initialContentAwaitingUpdate = false;
                    flow.FadeIn(transition_duration, Easing.OutQuint);
                    markInitialSpreadContentReady();
                }

                if (updateStart == 0)
                    return updated;

                long updateEnd = Stopwatch.GetTimestamp();
                double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

                if (updateMs > MaxUpdateSubtreeMsForTest)
                {
                    MaxUpdateSubtreeMsForTest = updateMs;
                    MaxUpdateSubtreeAtTimestampForTest = updateEnd;
                }

                return updated;
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager configManager)
            {
                Add(new FillFlowContainer
                {
                    AutoSizeAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(5),
                    Padding = new MarginPadding { Horizontal = 5 },
                    Children = new Drawable[]
                    {
                        flow = new MeasuredFlowContainer
                        {
                            AutoSizeAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(1),
                        },
                        icon = new SpriteIcon
                        {
                            Size = new Vector2(12),
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = FontAwesome.Solid.Eye,
                            Alpha = 0,
                        }
                    }
                });

                if (songSelect != null)
                    scopedBeatmapSet.BindTo(songSelect.ScopedBeatmapSet);

                configManager.BindWith(OsuSetting.ShowConvertedBeatmaps, showConvertedBeatmaps);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                BeatmapSet.BindValueChanged(_ => updateBeatmapSet());
                VisibleBeatmaps.BindValueChanged(_ => updateBeatmapSet());
                showConvertedBeatmaps.BindValueChanged(_ => updateBeatmapSet(), true);
                Expanded.BindValueChanged(_ => updateEnabled());
                scopedBeatmapSet.BindValueChanged(_ => updateEnabled(), true);
                scopedBeatmapSet.BindDisabledChanged(_ => updateEnabled(), true);
                Enabled.BindValueChanged(_ => updateAppearance(), true);
                FinishTransforms(true);
            }

            private void updateBeatmapSet()
            {
                if (BeatmapSet.Value == null)
                {
                    resetInitialSpreadContentReady();
                    updateBeatmapSetContent();
                    return;
                }

                long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                updateBeatmapSetContent();

                if (updateStart == 0)
                    return;

                long updateEnd = Stopwatch.GetTimestamp();
                double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

                if (updateMs > MaxBeatmapSetUpdateMsForTest)
                {
                    MaxBeatmapSetUpdateMsForTest = updateMs;
                    MaxBeatmapSetUpdateAtTimestampForTest = updateEnd;
                }
            }

            private void updateBeatmapSetContent()
            {
                if (BeatmapSet.Value == null)
                {
                    contentGeneration++;
                    resetInitialSpreadContentReady();
                    initialContentAwaitingUpdate = false;
                    initialContentPopulationScheduled = false;
                    Action = null;
                    flow.ClearTransforms();
                    flow.Clear();
                    this.FadeOut(transition_duration, Easing.OutQuint);
                    return;
                }

                int generation = ++contentGeneration;
                BeatmapSetInfo beatmapSet = BeatmapSet.Value;
                resetInitialSpreadContentReady();
                initialContentAwaitingUpdate = false;
                initialContentPopulationScheduled = true;
                Action = null;
                flow.ClearTransforms();
                flow.Clear();

                RulesetInfo currentRuleset = ruleset.Value;
                bool showConverted = showConvertedBeatmaps.Value;
                HashSet<BeatmapInfo>? visibleBeatmaps = VisibleBeatmaps.Value;
                List<Drawable> content = createInitialContent(beatmapSet, currentRuleset, showConverted, visibleBeatmaps);
                this.FadeTo(content.Count > 0 ? 1 : 0, transition_duration, Easing.OutQuint);

                Action = content.Count > 0 ? () => songSelect?.ScopeToBeatmapSet(beatmapSet) : null;

                if (CarouselTestConfiguration.DeferInitialSpreadContentForTest)
                {
                    scheduleInitialContentPopulation(generation, () =>
                    {
                        flow.AddRange(content);
                        updateEnabled();
                    });
                }
                else
                {
                    initialContentPopulationScheduled = false;
                    initialContentAwaitingUpdate = content.Count > 0;
                    flow.AddRange(content);
                    updateEnabled();
                }

                if (content.Count == 0)
                {
                    initialContentPopulationScheduled = false;
                    initialContentAwaitingUpdate = false;
                    markInitialSpreadContentReady();
                }

                updateEnabled();
            }

            private void resetInitialSpreadContentReady()
            {
                isInitialSpreadContentReady = false;
            }

            private void markInitialSpreadContentReady()
            {
                isInitialSpreadContentReady = true;

                if (CarouselTestConfiguration.TrackContentReadinessForTest)
                    initialContentDrawableCountForTest = flow.Count;
            }

            private List<Drawable> createInitialContent(BeatmapSetInfo beatmapSet, RulesetInfo currentRuleset, bool showConverted, HashSet<BeatmapInfo>? visibleBeatmaps)
            {
                const int max_difficulties_before_collapsing = 12;

                var beatmaps = beatmapSet.Beatmaps
                                         .Where(b => b.AllowGameplayWithRuleset(currentRuleset, showConverted))
                                         .ToList();

                List<Drawable> content = new List<Drawable>();

                if (beatmaps.Count == 0)
                    return content;

                bool showVisible = visibleBeatmaps == null || visibleBeatmaps.Count <= max_difficulties_before_collapsing;
                bool showHidden = beatmaps.Count <= max_difficulties_before_collapsing;

                var beatmapsByRuleset = beatmaps.GroupBy(beatmap => beatmap.Ruleset.OnlineID).OrderBy(group => group.Key);

                foreach (var rulesetGrouping in beatmapsByRuleset)
                {
                    int rulesetId = rulesetGrouping.Key;
                    var rulesetIcon = rulesets.GetRuleset(rulesetId)?.CreateInstance().CreateIcon() ?? new SpriteIcon { Icon = FontAwesome.Regular.QuestionCircle };
                    content.Add(rulesetIcon.With(i =>
                    {
                        i.Size = new Vector2(14);
                        i.Anchor = i.Origin = Anchor.CentreLeft;
                        i.Margin = new MarginPadding { Left = content.Count > 0 ? 9 : 0 };
                    }));

                    int overflowVisible = 0;
                    int overflowHidden = 0;
                    bool? lastBeatmapVisible = null;

                    foreach (var beatmap in rulesetGrouping.OrderBy(beatmap => beatmap.StarRating))
                    {
                        bool visible = visibleBeatmaps?.Contains(beatmap) != false;

                        if ((visible && showVisible) || (!visible && showHidden))
                        {
                            var circle = new Circle
                            {
                                Size = visible ? new Vector2(7, 12) : new Vector2(5, 10),
                                Alpha = visible ? 1 : 0.5f,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Colour = colours.ForStarDifficulty(beatmap.StarRating),
                                Margin = new MarginPadding { Left = lastBeatmapVisible != null && lastBeatmapVisible != visible ? 1 : 0 }
                            };
                            content.Add(circle);

                            lastBeatmapVisible = visible;
                        }
                        else
                        {
                            if (visible)
                                overflowVisible++;
                            else
                                overflowHidden++;
                        }
                    }

                    if (overflowVisible > 0)
                    {
                        content.Add(new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.Style.Caption2,
                            Text = overflowVisible.ToLocalisableString(),
                        });
                    }

                    if (overflowHidden > 0)
                    {
                        content.Add(new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.Style.Caption2,
                            Text = LocalisableString.Interpolate($@"+{overflowHidden}"),
                            Alpha = 0.7f,
                        });
                    }
                }

                return content;
            }

            private void scheduleInitialContentPopulation(int generation, Action populate)
            {
                bool populateIfCurrent()
                {
                    if (IsDisposed || generation != contentGeneration)
                        return false;

                    initialContentPopulationScheduled = false;
                    initialContentAwaitingUpdate = true;
                    populate();
                    return true;
                }

                Scheduler.AddOnce(() => populateIfCurrent());
            }

            private void updateEnabled()
            {
                Enabled.Value = Expanded.Value && !scopedBeatmapSet.Disabled && scopedBeatmapSet.Value == null;
            }

            private sealed partial class MeasuredFlowContainer : FillFlowContainer
            {
                internal double MaxUpdateSubtreeMsForTest { get; private set; }
                internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }

                internal void ResetMeasurementForTest()
                {
                    MaxUpdateSubtreeMsForTest = 0;
                    MaxUpdateSubtreeAtTimestampForTest = 0;
                }

                public override bool UpdateSubTree()
                {
                    long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                    bool updated = base.UpdateSubTree();

                    if (updateStart == 0)
                        return updated;

                    long updateEnd = Stopwatch.GetTimestamp();
                    double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

                    if (updateMs > MaxUpdateSubtreeMsForTest)
                    {
                        MaxUpdateSubtreeMsForTest = updateMs;
                        MaxUpdateSubtreeAtTimestampForTest = updateEnd;
                    }

                    return updated;
                }
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (!Enabled.Value)
                    return false;

                base.OnMouseDown(e);
                return true;
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!Enabled.Value)
                    return false;

                // this is a crude workaround with an issue with `OsuAnimatedButton` that isn't easily fixable.
                // the issue is that when wanting to turn off the hover layer upon click, `HoverColour` can be set to a transparent colour,
                // *but* this has to happen *before* `base.OnClick()`.
                // this is because `base.OnClick()` uses `FlashColour()` to flash the button on click,
                // but that `FlashColour()` call implicitly copies `hoverColour` *at the point of call* into the transform that ends the flash.
                updateAppearance(false);
                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateAppearance();

                if (!Enabled.Value)
                    return false;

                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateAppearance();

                if (!Enabled.Value)
                    return;

                base.OnHoverLost(e);
            }

            private void updateAppearance(bool? isInteractable = null)
            {
                isInteractable ??= Enabled.Value && IsHovered;

                HoverColour = isInteractable.Value ? Colour4.White.Opacity(0.1f) : Colour4.Transparent;
                icon.FadeTo(isInteractable.Value ? 1 : 0, transition_duration, Easing.OutQuint);
            }
        }
    }
}
