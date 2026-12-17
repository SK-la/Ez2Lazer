// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Solo-inspired presentation for the BMS-owned Raja navigator.
    /// </summary>
    public partial class BmsSongSelectShell : CompositeDrawable
    {
        private BmsSongSelectNavigator navigator;
        private BmsBarContext context;

        private readonly OsuSpriteText breadcrumbText;
        private readonly OsuSpriteText statusText;
        private readonly OsuSpriteText chartTitle;
        private readonly OsuSpriteText chartSubtitle;
        private readonly OsuSpriteText detailTitle;
        private readonly FillFlowContainer detailFlow;
        private readonly FillFlowContainer difficultyFlow;
        private readonly FillFlowContainer browseFlow;
        private readonly Container detailPanel;
        private readonly Container browsePanel;
        private readonly List<(BmsBar Bar, BmsRajaCarouselRow Row)> renderedBrowseRows = new List<(BmsBar Bar, BmsRajaCarouselRow Row)>();
        private OsuSpriteText? emptyListText;
        private BmsBar? lastClickedBrowseBar;
        private double lastBrowseClickTime;

        public BmsSongSelectShell(BmsSongSelectNavigator navigator, BmsBarContext context)
        {
            this.navigator = navigator;
            this.context = context;

            RelativeSizeAxes = Axes.Both;
            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black.Opacity(0.18f),
                    },
                    new Container
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        RelativeSizeAxes = Axes.X,
                        Width = 0.48f,
                        Height = 128,
                        Padding = new MarginPadding { Left = 24, Top = 14 },
                        Children = new Drawable[]
                        {
                            chartTitle = new OsuSpriteText
                            {
                                RelativeSizeAxes = Axes.X,
                                Font = OsuFont.GetFont(size: 28, weight: FontWeight.Bold),
                            },
                            chartSubtitle = new OsuSpriteText
                            {
                                Anchor = Anchor.TopLeft,
                                Origin = Anchor.TopLeft,
                                Y = 44,
                                RelativeSizeAxes = Axes.X,
                                Font = OsuFont.GetFont(size: 15, weight: FontWeight.SemiBold),
                                Colour = Colour4.White.Opacity(0.82f),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Font = OsuFont.Default.With(size: 12),
                                Colour = Colour4.White.Opacity(0.75f),
                                Text = BmsStrings.RAJA_HEADER_INPUT_HINT.ToString(),
                            },
                        },
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Top = 154, Left = 24, Right = 20, Bottom = 14 },
                        Children = new Drawable[]
                        {
                            detailPanel = createDetailPanel(out detailTitle, out detailFlow, out difficultyFlow),
                            browsePanel = createBrowsePanel(out breadcrumbText, out statusText, out browseFlow),
                        },
                    },
                },
            };

            navigator.Changed += refresh;
            refresh();
        }

        public event Action? RequestPlay;

        public event Action? RequestOpenDownload;

        public void Rebind(BmsSongSelectNavigator newNavigator, BmsBarContext newContext)
        {
            navigator.Changed -= refresh;
            navigator = newNavigator;
            context = newContext;
            navigator.Changed += refresh;
            refresh();
        }

        private static Container createDetailPanel(out OsuSpriteText heading, out FillFlowContainer details, out FillFlowContainer difficulties)
        {
            heading = new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                RelativeSizeAxes = Axes.X,
            };
            details = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 8),
            };
            difficulties = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 5),
            };

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Width = 0.43f,
                Masking = true,
                CornerRadius = 10,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black.Opacity(0.34f),
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding(18),
                        Children = new Drawable[]
                        {
                            heading,
                            new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Top = 42, Bottom = 8 },
                                Child = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 18),
                                    Children = new Drawable[]
                                    {
                                        details,
                                        new OsuSpriteText
                                        {
                                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                                            Colour = Colour4.White.Opacity(0.7f),
                                            Text = BmsStrings.RAJA_DIFFICULTY_LIST_HEADER,
                                        },
                                        difficulties,
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private static Container createBrowsePanel(out OsuSpriteText breadcrumb, out OsuSpriteText status, out FillFlowContainer rows)
        {
            breadcrumb = new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                RelativeSizeAxes = Axes.X,
            };
            status = new OsuSpriteText
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Font = OsuFont.Default.With(size: 11),
                Colour = Colour4.White.Opacity(0.68f),
            };
            rows = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
            };

            return new Container
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                RelativeSizeAxes = Axes.Both,
                Width = 0.55f,
                Children = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            breadcrumb,
                            status,
                            new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Top = 38 },
                                Child = rows,
                            },
                        },
                    },
                },
            };
        }

        private void refresh()
        {
            breadcrumbText.Text = navigator.Breadcrumb;
            statusText.Text = $"KEY: {context.KeyModeFilter.Current}  ·  排序: {context.SortPolicy.Mode}"
                              + (navigator.HasPreviousListPage || navigator.HasNextListPage ? $"  ·  第 {navigator.ListPageIndex + 1} 页" : string.Empty);

            refreshBrowseRows();
            refreshDetails();
        }

        private void refreshBrowseRows()
        {
            IReadOnlyList<BmsBar> bars = navigator.BrowseBars;
            bool rebuild = renderedBrowseRows.Count != bars.Count;

            if (!rebuild)
            {
                for (int i = 0; i < bars.Count; i++)
                {
                    if (!ReferenceEquals(renderedBrowseRows[i].Bar, bars[i]))
                    {
                        rebuild = true;
                        break;
                    }
                }
            }

            if (rebuild)
            {
                browseFlow.Clear();
                renderedBrowseRows.Clear();
                emptyListText = null;

                for (int i = 0; i < bars.Count; i++)
                {
                    int index = i;
                    BmsBar bar = bars[i];
                    BmsRajaRowInfo info = describeBar(bar, context);
                    var row = new BmsRajaCarouselRow(info, index == navigator.BrowseIndex, () => onBrowseRowClick(bar, index));
                    renderedBrowseRows.Add((bar, row));
                    browseFlow.Add(row);
                }
            }
            else
            {
                for (int i = 0; i < renderedBrowseRows.Count; i++)
                    renderedBrowseRows[i].Row.SetSelected(i == navigator.BrowseIndex);
            }

            if (bars.Count == 0 && emptyListText == null)
            {
                emptyListText = new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 14),
                    Colour = Colour4.White.Opacity(0.65f),
                    Text = BmsStrings.RAJA_EMPTY_LIST,
                    Padding = new MarginPadding { Vertical = 12 },
                };
                browseFlow.Add(emptyListText);
            }
            else if (bars.Count > 0 && emptyListText != null)
            {
                browseFlow.Remove(emptyListText, true);
                emptyListText = null;
            }
        }

        internal static BmsRajaRowInfo describeBar(BmsBar bar, BmsBarContext? context = null)
        {
            string title = bar is BmsSongBar songBar && string.IsNullOrWhiteSpace(songBar.Summary.Title)
                ? BmsStrings.RAJA_PLACEHOLDER_DASH.ToString()
                : bar.Title;

            switch (bar)
            {
                case BmsRajaRootCategoryBar category:
                    return new BmsRajaRowInfo(title, category.Subtitle, category.ChildCount.ToString("N0"), iconForCategory(category.Category), false);

                case BmsSongBar song:
                {
                    BmsAnalyticsRecord? analytics = null;
                    if (context != null && context.Analytics.TryGet(song.PathKey, out BmsAnalyticsRecord record))
                        analytics = record;

                    BmsClearLamp lamp = context?.LampStore.GetLamp(song.BeatmapId) ?? BmsClearLamp.NoPlay;
                    string artist = string.IsNullOrWhiteSpace(song.Summary.Artist)
                        ? (song.BackbeatBundleId == null ? BmsStrings.RAJA_SOURCE_LOCAL.ToString() : BmsStrings.RAJA_SOURCE_BACKBEAT.ToString())
                        : song.Summary.Artist;

                    return new BmsRajaRowInfo(
                        title,
                        artist,
                        string.Empty,
                        OsuIcon.RulesetMania,
                        true,
                        song.Summary.KeyCount,
                        song.Summary.PlayLevel,
                        formatLabel(song.Summary.FileName),
                        lamp,
                        analytics,
                        context?.LampStore.Scheme.GetLampColour(lamp),
                        context?.LampStore.Scheme.GetLampTextColour(lamp));
                }

                case BmsSongPackBar pack:
                    return new BmsRajaRowInfo(title, pack.Subtitle, pack.Difficulties.Count.ToString("N0"), FontAwesome.Solid.Music, false);

                case BmsMissingChartBar missing:
                    return new BmsRajaRowInfo(title, missing.Subtitle, missing.TableLevel,
                        missing.Entry.HasDownloadUrl ? FontAwesome.Solid.CloudDownloadAlt : FontAwesome.Solid.QuestionCircle, false);

                case BmsTableBar or BmsHashBar:
                    return new BmsRajaRowInfo(title, bar.Subtitle, string.Empty, FontAwesome.Solid.List, false);

                case BmsDirectoryBar:
                    return new BmsRajaRowInfo(title, bar.Subtitle, string.Empty, FontAwesome.Solid.Folder, false);

                default:
                    return new BmsRajaRowInfo(title, bar.Subtitle, string.Empty, FontAwesome.Solid.List, false);
            }
        }

        private static IconUsage iconForCategory(BmsRajaRootCategory category) => category switch
        {
            BmsRajaRootCategory.Library => FontAwesome.Solid.Book,
            BmsRajaRootCategory.Backbeat => FontAwesome.Solid.CloudDownloadAlt,
            BmsRajaRootCategory.Tables => FontAwesome.Solid.List,
            BmsRajaRootCategory.Collections => FontAwesome.Solid.Heart,
            _ => FontAwesome.Solid.Folder,
        };

        private static string formatLabel(string fileName)
        {
            string extension = Path.GetExtension(fileName).TrimStart('.');

            return string.IsNullOrWhiteSpace(extension) ? string.Empty : extension.ToUpperInvariant();
        }

        internal static string formatDifficultyRow(BmsSongBar song, BmsClearLamp lamp) => $"{lamp}   Lv.{song.Summary.PlayLevel} · {song.Summary.KeyCount}K";

        private void onBrowseRowClick(BmsBar bar, int index)
        {
            navigator.SelectBrowseIndex(index);

            if (bar is BmsDirectoryBar)
            {
                lastClickedBrowseBar = null;
                navigator.ActivateBrowse();
                return;
            }

            double now = Time.Current;
            bool doubleClick = ReferenceEquals(lastClickedBrowseBar, bar) && now - lastBrowseClickTime < 350;
            lastClickedBrowseBar = bar;
            lastBrowseClickTime = now;

            if (doubleClick)
                activateBrowseRow(bar);
        }

        private void activateBrowseRow(BmsBar bar)
        {
            navigator.ActivateBrowse();

            if (bar is BmsMissingChartBar)
            {
                if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    RequestOpenDownload?.Invoke();
                return;
            }

            if (bar is BmsSongBar or BmsSongPackBar && navigator.GetSelectedSong() is not null)
            {
                if (navigator.DifficultyBars.Count > 1)
                    navigator.FocusDifficulty();
                else
                    RequestPlay?.Invoke();
            }
        }

        private void refreshDetails()
        {
            detailFlow.Clear();
            difficultyFlow.Clear();

            BmsBar? selected = navigator.GetDetailBar();
            BmsSongBar? song = navigator.GetSelectedSong();

            if (song != null)
            {
                BmsChartSummary summary = song.Summary;
                chartTitle.Text = string.IsNullOrWhiteSpace(summary.Title) ? summary.FileName : summary.Title;
                chartSubtitle.Text = string.Join("  ·  ", summary.Artist, song.BackbeatBundleId == null ? BmsStrings.RAJA_SOURCE_LOCAL.ToString() : BmsStrings.RAJA_SOURCE_BACKBEAT.ToString());
                detailTitle.Text = chartTitle.Text;
                addDetail(BmsStrings.RAJA_DETAIL_CHART.ToString(), summary.FileName);
                addDetail(BmsStrings.RAJA_DETAIL_ARTIST.ToString(), summary.Artist);
                addDetail(BmsStrings.RAJA_DETAIL_LEVEL.ToString(), $"Lv.{summary.PlayLevel} / {summary.KeyCount}K");
                addDetail(BmsStrings.RAJA_DETAIL_BPM_LABEL.ToString(), summary.Bpm.ToString("0.#"));
                addDetail(BmsStrings.RAJA_DETAIL_OBJECTS.ToString(), summary.TotalNotes.ToString("N0"));
                addDetail(BmsStrings.RAJA_DETAIL_LAMP.ToString(), context.LampStore.GetLamp(song.BeatmapId).ToString());

                if (context.Analytics.TryGet(song.PathKey, out BmsAnalyticsRecord record))
                    addDetail(BmsStrings.RAJA_DETAIL_ANALYTICS.ToString(), BmsStrings.Raja_DetailAnalytics(record.Pp ?? 0, record.SunnySR ?? 0, record.AvgKps ?? 0, record.MaxKps ?? 0, record.StarRating ?? 0).ToString());

                for (int i = 0; i < navigator.DifficultyBars.Count; i++)
                {
                    int index = i;
                    BmsSongBar difficulty = navigator.DifficultyBars[index];
                    bool isSelected = index == navigator.DifficultyIndex;
                    difficultyFlow.Add(new BmsRajaDifficultyRow(difficulty, isSelected, context.LampStore.GetLamp(difficulty.BeatmapId),
                        () =>
                        {
                            navigator.SelectDifficultyIndex(index);
                            navigator.FocusDifficulty();
                        },
                        () =>
                        {
                            navigator.SelectDifficultyIndex(index);
                            RequestPlay?.Invoke();
                        }));
                }
            }
            else
            {
                chartTitle.Text = selected?.Title ?? "BMS";
                chartSubtitle.Text = selected?.Subtitle ?? string.Empty;
                detailTitle.Text = selected?.Title ?? BmsStrings.RAJA_PLACEHOLDER_DASH.ToString();

                if (selected is BmsMissingChartBar missing)
                {
                    addDetail(BmsStrings.RAJA_DETAIL_STATUS.ToString(), missing.Entry.HasDownloadUrl ? BmsStrings.RAJA_MISSING_DOWNLOAD.ToString() : BmsStrings.RAJA_MISSING.ToString());
                    addDetail(BmsStrings.RAJA_DETAIL_ARTIST.ToString(), missing.Entry.Artist);
                    addDetail(BmsStrings.RAJA_DETAIL_TABLE_LEVEL.ToString(), missing.TableLevel);
                }
                else if (selected != null)
                {
                    addDetail(BmsStrings.RAJA_DETAIL_CATEGORY.ToString(), navigator.Breadcrumb);
                    if (!string.IsNullOrWhiteSpace(selected.Subtitle))
                        addDetail(BmsStrings.RAJA_DETAIL_DESCRIPTION.ToString(), selected.Subtitle);
                }
            }
        }

        private void addDetail(string label, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            detailFlow.Add(new FillFlowContainer
            {
                Direction = FillDirection.Vertical,
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Font = OsuFont.Default.With(size: 11),
                        Colour = Colour4.White.Opacity(0.55f),
                        Text = label,
                    },
                    new TruncatingSpriteText
                    {
                        RelativeSizeAxes = Axes.X,
                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                        Text = value,
                    },
                },
            });
        }

        private void activateSelected()
        {
            BmsBar? selected = navigator.BrowseBars.ElementAtOrDefault(navigator.BrowseIndex);
            navigator.ActivateBrowse();

            if (selected is BmsMissingChartBar)
            {
                if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    RequestOpenDownload?.Invoke();
                return;
            }

            if (selected is BmsSongPackBar && navigator.DifficultyBars.Count > 1)
            {
                navigator.FocusDifficulty();
                return;
            }

            if (selected is BmsSongBar or BmsSongPackBar && navigator.GetSelectedSong() is not null)
            {
                if (navigator.DifficultyBars.Count > 1)
                    navigator.FocusDifficulty();
                else
                    RequestPlay?.Invoke();
            }
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            switch (e.Key)
            {
                case Key.Up:
                    if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
                        navigator.MoveDifficulty(-1);
                    else
                        navigator.MoveBrowse(-1);
                    return true;

                case Key.Down:
                    if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
                        navigator.MoveDifficulty(1);
                    else
                        navigator.MoveBrowse(1);
                    return true;

                case Key.Left:
                    if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
                        navigator.FocusList();
                    else if (!navigator.TryGoBack())
                        return base.OnKeyDown(e);
                    return true;

                case Key.Right:
                    if (navigator.BrowseBars.ElementAtOrDefault(navigator.BrowseIndex) is BmsDirectoryBar)
                        navigator.ActivateBrowse();
                    else
                        navigator.FocusDifficulty();
                    return true;

                case Key.Enter:
                    activateSelected();
                    return true;

                case Key.PageDown:
                    if (navigator.HasNextListPage)
                    {
                        navigator.MoveToNextListPage();
                        return true;
                    }
                    break;

                case Key.PageUp:
                    if (navigator.HasPreviousListPage)
                    {
                        navigator.MoveToPreviousListPage();
                        return true;
                    }
                    break;

                case Key.D:
                    if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    {
                        RequestOpenDownload?.Invoke();
                        return true;
                    }
                    break;

                case Key.Escape:
                    return navigator.TryGoBack();
            }

            return base.OnKeyDown(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
                navigator.Changed -= refresh;

            base.Dispose(isDisposing);
        }
    }

    internal sealed partial class BmsRajaDifficultyRow : CompositeDrawable
    {
        private readonly Action select;
        private readonly Action activate;
        private double lastClickTime;

        public BmsRajaDifficultyRow(BmsSongBar song, bool selected, BmsClearLamp lamp, Action select, Action activate)
        {
            this.select = select;
            this.activate = activate;
            RelativeSizeAxes = Axes.X;
            Height = 42;
            InternalChild = new OsuClickableContainer
            {
                RelativeSizeAxes = Axes.Both,
                Action = onClick,
                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 6,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = selected ? Colour4.FromHex("233B4B") : Colour4.Black.Opacity(0.3f) },
                        new TruncatingSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            X = 12,
                            RelativeSizeAxes = Axes.X,
                            Width = 0.94f,
                            Font = OsuFont.Default.With(size: 12, weight: FontWeight.SemiBold),
                            Text = BmsSongSelectShell.formatDifficultyRow(song, lamp),
                        },
                    },
                },
            };
        }

        private void onClick()
        {
            select();
            if (Time.Current - lastClickTime < 350)
                activate();
            lastClickTime = Time.Current;
        }
    }
}
