// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Skinning;
using osuTK.Graphics;
using SkinEditorComponent = osu.Game.Overlays.SkinEditor.SkinEditor;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Shared Ez V2 results HUD base. Binds the current score, loads analysis data asynchronously,
    /// and ignores stale completions after the score changes or the component is disposed.
    /// </summary>
    public abstract partial class EzResultsAnalysisComponent : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        [Resolved]
        private IBindable<IScoreInfo> score { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private ScoreManager? scoreManager { get; set; }

        [Resolved(CanBeNull = true)]
        private IEzReplaySession? replaySession { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsV2PreviewState? previewState { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsScoreDataCache? scoreDataCache { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsEnvironmentAnalysis? environmentAnalysis { get; set; }

        [Resolved(CanBeNull = true)]
        private SkinEditorComponent? skinEditor { get; set; }

        private IBindable<int>? backfillVersion;
        private IBindable<int>? analysisVersion;
        private readonly EzResultsLoadGate loadGate = new EzResultsLoadGate();
        private CancellationTokenSource? loadCancellation;
        private EzResultsScoreDataLoader? loader;

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        protected bool IsLayoutEditorPreview =>
            previewState?.IsLayoutEditorPreview == true
            || EzSkinEditorActiveState.Active
            || skinEditor != null;

        /// <summary>
        /// Whether this component should consume the screen-level hypothetical environment snapshot.
        /// </summary>
        protected bool UsesEnvironmentAnalysis => environmentAnalysis != null && !IsLayoutEditorPreview;

        protected EzResultsAnalysisComponent()
        {
            Width = 480;
            Height = 220;
        }

        protected IBindable<IScoreInfo> CurrentScore => score;

        /// <summary>
        /// Whether this component needs a playable beatmap before content can be created.
        /// </summary>
        protected virtual bool RequiresPlayableBeatmap => true;

        /// <summary>
        /// Whether the current score already has enough data to draw without waiting for a background load.
        /// </summary>
        protected virtual bool CanLoadFromScore(ScoreInfo scoreInfo)
            => !RequiresPlayableBeatmap && scoreInfo.HitEvents.Count > 0;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            loader = scoreDataCache?.Loader ?? new EzResultsScoreDataLoader(beatmapManager, scoreManager, replaySession);
            score.BindValueChanged(reloadOnScoreChanged, true);

            if (scoreDataCache != null)
            {
                backfillVersion = scoreDataCache.BackfillVersion.GetBoundCopy();
                backfillVersion.BindValueChanged(reloadOnBackfill, false);
            }

            if (environmentAnalysis != null)
            {
                analysisVersion = environmentAnalysis.AnalysisVersion.GetBoundCopy();
                analysisVersion.BindValueChanged(reloadOnEnvironmentChanged, false);
            }

            if (previewState != null)
                previewState.Changed += reloadOnPreviewContextChanged;

            EzSkinEditorActiveState.ActiveChanged += reloadOnPreviewContextChanged;
        }

        private void reload()
        {
            int generation = loadGate.Begin();
            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            loadCancellation = null;

            if (score.Value is not ScoreInfo scoreInfo)
            {
                ShowDataUnavailable();
                return;
            }

            if (UsesEnvironmentAnalysis)
            {
                applyEnvironmentSnapshot(scoreInfo, generation);
                return;
            }

            if (CanLoadFromScore(scoreInfo))
            {
                ApplySnapshot(new EzResultsScoreSnapshot(
                    scoreInfo,
                    null,
                    scoreInfo.HitEvents,
                    EzResultsHealthSeries.Resolve(scoreInfo),
                    Array.Empty<StatisticItem>()), generation);
                return;
            }

            if (IsLayoutEditorPreview)
                ShowPreviewFallback();

            var cancellation = loadCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = cancellation.Token;
            var currentLoader = loader!;
            var currentCache = scoreDataCache;
            bool requireBeatmap = RequiresPlayableBeatmap;

            Task.Run(() => currentCache != null
                    ? currentCache.EnsureAsync(scoreInfo, cancellationToken)
                    : currentLoader.LoadAsync(scoreInfo, requireBeatmap, cancellationToken))
                .ContinueWith(task => Schedule(() =>
                {
                    if (!loadGate.IsCurrent(generation) || cancellationToken.IsCancellationRequested)
                        return;

                    if (!task.IsCompletedSuccessfully)
                    {
                        ShowDataUnavailable();
                        return;
                    }

                    ApplySnapshot(task.GetResultSafely(), generation);
                }), TaskContinuationOptions.None);
        }

        /// <summary>
        /// Applies a completed load. Implementations must ignore the snapshot when <paramref name="generation"/> is no longer current.
        /// </summary>
        protected abstract void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation);

        protected virtual void ShowUnavailable()
        {
            if (IsLayoutEditorPreview)
                ShowPreviewFallback();
        }

        protected virtual void ShowDataUnavailable()
        {
            if (IsLayoutEditorPreview)
            {
                ShowPreviewFallback();
                return;
            }

            ClearContent();
            ShowUnavailable();
        }

        protected virtual void ShowPreviewFallback()
        {
            ReplaceContent(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Child = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.White,
                    Alpha = 0.08f,
                },
            });
        }

        protected bool IsCurrentLoad(int generation) => loadGate.IsCurrent(generation);

        protected virtual void ClearContent()
        {
            ClearInternal(true);
        }

        protected virtual void ReplaceContent(Drawable content)
        {
            ClearContent();
            AddInternal(content);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                loadGate.Invalidate();
                loadCancellation?.Cancel();
                loadCancellation?.Dispose();

                if (score != null)
                    score.ValueChanged -= reloadOnScoreChanged;

                if (backfillVersion != null)
                    backfillVersion.ValueChanged -= reloadOnBackfill;

                if (analysisVersion != null)
                    analysisVersion.ValueChanged -= reloadOnEnvironmentChanged;

                if (previewState != null)
                    previewState.Changed -= reloadOnPreviewContextChanged;

                EzSkinEditorActiveState.ActiveChanged -= reloadOnPreviewContextChanged;
            }

            base.Dispose(isDisposing);
        }

        private void applyEnvironmentSnapshot(ScoreInfo scoreInfo, int generation)
        {
            var environmentSnapshot = environmentAnalysis!.CurrentSnapshot.Value;

            if (environmentSnapshot == null || !environmentSnapshotMatches(environmentSnapshot, scoreInfo))
            {
                if (IsLayoutEditorPreview)
                    ShowPreviewFallback();
                else if (environmentSnapshot != null)
                    ShowDataUnavailable();

                return;
            }

            ApplySnapshot(EzResultsScoreSnapshot.FromEnvironment(environmentSnapshot), generation);
        }

        private static bool environmentSnapshotMatches(EzResultsEnvironmentSnapshot snapshot, ScoreInfo scoreInfo)
            => ReferenceEquals(snapshot.StoredScore, scoreInfo)
               || (snapshot.StoredScore.ID == scoreInfo.ID && snapshot.StoredScore.Hash == scoreInfo.Hash);

        private void reloadOnScoreChanged(ValueChangedEvent<IScoreInfo> _) => reload();

        private void reloadOnBackfill(ValueChangedEvent<int> _)
        {
            if (UsesEnvironmentAnalysis)
                environmentAnalysis!.NotifyScoreDataChanged();

            reload();
        }

        private void reloadOnEnvironmentChanged(ValueChangedEvent<int> _) => reload();

        private void reloadOnPreviewContextChanged() => Schedule(reload);
    }
}
