// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// The left portion of the song select screen which houses the metadata or leaderboards wedge, along with controls
    /// to switch between them and adjust specifics.
    /// </summary>
    public partial class BeatmapDetailsArea : VisibilityContainer
    {
        private readonly bool deferInitialContent;
        private Header header = null!;
        private Container contentContainer = null!;
        private bool initialContentAwaitingUpdate;
        private bool contentLoadPending;
        private int contentLoadSequence;
        internal bool InitialContentReadyForTest => IsLoaded && header.InitialisationReadyForTest && currentContent?.IsLoaded == true;
        internal bool EzAnalysisControlsReadyForTest => header.EzAnalysisControlsReadyForTest;
        internal double MaxUpdateSubtreeMsForTest { get; private set; }
        internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }

        /// <summary>
        /// Shared with <see cref="FilterControl"/> before <see cref="Header"/> exists; <see cref="Header.RightRadarMode"/> mirrors this in <see cref="load"/>.
        /// </summary>
        public Bindable<EzRadarDisplayMode> RightRadarMode { get; } = new Bindable<EzRadarDisplayMode>(EzRadarDisplayMode.MSDSkillDual);

        public BeatmapDetailsArea()
            : this(false)
        {
        }

        internal BeatmapDetailsArea(bool deferInitialContent)
        {
            this.deferInitialContent = deferInitialContent;
            RelativeSizeAxes = Axes.X;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            const float header_height = 35f;

            InternalChildren = new Drawable[]
            {
                new ShearAligningWrapper(header = new Header
                {
                    Shear = -OsuGame.SHEAR,
                    RelativeSizeAxes = Axes.X,
                    Height = header_height,
                }),
                new ShearAligningWrapper(contentContainer = new Container
                {
                    Shear = -OsuGame.SHEAR,
                    Padding = new MarginPadding { Top = header_height },
                    RelativeSizeAxes = Axes.Both,
                })
                {
                    Depth = 1f,
                },
            };

            header.RightRadarMode.BindTarget = RightRadarMode;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            header.Type.BindValueChanged(_ => updateDisplay());

            if (deferInitialContent)
                initialContentAwaitingUpdate = true;
            else
                updateDisplay();
        }

        protected override void Update()
        {
            base.Update();

            if (!initialContentAwaitingUpdate)
                return;

            initialContentAwaitingUpdate = false;
            Schedule(() =>
            {
                if (currentContent == null && !contentLoadPending)
                    updateDisplay();
            });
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

        protected override void PopIn()
        {
            this.MoveToX(0, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeIn(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        protected override void PopOut()
        {
            this.MoveToX(-150, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeOut(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        private Drawable? currentContent;

        private void updateDisplay()
        {
            currentContent?.Hide();
            currentContent?.Expire();
            currentContent = null;
            contentLoadPending = true;
            int loadSequence = ++contentLoadSequence;

            Drawable newContent = header.Type.Value switch
            {
                Header.Selection.Ranking when !GlobalConfigStore.EzConfig.Get<bool>(Ez2Setting.FlowMode) => new BeatmapLeaderboardWedge
                {
                    Scope = { BindTarget = header.Scope },
                    Sorting = { BindTarget = header.Sorting },
                    FilterBySelectedMods = { BindTarget = header.FilterBySelectedMods },
                    ModFilter = { BindTarget = header.ModFilter },
                },
                Header.Selection.EzAnalysis => new BeatmapEzAnalysisWedge
                {
                    TargetUsername = { BindTarget = header.EzAnalysisPlayer },
                    LeftRadarMode = { BindTarget = header.LeftRadarMode },
                    RightRadarMode = { BindTarget = header.RightRadarMode },
                },
                _ => new BeatmapMetadataWedge(),
            };

            LoadComponentAsync(newContent, loaded =>
            {
                if (IsDisposed || loadSequence != contentLoadSequence)
                {
                    loaded.Expire();
                    return;
                }

                contentLoadPending = false;
                currentContent = loaded;
                contentContainer.Add(loaded);
                loaded.Show();
            });
        }

        public void Refresh()
        {
            if (currentContent is BeatmapLeaderboardWedge leaderboardWedge)
                leaderboardWedge.RefetchScores();
        }
    }
}
