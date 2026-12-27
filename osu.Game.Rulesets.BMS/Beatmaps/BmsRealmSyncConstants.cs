// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Versioning for how BMS charts are registered in Realm <see cref="osu.Game.Models.RealmNamedFileUsage"/> rows.
    /// Bump when <c>Files.Filename</c> rules change so the next sync re-imports external sets.
    /// </summary>
    public static class BmsRealmSyncConstants
    {
        /// <summary>
        /// v1: chart files use paths relative to <see cref="osu.Game.Beatmaps.BeatmapSetInfo.ExternalContentRoot"/> (not bare file names).
        /// v2: chart background images are also registered in Realm <c>Files</c> so official background hash comparison works.
        /// </summary>
        public const int FILE_MAPPING_SCHEMA_VERSION = 2;

        public const string REALM_FILE_MAPPING_META_KEY = "realm_file_mapping_version";

        /// <summary>
        /// Set after Realm rows receive per-chart <c>BackgroundFile</c> values resolved from the BMS chart headers.
        /// </summary>
        public const string REALM_CHART_BACKGROUND_META_KEY = "realm_chart_background_ready";
    }
}
