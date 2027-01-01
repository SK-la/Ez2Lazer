// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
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
    /// Dedicated BMS song-select classification popup: source, lamp, key mode, difficulty tier and numeric ranges.
    /// </summary>
    internal partial class BmsClassificationFilterPopup : VisibilityContainer
    {
        private static readonly Colour4 overlay_colour = new Colour4(0f, 0f, 0f, 0.55f);
        private static readonly Colour4 panel_colour = new Colour4(0.07f, 0.07f, 0.07f, 0.98f);
        private static readonly Colour4 section_colour = new Colour4(0.12f, 0.10f, 0.06f, 0.96f);
        private static readonly Colour4 chip_selected = new Colour4(0.93f, 0.78f, 0.12f, 1f);
        private static readonly Colour4 chip_idle = new Colour4(0.22f, 0.22f, 0.22f, 1f);
        private static readonly Colour4 range_box = new Colour4(0.16f, 0.16f, 0.16f, 1f);

        private BmsBarContext context;
        private Action onFilterChanged;
        private readonly FillFlowContainer content;
        private readonly Dictionary<BmsChartSourceKind, FilterChip> sourceChips = new Dictionary<BmsChartSourceKind, FilterChip>();
        private readonly Dictionary<BmsClearLamp, FilterChip> lampChips = new Dictionary<BmsClearLamp, FilterChip>();
        private readonly Dictionary<BmsMode, FilterChip> keyModeChips = new Dictionary<BmsMode, FilterChip>();
        private readonly Dictionary<BmsChartDifficultyTier, FilterChip> tierChips = new Dictionary<BmsChartDifficultyTier, FilterChip>();
        private SelectAllButton sourceSelectAll = null!;
        private SelectAllButton lampSelectAll = null!;
        private SelectAllButton keyModeSelectAll = null!;
        private SelectAllButton tierSelectAll = null!;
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
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.72f, 0.86f),
                    Masking = true,
                    CornerRadius = 2,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = panel_colour,
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            RowDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 42),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new[] { createHeader() },
                                new Drawable[]
                                {
                                    new BasicScrollContainer
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Child = content = new FillFlowContainer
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
                    },
                },
            };

            buildSections();
            SyncFromContext();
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

                foreach (var pair in tierChips)
                    pair.Value.SetSelected(context.ClassificationFilter.DifficultyTiers.Contains(pair.Key));

                sourceSelectAll.SetAllSelected(context.ClassificationFilter.AreAllSourcesSelected);
                lampSelectAll.SetAllSelected(context.ClassificationFilter.AreAllLampsSelected);
                keyModeSelectAll.SetAllSelected(context.KeyModeFilter.AreAllSupportedModesSelected);
                tierSelectAll.SetAllSelected(context.ClassificationFilter.AreAllDifficultyTiersSelected);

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

        protected override void PopIn() => this.FadeIn(120, Easing.OutQuint);

        protected override void PopOut() => this.FadeOut(100, Easing.OutQuint);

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
            RelativeSizeAxes = Axes.Both,
            Children = new Drawable[]
            {
                new TitleLabel(),
                new CloseButton(Hide)
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Margin = new MarginPadding { Right = 12 },
                },
            },
        };

        private void buildSections()
        {
            sourceSelectAll = new SelectAllButton(() =>
            {
                context.ClassificationFilter.ToggleAllSources();
                applyChanged();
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
            tierSelectAll = new SelectAllButton(() =>
            {
                context.ClassificationFilter.ToggleAllDifficultyTiers();
                applyChanged();
            });

            content.Add(createChipSection(sourceSelectAll, BmsChartClassification.ALL_SOURCES.Select(source =>
            {
                var chip = new FilterChip(sourceLabel(source), sourceTooltip(source), null, () =>
                {
                    context.ClassificationFilter.SetSourceSelected(source, !context.ClassificationFilter.Sources.Contains(source));
                    applyChanged();
                });
                sourceChips[source] = chip;
                return chip;
            })));

            content.Add(createChipSection(lampSelectAll, BmsChartClassification.ALL_LAMPS.Select(lamp =>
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

            content.Add(createChipSection(keyModeSelectAll, BmsChartClassification.SUPPORTED_KEY_MODES.Select(mode =>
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

            content.Add(createChipSection(tierSelectAll, BmsChartClassification.ALL_DIFFICULTY_TIERS.Select(tier =>
            {
                var chip = new FilterChip(
                    tierLabel(tier),
                    BmsStrings.SONG_SELECT_FILTER_TIER_TOOLTIP,
                    BmsChartClassification.GetDifficultyTierColour(tier),
                    () =>
                    {
                        context.ClassificationFilter.SetDifficultyTierSelected(tier, !context.ClassificationFilter.DifficultyTiers.Contains(tier));
                        applyChanged();
                    });
                tierChips[tier] = chip;
                return chip;
            })));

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

        private static Container createChipSection(SelectAllButton selectAll, IEnumerable<FilterChip> chips)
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
                CornerRadius = 2,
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
                            selectAll,
                            flow,
                        },
                    },
                },
            };
        }

        private void applyChanged()
        {
            if (suppressing)
                return;

            SyncFromContext();
            onFilterChanged();
        }

        private static LocalisableString sourceLabel(BmsChartSourceKind source) => source switch
        {
            BmsChartSourceKind.Bmson => BmsStrings.SONG_SELECT_FILTER_SOURCE_BMSON,
            BmsChartSourceKind.Course => BmsStrings.SONG_SELECT_FILTER_SOURCE_COURSE,
            BmsChartSourceKind.Backbeat => BmsStrings.SONG_SELECT_FILTER_SOURCE_BACKBEAT,
            _ => BmsStrings.SONG_SELECT_FILTER_SOURCE_BMS,
        };

        private static LocalisableString sourceTooltip(BmsChartSourceKind source) => source switch
        {
            BmsChartSourceKind.Bmson => BmsStrings.SONG_SELECT_FILTER_SOURCE_BMSON_TOOLTIP,
            BmsChartSourceKind.Course => BmsStrings.SONG_SELECT_FILTER_SOURCE_COURSE_TOOLTIP,
            BmsChartSourceKind.Backbeat => BmsStrings.SONG_SELECT_FILTER_SOURCE_BACKBEAT_TOOLTIP,
            _ => BmsStrings.SONG_SELECT_FILTER_SOURCE_BMS_TOOLTIP,
        };

        private static LocalisableString tierLabel(BmsChartDifficultyTier tier) => tier switch
        {
            BmsChartDifficultyTier.Beginner => BmsStrings.SONG_SELECT_FILTER_TIER_BEGINNER,
            BmsChartDifficultyTier.Normal => BmsStrings.SONG_SELECT_FILTER_TIER_NORMAL,
            BmsChartDifficultyTier.Hyper => BmsStrings.SONG_SELECT_FILTER_TIER_HYPER,
            BmsChartDifficultyTier.Another => BmsStrings.SONG_SELECT_FILTER_TIER_ANOTHER,
            BmsChartDifficultyTier.Insane => BmsStrings.SONG_SELECT_FILTER_TIER_INSANE,
            _ => BmsStrings.SONG_SELECT_FILTER_TIER_UNDETERMINED,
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

        private partial class CloseButton : CompositeDrawable, IHasTooltip
        {
            private readonly Action onClose;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_FILTER_CLOSE_TOOLTIP;

            public CloseButton(Action onClose)
            {
                this.onClose = onClose;
                AutoSizeAxes = Axes.Both;
                InternalChild = new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = "ESC ×",
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClose();
                return true;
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
                RelativeSizeAxes = Axes.X;
                Height = 28;
                InternalChild = label = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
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
                    CornerRadius = 2,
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
                    checkbox = new OsuCheckbox(nubOnRight: false)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Width = 220,
                        LabelText = label,
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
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

                checkbox.Current.BindValueChanged(_ => emit());
                minSpinner.ValueChanged = emit;
                maxSpinner.ValueChanged = emit;
            }

            public void Sync(bool enabled, double min, double max)
            {
                suppressing = true;
                checkbox.Current.Value = enabled;
                minSpinner.SetValue(min);
                maxSpinner.SetValue(max);
                suppressing = false;
            }

            private void emit()
            {
                if (suppressing)
                    return;

                onChanged(checkbox.Current.Value, minSpinner.Value, maxSpinner.Value);
            }
        }

        private partial class RangeSpinner : CompositeDrawable, IHasTooltip
        {
            private readonly OsuSpriteText valueText;
            private readonly bool integer;

            public double Value { get; private set; }

            public Action? ValueChanged { get; set; }

            public LocalisableString TooltipText { get; }

            public RangeSpinner(LocalisableString unit, double step, bool integer, LocalisableString tooltip)
            {
                this.integer = integer;
                TooltipText = tooltip;
                Size = new Vector2(118, 32);
                Masking = true;
                CornerRadius = 2;

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = range_box,
                    },
                    valueText = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Margin = new MarginPadding { Left = 8 },
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = Colour4.White,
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
            }

            public void SetValue(double value)
            {
                Value = integer ? Math.Round(value) : value;
                valueText.Text = integer
                    ? ((int)Value).ToString(CultureInfo.InvariantCulture)
                    : Value.ToString("0.##", CultureInfo.InvariantCulture);
            }

            private void nudge(double delta)
            {
                SetValue(Math.Max(0, Value + delta));
                ValueChanged?.Invoke();
            }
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
