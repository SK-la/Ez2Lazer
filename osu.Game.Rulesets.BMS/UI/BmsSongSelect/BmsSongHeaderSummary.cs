// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 4: the values of the top-right header of the dedicated BMS song select.
    /// NOTES RADAR shows the current sort, VERSION the chart subtitle, LEVEL the play level and SONG TITLE the selection title.
    /// A value that the local data does not have is shown as a dash.
    /// </summary>
    internal sealed record BmsSongHeaderSummary(
        string NotesRadar,
        string Version,
        string Level,
        string SongTitle)
    {
        public const string DASH = "—";

        public static BmsSongHeaderSummary Empty(BmsSortMode sort) => new BmsSongHeaderSummary(SortLabel(sort), DASH, DASH, DASH);

        public static string SortLabel(BmsSortMode sort) => sort switch
        {
            BmsSortMode.Level => "LEVEL",
            BmsSortMode.Artist => "ARTIST",
            BmsSortMode.Folder => "FOLDER",
            _ => "TITLE",
        };

        public static string TextOrDash(string? value)
            => string.IsNullOrWhiteSpace(value) ? DASH : value.Trim();

        /// <summary>Play level of the selected chart. Zero or negative means the chart has no level.</summary>
        public static string LevelText(int playLevel)
            => playLevel > 0 ? playLevel.ToString(System.Globalization.CultureInfo.InvariantCulture) : DASH;

        /// <summary>Table level of a chart that is listed by a difficulty table but not installed.</summary>
        public static string TableLevelText(string? tableLevel)
            => TextOrDash(tableLevel);
    }
}
