// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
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
    public abstract partial class BmsDedicatedHudRegionComponent : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        [Resolved(canBeNull: true)]
        private BmsDedicatedSongSelectHudRegions? hudRegions { get; set; }

        private Drawable? hosted;
        private OsuSpriteText? previewLabel;

        protected BmsDedicatedHudRegionComponent()
        {
            Size = new Vector2(300, 120);
        }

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

        private void attachIfLive()
        {
            if (hudRegions == null)
                return;

            if (!isLive())
            {
                if (previewLabel == null)
                {
                    AddInternal(previewLabel = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = hudRegions.GetLabel(GetType()),
                    });
                    AddInternal(new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.White.Opacity(0.08f),
                        Depth = 1,
                    });
                }

                return;
            }

            Drawable? region = hudRegions.Get(GetType());

            if (region == null || ReferenceEquals(hosted, region))
                return;

            // The region can only have one parent. A previous host (for example before a layout reload) releases it first.
            if (region.Parent is BmsDedicatedHudRegionComponent previousHost && !ReferenceEquals(previousHost, this))
                previousHost.detachHosted(region);
            else if (region.Parent is Container<Drawable> previousContainer && !ReferenceEquals(previousContainer, this))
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
    }

    /// <summary>HUD component hosting the grade and clear lamp panel of the dedicated BMS song select.</summary>
    public partial class BmsGradeLampHudComponent : BmsDedicatedHudRegionComponent
    {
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
            foreach (BmsDedicatedHudRegionComponent component in this.ChildrenOfType<BmsDedicatedHudRegionComponent>().ToArray())
                component.DetachHostedForLayoutReload();

            base.ClearInternal(disposeChildren);
        }
    }

    /// <summary>HUD component hosting the score leaderboard of the dedicated BMS song select.</summary>
    public partial class BmsScoreLeaderboardHudComponent : BmsDedicatedHudRegionComponent
    {
    }

    /// <summary>HUD component hosting the notes radar of the dedicated BMS song select.</summary>
    public partial class BmsNotesRadarHudComponent : BmsDedicatedHudRegionComponent
    {
    }

    /// <summary>HUD component hosting the right-side song/folder list of the dedicated BMS song select.</summary>
    public partial class BmsSongListHudComponent : BmsDedicatedHudRegionComponent
    {
    }

    /// <summary>HUD component hosting the top-right song header and filter bar of the dedicated BMS song select.</summary>
    public partial class BmsSongHeaderHudComponent : BmsDedicatedHudRegionComponent
    {
    }

    /// <summary>HUD component hosting the bottom control bar of the dedicated BMS song select.</summary>
    public partial class BmsBottomControlHudComponent : BmsDedicatedHudRegionComponent
    {
    }

    /// <summary>HUD component hosting the search box of the dedicated BMS song select.</summary>
    public partial class BmsSearchHudComponent : BmsDedicatedHudRegionComponent
    {
    }

    /// <summary>HUD component hosting the top-left title, breadcrumb and status strip of the dedicated BMS song select.</summary>
    public partial class BmsSongSelectTitleHudComponent : BmsDedicatedHudRegionComponent
    {
    }
}
