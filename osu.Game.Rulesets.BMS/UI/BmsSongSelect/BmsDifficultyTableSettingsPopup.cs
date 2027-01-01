// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Dedicated BMS song-select difficulty table popup: grouping toggle, key-mode table list, and per-level selection.
    /// </summary>
    internal partial class BmsDifficultyTableSettingsPopup : VisibilityContainer
    {
        private const float panel_width_fraction = 0.57f;
        private const float panel_max_height_fraction = 0.70f;
        private const float panel_min_width_px = 760f;

        private static readonly Colour4 overlay_colour = new Colour4(0f, 0f, 0f, 0.55f);
        private static readonly Colour4 panel_colour = Colour4.FromHex("05070B").Opacity(0.98f);
        private static readonly Colour4 header_fill = Colour4.FromHex("080A0E").Opacity(0.46f);
        private static readonly Colour4 title_row_fill = Colour4.FromHex("080A0E").Opacity(0.55f);
        private static readonly Colour4 column_fill = Colour4.FromHex("080A0E").Opacity(0.28f);
        private static readonly Colour4 column_border = Colour4.FromHex("B8D3E0").Opacity(0.16f);
        private static readonly Colour4 accent = Colour4.FromHex("66CCFF");
        private static readonly Colour4 light = Colour4.FromHex("B8D3E0");
        private static readonly Colour4 text_secondary = Colour4.FromHex("DBE9F0");
        private static readonly Colour4 emphasis = Colour4.FromHex("99DDFF");
        private static readonly Colour4 toolbar_fill = light.Opacity(0.16f);
        private static readonly Colour4 toolbar_border = light.Opacity(0.40f);
        private static readonly Colour4 row_idle_fill = light.Opacity(0.10f);
        private static readonly Colour4 row_idle_border = light.Opacity(0.28f);
        private static readonly Colour4 delete_fill = Colour4.FromHex("E72C8B").Opacity(0.10f);
        private static readonly Colour4 delete_border = Colour4.FromHex("E72C8B").Opacity(0.55f);
        private static readonly Colour4 delete_icon = Colour4.FromHex("FFBACC");
        private static readonly Colour4 toggle_off = light.Opacity(0.22f);

        private BmsBarContext context;
        private IBmsDifficultyTableProvider tableProvider;
        private Action onGroupingChanged;
        private readonly FillFlowContainer tableColumn;
        private readonly FillFlowContainer levelColumn;
        private readonly TableDropdown tableDropdown;
        private readonly SelectAllButton selectAllButton;
        private readonly GroupingToggle groupingToggle;
        private readonly UrlPrompt urlPrompt;
        private BmsDifficultyTable? selectedTable;
        private ISystemFileSelector? fileSelector;
        private bool suppressing;
        private readonly Box classicBackground;
        private readonly EzMaterialPanelBackground materialBackground;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        public BmsDifficultyTableSettingsPopup(BmsBarContext context, IBmsDifficultyTableProvider tableProvider, Action onGroupingChanged)
        {
            this.context = context;
            this.tableProvider = tableProvider;
            this.onGroupingChanged = onGroupingChanged;

            RelativeSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                new DimLayer(Hide),
                new FittedPanel
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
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
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            RowDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 48),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new[] { createHeader() },
                                new Drawable[]
                                {
                                    new GridContainer
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding { Horizontal = 16, Bottom = 16, Top = 14 },
                                        ColumnDimensions = new[]
                                        {
                                            new Dimension(GridSizeMode.Relative, 0.25f),
                                            new Dimension(GridSizeMode.Absolute, 12),
                                            new Dimension(),
                                        },
                                        Content = new[]
                                        {
                                            new[]
                                            {
                                                createColumnSurface(new BasicScrollContainer
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    ClampExtension = 0,
                                                    Child = tableColumn = new FillFlowContainer
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                        AutoSizeAxes = Axes.Y,
                                                        Direction = FillDirection.Vertical,
                                                        Padding = new MarginPadding(8),
                                                        Spacing = new Vector2(0, 0),
                                                    },
                                                }),
                                                Spacer(),
                                                new GridContainer
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    RowDimensions = new[]
                                                    {
                                                        new Dimension(GridSizeMode.Absolute, 40),
                                                        new Dimension(GridSizeMode.Absolute, 8),
                                                        new Dimension(),
                                                    },
                                                    Content = new[]
                                                    {
                                                        new[] { createToolbar() },
                                                        [Empty()],
                                                        new Drawable[]
                                                        {
                                                            createColumnSurface(new GridContainer
                                                            {
                                                                RelativeSizeAxes = Axes.Both,
                                                                RowDimensions = new[]
                                                                {
                                                                    new Dimension(GridSizeMode.Absolute, 38),
                                                                    new Dimension(),
                                                                },
                                                                Content = new[]
                                                                {
                                                                    new[] { createLevelsHeader() },
                                                                    new Drawable[]
                                                                    {
                                                                        new BasicScrollContainer
                                                                        {
                                                                            RelativeSizeAxes = Axes.Both,
                                                                            ClampExtension = 0,
                                                                            Child = levelColumn = new FillFlowContainer
                                                                            {
                                                                                RelativeSizeAxes = Axes.X,
                                                                                AutoSizeAxes = Axes.Y,
                                                                                Direction = FillDirection.Vertical,
                                                                                Padding = new MarginPadding { Horizontal = 12, Top = 8, Bottom = 10 },
                                                                                Spacing = new Vector2(0, 4),
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            }),
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        urlPrompt = new UrlPrompt(importUrl),
                    },
                },
            };

            groupingToggle = headerToggle;
            tableDropdown = toolbarDropdown;
            selectAllButton = levelsSelectAll;
            refreshContents();
        }

        private GroupingToggle headerToggle = null!;
        private TableDropdown toolbarDropdown = null!;
        private SelectAllButton levelsSelectAll = null!;

        public void Rebind(BmsBarContext newContext, IBmsDifficultyTableProvider newTableProvider, Action newOnGroupingChanged)
        {
            context = newContext;
            tableProvider = newTableProvider;
            onGroupingChanged = newOnGroupingChanged;
            refreshContents();
        }

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig)
        {
            EzMaterialOverlayAlpha.BindExclusive(classicBackground, materialBackground, ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode));
        }

        protected override void PopIn()
        {
            refreshContents();
            materialBackground.MaterialCaptureVisible = true;
            this.FadeIn(120, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            materialBackground.MaterialCaptureVisible = false;
            urlPrompt.Hide();
            this.FadeOut(100, Easing.OutQuint);
        }

        internal void HidePromptOrSelf()
        {
            if (urlPrompt.IsVisible)
                urlPrompt.Hide();
            else
                Hide();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.Escape)
            {
                if (urlPrompt.IsVisible)
                {
                    urlPrompt.Hide();
                    return true;
                }

                Hide();
                return true;
            }

            return base.OnKeyDown(e);
        }

        private Drawable createHeader()
        {
            headerToggle = new GroupingToggle(toggleGrouping);

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = header_fill,
                    },
                    new TitleLabel(),
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(12, 0),
                        Margin = new MarginPadding { Right = 10 },
                        Children = new Drawable[]
                        {
                            headerToggle,
                            new IconButton
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Icon = FontAwesome.Solid.Times,
                                Scale = new Vector2(0.8f),
                                Action = Hide,
                                TooltipText = BmsStrings.SONG_SELECT_TABLE_CLOSE_TOOLTIP,
                            },
                        },
                    },
                    new Box
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        RelativeSizeAxes = Axes.X,
                        Height = 1,
                        Colour = light.Opacity(0.18f),
                        Margin = new MarginPadding { Horizontal = 16 },
                    },
                },
            };
        }

        private Drawable createToolbar()
        {
            toolbarDropdown = new TableDropdown(selectTable);

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                // Open dropdown menu draws over the level list below.
                Depth = -1,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.FromHex("080A0E").Opacity(0.22f),
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 8 },
                        ColumnDimensions = new[]
                        {
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.Absolute, 80),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.Absolute, 80),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.Absolute, 80),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.Absolute, 80),
                        },
                        Content = new[]
                        {
                            new[]
                            {
                                toolbarDropdown,
                                Spacer(),
                                new ToolbarIconButton(FontAwesome.Solid.Link, BmsStrings.SONG_SELECT_TABLE_ADD_URL_TOOLTIP, () => urlPrompt.Show()),
                                Spacer(),
                                new ToolbarIconButton(FontAwesome.Solid.FolderOpen, BmsStrings.SONG_SELECT_TABLE_ADD_FILE_TOOLTIP, addFileTable),
                                Spacer(),
                                new ToolbarIconButton(FontAwesome.Solid.Sync, BmsStrings.SONG_SELECT_TABLE_REFRESH_TOOLTIP, refreshSelectedTable),
                                Spacer(),
                                new ToolbarIconButton(FontAwesome.Solid.Trash, BmsStrings.SONG_SELECT_TABLE_DELETE_TOOLTIP, deleteSelectedTable, destructive: true),
                            },
                        },
                    },
                },
            };
        }

        private Drawable createLevelsHeader()
        {
            levelsSelectAll = new SelectAllButton(toggleSelectAll);

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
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
                        Margin = new MarginPadding { Left = 16 },
                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                        Colour = light.Opacity(0.90f),
                        Text = BmsStrings.SONG_SELECT_TABLE_LEVELS_HEADER,
                    },
                    levelsSelectAll,
                    new Box
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        RelativeSizeAxes = Axes.X,
                        Height = 1,
                        Colour = light.Opacity(0.16f),
                        Margin = new MarginPadding { Horizontal = 12 },
                    },
                },
            };
        }

        private static Container createColumnSurface(Drawable content)
        {
            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 2,
                BorderThickness = 1,
                BorderColour = column_border,
                Children = new[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = column_fill,
                    },
                    content,
                },
            };
        }

        private static Drawable Spacer() => new Container { RelativeSizeAxes = Axes.Both };

        private void refreshContents()
        {
            suppressing = true;

            try
            {
                groupingToggle.SetEnabled(context.TableGrouping.Enabled);
                rebuildTableColumn();
                rebuildDropdown();
                rebuildLevels();
            }
            finally
            {
                suppressing = false;
            }
        }

        private void rebuildTableColumn()
        {
            tableColumn.Clear();
            var tables = tableProvider.GetTables().Select(bar => bar.Table).ToList();

            if (selectedTable != null)
            {
                selectedTable = tables.FirstOrDefault(table =>
                    string.Equals(BmsDifficultyTableGroupingState.GetTableKey(table), BmsDifficultyTableGroupingState.GetTableKey(selectedTable), StringComparison.OrdinalIgnoreCase));
            }

            selectedTable ??= tables.FirstOrDefault();

            var groupedByMode = tables.GroupBy(table => BmsDifficultyTableKeyModeResolver.Infer(table, context))
                                      .ToDictionary(group => group.Key, group => group.ToList());

            foreach (BmsDifficultyTableKeyMode mode in BmsDifficultyTableKeyModeResolver.DISPLAY_ORDER)
            {
                if (!groupedByMode.TryGetValue(mode, out List<BmsDifficultyTable>? grouped) || grouped.Count == 0)
                    continue;

                bool firstGroup = tableColumn.Count == 0;
                tableColumn.Add(new KeyModeHeader(mode, firstGroup));

                foreach (BmsDifficultyTable table in grouped)
                {
                    bool selected = selectedTable != null
                                    && string.Equals(BmsDifficultyTableGroupingState.GetTableKey(table), BmsDifficultyTableGroupingState.GetTableKey(selectedTable), StringComparison.OrdinalIgnoreCase);
                    tableColumn.Add(new TableRow(table, selected, () => selectTable(table)));
                }
            }
        }

        private void rebuildDropdown()
        {
            var tables = tableProvider.GetTables().Select(bar => bar.Table).ToList();
            tableDropdown.SetTables(tables, selectedTable);
        }

        private void rebuildLevels()
        {
            levelColumn.Clear();

            if (selectedTable == null)
            {
                selectAllButton.SetAllSelected(false);
                return;
            }

            selectAllButton.SetAllSelected(context.TableGrouping.AreAllLevelsSelected(selectedTable));

            foreach (BmsTableLevel level in selectedTable.Levels)
            {
                var checkbox = new LevelCheckbox(selectedTable, level, context.TableGrouping.IsLevelSelected(selectedTable, level.Name), onLevelToggled);
                levelColumn.Add(checkbox);
            }
        }

        private void selectTable(BmsDifficultyTable table)
        {
            selectedTable = table;
            refreshContents();
        }

        private void toggleGrouping()
        {
            if (suppressing)
                return;

            context.TableGrouping.SetEnabled(!context.TableGrouping.Enabled);

            if (!string.IsNullOrWhiteSpace(context.TableGroupingPath))
                context.TableGrouping.Save(context.TableGroupingPath);

            groupingToggle.SetEnabled(context.TableGrouping.Enabled);
            onGroupingChanged();
        }

        private void toggleSelectAll()
        {
            if (selectedTable == null)
                return;

            context.TableGrouping.ToggleAllLevels(selectedTable);
            persistAndNotify();
        }

        private void onLevelToggled(BmsDifficultyTable table, string levelName, bool selected)
        {
            context.TableGrouping.SetLevelSelected(table, levelName, selected);
            persistAndNotify();
        }

        private void persistAndNotify()
        {
            if (!string.IsNullOrWhiteSpace(context.TableGroupingPath))
                context.TableGrouping.Save(context.TableGroupingPath);

            refreshContents();
            onGroupingChanged();
        }

        private void addFileTable()
        {
            fileSelector ??= host.CreateSystemFileSelector(BmsFileExtensions.TABLE_EXTENSIONS.ToArray());

            if (fileSelector == null)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_FILE_SELECTOR_UNAVAILABLE });
                return;
            }

            fileSelector.Selected -= onFileSelected;
            fileSelector.Selected += onFileSelected;
            fileSelector.Present();
        }

        private void onFileSelected(FileInfo file) => Schedule(() =>
        {
            if (context.TableStore == null)
                return;

            var imported = context.TableStore.ImportLocalFile(file.FullName);

            if (imported == null)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORT_FAILED });
                return;
            }

            selectedTable = imported;
            notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableImported(imported.Name) });
            persistAndNotify();
        });

        private void importUrl(string url)
        {
            var store = context.TableStore;

            if (store == null || string.IsNullOrWhiteSpace(url))
                return;

            notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORTING });

            Task.Run(async () =>
            {
                BmsDifficultyTable? imported = null;

                try
                {
                    imported = await store.ImportFromUrlAsync(url).ConfigureAwait(false);
                }
                catch (Exception)
                {
                }

                Schedule(() =>
                {
                    if (imported == null)
                    {
                        notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORT_FAILED });
                        return;
                    }

                    selectedTable = imported;
                    notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableImported(imported.Name) });
                    persistAndNotify();
                });
            });
        }

        private void refreshSelectedTable()
        {
            var store = context.TableStore;

            if (store == null)
                return;

            if (selectedTable == null)
            {
                store.Invalidate();
                persistAndNotify();
                return;
            }

            notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_REFRESHING });
            var current = selectedTable;

            Task.Run(async () =>
            {
                BmsDifficultyTable? reloaded = null;
                bool failed = false;

                try
                {
                    reloaded = await store.ReloadTableAsync(current).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    failed = true;
                }

                Schedule(() =>
                {
                    if (failed || reloaded == null)
                    {
                        notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_REFRESH_FAILED });
                        return;
                    }

                    selectedTable = ResolveSelectedTableAfterRefresh(selectedTable, current, reloaded);
                    persistAndNotify();
                });
            });
        }

        internal static BmsDifficultyTable? ResolveSelectedTableAfterRefresh(
            BmsDifficultyTable? selectedTable,
            BmsDifficultyTable refreshTarget,
            BmsDifficultyTable? reloaded)
        {
            if (!ReferenceEquals(selectedTable, refreshTarget))
                return selectedTable;

            return reloaded ?? selectedTable;
        }

        private void deleteSelectedTable()
        {
            if (context.TableStore == null || selectedTable == null)
                return;

            if (!context.TableStore.DeleteTable(selectedTable))
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_DELETE_FAILED });
                return;
            }

            notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableDeleted(selectedTable.Name) });
            selectedTable = null;
            persistAndNotify();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && fileSelector != null)
            {
                fileSelector.Selected -= onFileSelected;
                fileSelector.Dispose();
            }

            base.Dispose(isDisposing);
        }

        private partial class FittedPanel : Container
        {
            protected override bool OnClick(ClickEvent e) => true;

            protected override void Update()
            {
                base.Update();

                if (Parent == null)
                    return;

                float parentWidth = Parent.ChildSize.X;
                float parentHeight = Parent.ChildSize.Y;
                float widthFraction = panel_width_fraction;

                if (parentWidth * widthFraction < panel_min_width_px)
                    widthFraction = Math.Min(0.92f, panel_min_width_px / Math.Max(1f, parentWidth));

                // Prefer content-driven height around the design sample (~39%), capped at 70%.
                float contentHeight = Math.Clamp(estimateContentHeight(), parentHeight * 0.28f, parentHeight * panel_max_height_fraction);

                RelativeSizeAxes = Axes.None;
                Width = parentWidth * widthFraction;
                Height = contentHeight;
            }

            private float estimateContentHeight()
            {
                // Header 48 + body padding + toolbar 40 + gap 8 + levels header 38 + a few level rows.
                // Scroll areas absorb overflow beyond this estimate.
                return 48 + 14 + 16 + 40 + 8 + 38 + 8 + 8 * 34 + 16;
            }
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
            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_POPUP_TITLE_TOOLTIP;

            public TitleLabel()
            {
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                AutoSizeAxes = Axes.Both;
                Margin = new MarginPadding { Left = 22 };
                InternalChild = new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = BmsStrings.SONG_SELECT_TABLE_POPUP_TITLE,
                };
            }
        }

        private partial class GroupingToggle : CompositeDrawable, IHasTooltip
        {
            private readonly Box track;
            private readonly Circle nub;
            private readonly Action onToggle;
            private bool enabled = true;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_GROUPING_TOGGLE_TOOLTIP;

            public GroupingToggle(Action onToggle)
            {
                this.onToggle = onToggle;
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
                Size = new Vector2(46, 24);
                Masking = true;
                CornerRadius = 12;

                InternalChildren = new Drawable[]
                {
                    track = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = accent.Opacity(0.85f),
                    },
                    nub = new Circle
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.Centre,
                        Size = new Vector2(18),
                        Position = new Vector2(-12, 0),
                        Colour = Colour4.FromHex("080A0E").Opacity(0.92f),
                    },
                };
            }

            public void SetEnabled(bool isEnabled)
            {
                enabled = isEnabled;
                track.Colour = enabled ? accent.Opacity(0.85f) : toggle_off;
                nub.Anchor = enabled ? Anchor.CentreRight : Anchor.CentreLeft;
                nub.X = enabled ? -12 : 12;
            }

            protected override bool OnClick(ClickEvent e)
            {
                onToggle();
                return true;
            }
        }

        private partial class KeyModeHeader : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_KEY_GROUP_TOOLTIP;

            public KeyModeHeader(BmsDifficultyTableKeyMode mode, bool isFirst)
            {
                RelativeSizeAxes = Axes.X;
                Height = 22;
                Margin = new MarginPadding { Top = isFirst ? 0 : 10, Bottom = 4 };
                Masking = true;
                CornerRadius = 2;

                LocalisableString label = BmsDifficultyTableKeyModeResolver.GetLabel(mode);

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = title_row_fill,
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 8 },
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                Colour = light.Opacity(0.86f),
                                Text = label,
                            },
                            new Box
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                RelativeSizeAxes = Axes.X,
                                Width = 0.55f,
                                Height = 1,
                                Colour = light.Opacity(0.22f),
                            },
                        },
                    },
                };
            }
        }

        private partial class TableRow : CompositeDrawable, IHasTooltip
        {
            private readonly Box background;
            private readonly Box accentBar;
            private readonly Action onClick;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_ITEM_TOOLTIP;

            public TableRow(BmsDifficultyTable table, bool selected, Action onClick)
            {
                this.onClick = onClick;
                RelativeSizeAxes = Axes.X;
                Height = 30;
                Margin = new MarginPadding { Bottom = 4 };
                Masking = true;
                CornerRadius = 2;
                BorderThickness = 1;

                InternalChildren = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    accentBar = new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                        Width = 2,
                        Colour = accent,
                        Alpha = 0,
                        Margin = new MarginPadding { Vertical = 4 },
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Margin = new MarginPadding { Left = 14 },
                        Font = OsuFont.GetFont(size: 14),
                        Colour = text_secondary.Opacity(0.95f),
                        Text = string.IsNullOrWhiteSpace(table.Tag) ? table.Name : table.Tag,
                    },
                };

                applySelected(selected);
            }

            private void applySelected(bool selected)
            {
                if (selected)
                {
                    background.Colour = accent.Opacity(0.20f);
                    BorderColour = accent.Opacity(0.70f);
                    accentBar.Alpha = 1;
                }
                else
                {
                    background.Colour = row_idle_fill;
                    BorderColour = row_idle_border;
                    accentBar.Alpha = 0;
                }
            }

            protected override bool OnHover(HoverEvent e)
            {
                if (accentBar.Alpha < 1)
                    background.Colour = light.Opacity(0.20f);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (accentBar.Alpha < 1)
                    background.Colour = row_idle_fill;
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private partial class ToolbarIconButton : CompositeDrawable, IHasTooltip
        {
            private readonly Action onClick;

            public LocalisableString TooltipText { get; }

            public ToolbarIconButton(IconUsage icon, LocalisableString tooltip, Action onClick, bool destructive = false)
            {
                this.onClick = onClick;
                TooltipText = tooltip;
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                Size = new Vector2(80, 36);
                Masking = true;
                CornerRadius = 2;
                BorderThickness = 1;
                BorderColour = destructive ? delete_border : toolbar_border;

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = destructive ? delete_fill : toolbar_fill,
                    },
                    new SpriteIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(16),
                        Icon = icon,
                        Colour = destructive ? delete_icon : Colour4.White,
                    },
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private partial class TableDropdown : CompositeDrawable, IHasTooltip
        {
            private readonly OsuSpriteText label;
            private readonly FillFlowContainer menu;
            private readonly Action<BmsDifficultyTable> onSelected;
            private bool menuOpen;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_DROPDOWN_TOOLTIP;

            public TableDropdown(Action<BmsDifficultyTable> onSelected)
            {
                this.onSelected = onSelected;
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                RelativeSizeAxes = Axes.X;
                Height = 36;
                Masking = false;

                InternalChildren = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 2,
                        BorderThickness = 1,
                        BorderColour = toolbar_border,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = light.Opacity(0.12f),
                            },
                            label = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Margin = new MarginPadding { Left = 12, Right = 28 },
                                Font = OsuFont.GetFont(size: 14),
                                Colour = Colour4.White,
                            },
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                Margin = new MarginPadding { Right = 12 },
                                Size = new Vector2(10),
                                Icon = FontAwesome.Solid.ChevronDown,
                                Colour = text_secondary.Opacity(0.95f),
                            },
                        },
                    },
                    menu = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Y = 38,
                        Alpha = 0,
                        Masking = true,
                        CornerRadius = 2,
                        BorderThickness = 1,
                        BorderColour = toolbar_border,
                    },
                };
            }

            public void SetTables(IReadOnlyList<BmsDifficultyTable> tables, BmsDifficultyTable? selected)
            {
                label.Text = selected?.Name ?? BmsStrings.SONG_SELECT_TABLE_DROPDOWN_EMPTY.ToString();
                menu.Clear();

                foreach (BmsDifficultyTable table in tables)
                {
                    var captured = table;
                    menu.Add(new DropdownItem(table.Name, () =>
                    {
                        closeMenu();
                        onSelected(captured);
                    }));
                }
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (menuOpen)
                    closeMenu();
                else
                    openMenu();

                return true;
            }

            private void openMenu()
            {
                menuOpen = true;
                menu.FadeIn(80);
            }

            private void closeMenu()
            {
                menuOpen = false;
                menu.FadeOut(80);
            }

            private partial class DropdownItem : CompositeDrawable, IHasTooltip
            {
                private readonly Action onClick;

                public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_ITEM_TOOLTIP;

                public DropdownItem(string name, Action onClick)
                {
                    this.onClick = onClick;
                    RelativeSizeAxes = Axes.X;
                    Height = 26;

                    InternalChildren = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Colour4.FromHex("080A0E").Opacity(0.94f),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Margin = new MarginPadding { Left = 10 },
                            Font = OsuFont.GetFont(size: 12),
                            Colour = text_secondary,
                            Text = name,
                        },
                    };
                }

                protected override bool OnClick(ClickEvent e)
                {
                    onClick();
                    return true;
                }
            }
        }

        private partial class SelectAllButton : CompositeDrawable, IHasTooltip
        {
            private readonly OsuSpriteText label;
            private readonly Action onClick;
            private bool allSelected;

            public LocalisableString TooltipText => allSelected
                ? BmsStrings.SONG_SELECT_TABLE_DESELECT_ALL_TOOLTIP
                : BmsStrings.SONG_SELECT_TABLE_SELECT_ALL_TOOLTIP;

            public SelectAllButton(Action onClick)
            {
                this.onClick = onClick;
                Anchor = Anchor.CentreRight;
                Origin = Anchor.CentreRight;
                AutoSizeAxes = Axes.Both;
                Margin = new MarginPadding { Right = 16 };

                InternalChild = label = new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 13),
                    Colour = emphasis.Opacity(0.95f),
                };

                SetAllSelected(false);
            }

            public void SetAllSelected(bool selected)
            {
                allSelected = selected;
                label.Text = allSelected ? BmsStrings.SONG_SELECT_TABLE_DESELECT_ALL : BmsStrings.SONG_SELECT_TABLE_SELECT_ALL;
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private partial class LevelCheckbox : CompositeDrawable, IHasTooltip
        {
            private readonly BmsDifficultyTable table;
            private readonly string levelName;
            private readonly Action<BmsDifficultyTable, string, bool> onToggled;
            private readonly Container box;
            private readonly Box boxFill;
            private readonly SpriteIcon check;
            private readonly OsuSpriteText label;
            private bool selected;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_LEVEL_TOOLTIP;

            public LevelCheckbox(BmsDifficultyTable table, BmsTableLevel level, bool selected, Action<BmsDifficultyTable, string, bool> onToggled)
            {
                this.table = table;
                levelName = level.Name;
                this.onToggled = onToggled;
                this.selected = selected;

                RelativeSizeAxes = Axes.X;
                Height = 30;

                InternalChildren = new Drawable[]
                {
                    box = new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(16),
                        Masking = true,
                        CornerRadius = 2,
                        BorderThickness = 1,
                        Children = new Drawable[]
                        {
                            boxFill = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = Colour4.Transparent,
                            },
                            check = new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(9),
                                Icon = FontAwesome.Solid.Check,
                                Colour = Colour4.FromHex("080A0E"),
                            },
                        },
                    },
                    label = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Margin = new MarginPadding { Left = 26 },
                        Font = OsuFont.GetFont(size: 14),
                        Text = level.Name,
                    },
                };

                applySelected(selected);
            }

            private void applySelected(bool isSelected)
            {
                selected = isSelected;
                box.BorderColour = selected ? accent : light.Opacity(0.55f);
                boxFill.Colour = selected ? accent.Opacity(0.85f) : Colour4.Transparent;
                check.Alpha = selected ? 1 : 0;
                label.Colour = selected ? Colour4.White : light.Opacity(0.70f);
            }

            protected override bool OnClick(ClickEvent e)
            {
                applySelected(!selected);
                onToggled(table, levelName, selected);
                return true;
            }
        }

        private partial class UrlPrompt : VisibilityContainer
        {
            public bool IsVisible => State.Value == Visibility.Visible;

            public UrlPrompt(Action<string> onSubmit)
            {
                RelativeSizeAxes = Axes.Both;

                var textBox = new OsuTextBox
                {
                    Position = new Vector2(16, 42),
                    Size = new Vector2(388, 32),
                    PlaceholderText = BmsStrings.SONG_SELECT_TABLE_URL_PLACEHOLDER,
                };

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = overlay_colour,
                    },
                    new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(420, 120),
                        Masking = true,
                        CornerRadius = 2,
                        BorderThickness = 1,
                        BorderColour = toolbar_border,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = panel_colour,
                            },
                            new OsuSpriteText
                            {
                                Position = new Vector2(16, 14),
                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                Colour = Colour4.White,
                                Text = BmsStrings.SONG_SELECT_TABLE_URL_PROMPT,
                            },
                            textBox,
                            new UrlConfirmButton(() =>
                            {
                                string url = textBox.Text.Trim();
                                Hide();
                                onSubmit(url);
                            }),
                        },
                    },
                };
            }

            protected override void PopIn() => this.FadeIn(80);

            protected override void PopOut() => this.FadeOut(80);

            protected override bool OnClick(ClickEvent e) => true;

            private partial class UrlConfirmButton : CompositeDrawable, IHasTooltip
            {
                private readonly Action onClick;

                public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_URL_CONFIRM_TOOLTIP;

                public UrlConfirmButton(Action onClick)
                {
                    this.onClick = onClick;
                    Anchor = Anchor.BottomRight;
                    Origin = Anchor.BottomRight;
                    Size = new Vector2(88, 28);
                    Margin = new MarginPadding { Right = 16, Bottom = 12 };
                    Masking = true;
                    CornerRadius = 2;

                    InternalChildren = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = accent,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                            Colour = Colour4.FromHex("080A0E"),
                            Text = BmsStrings.SONG_SELECT_TABLE_URL_CONFIRM,
                        },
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
}
