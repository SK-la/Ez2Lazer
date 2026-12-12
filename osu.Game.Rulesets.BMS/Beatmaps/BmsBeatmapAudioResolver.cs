// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Prepares BMS keysounds for externally hosted library beatmaps (Realm index + on-disk folder).
    /// </summary>
    public static class BmsBeatmapAudioResolver
    {
        /// <summary>
        /// Resolves the keysound source for an externally hosted BMS set: either a Backbeat bundle
        /// provider or the on-disk BMS folder.
        /// </summary>
        public static bool TryResolveContentSource(BeatmapSetInfo? beatmapSet, out string folder, out IBmsChartResourceProvider? provider)
        {
            folder = string.Empty;
            provider = null;

            if (beatmapSet == null || !beatmapSet.IsExternallyHosted)
                return false;

            if (BackbeatVirtualLibrary.TryGetBundleId(beatmapSet, out string bundleId))
            {
                provider = BackbeatContentService.Instance.TryOpenChart(bundleId);
                return provider != null;
            }

            return BMSExternalPath.TryGetContentRoot(beatmapSet, out folder);
        }

        public static BmsKeysoundManager? TryPrepare(IWorkingBeatmap workingBeatmap, AudioManager audioManager, bool preloadKeysounds)
        {
            BeatmapInfo? info = workingBeatmap.BeatmapInfo as BeatmapInfo;

            if (info?.BeatmapSet == null || !info.BeatmapSet.IsExternallyHosted)
                return null;

            if (!string.Equals(info.Ruleset.ShortName, "bms", StringComparison.Ordinal))
                return null;

            if (!TryResolveContentSource(info.BeatmapSet, out string folder, out IBmsChartResourceProvider? provider))
                return null;

            var manager = new BmsKeysoundManager(audioManager, folder, provider);
            IBeatmap? beatmap = workingBeatmap.Beatmap;

            if (beatmap is BMSBeatmap bmsBeatmap)
            {
                if (preloadKeysounds)
                    manager.Prepare(bmsBeatmap.HitObjects, bmsBeatmap.BackgroundSoundEvents);
                else
                    manager.EnsureBackgroundSoundEvents(bmsBeatmap.BackgroundSoundEvents);

                return manager;
            }

            if (!preloadKeysounds)
                return manager;

            if (beatmap == null)
            {
                manager.Prepare(Array.Empty<HitObject>());
                return manager;
            }

            manager.Prepare(ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(beatmap).HitObjects);
            return manager;
        }
    }
}
