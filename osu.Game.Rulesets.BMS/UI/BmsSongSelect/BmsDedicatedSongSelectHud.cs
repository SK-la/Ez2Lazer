// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// The live regions of the dedicated BMS song select, handed to the HUD components that host them.
    /// Cached by <see cref="BmsBmsSongSelect"/> so components loaded from the layout can find their region.
    /// </summary>
    internal sealed class BmsDedicatedSongSelectHudRegions
    {
        private readonly Dictionary<Type, Drawable> regions = new Dictionary<Type, Drawable>();
        private readonly Dictionary<Type, string> labels = new Dictionary<Type, string>();

        public EzLayoutContainer? Container { get; set; }

        public void Set(Type componentType, Drawable region, string label)
        {
            regions[componentType] = region;
            labels[componentType] = label;
        }

        public Drawable? Get(Type componentType) => regions.GetValueOrDefault(componentType);

        public string GetLabel(Type componentType) => labels.GetValueOrDefault(componentType) ?? componentType.Name;
    }

    /// <summary>
    /// Base of the dedicated BMS song select HUD components that stand for one region of the screen
    /// (song list, filter bar, bottom bar, search box, title strip). The region itself is built and driven
    /// by the screen; the component hosts it so the skin editor can move and resize it like any HUD component.
    /// </summary>
    [EzHudComponentFamily(EzHudComponentFamily.Ez)]
    public abstract partial class BmsDedicatedHudRegionComponent : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        [Resolved(canBeNull: true)]
        private BmsDedicatedSongSelectHudRegions? hudRegions { get; set; }

        private Drawable? hosted;
        private OsuSpriteText? previewLabel;
        private Box? previewBackground;
        private bool removalScheduled;

        protected abstract string DefaultLabel { get; }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            attachIfLive();
        }

        protected override void Update()
        {
            base.Update();

            if (hosted == null)
                attachIfLive();
        }

        private bool isLive()
        {
            if (hudRegions?.Container == null)
                return false;

            for (Drawable? d = Parent; d != null; d = d.Parent)
            {
                if (ReferenceEquals(d, hudRegions.Container))
                    return true;
            }

            return false;
        }

        private SkinnableContainer? findForeignSkinnableContainer()
        {
            for (Drawable? d = Parent; d != null; d = d.Parent)
            {
                if (d is SkinnableContainer container)
                    return container;
            }

            return null;
        }

        private void clearPreview()
        {
            if (previewLabel != null)
            {
                RemoveInternal(previewLabel, true);
                previewLabel = null;
            }

            if (previewBackground != null)
            {
                RemoveInternal(previewBackground, true);
                previewBackground = null;
            }
        }

        private void attachIfLive()
        {
            if (!isLive())
            {
                if (findForeignSkinnableContainer() is { } foreignContainer)
                {
                    clearPreview();

                    if (!removalScheduled)
                    {
                        removalScheduled = true;
                        Schedule(() =>
                        {
                            if (IsDisposed || isLive())
                                return;

                            foreignContainer.Remove(this, true);
                        });
                    }

                    return;
                }

                if (previewLabel == null)
                {
                    AddInternal(previewLabel = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = hudRegions?.GetLabel(GetType()) ?? DefaultLabel,
                    });
                    AddInternal(previewBackground = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.White.Opacity(0.08f),
                        Depth = 1,
                    });
                }

                return;
            }

            Drawable? region = hudRegions?.Get(GetType());

            if (region == null || ReferenceEquals(hosted, region))
                return;

            clearPreview();

            // The region can only have one parent. A previous host (for example before a layout reload) releases it first.
            if (region.Parent is BmsDedicatedHudRegionComponent previousHost && !ReferenceEquals(previousHost, this))
                previousHost.detachHosted(region);
            else if (region.Parent is Container<Drawable> previousContainer)
                previousContainer.Remove(region, false);

            hosted = region;
            region.Anchor = Anchor.TopLeft;
            region.Origin = Anchor.TopLeft;
            region.Position = Vector2.Zero;
            // The host component carries the region's original margin and relative position.
            region.Margin = new MarginPadding();
            region.RelativePositionAxes = Axes.None;
            region.RelativeSizeAxes = Axes.Both;
            region.Size = Vector2.One;

            if (!ReferenceEquals(region.Parent, this))
                AddInternal(region);

            OnHostedRegionAttached();
        }

        protected virtual void OnHostedRegionAttached()
        {
        }

        internal void DetachHostedForLayoutReload()
            => detachHosted();

        private void detachHosted(Drawable? target = null)
        {
            Drawable? region = target ?? hosted;

            if (region == null)
                return;

            if (ReferenceEquals(hosted, region))
                hosted = null;

            if (ReferenceEquals(region.Parent, this))
                RemoveInternal(region, false);
        }

        protected override void Dispose(bool isDisposing)
        {
            // Keep the screen's region alive when the layout drops or reloads this component.
            if (isDisposing && ThreadSafety.IsUpdateThread)
                detachHosted();

            base.Dispose(isDisposing);
        }
    }

    /// <summary>HUD component hosting the SCORE DATA panel of the dedicated BMS song select.</summary>
    public partial class BmsScoreDataHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "SCORE DATA";

        public BmsScoreDataHudComponent()
        {
            Anchor = Anchor.BottomLeft;
            Origin = Anchor.BottomLeft;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(BmsSongSelectShell.SCORE_DATA_WIDTH, BmsSongSelectShell.SCORE_DATA_HEIGHT);
            Position = new Vector2(BmsSongSelectShell.SCORE_DATA_X, -BmsSongSelectShell.CONTENT_BOTTOM_OFFSET);
        }
    }

    /// <summary>HUD component hosting the grade and clear lamp panel of the dedicated BMS song select.</summary>
    public partial class BmsGradeLampHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "GRADE / LAMP";

        public BmsGradeLampHudComponent()
        {
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(BmsSongSelectShell.GRADE_LAMP_WIDTH, BmsSongSelectShell.GRADE_LAMP_HEIGHT);
            Position = new Vector2(BmsSongSelectShell.GRADE_LAMP_X, BmsSongSelectShell.GRADE_LAMP_TOP_Y);
        }
    }

    /// <summary>Layout container that detaches BMS-owned regions before asynchronous component disposal.</summary>
    internal sealed partial class BmsDedicatedHudLayoutContainer : EzLayoutContainer
    {
        public BmsDedicatedHudLayoutContainer(EzConfigLayoutStore store, string layoutFile)
            : base(store, layoutFile, null, GlobalSkinnableContainers.SongSelect)
        {
        }

        protected override void ClearInternal(bool disposeChildren = true)
        {
            defaultPlacements.Clear();
            foreach (BmsDedicatedHudRegionComponent component in this.ChildrenOfType<BmsDedicatedHudRegionComponent>().ToArray())
                component.DetachHostedForLayoutReload();

            base.ClearInternal(disposeChildren);
        }
    }

    /// <summary>HUD component hosting the score leaderboard of the dedicated BMS song select.</summary>
    public partial class BmsScoreLeaderboardHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "LEADERBOARD";

        public BmsScoreLeaderboardHudComponent()
        {
            Anchor = Anchor.BottomCentre;
            Origin = Anchor.BottomCentre;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(BmsSongSelectShell.LEADERBOARD_WIDTH, BmsSongSelectShell.LEADERBOARD_HEIGHT);
            Position = new Vector2(BmsSongSelectShell.LEADERBOARD_CENTRE_OFFSET_X, -BmsSongSelectShell.BOTTOM_PANEL_OFFSET);
        }
    }

    /// <summary>HUD component hosting the skill axis and KPS timeline panel of the dedicated BMS song select.</summary>
    public partial class BmsSkillAxisHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "SKILL AXIS";

        public BmsSkillAxisHudComponent()
        {
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            Size = new Vector2(BmsSongSelectShell.ANALYSIS_PANEL_WIDTH, BmsSongSelectShell.ANALYSIS_PANEL_HEIGHT);
            Position = new Vector2(BmsSongSelectShell.SKILL_AXIS_CENTRE_OFFSET_X, BmsSongSelectShell.ANALYSIS_CENTRE_OFFSET_Y);
        }
    }

    /// <summary>HUD component hosting the right-side song/folder list of the dedicated BMS song select.</summary>
    public partial class BmsSongListHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "SONG LIST";

        public BmsSongListHudComponent()
        {
            Anchor = Anchor.TopRight;
            Origin = Anchor.TopRight;
            RelativeSizeAxes = Axes.Both;
            Size = new Vector2(BmsSongSelectShell.LIST_WIDTH, BmsSongSelectShell.LIST_HEIGHT);
            Position = new Vector2(0, BmsSongSelectShell.LIST_TOP_Y);
        }
    }

    /// <summary>HUD component hosting the top-right song header and filter bar of the dedicated BMS song select.</summary>
    public partial class BmsSongHeaderHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "FILTER";

        [SettingSource(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_1), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_TOOLTIP))]
        public Bindable<BmsSortMode> QuickSlot1 { get; } = new Bindable<BmsSortMode>(BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS[0]);

        [SettingSource(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_2), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_TOOLTIP))]
        public Bindable<BmsSortMode> QuickSlot2 { get; } = new Bindable<BmsSortMode>(BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS[1]);

        [SettingSource(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_3), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_TOOLTIP))]
        public Bindable<BmsSortMode> QuickSlot3 { get; } = new Bindable<BmsSortMode>(BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS[2]);

        [SettingSource(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_4), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_TOOLTIP))]
        public Bindable<BmsSortMode> QuickSlot4 { get; } = new Bindable<BmsSortMode>(BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS[3]);

        [SettingSource(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_5), nameof(BmsStrings.SONG_SELECT_HUD_SLOT_TOOLTIP))]
        public Bindable<BmsSortMode> QuickSlot5 { get; } = new Bindable<BmsSortMode>(BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS[4]);

        public BmsSongHeaderHudComponent()
        {
            Anchor = Anchor.TopRight;
            Origin = Anchor.TopRight;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(BmsSongSelectShell.SONG_HEADER_WIDTH, BmsSongSelectShell.SONG_HEADER_HEIGHT);
            Position = Vector2.Zero;

            QuickSlot1.BindValueChanged(_ => applyQuickSlots());
            QuickSlot2.BindValueChanged(_ => applyQuickSlots());
            QuickSlot3.BindValueChanged(_ => applyQuickSlots());
            QuickSlot4.BindValueChanged(_ => applyQuickSlots());
            QuickSlot5.BindValueChanged(_ => applyQuickSlots());
        }

        public IReadOnlyList<BmsSortMode> GetQuickSlots() => new[]
        {
            QuickSlot1.Value,
            QuickSlot2.Value,
            QuickSlot3.Value,
            QuickSlot4.Value,
            QuickSlot5.Value,
        };

        protected override void OnHostedRegionAttached()
        {
            applyQuickSlots();
        }

        private void applyQuickSlots()
        {
            if (InternalChildren.OfType<BmsSongHeaderPanel>().FirstOrDefault() is BmsSongHeaderPanel panel)
                panel.SetQuickSlots(GetQuickSlots());
        }
    }

    /// <summary>HUD component hosting the bottom control bar of the dedicated BMS song select.</summary>
    public partial class BmsBottomControlHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "BOTTOM BAR";

        public BmsBottomControlHudComponent()
        {
            Anchor = Anchor.BottomLeft;
            Origin = Anchor.BottomLeft;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(1, BmsBottomControlBar.BAR_HEIGHT);
        }
    }

    /// <summary>HUD component hosting the search box of the dedicated BMS song select.</summary>
    public partial class BmsSearchHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "SEARCH";

        public BmsSearchHudComponent()
        {
            Anchor = Anchor.TopCentre;
            Origin = Anchor.TopLeft;
            UsesFixedAnchor = true;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(BmsSongSelectShell.SEARCH_WIDTH, BmsSongSelectShell.SEARCH_HEIGHT);
            Position = Vector2.Zero;
        }
    }

    /// <summary>HUD component hosting the title, breadcrumb and status strip left of the search box.</summary>
    public partial class BmsSongSelectTitleHudComponent : BmsDedicatedHudRegionComponent
    {
        protected override string DefaultLabel => "TITLE";

        public BmsSongSelectTitleHudComponent()
        {
            Anchor = Anchor.TopCentre;
            Origin = Anchor.TopRight;
            UsesFixedAnchor = true;
            RelativeSizeAxes = Axes.X;
            Size = new Vector2(BmsSongSelectShell.TITLE_WIDTH, BmsSongSelectShell.TITLE_HEIGHT);
            Position = Vector2.Zero;
        }
    }
}

