// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Input;

namespace osu.Game.EzOsuGame.UserInterface
{
    /// <summary>
    /// 难度卡底部标签行：当前 readout 的主要技能轴 / 视频 / 故事版 / 用户标签。
    /// Video/Storyboard 标记由 <see cref="BeatmapUpdater"/> 写入 <see cref="BeatmapInfo"/>，此处只读 Realm 字段。
    /// 技能轴标签按 <see cref="EzRulesetReadout.Selected"/> 选择的轴系统排序；高差异转换 mod 仅对可见面板即时复算。
    /// </summary>
    public partial class EzDisplayTag : CompositeDrawable
    {
        private const int max_visible_tags = 10;
        private const float tag_corner_radius = EzUIStyleV1.CORNER_RADIUS_CHIP;

        private readonly FillFlowContainer tagFlow;

        private ScheduledDelegate? scheduledTagUpdate;
        private CancellationTokenSource? skillTagCancellationSource;
        private int skillTagRequestId;
        private SkillTagRequestKey? pendingOrActiveSkillTagRequest;
        private SkillTagRequestKey? completedSkillTagRequest;
        private bool skillTagRefreshRequested;
        private string? displayedBeatmapHash;
        private EzSkillTag[] displayedSkillTags = [];
        private Bindable<string>? analysisSystemSelection;

        [Resolved(canBeNull: true)]
        private Bindable<EzRadarDisplayMode>? rightRadarModeForSkillTags { get; set; }

        private bool altHighlightActive;
        private bool panelVisible;

        private BeatmapInfo? beatmap;

        public bool PanelVisible
        {
            get => panelVisible;
            set
            {
                if (panelVisible == value)
                    return;

                panelVisible = value;

                if (panelVisible)
                    scheduleTagUpdate();
                else
                    cancelPendingSkillTagRequest();
            }
        }

        public BeatmapInfo? Beatmap
        {
            get => beatmap;
            set
            {
                if (beatmap != null && beatmap.Equals(value))
                    return;

                beatmap = value;
                skillTagRequestId++;

                SkillTagRequestKey? request = IsLoaded ? getCurrentSkillTagRequest() : null;

                if (beatmap == null || !IsLoaded || request != completedSkillTagRequest)
                {
                    completedSkillTagRequest = null;
                    replaceDisplayedTags(beatmap?.Hash, []);
                }
                else
                {
                    rebuildTagFlow(displayedSkillTags);
                }

                scheduleTagUpdate();
            }
        }

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved(canBeNull: true)]
        private EzAnalysisCache? analysisCache { get; set; }

        [Resolved(canBeNull: true)]
        private EzSkillProvider? skillProvider { get; set; }

