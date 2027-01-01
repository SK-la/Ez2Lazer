// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Dedicated BMS song-select classification popup: source, lamp, key mode and numeric ranges.
    /// </summary>
    internal partial class BmsClassificationFilterPopup : OsuFocusedOverlayContainer
    {
        private static readonly Colour4 overlay_colour = new Colour4(0f, 0f, 0f, 0.55f);
        private static readonly Colour4 panel_colour = new Colour4(0.173f, 0.208f, 0.196f, 0.96f);
        private static readonly Colour4 section_colour = new Colour4(0.118f, 0.141f, 0.133f, 0.96f);
        private static readonly Colour4 header_fill = Colour4.FromHex("080A0E").Opacity(0.46f);
        private static readonly Colour4 title_row_fill = Colour4.FromHex("080A0E").Opacity(0.55f);

        /// <summary>Panel width as a fraction of the window. Sized so the lamp row stays on one line at typical window sizes.</summary>
        private const float panel_width_fraction = 0.54f;
        private static readonly Colour4 chip_selected = new Colour4(0.93f, 0.78f, 0.12f, 1f);
        private static readonly Colour4 chip_idle = new Colour4(0.200f, 0.255f, 0.235f, 1f);
        private static readonly Colour4 range_box = new Colour4(0.118f, 0.141f, 0.133f, 1f);

        private readonly Box classicBackground;
        private readonly EzMaterialPanelBackground materialBackground;

        private BmsBarContext context;
        private Action onFilterChanged;

        /// <summary>Raised after the source selection changes, so the screen can follow it with the active library pool.</summary>
        public Action<BmsChartSourceKind?>? SourceSelectionChanged { get; init; }

        private readonly FillFlowContainer content;
        private readonly Dictionary<BmsChartSourceKind, FilterChip> sourceChips = new Dictionary<BmsChartSourceKind, FilterChip>();
        private readonly Dictionary<BmsClearLamp, FilterChip> lampChips = new Dictionary<BmsClearLamp, FilterChip>();
        private readonly Dictionary<BmsMode, FilterChip> keyModeChips = new Dictionary<BmsMode, FilterChip>();
        private SelectAllButton sourceSelectAll = null!;
        private SelectAllButton lampSelectAll = null!;
        private SelectAllButton keyModeSelectAll = null!;
        private RangeRow levelRange = null!;
        private RangeRow bpmRange = null!;
        private RangeRow npsRange = null!;
        private RangeRow peakNpsRange = null!;
        private bool suppressing;

        public BmsClassificationFilterPopup(BmsBarContext context, Action onFilterChanged)
        {
            this.context = context;
            this.onFilterChanged = onFilterChanged;

            RelativeSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                new DimLayer(Hide),
                new PanelBlocker
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.X,
                    Width = panel_width_fraction,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                    Children = new Drawable[]
                    {
                        materialBackground = new EzMaterialPanelBackground(EzUIStyleV1.PanelVeil)
                        {
                            MaterialCornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                        },
                        classicBackground = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = panel_colour,
                        },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Children = new Drawable[]
                            {
                                createHeader(),
                                content = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Padding = new MarginPadding { Horizontal = 18, Vertical = 10 },
                                    Spacing = new Vector2(0, 10),
                                },
                            },
                        },
                    },
                },
            };

            buildSections();
            SyncFromContext();
        }

        protected override bool DimMainContent => false;

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig)
        {
            EzMaterialOverlayAlpha.BindExclusive(classicBackground, materialBackground, ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode));
        }

        public void Rebind(BmsBarContext newContext, Action newOnFilterChanged)
        {
            context = newContext;
            onFilterChanged = newOnFilterChanged;
            SyncFromContext();
        }

        public void SyncFromContext()
        {
            suppressing = true;

            try
            {
                foreach (var pair in sourceChips)
                    pair.Value.SetSelected(context.ClassificationFilter.Sources.Contains(pair.Key));

                foreach (var pair in lampChips)
                    pair.Value.SetSelected(context.ClassificationFilter.Lamps.Contains(pair.Key));

                foreach (var pair in keyModeChips)
                    pair.Value.SetSelected(context.KeyModeFilter.SelectedModes.Contains(pair.Key));

                sourceSelectAll.SetAllSelected(context.ClassificationFilter.AreAllSourcesSelected);
                lampSelectAll.SetAllSelected(context.ClassificationFilter.AreAllLampsSelected);
                keyModeSelectAll.SetAllSelected(context.KeyModeFilter.AreAllSupportedModesSelected);

                levelRange.Sync(context.ClassificationFilter.LevelRangeEnabled, context.ClassificationFilter.MinLevel, context.ClassificationFilter.MaxLevel);
                bpmRange.Sync(context.ClassificationFilter.BpmRangeEnabled, context.ClassificationFilter.MinBpm, context.ClassificationFilter.MaxBpm);
                npsRange.Sync(context.ClassificationFilter.NpsRangeEnabled, context.ClassificationFilter.MinNps, context.ClassificationFilter.MaxNps);
                peakNpsRange.Sync(context.ClassificationFilter.PeakNpsRangeEnabled, context.ClassificationFilter.MinPeakNps, context.ClassificationFilter.MaxPeakNps);
            }
            finally
            {
                suppressing = false;
            }
        }

        protected override void PopIn()
        {
            materialBackground.MaterialCaptureVisible = true;
            this.FadeIn(120, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            materialBackground.MaterialCaptureVisible = false;
            this.FadeOut(100, Easing.OutQuint);
            base.PopOut();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                return true;
            }

            return base.OnKeyDown(e);
        }

        private Drawable createHeader() => new Container
        {
            RelativeSizeAxes = Axes.X,
            Height = 42,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = header_fill,
                },
                new TitleLabel(),
                new IconButton
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Icon = FontAwesome.Solid.Times,
                    Scale = new Vector2(0.8f),
                    Margin = new MarginPadding { Right = 10 },
                    Action = Hide,
                    TooltipText = BmsStrings.SONG_SELECT_FILTER_CLOSE_TOOLTIP,
                },
            },
        };

        private void buildSections()
        {
            sourceSelectAll = new SelectAllButton(() =>
            {
                context.ClassificationFilter.ToggleAllSources();
                applyChanged();
                SourceSelectionChanged?.Invoke(null);
            });
            lampSelectAll = new SelectAllButton(() =>
            {
                context.ClassificationFilter.ToggleAllLamps();
                applyChanged();
            });
            keyModeSelectAll = new SelectAllButton(() =>
            {
                context.KeyModeFilter.ToggleAllSupportedModes();
                applyChanged();
            });

            content.Add(createChipSection(BmsStrings.SONG_SELECT_FILTER_SOURCE_GROUP, sourceSelectAll, BmsChartClassification.ALL_SOURCES.Select(source =>
            {
                var chip = new FilterChip(source.GetDescription(), sourceTooltip(source), null, () =>
                {
                    context.ClassificationFilter.SetSourceSelected(source, !context.ClassificationFilter.Sources.Contains(source));
                    applyChanged();
                    SourceSelectionChanged?.Invoke(source);
                });
                sourceChips[source] = chip;
                return chip;
            })));

            content.Add(createChipSection(BmsStrings.SONG_SELECT_SORT_CLEAR_LAMP, lampSelectAll, BmsChartClassification.ALL_LAMPS.Select(lamp =>
            {
                var chip = new FilterChip(
                    BmsChartClassification.GetLampLabel(lamp),
                    BmsStrings.SONG_SELECT_FILTER_LAMP_TOOLTIP,
                    BmsLampPalette.GetDefaultColour(lamp),
                    () =>
                    {
                        context.ClassificationFilter.SetLampSelected(lamp, !context.ClassificationFilter.Lamps.Contains(lamp));
                        applyChanged();
                    });
                lampChips[lamp] = chip;
                return chip;
            })));

            content.Add(createChipSection(BmsStrings.SONG_SELECT_FILTER_KEY_MODE_GROUP, keyModeSelectAll, BmsChartClassification.SUPPORTED_KEY_MODES.Select(mode =>
            {
                var chip = new FilterChip(
                    BmsChartClassification.GetKeyModeLabel(mode),
                    BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP,
                    null,
                    () =>
                    {
                        context.KeyModeFilter.SetModeSelected(mode, !context.KeyModeFilter.SelectedModes.Contains(mode));
                        applyChanged();
                    });
                keyModeChips[mode] = chip;
                return chip;
            })));

            // TODO: Enable 4K when the BMS ruleset supports that key mode.
            // content.Add(new FilterChip("4K", BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP, null, () => { }));
            // TODO: Enable 6K when the BMS ruleset supports that key mode.
            // content.Add(new FilterChip("6K", BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP, null, () => { }));
            // TODO: Enable 8K when the BMS ruleset supports that key mode.
            // content.Add(new FilterChip("8K", BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP, null, () => { }));
            // TODO: Enable 10K when the BMS ruleset supports that key mode.
            // content.Add(new FilterChip("10K", BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP, null, () => { }));
            // TODO: Enable 24+2K when the BMS ruleset supports that key mode.
            // content.Add(new FilterChip("24+2K", BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP, null, () => { }));
            // TODO: Enable 48+4K when the BMS ruleset supports that key mode.
            // content.Add(new FilterChip("48+4K", BmsStrings.SONG_SELECT_FILTER_KEY_TOOLTIP, null, () => { }));

            content.Add(levelRange = new RangeRow(
                BmsStrings.SONG_SELECT_FILTER_LEVEL_RANGE,
                BmsStrings.SONG_SELECT_FILTER_LEVEL_RANGE_TOOLTIP,
                BmsStrings.SONG_SELECT_FILTER_LEVEL_UNIT,
                1,
                true,
                (enabled, min, max) =>
                {
                    context.ClassificationFilter.LevelRangeEnabled = enabled;
                    context.ClassificationFilter.MinLevel = (int)Math.Round(min);
                    context.ClassificationFilter.MaxLevel = (int)Math.Round(max);
                    applyChanged();
                }));

            content.Add(bpmRange = new RangeRow(
                BmsStrings.SONG_SELECT_FILTER_BPM_RANGE,
                BmsStrings.SONG_SELECT_FILTER_BPM_RANGE_TOOLTIP,
                BmsStrings.SONG_SELECT_FILTER_BPM_UNIT,
                1,
                true,
                (enabled, min, max) =>
                {
                    context.ClassificationFilter.BpmRangeEnabled = enabled;
                    context.ClassificationFilter.MinBpm = min;
                    context.ClassificationFilter.MaxBpm = max;
                    applyChanged();
                }));

            content.Add(npsRange = new RangeRow(
                BmsStrings.SONG_SELECT_FILTER_NPS_RANGE,
                BmsStrings.SONG_SELECT_FILTER_NPS_RANGE_TOOLTIP,
                BmsStrings.SONG_SELECT_FILTER_NPS_UNIT,
                0.5,
                false,
                (enabled, min, max) =>
                {
                    context.ClassificationFilter.NpsRangeEnabled = enabled;
                    context.ClassificationFilter.MinNps = min;
                    context.ClassificationFilter.MaxNps = max;
                    applyChanged();
                }));

            content.Add(peakNpsRange = new RangeRow(
                BmsStrings.SONG_SELECT_FILTER_PEAK_NPS_RANGE,
                BmsStrings.SONG_SELECT_FILTER_PEAK_NPS_RANGE_TOOLTIP,
                BmsStrings.SONG_SELECT_FILTER_NPS_UNIT,
                0.5,
                false,
                (enabled, min, max) =>
                {
                    context.ClassificationFilter.PeakNpsRangeEnabled = enabled;
                    context.ClassificationFilter.MinPeakNps = min;
                    context.ClassificationFilter.MaxPeakNps = max;
                    applyChanged();
                }));
        }

        private static Container createChipSection(LocalisableString title, SelectAllButton selectAll, IEnumerable<FilterChip> chips)
        {
            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Spacing = new Vector2(8, 8),
                Padding = new MarginPadding { Horizontal = 12, Bottom = 12 },
            };

            foreach (FilterChip chip in chips)
                flow.Add(chip);

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Masking = true,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = section_colour,
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 30,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = title_row_fill,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Margin = new MarginPadding { Left = 12 },
                                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                                        Colour = Colour4.White,
                                        Text = title,
                                    },
                                    selectAll,
                                },
                            },
                            flow,
                        },
                    },
                },
            };
        }

        protected override void Update()
        {
            base.Update();

            float labelWidth = Math.Max(
                Math.Max(levelRange.LabelWidth, bpmRange.LabelWidth),
                Math.Max(npsRange.LabelWidth, peakNpsRange.LabelWidth));

            float inputX = labelWidth + 16;
            levelRange.SetInputOffset(inputX);
            bpmRange.SetInputOffset(inputX);
            npsRange.SetInputOffset(inputX);
            peakNpsRange.SetInputOffset(inputX);
        }

        private void applyChanged()
        {
            if (suppressing)
                return;

            SyncFromContext();
            onFilterChanged();
        }

        private static LocalisableString sourceTooltip(BmsChartSourceKind source) => source switch
        {
            BmsChartSourceKind.Bmson => BmsStrings.SONG_SELECT_FILTER_SOURCE_BMSON_TOOLTIP,
            BmsChartSourceKind.Course => BmsStrings.SONG_SELECT_FILTER_SOURCE_COURSE_TOOLTIP,
            BmsChartSourceKind.Backbeat => BmsStrings.SONG_SELECT_FILTER_SOURCE_BACKBEAT_TOOLTIP,
            _ => BmsStrings.SONG_SELECT_FILTER_SOURCE_BMS_TOOLTIP,
        };

        private partial class PanelBlocker : Container
        {
            protected override bool OnClick(ClickEvent e) => true;
        }

        private partial class DimLayer : CompositeDrawable
        {
            private readonly Action onClose;

            public DimLayer(Action onClose)
            {
                this.onClose = onClose;
                RelativeSizeAxes = Axes.Both;
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = overlay_colour,
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClose();
                return true;
            }
        }

        private partial class TitleLabel : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_FILTER_POPUP_TITLE_TOOLTIP;

            public TitleLabel()
            {
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                AutoSizeAxes = Axes.Both;
                Margin = new MarginPadding { Left = 16 };
                InternalChild = new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = BmsStrings.SONG_SELECT_FILTER_POPUP_TITLE,
                };
            }
        }

        private partial class SelectAllButton : CompositeDrawable, IHasTooltip
        {
            private readonly OsuSpriteText label;
            private bool allSelected = true;

            public LocalisableString TooltipText => allSelected
                ? BmsStrings.SONG_SELECT_FILTER_DESELECT_ALL_TOOLTIP
                : BmsStrings.SONG_SELECT_FILTER_SELECT_ALL_TOOLTIP;

            private readonly Action onToggle;

            public SelectAllButton(Action onToggle)
            {
                this.onToggle = onToggle;
                Anchor = Anchor.CentreRight;
                Origin = Anchor.CentreRight;
                AutoSizeAxes = Axes.X;
                RelativeSizeAxes = Axes.Y;
                InternalChild = label = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Margin = new MarginPadding { Horizontal = 12 },
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                    Colour = Colour4.White.Opacity(0.9f),
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onToggle();
                return true;
            }

            public void SetAllSelected(bool selected)
            {
                allSelected = selected;
                label.Text = selected ? BmsStrings.SONG_SELECT_FILTER_DESELECT_ALL : BmsStrings.SONG_SELECT_FILTER_SELECT_ALL;
            }
        }

        private partial class FilterChip : CompositeDrawable, IHasTooltip
        {
            private readonly Box background;
            private readonly OsuSpriteText label;
            private readonly Action onClick;
            private bool selected;

            public LocalisableString TooltipText { get; }

            public FilterChip(LocalisableString text, LocalisableString tooltip, Color4? accent, Action onClick)
            {
                this.onClick = onClick;
                TooltipText = tooltip;
                AutoSizeAxes = Axes.Both;

                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = chip_idle,
                };

                var children = new List<Drawable> { background };

                if (accent is Color4 colour)
                {
                    children.Add(new Box
                    {
                        Width = 6,
                        RelativeSizeAxes = Axes.Y,
                        Colour = colour,
                    });
                }

                children.Add(label = new OsuSpriteText
                {
                    Margin = new MarginPadding { Horizontal = accent == null ? 12 : 16, Vertical = 7 },
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = text,
                });

                InternalChild = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                    Children = children.ToArray(),
                };
            }

            public void SetSelected(bool isSelected)
            {
                selected = isSelected;
                background.Colour = selected ? chip_selected : chip_idle;
                label.Colour = selected ? Colour4.Black : Colour4.White;
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private partial class RangeRow : CompositeDrawable, IHasTooltip
        {
            private readonly OsuCheckbox checkbox;
            private readonly RangeSpinner minSpinner;
            private readonly RangeSpinner maxSpinner;
            private readonly FillFlowContainer labelGroup;
            private readonly FillFlowContainer inputGroup;

            public float LabelWidth => labelGroup.DrawWidth;

            public void SetInputOffset(float x) => inputGroup.X = x;
            private readonly Action<bool, double, double> onChanged;
            private bool suppressing;

            public LocalisableString TooltipText { get; }

            public RangeRow(LocalisableString label, LocalisableString tooltip, LocalisableString unit, double step, bool integer, Action<bool, double, double> onChanged)
            {
                this.onChanged = onChanged;
                TooltipText = tooltip;
                RelativeSizeAxes = Axes.X;
                Height = 42;

                InternalChildren = new Drawable[]
                {
                    labelGroup = new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(10, 0),
                        Children = new Drawable[]
                        {
                            checkbox = new OsuCheckbox(nubOnRight: false)
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.None,
                                AutoSizeAxes = Axes.None,
                                Size = new Vector2(Nub.DEFAULT_EXPANDED_SIZE, Nub.HEIGHT),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                Colour = Colour4.White,
                                Text = label,
                            },
                        },
                    },
                    inputGroup = new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(8, 0),
                        Children = new Drawable[]
                        {
                            minSpinner = new RangeSpinner(unit, step, integer, BmsStrings.SONG_SELECT_FILTER_RANGE_MIN_TOOLTIP),
                            new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                                Colour = Colour4.White,
                                Text = "~",
                            },
                            maxSpinner = new RangeSpinner(unit, step, integer, BmsStrings.SONG_SELECT_FILTER_RANGE_MAX_TOOLTIP),
                        },
                    },
                };

                checkbox.Current.BindValueChanged(_ => emit(null));
                minSpinner.ValueChanged = () => emit(true);
                maxSpinner.ValueChanged = () => emit(false);
            }

            public void Sync(bool enabled, double min, double max)
            {
                suppressing = true;
                checkbox.Current.Value = enabled;
                minSpinner.SetValue(min);
                maxSpinner.SetValue(max);
                suppressing = false;
            }

            private void emit(bool? changedMinimum)
            {
                if (suppressing)
                    return;

                double min = minSpinner.Value;
                double max = maxSpinner.Value;

                // Keep the committed range ordered. The edited bound stops at the opposite bound,
                // so typing or nudging past it cannot leave the minimum above the maximum.
                if (min > max)
                {
                    if (changedMinimum == true)
                    {
                        min = max;
                        minSpinner.SetValue(min);
                    }
                    else if (changedMinimum == false)
                    {
                        max = min;
                        maxSpinner.SetValue(max);
                    }
                    else
                    {
                        (min, max) = (max, min);
                        minSpinner.SetValue(min);
                        maxSpinner.SetValue(max);
                    }
                }

                onChanged(checkbox.Current.Value, min, max);
            }
        }

        private partial class RangeSpinner : CompositeDrawable, IHasTooltip
        {
            private readonly RangeValueBox valueBox;
            private readonly bool integer;
            private bool updatingText;

            public double Value { get; private set; }

            public Action? ValueChanged { get; set; }

            public LocalisableString TooltipText { get; }

            public RangeSpinner(LocalisableString unit, double step, bool integer, LocalisableString tooltip)
            {
                this.integer = integer;
                TooltipText = tooltip;
                Size = new Vector2(132, 32);
                Masking = true;
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP;

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = range_box,
                    },
                    valueBox = new RangeValueBox(integer)
                    {
                        RelativeSizeAxes = Axes.X,
                        Width = 1,
                        Padding = new MarginPadding { Right = 36 },
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Margin = new MarginPadding { Right = 22 },
                        Font = OsuFont.GetFont(size: 10),
                        Colour = Colour4.White.Opacity(0.7f),
                        Text = unit,
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new SpinnerButton(FontAwesome.Solid.ChevronUp, BmsStrings.SONG_SELECT_FILTER_RANGE_INCREMENT_TOOLTIP, () => nudge(step)),
                            new SpinnerButton(FontAwesome.Solid.ChevronDown, BmsStrings.SONG_SELECT_FILTER_RANGE_DECREMENT_TOOLTIP, () => nudge(-step)),
                        },
                    },
                };

                valueBox.OnCommit += (_, _) => commitTypedValue();
            }

            public void SetValue(double value)
            {
                Value = integer ? Math.Round(value) : value;
                updatingText = true;
                valueBox.Text = integer
                    ? ((int)Value).ToString(CultureInfo.InvariantCulture)
                    : Value.ToString("0.##", CultureInfo.InvariantCulture);
                updatingText = false;
            }

            private void nudge(double delta)
            {
                SetValue(Math.Max(0, Value + delta));
                ValueChanged?.Invoke();
            }

            private void commitTypedValue()
            {
                if (updatingText)
                    return;

                if (!double.TryParse(valueBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) || parsed < 0)
                {
                    SetValue(Value);
                    return;
                }

                SetValue(parsed);
                ValueChanged?.Invoke();
            }
        }

        private partial class RangeValueBox : OsuTextBox
        {
            private readonly bool integer;

            public RangeValueBox(bool integer)
            {
                this.integer = integer;
                Height = 32;
                LengthLimit = 8;
                CommitOnFocusLost = true;
                SelectAllOnFocus = true;
                InputProperties = new TextInputProperties(integer ? TextInputType.Number : TextInputType.Decimal, false);
            }

            protected override float LeftRightPadding => 8;

            protected override bool CanAddCharacter(char character)
                => char.IsDigit(character) || (!integer && character == '.' && !Text.Contains('.'));
        }

        private partial class SpinnerButton : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private readonly Action onClick;

            public SpinnerButton(IconUsage icon, LocalisableString tooltip, Action onClick)
            {
                this.onClick = onClick;
                TooltipText = tooltip;
                Size = new Vector2(16, 14);
                InternalChild = new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(8),
                    Icon = icon,
                    Colour = Colour4.White,
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }
    }
}
