// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.Graphics;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2.Legacy;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Screens.RankingV2.Argon
{
    public partial class ArgonResultsFooter : CompositeDrawable, ISerialisableDrawable
    {
        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> components) => components.All(c => c is not ArgonResultsFooter && c is not LegacyOnlineRankingButton);
        public bool CanBeMoved => false;
        public bool CanBeRotated => false;
        public bool CanBeScaled(Axes _) => false;

        private static readonly Lock lease_lock = new Lock();
        private static readonly ConditionalWeakTable<Bindable<ScreenFooterContent?>, ArgonResultsFooter> active_leases = new ConditionalWeakTable<Bindable<ScreenFooterContent?>, ArgonResultsFooter>();

        private IResultsScreenV2? results;
        private ResultsScreen? v1Results;
        private SkinEditor? skinEditor;
        private Bindable<ScreenFooterContent?>? leasedTarget;
        private LeasedBindable<ScreenFooterContent?>? leasedFooterContent;
        private bool disposed;

        public ArgonResultsFooter()
        {
            RelativeSizeAxes = Axes.X;
            Height = ScreenFooter.HEIGHT;
        }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private readonly Bindable<float> uiScale = new BindableFloat(1);

        [BackgroundDependencyLoader]
        private void load(IResultsScreenV2? results, ResultsScreen? v1Results, SkinEditor? skinEditor, OsuConfigManager configManager)
        {
            Anchor = Anchor.BottomCentre;
            Origin = Anchor.BottomCentre;

            configManager.BindWith(OsuSetting.UIScale, uiScale);

            this.results = results;
            this.v1Results = v1Results;
            this.skinEditor = skinEditor;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            uiScale.BindValueChanged(_ =>
            {
                Height = ScreenFooterButton.HEIGHT * uiScale.Value;
                Y = ScreenFooter.HEIGHT * uiScale.Value;
            }, true);

            if (isLiveResultsFooter())
            {
                if (results != null)
                    acquireLease(results.FooterContent, results.CreateFooterContent());
                else if (v1Results != null)
                    acquireLease(v1Results.FooterContent, ScreenFooterContent.Argon(leftButtons: v1Results.CreateFooterButtons));

                return;
            }

            if (skinEditor != null)
            {
                InternalChild = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(7, 0),
                    ChildrenEnumerable = SoloResultsScreenV2.CreateLeftButtons(colours)
                };
            }
        }

        private bool isLiveResultsFooter()
            => !isSkinEditorPreviewInstance() && isAttachedToResultsScreen();

        private bool isAttachedToResultsScreen()
            => this.FindClosestParent<SoloResultsScreenV2>() != null
               || this.FindClosestParent<ResultsScreen>() != null;

        private bool isSkinEditorPreviewInstance()
            => this.FindClosestParent<SkinEditor>() != null
               || this.FindClosestParent<SkinComponentToolbox>() != null
               || this.FindClosestParent<EzSkinEditorScreen>() != null
               || this.FindClosestParent<EzSkinEditorComponentLibrarySection>() != null;

        private void acquireLease(Bindable<ScreenFooterContent?> footerContent, ScreenFooterContent content)
        {
            lock (lease_lock)
            {
                if (disposed)
                    return;

                // A replaced instance may still be queued for async disposal during rapid skin reloads.
                if (active_leases.TryGetValue(footerContent, out var previous) && !ReferenceEquals(previous, this))
                    previous.returnLeaseLocked();

                returnLeaseLocked();

                var lease = footerContent.BeginLease(true);
                leasedFooterContent = lease;
                leasedTarget = footerContent;
                active_leases.AddOrUpdate(footerContent, this);
                lease.Value = content;
            }
        }

        private void returnLeaseLocked()
        {
            if (leasedTarget != null && active_leases.TryGetValue(leasedTarget, out var owner) && ReferenceEquals(owner, this))
                active_leases.Remove(leasedTarget);

            leasedTarget = null;

            if (leasedFooterContent != null)
            {
                var lease = leasedFooterContent;
                leasedFooterContent = null;
                lease.Return();
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                lock (lease_lock)
                {
                    disposed = true;
                    returnLeaseLocked();
                }
            }

            base.Dispose(isDisposing);
        }

        #region ISerialisableDrawable

        public bool UsesFixedAnchor { get; set; } = true;

        #endregion
    }
}
