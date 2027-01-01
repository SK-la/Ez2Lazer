// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using Container = osu.Framework.Graphics.Containers.Container;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Overlays.Preview;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.EzOsuGame.HUD
{
    /// <summary>
    /// Display mode for <see cref="EzHUDChartPreview"/>.
    /// </summary>
    public enum EzHudChartPreviewMode
    {
        /// <summary>Shows the entire chart fitted into a multi-column measure grid.</summary>
        [Description("Full Map")]
        FullMap,

        /// <summary>Shows a horizontally scrollable column strip of the chart.</summary>
        [Description("Scroll")]
        Scroll,
    }

    /// <summary>
    /// Ruleset-agnostic song-select HUD component rendering a static chart preview for the selected beatmap.
    /// Works with any column-based playable beatmap (including standalone <see cref="WorkingBeatmap"/> instances)
    /// and displays a synthetic sample preview in skin-editor previews when no beatmap is active.
    /// </summary>
    [EzHudComponentFamily(EzHudComponentFamily.Ez)]
    public partial class EzHUDChartPreview : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        /// <summary>Default width of the chart preview HUD component.</summary>
        public const float DEFAULT_WIDTH = 360;

        /// <summary>Default height of the chart preview HUD component.</summary>
        public const float DEFAULT_HEIGHT = 220;

        /// <inheritdoc />
        public bool UsesFixedAnchor { get; set; }

        /// <inheritdoc />
        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        /// <summary>Preview layout mode (full-map grid or scrollable strip).</summary>
        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.CHART_PREVIEW_MODE), nameof(EzHUDStrings.CHART_PREVIEW_MODE_TOOLTIP))]
        public Bindable<EzHudChartPreviewMode> PreviewMode { get; } = new Bindable<EzHudChartPreviewMode>(EzHudChartPreviewMode.FullMap);

        /// <summary>Measure/row density multiplier for the static preview renderer.</summary>
        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.CHART_PREVIEW_DENSITY), nameof(EzHUDStrings.CHART_PREVIEW_DENSITY_TOOLTIP))]
        public BindableFloat Density { get; } = new BindableFloat(1f)
        {
            MinValue = 0.25f,
            MaxValue = 3f,
            Precision = 0.05f,
        };

        /// <summary>Opacity of the panel background behind the chart preview.</summary>
        [SettingSource(typeof(EzHUDStrings), nameof(EzHUDStrings.CHART_PREVIEW_BACKGROUND_OPACITY), nameof(EzHUDStrings.CHART_PREVIEW_BACKGROUND_OPACITY_TOOLTIP))]
        public BindableFloat BackgroundOpacity { get; } = new BindableFloat(0.75f)
        {
            MinValue = 0f,
            MaxValue = 1f,
            Precision = 0.05f,
        };

        [Resolved(canBeNull: true)]
        private IBindable<WorkingBeatmap>? working { get; set; }

        private IBindable<WorkingBeatmap>? boundWorking;

        [Resolved(canBeNull: true)]
        private IBindable<RulesetInfo>? ruleset { get; set; }

        private IBindable<RulesetInfo>? boundRuleset;

        [Resolved(canBeNull: true)]
        private IBindable<IReadOnlyList<Mod>>? mods { get; set; }

        private IBindable<IReadOnlyList<Mod>>? boundMods;

        [Resolved(canBeNull: true)]
        private EzConfigStore? configStore { get; set; }

        private Box background = null!;
        private Container rendererHost = null!;
        private OsuSpriteText statusText = null!;

        private IManiaStaticPreviewRenderer? activeRenderer;
        private EzPreviewManiaSettings previewSettings = null!;
        private IBindable<Colour4>? boundNoteColour;
        private IBindable<Colour4>? boundHoldHeadColour;
        private IBindable<Colour4>? boundHoldBodyColour;
        private IBindable<Colour4>? boundLaneBackgroundColour;
        private IBindable<float>? boundThicknessScale;
        private Bindable<ManiaLongNoteStyle>? boundStyle;

        private CancellationTokenSource? loadCts;
        private ManiaPreviewData? currentData;
        private bool hasCurrentData;

        /// <summary>Creates a new <see cref="EzHUDChartPreview"/> with its default song-select dimensions.</summary>
        public EzHUDChartPreview()
        {
            Size = new Vector2(DEFAULT_WIDTH, DEFAULT_HEIGHT);
            Masking = true;
            CornerRadius = 8;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            previewSettings = configStore?.PreviewManiaSettings ?? new EzPreviewManiaSettings();

            InternalChildren = new Drawable[]
            {
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Colour4(0.04f, 0.06f, 0.08f, 1f),
                },
                rendererHost = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(6),
                },
                statusText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                    Colour = Colour4.White.Opacity(0.65f),
                    Alpha = 0,
                },
            };

            BackgroundOpacity.BindValueChanged(e => background.Alpha = e.NewValue, true);
            PreviewMode.BindValueChanged(_ => rebuildRenderer(), true);
            Density.BindValueChanged(e => activeRenderer?.SetDensity(e.NewValue), true);

            bindPreviewSettings();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (working != null)
            {
                boundWorking = working.GetBoundCopy();
                boundWorking.BindValueChanged(_ => scheduleRefresh());
            }

            if (ruleset != null)
            {
                boundRuleset = ruleset.GetBoundCopy();
                boundRuleset.BindValueChanged(_ => scheduleRefresh());
            }

            if (mods != null)
            {
                boundMods = mods.GetBoundCopy();
                boundMods.BindValueChanged(_ => scheduleRefresh());
            }

            scheduleRefresh();
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (activeRenderer is StaticScrollPreviewRenderer scroll)
            {
                scroll.AdjustScroll(-e.ScrollDelta.Y * 80f);
                return true;
            }

            return base.OnScroll(e);
        }

        private void bindPreviewSettings()
        {
            boundNoteColour = previewSettings.NoteColour.GetBoundCopy();
            boundHoldHeadColour = previewSettings.HoldHeadColour.GetBoundCopy();
            boundHoldBodyColour = previewSettings.HoldBodyColour.GetBoundCopy();
            boundLaneBackgroundColour = previewSettings.LaneBackgroundColour.GetBoundCopy();
            boundThicknessScale = previewSettings.ThicknessScale.GetBoundCopy();
            boundStyle = previewSettings.Style.GetBoundCopy();

            boundNoteColour.BindValueChanged(_ => applySettingsToRenderer());
            boundHoldHeadColour.BindValueChanged(_ => applySettingsToRenderer());
            boundHoldBodyColour.BindValueChanged(_ => applySettingsToRenderer());
            boundLaneBackgroundColour.BindValueChanged(_ => applySettingsToRenderer());
            boundThicknessScale.BindValueChanged(_ => applySettingsToRenderer());
            boundStyle.BindValueChanged(_ => applySettingsToRenderer());
        }

        private void applySettingsToRenderer()
        {
            activeRenderer?.SetSettings(previewSettings);
        }

        private void rebuildRenderer()
        {
            rendererHost.Clear();

            IManiaStaticPreviewRenderer renderer = PreviewMode.Value switch
            {
                EzHudChartPreviewMode.Scroll => new StaticScrollPreviewRenderer(),
                _ => new StaticFullMapPreviewRenderer(),
            };

            renderer.SetSettings(previewSettings);
            renderer.SetDensity(Density.Value);

            activeRenderer = renderer;
            rendererHost.Child = (Drawable)renderer;

            if (hasCurrentData && currentData is ManiaPreviewData data)
                activeRenderer.SetData(data);
        }

        private void scheduleRefresh()
        {
            loadCts?.Cancel();
            loadCts?.Dispose();
            loadCts = null;

            WorkingBeatmap? beatmap = working?.Value;

            if (beatmap == null || beatmap is DummyWorkingBeatmap)
            {
                applyPreviewData(BuildSamplePreviewData(), null);
                return;
            }

            RulesetInfo? selectedRuleset = ruleset?.Value;
            IReadOnlyList<Mod> selectedMods = mods?.Value ?? Array.Empty<Mod>();

            var cts = new CancellationTokenSource();
            loadCts = cts;
            var token = cts.Token;

            Task.Run(() =>
            {
                if (token.IsCancellationRequested)
                    return;

                ManiaPreviewData? data = BuildPreviewData(beatmap, selectedRuleset, selectedMods);

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || IsDisposed)
                        return;

                    if (data is ManiaPreviewData valid)
                        applyPreviewData(valid, null);
                    else
                        applyPreviewData(null, EzHUDStrings.CHART_PREVIEW_UNAVAILABLE);
                });
            }, token);
        }

        private void applyPreviewData(ManiaPreviewData? data, LocalisableString? message)
        {
            currentData = data;
            hasCurrentData = data != null;

            if (data is ManiaPreviewData valid)
            {
                statusText.FadeOut(100);
                rendererHost.FadeIn(120);
                activeRenderer?.SetData(valid);
            }
            else
            {
                rendererHost.FadeOut(100);
                statusText.Text = message ?? string.Empty;
                statusText.FadeIn(120);
            }
        }

        /// <summary>
        /// Builds static column-preview geometry for <paramref name="working"/> using its playable beatmap.
        /// Returns <see langword="null"/> when the beatmap has no column-based hit objects or cannot be built.
        /// </summary>
        internal static ManiaPreviewData? BuildPreviewData(WorkingBeatmap? working, RulesetInfo? ruleset, IReadOnlyList<Mod>? mods)
        {
            if (working == null || working is DummyWorkingBeatmap)
                return null;

            RulesetInfo effectiveRuleset = ruleset ?? working.BeatmapInfo.Ruleset;

            if (tryBuildPreviewData(working, effectiveRuleset, mods ?? Array.Empty<Mod>(), out ManiaPreviewData? data))
                return data;

            // The globally selected ruleset can be unable to convert the beatmap, for example when a column-based
            // chart is browsed from a custom song select while another ruleset is active. Fall back to the beatmap's
            // own ruleset (without the other ruleset's mods) so the static preview still shows its columns.
            RulesetInfo ownRuleset = working.BeatmapInfo.Ruleset;

            if (!ownRuleset.Equals(effectiveRuleset) && tryBuildPreviewData(working, ownRuleset, Array.Empty<Mod>(), out data))
                return data;

            return null;
        }

        private static bool tryBuildPreviewData(WorkingBeatmap working, RulesetInfo ruleset, IReadOnlyList<Mod> mods, out ManiaPreviewData? data)
        {
            data = null;

            try
            {
                IBeatmap playable = working.GetPlayableBeatmap(ruleset, mods);
                ManiaPreviewData built = ManiaPreviewGeometryBuilder.Build(playable);

                if (built.Notes.Count == 0)
                    return false;

                data = built;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Builds a deterministic sample chart preview used when no beatmap is active (such as skin-editor library previews).
        /// </summary>
        internal static ManiaPreviewData BuildSamplePreviewData()
        {
            var notes = new List<ManiaPreviewNote>
            {
                new ManiaPreviewNote(0, 0, 0, EzManiaNotePart.Note),
                new ManiaPreviewNote(250, 250, 1, EzManiaNotePart.Note),
                new ManiaPreviewNote(500, 500, 2, EzManiaNotePart.Note),
                new ManiaPreviewNote(750, 750, 3, EzManiaNotePart.Note),
                new ManiaPreviewNote(1000, 1750, 0, EzManiaNotePart.HoldHead),
                new ManiaPreviewNote(1250, 1250, 2, EzManiaNotePart.Note),
                new ManiaPreviewNote(1500, 1500, 3, EzManiaNotePart.Note),
                new ManiaPreviewNote(2000, 2000, 1, EzManiaNotePart.Note),
                new ManiaPreviewNote(2250, 2250, 2, EzManiaNotePart.Note),
                new ManiaPreviewNote(2500, 3250, 3, EzManiaNotePart.HoldHead),
                new ManiaPreviewNote(2750, 2750, 0, EzManiaNotePart.Note),
                new ManiaPreviewNote(3500, 3500, 1, EzManiaNotePart.Note),
                new ManiaPreviewNote(3500, 3500, 2, EzManiaNotePart.Note),
            };

            return new ManiaPreviewData(4, new[] { false, false, false }, notes, 0, 4000, 2000);
        }

        protected override void Dispose(bool isDisposing)
        {
            loadCts?.Cancel();
            loadCts?.Dispose();
            loadCts = null;

            boundWorking?.UnbindAll();
            boundRuleset?.UnbindAll();
            boundMods?.UnbindAll();

            boundNoteColour?.UnbindAll();
            boundHoldHeadColour?.UnbindAll();
            boundHoldBodyColour?.UnbindAll();
            boundLaneBackgroundColour?.UnbindAll();
            boundThicknessScale?.UnbindAll();
            boundStyle?.UnbindAll();

            base.Dispose(isDisposing);
        }
    }
}
