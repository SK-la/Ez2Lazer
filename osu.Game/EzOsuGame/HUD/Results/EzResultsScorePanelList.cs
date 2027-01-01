// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Collections.Specialized;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsScorePanelList : ScorePanelList, ISerialisableDrawable, IEzSceneHudComponent
    {
        private readonly HashSet<System.Guid> addedScoreIds = new HashSet<System.Guid>();

        [Resolved(CanBeNull = true)]
        private IBindableList<IScoreInfo>? v1Scores { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<IScoreInfo>? v2Score { get; set; }

        public EzResultsScorePanelList()
        {
            Width = 1;
            Height = 1;
        }

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (v1Scores != null)
                v1Scores.BindCollectionChanged(scoresChanged, true);
            else if (v2Score != null)
                v2Score.BindValueChanged(scoreChanged, true);
        }

        private void scoresChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems == null)
                return;

            foreach (object score in e.NewItems)
                addScore(score as IScoreInfo);
        }

        private void scoreChanged(ValueChangedEvent<IScoreInfo> score) => addScore(score.NewValue);

        private void addScore(IScoreInfo? score)
        {
            if (score is not ScoreInfo scoreInfo || !addedScoreIds.Add(scoreInfo.ID))
                return;

            AddScore(scoreInfo);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                if (v1Scores != null)
                    v1Scores.CollectionChanged -= scoresChanged;

                if (v2Score != null)
                    v2Score.ValueChanged -= scoreChanged;
            }

            base.Dispose(isDisposing);
        }
    }
}
