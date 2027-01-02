// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Screens;

namespace osu.Game.Rulesets.BMS.UI.SongSelect
{
    /// <summary>
    /// Shared launch path from BMS song-select screens into <see cref="BMSPlayerLoader"/>.
    /// </summary>
    public static class BmsSongSelectPlayHelper
    {
        public static bool TryLaunchFromChart(
            OsuScreen screen,
            string chartPath,
            BMSChartCache? chartCache,
            BeatmapInfo? beatmapInfo,
            AudioManager audioManager,
            IRenderer renderer,
            MusicController? musicController,
            INotificationOverlay? notifications)
            => TryLaunchFromChart(screen, chartPath, chartCache, beatmapInfo, audioManager, renderer, musicController, notifications, null);

        public static bool TryLaunchFromChart(
            OsuScreen screen,
            string chartPath,
            BMSChartCache? chartCache,
            BeatmapInfo? beatmapInfo,
            AudioManager audioManager,
            IRenderer renderer,
            MusicController? musicController,
            INotificationOverlay? notifications,
            IBmsChartResourceProvider? resourceProvider)
        {
            if (string.IsNullOrEmpty(chartPath))
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = BmsStrings.SONG_SELECT_SOURCE_FILE_NOT_FOUND,
                });
                return false;
            }

            try
            {
                BeatmapInfo? info = beatmapInfo?.Detach();
                var workingBeatmap = new BMSWorkingBeatmap(chartPath, audioManager, renderer, chartCache, info, resourceProvider, null);

                Logger.Log(
                    $"[BMS] StartGame chart resolve: title={chartCache?.Title}, file={chartCache?.FileName}, path={chartPath}",
                    LoggingTarget.Runtime, LogLevel.Debug);

                screen.Beatmap.Value = workingBeatmap;
                musicController?.Stop();
                screen.Push(new BMSPlayerLoader(workingBeatmap));
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to launch BMS gameplay");
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_LoadBeatmapFailed(ex.Message) });
                return false;
            }
        }

        public static bool TryLaunchFromBeatmapInfo(
            OsuScreen screen,
            BeatmapInfo beatmapInfo,
            BMSBeatmapManager beatmapManager,
            AudioManager audioManager,
            IRenderer renderer,
            MusicController? musicController,
            INotificationOverlay? notifications)
        {
            if (!TryResolveSource(beatmapManager, beatmapInfo, out string chartPath, out BMSChartCache? chartCache, out IBmsChartResourceProvider? resourceProvider))
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_SOURCE_FILE_NOT_FOUND });
                return false;
            }

            return TryLaunchFromChart(screen, chartPath, chartCache, beatmapInfo, audioManager, renderer, musicController, notifications, resourceProvider);
        }

        public static bool TryResolveSource(BMSBeatmapManager beatmapManager, BeatmapInfo info, out string chartPath, out BMSChartCache? chartCache)
            => TryResolveSource(beatmapManager, info, out chartPath, out chartCache, out _);

        /// <summary>
        /// Resolves a Backbeat bundle to the chart source and the standalone <see cref="BeatmapInfo"/> that anchors its scores.
        /// A bundle without a Realm projection gets a detached identity that <see cref="BackbeatVirtualLibrary"/> recognises.
        /// </summary>
        public static bool TryResolveBackbeatSource(
            string bundleId,
            RealmAccess? realm,
            BMSBeatmapManager beatmapManager,
            RulesetInfo bmsRulesetInfo,
            string title,
            IBackbeatContentSource backbeatSource,
            out BeatmapInfo? beatmapInfo,
            out string chartPath,
            out IBmsChartResourceProvider? resourceProvider)
        {
            chartPath = string.Empty;
            resourceProvider = null;
            beatmapInfo = findProjection(realm, bundleId)
                          ?? new BeatmapInfo(bmsRulesetInfo, new BeatmapDifficulty(), new BeatmapMetadata
                          {
                              Title = title,
                              Source = "BMS",
                          })
                          {
                              ID = BackbeatVirtualLibrary.CreateBeatmapId(bundleId),
                              Hash = bundleId,
                          };

            BackbeatBmsChart? chart = backbeatSource.TryOpenChart(bundleId);
            if (chart == null)
                return false;

            string bundleTag = $"backbeat-bundle:{bundleId}";
            if (beatmapInfo.Metadata.Tags.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(bundleTag, StringComparer.Ordinal) != true)
                beatmapInfo.Metadata.Tags = BackbeatVirtualLibrary.CreateTag(bundleId, (int)beatmapInfo.Difficulty.CircleSize, null);

            if (!chart.ChartData.IsEmpty)
            {
                beatmapInfo.Hash = BmsContentHash.LooksLikeSha256(chart.Sha256)
                    ? chart.Sha256
                    : BmsContentHash.ComputeBytes(chart.ChartData.Span).PreferredScoreHash;
            }
            chartPath = BackbeatVirtualLibrary.GetVirtualChartPath(bundleId, chart.Extension);
            resourceProvider = chart;
            return true;
        }

        // The projection only adds metadata; its id and hash equal the detached identity's, so a failed lookup is not fatal.
        private static BeatmapInfo? findProjection(RealmAccess? realm, string bundleId)
        {
            try
            {
                return realm?.Run(r => r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundleId))?.Detach());
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"[BMS] Backbeat projection lookup failed for bundle {bundleId}");
                return null;
            }
        }

        public static bool TryResolveSource(BMSBeatmapManager beatmapManager, BeatmapInfo info, out string chartPath, out BMSChartCache? chartCache, out IBmsChartResourceProvider? resourceProvider)
            => TryResolveSource(beatmapManager, info, BackbeatContentService.INSTANCE, out chartPath, out chartCache, out resourceProvider);

        public static bool TryResolveSource(BMSBeatmapManager beatmapManager,
                                            BeatmapInfo info,
                                            IBackbeatContentSource backbeatSource,
                                            out string chartPath,
                                            out BMSChartCache? chartCache,
                                            out IBmsChartResourceProvider? resourceProvider)
            => TryResolveSource(
                beatmapManager,
                info,
                BackbeatVirtualLibrary.IsBackbeatBeatmap(info) ? BmsLibrarySource.Backbeat : BmsLibrarySource.Local,
                backbeatSource,
                out chartPath,
                out chartCache,
                out resourceProvider);

        /// <summary>
        /// Resolves a beatmap strictly within <paramref name="expectedSource"/>.
        /// Local never falls back to Backbeat, and Backbeat never falls back to local disk paths.
        /// </summary>
        public static bool TryResolveSource(BMSBeatmapManager beatmapManager,
                                            BeatmapInfo info,
                                            BmsLibrarySource expectedSource,
                                            IBackbeatContentSource? backbeatSource,
                                            out string chartPath,
                                            out BMSChartCache? chartCache,
                                            out IBmsChartResourceProvider? resourceProvider)
        {
            chartPath = string.Empty;
            chartCache = null;
            resourceProvider = null;

            if (expectedSource == BmsLibrarySource.Backbeat)
            {
                if (backbeatSource == null || !BackbeatVirtualLibrary.TryGetBundleId(info, out string bundleId))
                    return false;

                BackbeatBmsChart? chart = backbeatSource.TryOpenChart(bundleId);

                if (chart == null)
                    return false;

                resourceProvider = chart;
                chartPath = BackbeatVirtualLibrary.GetVirtualChartPath(bundleId, chart.Extension);
                return true;
            }

            if (BackbeatVirtualLibrary.IsBackbeatBeatmap(info))
                return false;

            if (tryResolveRealmExternalPath(info, out string realmPath))
                chartPath = realmPath;
            else if (beatmapManager.TryGetSourceReference(info.ID, out BMSSourceReference byId))
                chartPath = byId.ChartPath;
            else if (!string.IsNullOrEmpty(info.MD5Hash) && beatmapManager.TryGetSourceReferenceByHash(info.MD5Hash, out BMSSourceReference byHash))
                chartPath = byHash.ChartPath;
            else
                return false;

            if (!beatmapManager.TryGetChart(info.ID, out chartCache)
                && !string.IsNullOrEmpty(info.MD5Hash))
                beatmapManager.TryGetChartByPathKey(info.MD5Hash, out chartCache);

            return !string.IsNullOrEmpty(chartPath);
        }

        private static bool tryResolveRealmExternalPath(BeatmapInfo info, out string chartPath)
        {
            chartPath = string.Empty;
            string? contentRoot = info.BeatmapSet?.GetEffectiveExternalContentRoot();
            string? relativePath = info.Path;

            if (string.IsNullOrWhiteSpace(contentRoot)
                || string.IsNullOrWhiteSpace(relativePath)
                || Path.IsPathRooted(relativePath))
                return false;

            try
            {
                string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentRoot));
                string candidate = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
                string relative = Path.GetRelativePath(fullRoot, candidate);

                if (relative.Equals("..", StringComparison.Ordinal)
                    || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal)
                    || Path.IsPathRooted(relative)
                    || !File.Exists(candidate))
                    return false;

                chartPath = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
