// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Collections;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osuTK;
using osuTK.Graphics;
using WebCommonStrings = osu.Game.Resources.Localisation.Web.CommonStrings;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmapSet : Panel
    {
        public const float HEIGHT = CarouselItem.DEFAULT_HEIGHT * 1.6f;

        public Bindable<HashSet<BeatmapInfo>?> VisibleBeatmaps { get; } = new Bindable<HashSet<BeatmapInfo>?>();

        private Box chevronBackground = null!;
        private PanelSetBackground setBackground = null!;
        private ScheduledDelegate? scheduledBackgroundRetrieval;

        private OsuSpriteText titleText = null!;
        private OsuSpriteText artistText = null!;
        private Drawable chevronIcon = null!;
        private PanelUpdateBeatmapButton updateButton = null!;
        private BeatmapSetOnlineStatusPill statusPill = null!;
        private SpreadDisplay spreadDisplay = null!;
        private MeasuredFlowContainer metadataFlow = null!;
        private MeasuredFlowContainer statusFlow = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private Bindable<EzMaterialUiMode> materialUiMode = null!;

        [Resolved]
        private BeatmapSetOverlay? beatmapOverlay { get; set; }

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        internal double MaxLoadCompleteMsForTest { get; private set; }
        internal double MaxPrepareForUseMsForTest { get; private set; }
        internal double MaxBackgroundRetrievalMsForTest { get; private set; }
        internal double MaxUpdateMsForTest { get; private set; }
        internal double MaxUpdateSubtreeMsForTest { get; private set; }
        internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }
        internal SpreadDisplay SpreadDisplayForTest => spreadDisplay;
        internal PanelSetBackground SetBackgroundForTest => setBackground;
        internal double MaxMetadataFlowUpdateSubtreeMsForTest => metadataFlow.MaxUpdateSubtreeMsForTest;
        internal long MaxMetadataFlowUpdateSubtreeAtTimestampForTest => metadataFlow.MaxUpdateSubtreeAtTimestampForTest;
        internal double MaxStatusFlowUpdateSubtreeMsForTest => statusFlow.MaxUpdateSubtreeMsForTest;
        internal long MaxStatusFlowUpdateSubtreeAtTimestampForTest => statusFlow.MaxUpdateSubtreeAtTimestampForTest;

        private GroupedBeatmapSet groupedBeatmapSet
        {
            get
            {
                Debug.Assert(Item != null);
                return (GroupedBeatmapSet)Item!.Model;
            }
        }

        public PanelBeatmapSet()
        {
            PanelXOffset = 20f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Height = HEIGHT;

            materialUiMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);

            Icon = chevronIcon = new Container
            {
                Size = new Vector2(0, 22),
                Child = new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Icon = FontAwesome.Solid.ChevronRight,
                    Size = new Vector2(8),
                    X = 1f,
                    Colour = colourProvider.Background5,
                },
            };

            Background = chevronBackground = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = Color4.White,
                Alpha = 0f,
            };

            Content.Children = new Drawable[]
            {
                setBackground = new PanelSetBackground(),
                metadataFlow = new MeasuredFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Padding = new MarginPadding { Top = 7.5f, Left = 15, Bottom = 13 },
                    Children = new Drawable[]
                    {
                        titleText = new OsuSpriteText
                        {
                            Font = OsuFont.Style.Heading1.With(typeface: Typeface.TorusAlternate),
                        },
                        artistText = new OsuSpriteText
                        {
                            Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                        },
                        statusFlow = new MeasuredFlowContainer
                        {
                            Direction = FillDirection.Horizontal,
                            AutoSizeAxes = Axes.Both,
                            Margin = new MarginPadding { Top = 4f },
                            Children = new Drawable[]
                            {
                                statusPill = new BeatmapSetOnlineStatusPill
                                {
                                    Origin = Anchor.CentreLeft,
                                    Anchor = Anchor.CentreLeft,
                                    TextSize = OsuFont.Style.Caption2.Size,
                                    Margin = new MarginPadding { Right = 5f },
                                    Animated = false,
                                },
                                updateButton = new PanelUpdateBeatmapButton
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Margin = new MarginPadding { Right = 5f, Top = -2f },
                                },
                                spreadDisplay = new SpreadDisplay
                                {
                                    Origin = Anchor.CentreLeft,
                                    Anchor = Anchor.CentreLeft,
                                    VisibleBeatmaps = { BindTarget = VisibleBeatmaps },
                                },
                            },
                        }
                    }
                }
            };
        }

        protected override void LoadComplete()
        {
            long loadCompleteStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            base.LoadComplete();

            Expanded.BindValueChanged(_ => onExpanded(), true);
            materialUiMode.BindValueChanged(_ => onExpanded());
            KeyboardSelected.BindValueChanged(k => KeyboardSelected.Value = k.NewValue, true);

            if (loadCompleteStart != 0)
                MaxLoadCompleteMsForTest = Math.Max(MaxLoadCompleteMsForTest, Stopwatch.GetElapsedTime(loadCompleteStart).TotalMilliseconds);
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

        protected override void Update()
        {
            long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            base.Update();

            if (Item == null)
            {
                scheduledBackgroundRetrieval?.Cancel();
                scheduledBackgroundRetrieval = null;
            }

            // Keep accent strip width in sync while the chevron icon animates open/closed.
            if (EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value))
                ApplyAcrylicIconStripBackground(chevronBackground, true, colourProvider.Highlight1);

            if (updateStart != 0)
                MaxUpdateMsForTest = Math.Max(MaxUpdateMsForTest, Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds);
        }

        private void onExpanded()
        {
            bool acrylic = EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value);

            // Cancel size/alpha fades before retargeting — a FadeIn started while still full-bleed white
            // is what washed the whole set card under acrylic.
            chevronBackground.ClearTransforms();

            if (acrylic)
            {
                ApplyAcrylicIconStripBackground(chevronBackground, true, colourProvider.Highlight1);
                chevronBackground.Alpha = Expanded.Value ? 1f : 0f;
            }
            else
            {
                ApplyAcrylicIconStripBackground(chevronBackground, false, Color4.White);

                if (Expanded.Value)
                    chevronBackground.FadeIn(DURATION / 2, Easing.OutQuint);
                else
                    chevronBackground.FadeOut(DURATION, Easing.OutQuint);
            }

            if (Expanded.Value)
            {
                chevronIcon.ResizeWidthTo(18, DURATION * 1.5f, Easing.OutElasticQuarter);
                chevronIcon.FadeTo(1f, DURATION, Easing.OutQuint);
            }
            else
            {
                chevronIcon.ResizeWidthTo(0f, DURATION, Easing.OutQuint);
                chevronIcon.FadeTo(0f, DURATION, Easing.OutQuint);
            }

            spreadDisplay.Expanded.Value = Expanded.Value;
        }

        protected override void PrepareForUse()
        {
            long prepareForUseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            base.PrepareForUse();

            var beatmapSet = groupedBeatmapSet.BeatmapSet;

            // Choice of background image matches BSS implementation (always uses the lowest `beatmap_id` from the set).
            scheduledBackgroundRetrieval?.Cancel();
            scheduledBackgroundRetrieval = Scheduler.AddDelayed(s =>
            {
                if (Item == null)
                    return;

                long backgroundRetrievalStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                setBackground.Beatmap = beatmaps.GetWorkingBeatmapIfNotCached(s.Beatmaps.MinBy(b => b.OnlineID));

                if (backgroundRetrievalStart != 0)
                    MaxBackgroundRetrievalMsForTest = Math.Max(MaxBackgroundRetrievalMsForTest, Stopwatch.GetElapsedTime(backgroundRetrievalStart).TotalMilliseconds);
            }, beatmapSet, 50);

            titleText.Text = new RomanisableString(beatmapSet.Metadata.TitleUnicode, beatmapSet.Metadata.Title);
            artistText.Text = new RomanisableString(beatmapSet.Metadata.ArtistUnicode, beatmapSet.Metadata.Artist);
            updateButton.BeatmapSet = beatmapSet;
            statusPill.Status = beatmapSet.Status;
            spreadDisplay.BeatmapSet.Value = beatmapSet;

            if (prepareForUseStart != 0)
                MaxPrepareForUseMsForTest = Math.Max(MaxPrepareForUseMsForTest, Stopwatch.GetElapsedTime(prepareForUseStart).TotalMilliseconds);
        }

        internal override void ResetPerformanceMeasurementsForTest()
        {
            base.ResetPerformanceMeasurementsForTest();
            MaxLoadCompleteMsForTest = 0;
            MaxPrepareForUseMsForTest = 0;
            MaxBackgroundRetrievalMsForTest = 0;
            MaxUpdateMsForTest = 0;
            MaxUpdateSubtreeMsForTest = 0;
            MaxUpdateSubtreeAtTimestampForTest = 0;
            metadataFlow.ResetMeasurementForTest();
            statusFlow.ResetMeasurementForTest();
            spreadDisplay.ResetPerformanceMeasurementsForTest();
            setBackground.ResetPerformanceMeasurementsForTest();
        }

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            scheduledBackgroundRetrieval?.Cancel();
            scheduledBackgroundRetrieval = null;
            setBackground.Beatmap = null;
            updateButton.BeatmapSet = null;
            spreadDisplay.BeatmapSet.Value = null;
        }

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        public override MenuItem[] ContextMenuItems
        {
            get
            {
                if (Item == null)
                    return Array.Empty<MenuItem>();

                var beatmapSet = groupedBeatmapSet.BeatmapSet;

                List<MenuItem> items = new List<MenuItem>();

                if (Expanded.Value)
                {
                    if (songSelect is SoloSongSelect soloSongSelect)
                    {
                        // Assume the current set has one of its beatmaps selected since it is expanded.
                        items.Add(new OsuMenuItem(ButtonSystemStrings.Edit.ToSentence(), MenuItemType.Standard, () => soloSongSelect.Edit(soloSongSelect.Beatmap.Value.BeatmapInfo))
                        {
                            Icon = FontAwesome.Solid.PencilAlt
                        });
                        items.Add(new OsuMenuItemSpacer());
                    }
                }
                else
                {
                    items.Add(new OsuMenuItem(WebCommonStrings.ButtonsExpand.ToSentence(), MenuItemType.Highlighted, () => TriggerClick()));
                    items.Add(new OsuMenuItemSpacer());
                }

                if (beatmapSet.OnlineID > 0)
                {
                    items.Add(new OsuMenuItem(LocalisableString.Interpolate($@"{CommonStrings.Details}..."), MenuItemType.Standard, () => beatmapOverlay?.FetchAndShowBeatmapSet(beatmapSet.OnlineID)));

                    if (beatmapSet.GetOnlineURL(api, ruleset.Value) is string url)
                        items.Add(new OsuMenuItem(CommonStrings.CopyLink, MenuItemType.Standard, () => game?.CopyToClipboard(url)));

                    items.Add(new OsuMenuItemSpacer());
                }

                var collectionItems = realm.Realm.All<BeatmapCollection>()
                                           .OrderBy(c => c.Name)
                                           .AsEnumerable()
                                           .Select(createCollectionMenuItem)
                                           .ToList();

                if (manageCollectionsDialog != null)
                    collectionItems.Add(new OsuMenuItem(LocalisableString.Interpolate($@"{CommonStrings.Manage}..."), MenuItemType.Standard, manageCollectionsDialog.Show));

                items.Add(new OsuMenuItem(CommonStrings.Collections) { Items = collectionItems });

                if (beatmapSet.Beatmaps.Any(b => b.Hidden))
                    items.Add(new OsuMenuItem(SongSelectStrings.RestoreAllHidden, MenuItemType.Standard, () => songSelect?.RestoreAllHidden(beatmapSet)));

                items.Add(new OsuMenuItem(WebCommonStrings.ButtonsDelete, MenuItemType.Destructive, () => songSelect?.Delete(beatmapSet)));
                return items.ToArray();
            }
        }

        private MenuItem createCollectionMenuItem(BeatmapCollection collection)
        {
            var beatmapSet = groupedBeatmapSet.BeatmapSet;

            TernaryState state;

            int countExisting = beatmapSet.Beatmaps.Count(b => collection.BeatmapMD5Hashes.Contains(b.MD5Hash));

            if (countExisting == beatmapSet.Beatmaps.Count)
                state = TernaryState.True;
            else if (countExisting > 0)
                state = TernaryState.Indeterminate;
            else
                state = TernaryState.False;

            var liveCollection = collection.ToLive(realm);

            return new TernaryStateToggleMenuItem(collection.Name, MenuItemType.Standard, s =>
            {
                Task.Run(() => liveCollection.PerformWrite(c =>
                {
                    foreach (var b in beatmapSet.Beatmaps)
                    {
                        switch (s)
                        {
                            case TernaryState.True:
                                if (c.BeatmapMD5Hashes.Contains(b.MD5Hash))
                                    continue;

                                c.BeatmapMD5Hashes.Add(b.MD5Hash);
                                break;

                            case TernaryState.False:
                                c.BeatmapMD5Hashes.Remove(b.MD5Hash);
                                break;
                        }
                    }
                }));
            })
            {
                State = { Value = state }
            };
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
    }
}
