// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public static class BmsBeatmapAudioResolver
    {
        public static bool TryResolveContentSource(BeatmapInfo? beatmapInfo, out string folder, out IBmsChartResourceProvider? provider)
            => TryResolveContentSource(beatmapInfo, BackbeatContentService.INSTANCE, out folder, out provider);

        public static bool TryResolveContentSource(BeatmapInfo? beatmapInfo, IBackbeatContentSource backbeatSource, out string folder, out IBmsChartResourceProvider? provider)
            => TryResolveContentSource(
                beatmapInfo,
                BackbeatVirtualLibrary.IsBackbeatBeatmap(beatmapInfo) ? BmsLibrarySource.Backbeat : BmsLibrarySource.Local,
                backbeatSource,
                out folder,
                out provider);

        /// <summary>
        /// Resolves audio/resource content strictly within <paramref name="expectedSource"/>.
        /// Never falls back across Local and Backbeat sources.
        /// </summary>
        public static bool TryResolveContentSource(BeatmapInfo? beatmapInfo, BmsLibrarySource expectedSource, IBackbeatContentSource? backbeatSource,
                                                   out string folder, out IBmsChartResourceProvider? provider)
        {
            folder = string.Empty;
            provider = null;
            if (beatmapInfo == null || !string.Equals(beatmapInfo.Ruleset.ShortName, "bms", StringComparison.Ordinal))
                return false;

            if (expectedSource == BmsLibrarySource.Backbeat)
            {
                if (backbeatSource == null || !BackbeatVirtualLibrary.TryGetBundleId(beatmapInfo, out string bundleId))
                    return false;

                provider = backbeatSource.TryOpenChart(bundleId);
                return provider != null;
            }

            if (BackbeatVirtualLibrary.IsBackbeatBeatmap(beatmapInfo))
                return false;

            BeatmapSetInfo? set = beatmapInfo.BeatmapSet;
            if (set == null || !set.IsExternallyHosted)
                return false;

            return BMSExternalPath.TryGetContentRoot(set, out folder);
        }

        public static bool TryResolveContentSource(BeatmapSetInfo? beatmapSet, out string folder, out IBmsChartResourceProvider? provider)
        {
            folder = string.Empty;
            provider = null;
            if (beatmapSet == null || !beatmapSet.IsExternallyHosted)
                return false;

            if (BackbeatVirtualLibrary.TryGetBundleId(beatmapSet, out string bundleId))
            {
                provider = BackbeatContentService.INSTANCE.TryOpenChart(bundleId);
                return provider != null;
            }

            return BMSExternalPath.TryGetContentRoot(beatmapSet, out folder);
        }

        public static bool HasSelectedContentSource(IBeatmapInfo? beatmapInfo)
            => beatmapInfo is BeatmapInfo info && TryResolveContentSource(info, out _, out _);

        public static BmsKeySoundManager? TryPrepare(IWorkingBeatmap workingBeatmap, AudioManager audioManager, bool preloadKeySounds)
        {
            BeatmapInfo? info = workingBeatmap.BeatmapInfo as BeatmapInfo;
            if (info == null)
                return null;

            string folder;
            IBmsChartResourceProvider? provider;

            if (workingBeatmap is BMSWorkingBeatmap bmsWorking)
            {
                if (!TryResolveContentSource(info, bmsWorking.LibrarySource, bmsWorking.LibrarySource == BmsLibrarySource.Backbeat ? BackbeatContentService.INSTANCE : null, out folder, out provider))
                    return null;
            }
            else if (!TryResolveContentSource(info, out folder, out provider))
            {
                return null;
            }

            var manager = new BmsKeySoundManager(audioManager, folder, provider);

            if (workingBeatmap.Beatmap is BMSBeatmap bmsBeatmap)
            {
                if (preloadKeySounds)
                    manager.Prepare(bmsBeatmap.HitObjects, bmsBeatmap.BackgroundSoundEvents);
                else
                    manager.EnsureBackgroundSoundEvents(bmsBeatmap.BackgroundSoundEvents);
                return manager;
            }

            if (!preloadKeySounds)
                return manager;

            if (workingBeatmap.Beatmap == null)
                manager.Prepare(Array.Empty<HitObject>());
            else
                manager.Prepare(ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(workingBeatmap.Beatmap).HitObjects);
            return manager;
        }
    }
}
