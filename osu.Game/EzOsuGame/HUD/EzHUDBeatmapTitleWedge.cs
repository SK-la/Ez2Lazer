// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.EzOsuGame.HUD
{
    /// <summary>
    /// Song-select HUD component hosting Solo song select's top-left <see cref="BeatmapTitleWedge"/>.
    /// Safe to place in Solo song select, custom song select screens, and skin-editor previews,
    /// including standalone <see cref="WorkingBeatmap"/> instances without a Realm <see cref="BeatmapSetInfo"/>.
    /// </summary>
    [EzHudComponentFamily(EzHudComponentFamily.Ez)]
    public partial class EzHUDBeatmapTitleWedge : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        /// <summary>Default width of the title wedge HUD component.</summary>
        public const float DEFAULT_WIDTH = 520;

        /// <summary>Default height of the title wedge HUD component.</summary>
        public const float DEFAULT_HEIGHT = 196;

        /// <inheritdoc />
        public bool UsesFixedAnchor { get; set; }

        /// <inheritdoc />
        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        private readonly Bindable<SongSelect.BeatmapSetLookupResult?> fallbackOnlineLookup =
            new Bindable<SongSelect.BeatmapSetLookupResult?>(SongSelect.BeatmapSetLookupResult.Completed(null));

        private BeatmapTitleWedge? titleWedge;

        /// <summary>Creates a new <see cref="EzHUDBeatmapTitleWedge"/> with its default song-select dimensions.</summary>
        public EzHUDBeatmapTitleWedge()
        {
            Size = new Vector2(DEFAULT_WIDTH, DEFAULT_HEIGHT);
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

            if (parent.Get<IBindable<SongSelect.BeatmapSetLookupResult?>>() == null)
                dependencies.CacheAs<IBindable<SongSelect.BeatmapSetLookupResult?>>(fallbackOnlineLookup);

            if (parent.Get<OverlayColourProvider>() == null)
                dependencies.Cache(new OverlayColourProvider(OverlayColourScheme.Aquamarine));

            return dependencies;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (!hasRequiredDependencies())
            {
                InternalChild = createPlaceholder();
                return;
            }

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Shear = OsuGame.SHEAR,
                Masking = true,
                Child = new ShearAligningWrapper(titleWedge = new BeatmapTitleWedge()),
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            titleWedge?.Show();
        }

        private bool hasRequiredDependencies() =>
            Dependencies.Get<IBindable<WorkingBeatmap>>() != null
            && Dependencies.Get<IBindable<RulesetInfo>>() != null
            && Dependencies.Get<IBindable<IReadOnlyList<Mod>>>() != null
            && Dependencies.Get<LocalisationManager>() != null
            && Dependencies.Get<RealmAccess>() != null
            && Dependencies.Get<EzAnalysisCache>() != null
            && Dependencies.Get<Ez2ConfigManager>() != null
            && Dependencies.Get<BeatmapDifficultyCache>() != null
            && Dependencies.Get<OsuColour>() != null
            && Dependencies.Get<RulesetStore>() != null
            && Dependencies.Get<OsuConfigManager>() != null
            && Dependencies.Get<IAPIProvider>() != null;

        private static Drawable createPlaceholder() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = BeatmapTitleWedge.CORNER_RADIUS,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Colour4.Black.Opacity(0.55f),
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                    Text = nameof(BeatmapTitleWedge),
                },
            },
        };
    }
}
