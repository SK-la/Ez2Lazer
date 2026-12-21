// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Game.EzOsuGame.Edit;
using osu.Game.Scoring;
using SkinEditorComponent = osu.Game.Overlays.SkinEditor.SkinEditor;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Resolves the score a Results V2 HUD should display.
    /// Hypothetical snapshot values are used when live; otherwise the stored score is returned unchanged.
    /// </summary>
    public static class EzResultsDisplayScore
    {
        /// <summary>
        /// Whether score-summary HUDs should consume the screen-level environment snapshot.
        /// </summary>
        public static bool UsesEnvironmentAnalysis(
            EzResultsEnvironmentAnalysis? analysis,
            EzResultsV2PreviewState? previewState,
            SkinEditorComponent? skinEditor)
            => analysis != null
               && previewState?.IsLayoutEditorPreview != true
               && !EzSkinEditorActiveState.Active
               && skinEditor == null;

        /// <summary>
        /// Returns the hypothetical <see cref="EzResultsEnvironmentSnapshot.DisplayScore"/> when a matching snapshot is live;
        /// otherwise returns <paramref name="stored"/>. Never mutates the stored score.
        /// </summary>
        public static IScoreInfo Resolve(
            IScoreInfo stored,
            EzResultsEnvironmentAnalysis? analysis,
            EzResultsV2PreviewState? previewState = null,
            SkinEditorComponent? skinEditor = null)
        {
            if (!UsesEnvironmentAnalysis(analysis, previewState, skinEditor) || stored is not ScoreInfo storedScore)
                return stored;

            var snapshot = analysis!.CurrentSnapshot.Value;

            if (snapshot == null || !Matches(snapshot, storedScore))
                return stored;

            return snapshot.DisplayScore;
        }

        /// <summary>
        /// Whether <paramref name="displayed"/> is a hypothetical clone rather than the stored score.
        /// </summary>
        public static bool IsHypotheticalDisplay(IScoreInfo stored, IScoreInfo displayed)
            => !ReferenceEquals(stored, displayed);

        internal static bool Matches(EzResultsEnvironmentSnapshot snapshot, ScoreInfo scoreInfo)
            => ReferenceEquals(snapshot.StoredScore, scoreInfo)
               || (snapshot.StoredScore.ID == scoreInfo.ID && snapshot.StoredScore.Hash == scoreInfo.Hash);
    }

    /// <summary>
    /// Subscribes a Results V2 HUD to environment snapshot publication and editor-preview changes.
    /// </summary>
    internal sealed class EzResultsDisplayScoreBinder : IDisposable
    {
        private readonly Action refresh;
        private readonly EzResultsV2PreviewState? previewState;
        private IBindable<int>? analysisVersion;
        private bool disposed;

        public EzResultsDisplayScoreBinder(
            EzResultsEnvironmentAnalysis? analysis,
            EzResultsV2PreviewState? previewState,
            Action refresh)
        {
            this.previewState = previewState;
            this.refresh = refresh;

            if (analysis != null)
            {
                analysisVersion = analysis.AnalysisVersion.GetBoundCopy();
                analysisVersion.BindValueChanged(onAnalysisChanged, false);
            }

            if (previewState != null)
                previewState.Changed += onPreviewChanged;

            EzSkinEditorActiveState.ActiveChanged += onPreviewChanged;
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;

            analysisVersion?.UnbindAll();
            analysisVersion = null;

            if (previewState != null)
                previewState.Changed -= onPreviewChanged;

            EzSkinEditorActiveState.ActiveChanged -= onPreviewChanged;
        }

        private void onAnalysisChanged(ValueChangedEvent<int> _) => refresh();

        private void onPreviewChanged() => refresh();
    }
}
