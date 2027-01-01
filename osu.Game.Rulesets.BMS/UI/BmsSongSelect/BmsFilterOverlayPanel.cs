// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Expandable multi-dimensional filter drawer for dedicated BMS song select.
    /// Connects unified chart metric ranges (SR / BPM / Notes) with BMS dimensions
    /// (ownership, clear lamp, key mode, sort/group) and persistent filter presets.
    /// </summary>
    internal partial class BmsFilterOverlayPanel : VisibilityContainer
    {
        private static readonly Colour4 panel_colour = new Colour4(0.03f, 0.055f, 0.075f, 0.96f);
        private static readonly Colour4 border_colour = new Colour4(0.32f, 0.72f, 0.80f, 0.92f);
        private static readonly Colour4 accent_colour = new Colour4(0.98f, 0.82f, 0.30f, 1f);
        private static readonly Colour4 title_colour = new Colour4(0.50f, 0.88f, 0.96f, 1f);

        private BmsBarContext context;
        private readonly BmsFilterPresetStore presetStore;
        private Action onFilterChanged;

        private readonly OsuTextBox minStarBox;
        private readonly OsuTextBox maxStarBox;
        private readonly OsuTextBox minBpmBox;
        private readonly OsuTextBox maxBpmBox;
        private readonly OsuTextBox minNotesBox;
        private readonly OsuTextBox maxNotesBox;
        private readonly OsuTextBox presetNameBox;

        private readonly EzSongSelectFilterChip ownershipChip;
        private readonly EzSongSelectFilterChip lampChip;
        private readonly EzSongSelectFilterChip keyModeChip;
        private readonly EzSongSelectFilterChip sortChip;
        private readonly EzSongSelectFilterChip groupChip;
        private readonly FillFlowContainer presetFlow;

        private bool suppressingInput;

        public BmsFilterOverlayPanel(BmsBarContext context, BmsFilterPresetStore presetStore, Action onFilterChanged)
        {
            this.context = context;
            this.presetStore = presetStore;
            this.onFilterChanged = onFilterChanged;

            Size = new Vector2(360, 324);
            Masking = true;
            CornerRadius = 6;
            BorderThickness = 1.5f;
            BorderColour = border_colour;

            minStarBox = createNumberBox(BmsStrings.SONG_SELECT_FILTER_OVERLAY_MIN_SR, onMetricInputChanged);
            maxStarBox = createNumberBox(BmsStrings.SONG_SELECT_FILTER_OVERLAY_MAX_SR, onMetricInputChanged);
            minBpmBox = createNumberBox(BmsStrings.SONG_SELECT_FILTER_OVERLAY_MIN_BPM, onMetricInputChanged);
            maxBpmBox = createNumberBox(BmsStrings.SONG_SELECT_FILTER_OVERLAY_MAX_BPM, onMetricInputChanged);
            minNotesBox = createNumberBox(BmsStrings.SONG_SELECT_FILTER_OVERLAY_MIN_NOTES, onMetricInputChanged);
            maxNotesBox = createNumberBox(BmsStrings.SONG_SELECT_FILTER_OVERLAY_MAX_NOTES, onMetricInputChanged);
            presetNameBox = new OsuTextBox
            {
                RelativeSizeAxes = Axes.X,
                Width = 0.54f,
                Height = 26,
                PlaceholderText = BmsStrings.SONG_SELECT_FILTER_OVERLAY_PRESET_NAME,
            };

            ownershipChip = new EzSongSelectFilterChip(BmsStrings.SongSelect_FilterOverlayOwn(BmsOwnershipFilter.All.GetLocalisableDescription()).ToString(), cycleOwnership);
            lampChip = new EzSongSelectFilterChip(BmsStrings.SongSelect_FilterOverlayLamp(BmsStrings.SONG_SELECT_FILTER_OVERLAY_ANY).ToString(), cycleMinLamp);
            keyModeChip = new EzSongSelectFilterChip(BmsStrings.SongSelect_FilterOverlayKey(nameof(BmsKeyMode.Any)).ToString(), cycleKeyMode);
            sortChip = new EzSongSelectFilterChip(BmsStrings.SongSelect_FilterOverlaySort(BmsSortMode.Title.GetLocalisableDescription()).ToString(), cycleSortMode);
            groupChip = new EzSongSelectFilterChip(BmsStrings.SongSelect_FilterOverlayGroup(BmsGroupMode.None.GetLocalisableDescription()).ToString(), cycleGroupMode);

            presetFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Spacing = new Vector2(4, 4),
            };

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
                    Padding = new MarginPadding(10),
                    Spacing = new Vector2(0, 7),
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 20,
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                    Colour = title_colour,
                                    Text = BmsStrings.SONG_SELECT_FILTER_OVERLAY_TITLE,
                                },
                                new EzSongSelectFilterChip(BmsStrings.SONG_SELECT_FILTER_OVERLAY_RESET.ToString(), resetAll)
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    X = -46,
                                },
                                new EzSongSelectFilterChip(BmsStrings.SONG_SELECT_FILTER_OVERLAY_CLOSE.ToString(), Hide)
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                },
                            },
                        },
                        createRangeRow(BmsStrings.SONG_SELECT_FILTER_OVERLAY_STAR, minStarBox, maxStarBox),
                        createRangeRow(BmsStrings.SONG_SELECT_FILTER_OVERLAY_BPM, minBpmBox, maxBpmBox),
                        createRangeRow(BmsStrings.SONG_SELECT_FILTER_OVERLAY_NOTES, minNotesBox, maxNotesBox),
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Full,
                            Spacing = new Vector2(5, 5),
                            Children = new Drawable[]
                            {
                                ownershipChip,
                                lampChip,
                                keyModeChip,
                                sortChip,
                                groupChip,
                            },
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 28,
                            Children = new Drawable[]
                            {
                                presetNameBox,
                                new EzSongSelectFilterChip(BmsStrings.SONG_SELECT_FILTER_OVERLAY_SAVE_PRESET.ToString(), savePreset)
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                },
                            },
                        },
                        new BasicScrollContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 68,
                            Child = presetFlow,
                        },
                    },
                },
            };

            SyncFromContext();
        }

        /// <summary>Points this overlay at the active bar context and list refresh callback.</summary>
        public void Rebind(BmsBarContext newContext, Action newOnFilterChanged)
        {
            context = newContext;
            onFilterChanged = newOnFilterChanged;
            SyncFromContext();
            rebuildPresets();
        }

        public void SyncFromContext()
        {
            suppressingInput = true;

            try
            {
                minStarBox.Text = formatDouble(context.MetricFilter.MinStar);
                maxStarBox.Text = formatDouble(context.MetricFilter.MaxStar);
                minBpmBox.Text = formatDouble(context.MetricFilter.MinBpm);
                maxBpmBox.Text = formatDouble(context.MetricFilter.MaxBpm);
                minNotesBox.Text = context.MetricFilter.MinNoteCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                maxNotesBox.Text = context.MetricFilter.MaxNoteCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            }
            finally
            {
                suppressingInput = false;
            }

            ownershipChip.SetLabel(BmsStrings.SongSelect_FilterOverlayOwn(context.MultiFilter.Ownership.GetLocalisableDescription()).ToString());
            lampChip.SetLabel(BmsStrings.SongSelect_FilterOverlayLamp(context.MultiFilter.MinClearLamp?.GetDescription() ?? BmsStrings.SONG_SELECT_FILTER_OVERLAY_ANY.ToString()).ToString());
            keyModeChip.SetLabel(BmsStrings.SongSelect_FilterOverlayKey(context.KeyModeFilter.HudLabel).ToString());
            sortChip.SetLabel(BmsStrings.SongSelect_FilterOverlaySort(context.SortPolicy.Mode.GetLocalisableDescription()).ToString());
            groupChip.SetLabel(BmsStrings.SongSelect_FilterOverlayGroup(context.GroupMode.GetLocalisableDescription()).ToString());
            rebuildPresets();
        }

        protected override void PopIn()
        {
            SyncFromContext();
            this.FadeIn(120, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            this.FadeOut(100, Easing.OutQuint);
        }

        private void onMetricInputChanged()
        {
            if (suppressingInput)
                return;

            context.MetricFilter.MinStar = parseDouble(minStarBox.Text);
            context.MetricFilter.MaxStar = parseDouble(maxStarBox.Text);
            context.MetricFilter.MinBpm = parseDouble(minBpmBox.Text);
            context.MetricFilter.MaxBpm = parseDouble(maxBpmBox.Text);
            context.MetricFilter.MinNoteCount = parseInt(minNotesBox.Text);
            context.MetricFilter.MaxNoteCount = parseInt(maxNotesBox.Text);
            onFilterChanged();
        }

        private void cycleOwnership()
        {
            var values = Enum.GetValues<BmsOwnershipFilter>();
            int next = ((int)context.MultiFilter.Ownership + 1) % values.Length;
            context.MultiFilter.Ownership = values[next];
            SyncFromContext();
            onFilterChanged();
        }

        private void cycleMinLamp()
        {
            var lamps = Enum.GetValues<BmsClearLamp>();

            if (context.MultiFilter.MinClearLamp is not BmsClearLamp current)
            {
                context.MultiFilter.MinClearLamp = lamps[0];
            }
            else
            {
                int idx = Array.IndexOf(lamps, current);
                context.MultiFilter.MinClearLamp = idx + 1 < lamps.Length ? lamps[idx + 1] : null;
            }

            SyncFromContext();
            onFilterChanged();
        }

        private void cycleKeyMode()
        {
            context.KeyModeFilter.CycleNext();
            SyncFromContext();
            onFilterChanged();
        }

        private void cycleSortMode()
        {
            context.SortPolicy.CycleNext();
            context.GroupMode = BmsSongSelectListCatalog.ToGroupMode(context.SortPolicy.Mode);
            SyncFromContext();
            onFilterChanged();
        }

        private void cycleGroupMode()
        {
            var modes = Enum.GetValues<BmsGroupMode>();
            int next = ((int)context.GroupMode + 1) % modes.Length;
            context.GroupMode = modes[next];
            SyncFromContext();
            onFilterChanged();
        }

        private void resetAll()
        {
            context.MetricFilter.Clear();
            context.MultiFilter.Clear();
            context.KeyModeFilter.SetMode(BmsKeyMode.Any);
            context.SortPolicy.SetMode(BmsSortMode.Title);
            context.GroupMode = BmsGroupMode.None;
            context.ListFilterText = string.Empty;
            SyncFromContext();
            onFilterChanged();
        }

        private void savePreset()
        {
            string name = presetNameBox.Text.Trim();
            if (string.IsNullOrEmpty(name))
                return;

            try
            {
                presetStore.Save(BmsFilterPreset.Capture(name, context));
            }
            catch (InvalidDataException)
            {
                return;
            }

            presetNameBox.Text = string.Empty;
            rebuildPresets();
        }

        private void rebuildPresets()
        {
            presetFlow.Clear();

            foreach (BmsFilterPreset preset in presetStore.LoadAll())
            {
                BmsFilterPreset captured = preset;
                presetFlow.Add(new EzSongSelectFilterChip(captured.Name, () =>
                {
                    captured.ApplyTo(context);
                    SyncFromContext();
                    onFilterChanged();
                }));
                presetFlow.Add(new EzSongSelectFilterChip("×", () =>
                {
                    try
                    {
                        presetStore.Delete(captured.Name);
                    }
                    catch (InvalidDataException)
                    {
                        return;
                    }

                    rebuildPresets();
                }));
            }
        }

        private static Container createRangeRow(LocalisableString label, OsuTextBox minBox, OsuTextBox maxBox) => new Container
        {
            RelativeSizeAxes = Axes.X,
            Height = 26,
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                    Colour = accent_colour,
                    Text = label,
                },
                new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    X = 56,
                    RelativeSizeAxes = Axes.X,
                    Width = 0.36f,
                    Height = 26,
                    Child = minBox,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    X = 26,
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = "~",
                },
                new Container
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    RelativeSizeAxes = Axes.X,
                    Width = 0.36f,
                    Height = 26,
                    Child = maxBox,
                },
            },
        };

        private static OsuTextBox createNumberBox(LocalisableString placeholder, Action onChanged)
        {
            var box = new OsuTextBox
            {
                RelativeSizeAxes = Axes.Both,
                PlaceholderText = placeholder,
            };
            box.Current.BindValueChanged(_ => onChanged());
            return box;
        }

        private static string formatDouble(double? value)
            => value is double v && double.IsFinite(v) ? v.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;

        private static double? parseDouble(string text)
            => double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;

        private static int? parseInt(string text)
            => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;
    }
}