        [Resolved]
        private EzConfigStore ezConfigStore { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private IBindable<IReadOnlyList<Mod>>? mods { get; set; }

        public EzDisplayTag()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            tagFlow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3, 0),
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            };

            InternalChild = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Children = new Drawable[]
                {
                    tagFlow,
                },
            };
        }

        private void scheduleTagUpdate(bool forceRefresh = false)
        {
            if (!IsLoaded)
                return;

            SkillTagRequestKey? request = getCurrentSkillTagRequest();

            if (request == null)
            {
                cancelPendingSkillTagRequest();
                completedSkillTagRequest = null;
                replaceDisplayedTags(null, []);
                return;
            }

            if (!panelVisible)
                return;

            if (request == pendingOrActiveSkillTagRequest && (scheduledTagUpdate != null || skillTagCancellationSource != null))
            {
                if (forceRefresh && scheduledTagUpdate == null)
                    skillTagRefreshRequested = true;

                return;
            }

            if (!forceRefresh && request == completedSkillTagRequest)
                return;

            cancelPendingSkillTagRequest();
            int requestId = ++skillTagRequestId;
            pendingOrActiveSkillTagRequest = request;

            scheduledTagUpdate = Scheduler.AddDelayed(() =>
            {
                updateTags(requestId, request.Value);
                scheduledTagUpdate = null;
            }, beatmap != null ? 50 : 0);
        }

        private void cancelPendingSkillTagRequest()
        {
            skillTagRequestId++;
            scheduledTagUpdate?.Cancel();
            scheduledTagUpdate = null;
            pendingOrActiveSkillTagRequest = null;
            skillTagRefreshRequested = false;
            cancelSkillTagCalculation();
        }

        private void cancelSkillTagCalculation()
        {
            var cancellationSource = Interlocked.Exchange(ref skillTagCancellationSource, null);

            if (cancellationSource == null)
                return;

            try
            {
                cancellationSource.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The worker disposes the source after it no longer uses the token.
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            analysisSystemSelection = ezConfig.GetBindable<string>(Ez2Setting.AnalysisSystemSelection);
            if (rightRadarModeForSkillTags != null)
                rightRadarModeForSkillTags.ValueChanged += onRightRadarModeChanged;
            else
                analysisSystemSelection.BindValueChanged(_ => scheduleTagUpdate());

            if (skillProvider != null)
                skillProvider.SongSelectSkillFiltersInvalidated += onSongSelectSkillDataInvalidated;

            scheduleTagUpdate();
            EzDisplayTagAltHighlight.ActiveChanged += onAltHighlightChanged;
            onAltHighlightChanged(EzDisplayTagAltHighlight.Active);
        }

        /// <summary>Re-resolves skill chips after the mods change on a visible panel.</summary>
        public void RefreshSkillTags()
        {
            if (panelVisible)
                scheduleTagUpdate();
        }

        /// <summary>Refreshes skill chips after the visible panel's analysis result changes.</summary>
        internal void RefreshSkillTagsForAnalysis()
        {
            if (panelVisible)
                scheduleTagUpdate(forceRefresh: true);
        }

        private void onRightRadarModeChanged(ValueChangedEvent<EzRadarDisplayMode> _) => scheduleTagUpdate();

        private void onSongSelectSkillDataInvalidated() => Schedule(() =>
        {
            if (panelVisible)
                scheduleTagUpdate(forceRefresh: true);
        });

        private void onAltHighlightChanged(bool active)
        {
            if (altHighlightActive == active)
                return;

            altHighlightActive = active;

            foreach (var tag in tagFlow.Children)
            {
                if (tag is SimpleTag simpleTag)
                    simpleTag.SetAltHighlight(altHighlightActive);
                else if (tag is IconTag iconTag)
                    iconTag.SetAltHighlight(altHighlightActive);
                else if (tag is SkillChipTag skillTag)
                    skillTag.SetAltHighlight(altHighlightActive);
            }
        }

        private SkillTagRequestKey? getCurrentSkillTagRequest()
        {
            if (beatmap == null)
                return null;

            int rulesetOnlineId = beatmap.Ruleset.OnlineID;
            EzAnalysisSystem readoutSystem = EzRulesetReadout.Selected(rulesetOnlineId)?.SkillAxisSystem ?? EzAnalysisSystem.None;
            EzRadarDisplayMode? wedgeRadarMode = rightRadarModeForSkillTags?.Value;
            EzAnalysisSystem skillAxisSystem = wedgeRadarMode.SkillAxisSystemForSkillTag(rulesetOnlineId, readoutSystem);
            IReadOnlyList<Mod>? activeMods = mods?.Value;
            bool useModdedLiveAxes = panelVisible && hasHighDifferenceConversionMods(activeMods);
            int modsSignature = useModdedLiveAxes ? EzAnalysisLookupCache.ComputeModsSignature(activeMods) : 0;

            return new SkillTagRequestKey(beatmap.Hash, rulesetOnlineId, skillAxisSystem, useModdedLiveAxes, modsSignature);
        }

        private void updateTags(int requestId, SkillTagRequestKey request)
        {
            var target = beatmap;
            if (target == null || requestId != skillTagRequestId || getCurrentSkillTagRequest() != request)
                return;

            var cache = analysisCache;
            string hash = request.BeatmapHash;
            int rulesetOnlineId = request.RulesetOnlineId;
            EzAnalysisSystem skillAxisSystem = request.SkillAxisSystem;
            IReadOnlyList<Mod>? activeMods = mods?.Value;
            bool useModdedLiveAxes = request.UseModdedLiveAxes;

            if (cache == null || skillAxisSystem == EzAnalysisSystem.None || string.IsNullOrEmpty(hash))
            {
                pendingOrActiveSkillTagRequest = null;
                completedSkillTagRequest = request;
                replaceDisplayedTags(hash, []);
                return;
            }

            var detachedTarget = target.Detach();
            var cancellationSource = new CancellationTokenSource();
            skillTagCancellationSource = cancellationSource;

            Task.Run(() => getSkillAxisTagsAsync(cache, detachedTarget, skillAxisSystem, rulesetOnlineId, activeMods, useModdedLiveAxes,
                cancellationSource.Token), cancellationSource.Token).ContinueWith(t =>
            {
                cancellationSource.Dispose();

                if (t.IsCanceled)
                    return;

                EzSkillTag[] cachedTags = t.Status == TaskStatus.RanToCompletion ? t.GetResultSafely() : [];

                Schedule(() =>
                {
                    Interlocked.CompareExchange(ref skillTagCancellationSource, null, cancellationSource);

                    if (!isCurrent(requestId, hash))
                        return;

                    pendingOrActiveSkillTagRequest = null;
                    completedSkillTagRequest = request;
                    replaceDisplayedTags(hash, cachedTags);

                    if (!skillTagRefreshRequested)
                        return;

                    skillTagRefreshRequested = false;
                    scheduleTagUpdate(forceRefresh: true);
                });
            }, CancellationToken.None);
        }

        private void replaceDisplayedTags(string? hash, EzSkillTag[] tags)
        {
            bool beatmapChanged = !string.Equals(displayedBeatmapHash, hash, StringComparison.Ordinal);
            bool tagsChanged = !displayedSkillTags.SequenceEqual(tags);

            if (!beatmapChanged && !tagsChanged)
                return;

            displayedBeatmapHash = hash;

            if (tagsChanged)
                displayedSkillTags = tags;

            rebuildTagFlow(displayedSkillTags);
        }

        private bool hasHighDifferenceConversionMods(IReadOnlyList<Mod>? activeMods)
            => activeMods is { Count: > 0 }
               && ezConfigStore.ModImpactUnit.GetRelevantMods(activeMods, LeaderboardModFilter.Conversion).Length > 0;

        private static async Task<EzSkillTag[]> getSkillAxisTagsAsync(
            EzAnalysisCache cache,
            BeatmapInfo beatmap,
            EzAnalysisSystem system,
            int rulesetOnlineId,
            IReadOnlyList<Mod>? activeMods,
            bool useModdedLiveAxes,
            CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                bool useLnSkillAxes = shouldUseLnSkillAxes(cache, beatmap, system, rulesetOnlineId, out double holdRatio, out int keyCount);

                if (useModdedLiveAxes && cache.TryGet(beatmap, activeMods) is { } live)
                    return getTagsFromAnalysis(system, rulesetOnlineId, live, useLnSkillAxes, holdRatio, keyCount);

                return useLnSkillAxes
                    ? await getStoredLnSkillTagsAsync(cache, beatmap.Hash, rulesetOnlineId, holdRatio, keyCount, cancellationToken).ConfigureAwait(false)
                    : await getStoredSkillTagsAsync(cache, beatmap.Hash, system, rulesetOnlineId, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return [];
            }
        }

        private static bool shouldUseLnSkillAxes(EzAnalysisCache cache, BeatmapInfo beatmap, EzAnalysisSystem system, int rulesetOnlineId, out double holdRatio, out int keyCount)
        {
            holdRatio = 0;
            keyCount = 0;

            if (rulesetOnlineId != EzLocalProfileConstants.MANIA_RULESET_ID || system != EzAnalysisSystem.Mina)
                return false;

            EzPersistedChartDan? persistedChartDan = null;

            if ((int)Math.Round(beatmap.Difficulty.CircleSize) <= 0)
                cache.TryGetPersistedChartDan(beatmap, out persistedChartDan);

            return EzLnSkillRadar.ShouldUseLnAxes(beatmap, persistedChartDan, out holdRatio, out keyCount);
        }

        private static async Task<EzSkillTag[]> getStoredLnSkillTagsAsync(
            EzAnalysisCache cache,
            string beatmapHash,
            int rulesetOnlineId,
            double holdRatio,
            int keyCount,
            CancellationToken cancellationToken)
        {
            string[] axisIds = EzManiaLNAxisExtensions.All.Select(static axis => axis.ToId()).ToArray();
            var values = await cache.GetBeatmapSkillAxesForTagAsync(beatmapHash, EzAnalysisSystem.CSI, rulesetOnlineId, axisIds, cancellationToken).ConfigureAwait(false);
            return EzSkillTagUtil.FromLnAxes(values, holdRatio, keyCount).ToArray();
        }

        private static async Task<EzSkillTag[]> getStoredSkillTagsAsync(
            EzAnalysisCache cache,
            string beatmapHash,
            EzAnalysisSystem system,
            int rulesetOnlineId,
            CancellationToken cancellationToken)
        {
            var axisIds = EzSkillTagUtil.AxisIds(system, rulesetOnlineId);
            var values = await cache.GetBeatmapSkillAxesForTagAsync(beatmapHash, system, rulesetOnlineId, axisIds, cancellationToken).ConfigureAwait(false);
            return EzSkillTagUtil.FromAxes(system, rulesetOnlineId, values).ToArray();
        }

        private static EzSkillTag[] getTagsFromAnalysis(
            EzAnalysisSystem system,
            int rulesetOnlineId,
            in EzAnalysisResult analysis,
            bool useLnSkillAxes,
            double holdRatio,
            int keyCount)
            => useLnSkillAxes
                ? EzSkillTagUtil.FromLnAxes(analysis.AxesOf(EzAnalysisSystem.CSI), holdRatio, keyCount).ToArray()
                : EzSkillTagUtil.FromAnalysis(system, rulesetOnlineId, analysis).ToArray();

        private bool isCurrent(int requestId, string hash)
            => requestId == skillTagRequestId
               && panelVisible
               && beatmap != null
               && string.Equals(beatmap.Hash, hash, StringComparison.Ordinal);

        private readonly record struct SkillTagRequestKey(
            string BeatmapHash,
            int RulesetOnlineId,
            EzAnalysisSystem SkillAxisSystem,
            bool UseModdedLiveAxes,
            int ModsSignature);

        private void rebuildTagFlow(IReadOnlyList<EzSkillTag> skillTags)
        {
            tagFlow.Clear();

            if (beatmap == null)
                return;

            int remaining = max_visible_tags;

            var prominentTags = EzSkillTagUtil.SelectProminent(skillTags, EzSkillTagUtil.MAX_PROMINENT_TAGS);

            for (int index = 0; index < prominentTags.Count; index++)
            {
                if (remaining <= 0)
                    break;

                var tag = prominentTags[index];
                var skillTag = new SkillChipTag(tag.Chip, index == 0)
                {
                    Action = () => songSelect?.AddToSearch($@"skill:{tag.Id}"),
                };
                tagFlow.Add(skillTag);
                skillTag.SetAltHighlight(altHighlightActive);
                remaining--;
            }

            if (beatmap.HasVideo == true && remaining > 0)
            {
                var icon = new IconTag(FontAwesome.Solid.Film, BeatmapsetsStrings.ShowInfoVideo)
                {
                    Action = () => songSelect?.AddToSearch(@"video:true"),
                };
                tagFlow.Add(icon);
                icon.SetAltHighlight(altHighlightActive);
                remaining--;
            }

            if (beatmap.HasStoryboard == true && remaining > 0)
            {
                var icon = new IconTag(FontAwesome.Solid.Image, BeatmapsetsStrings.ShowInfoStoryboard)
                {
                    Action = () => songSelect?.AddToSearch(@"storyboard:true"),
                };
                tagFlow.Add(icon);
                icon.SetAltHighlight(altHighlightActive);
                remaining--;
            }

            foreach (string tag in beatmap.Metadata.UserTags.Take(remaining))
            {
                var simpleTag = new SimpleTag(tag)
                {
                    Action = () => songSelect?.AddToSearch($@"tag=""{tag}""!"),
                };
                tagFlow.Add(simpleTag);
                simpleTag.SetAltHighlight(altHighlightActive);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (isDisposing)
            {
                EzDisplayTagAltHighlight.ActiveChanged -= onAltHighlightChanged;
                if (rightRadarModeForSkillTags != null)
                    rightRadarModeForSkillTags.ValueChanged -= onRightRadarModeChanged;

                if (skillProvider != null)
                    skillProvider.SongSelectSkillFiltersInvalidated -= onSongSelectSkillDataInvalidated;

                analysisSystemSelection?.UnbindAll();
                analysisSystemSelection = null;
                scheduledTagUpdate?.Cancel();
                scheduledTagUpdate = null;
                cancelSkillTagCalculation();
                skillTagRequestId++;
                beatmap = null;
            }
        }

        private partial class SkillChipTag : OsuClickableContainer
        {
            private readonly EzSkillChip chip;
            private readonly bool dominant;

            private Box background = null!;
            private OsuSpriteText label = null!;
            private bool altHighlightActive;
            private Colour4 accent;
            private Colour4 idleBackground;

            public SkillChipTag(EzSkillChip chip, bool dominant)
            {
                this.chip = chip;
                this.dominant = dominant;
                AutoSizeAxes = Axes.Both;
            }

            public void SetAltHighlight(bool active)
            {
                if (altHighlightActive == active)
                    return;

                altHighlightActive = active;
                refreshColours();
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!e.CurrentState.Keyboard.Keys.IsPressed(Key.LAlt))
                    return false;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e) => altHighlightActive && base.OnHover(e);

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!altHighlightActive)
                    refreshColours();

                base.OnHoverLost(e);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                refreshColours();
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                accent = Colour4.FromHex(chip.AccentHex);
                idleBackground = accent.Opacity(dominant ? 0.38f : 0.18f);

                CornerRadius = tag_corner_radius;
                Masking = true;

                Child = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = idleBackground,
                        },
                        label = new OsuSpriteText
                        {
                            Text = chip.Name,
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                            Colour = colourProvider.Content2,
                            Margin = new MarginPadding { Horizontal = 4, Vertical = 1 },
                        }
                    }
                };
            }

            private void refreshColours()
            {
                if (!IsLoaded)
                    return;

                background.FadeColour(altHighlightActive ? accent.Opacity(0.55f) : idleBackground, 200, Easing.OutQuint);
            }
        }

        private partial class IconTag : CompositeDrawable, IHasTooltip
        {
            public Action? Action { get; set; }

            private readonly IconUsage icon;
            public LocalisableString TooltipText { get; }

            private OverlayColourProvider colourProvider = null!;
            private Box background = null!;
            private SpriteIcon spriteIcon = null!;
            private bool altHighlightActive;

            public IconTag(IconUsage icon, LocalisableString tooltipText)
            {
                this.icon = icon;
                TooltipText = tooltipText;

                AutoSizeAxes = Axes.Both;
                CornerRadius = tag_corner_radius;
                Masking = true;
            }

            public void SetAltHighlight(bool active)
            {
                if (altHighlightActive == active)
                    return;

                altHighlightActive = active;
                refreshColours();
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!e.CurrentState.Keyboard.Keys.IsPressed(Key.LAlt))
                    return false;

                Action?.Invoke();
                return true;
            }

            protected override bool OnHover(HoverEvent e) => altHighlightActive && base.OnHover(e);

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!altHighlightActive)
                    refreshColours();

                base.OnHoverLost(e);
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                this.colourProvider = colourProvider;

                InternalChild = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background3,
                        },
                        spriteIcon = new SpriteIcon
                        {
                            Icon = icon,
                            Size = new Vector2(10),
                            Colour = colourProvider.Content2,
                            Margin = new MarginPadding { Horizontal = 2, Vertical = 1 },
                        }
                    }
                };
            }

            private void refreshColours()
            {
                if (!IsLoaded)
                    return;

                background.FadeColour(altHighlightActive ? colourProvider.Highlight1 : colourProvider.Background3, 200, Easing.OutQuint);
                spriteIcon.FadeColour(altHighlightActive ? colourProvider.Content1 : colourProvider.Content2, 200, Easing.OutQuint);
            }
        }

        private partial class SimpleTag : OsuClickableContainer
        {
            private readonly string tagText;

            private OverlayColourProvider colourProvider = null!;
            private Box background = null!;
            private OsuSpriteText label = null!;
            private bool altHighlightActive;

            public SimpleTag(string text)
            {
                tagText = text;
                AutoSizeAxes = Axes.Both;
            }

            public void SetAltHighlight(bool active)
            {
                if (altHighlightActive == active)
                    return;

                altHighlightActive = active;
                refreshColours();
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!e.CurrentState.Keyboard.Keys.IsPressed(Key.LAlt))
                    return false;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e) => altHighlightActive && base.OnHover(e);

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!altHighlightActive)
                    refreshColours();

                base.OnHoverLost(e);
            }

            private void refreshColours()
            {
                if (!IsLoaded)
                    return;

                background.FadeColour(altHighlightActive ? colourProvider.Highlight1 : colourProvider.Background3, 200, Easing.OutQuint);
                label.FadeColour(altHighlightActive ? colourProvider.Content1 : colourProvider.Content2, 200, Easing.OutQuint);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                refreshColours();
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                this.colourProvider = colourProvider;

                CornerRadius = tag_corner_radius;
                Masking = true;

                Child = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background3,
                        },
                        label = new OsuSpriteText
                        {
                            Text = tagText,
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                            Colour = colourProvider.Content2,
                            Margin = new MarginPadding { Horizontal = 4, Vertical = 1 },
                        }
                    }
                };
            }
        }
    }
}
