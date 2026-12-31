// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// Ownership filter mode for song-select collections that may include unowned entries.
    /// </summary>
    public enum EzSongSelectOwnershipFilter
    {
        /// <summary>Include both owned and unowned entries.</summary>
        [Description("All")]
        All,

        /// <summary>Include only locally owned entries.</summary>
        [Description("Owned")]
        OwnedOnly,

        /// <summary>Include only unowned entries.</summary>
        [Description("Unowned")]
        UnownedOnly,
    }

    /// <summary>
    /// Ruleset-agnostic numeric metrics snapshot for one song-select chart entry.
    /// </summary>
    /// <param name="StarRating">Independent star rating (e.g. SSR), if available.</param>
    /// <param name="Performance">Baseline performance points, if available.</param>
    /// <param name="Bpm">Primary chart BPM, if available.</param>
    /// <param name="NoteCount">Total playable note count, if available.</param>
    /// <param name="LengthMs">Chart length in milliseconds, if available.</param>
    public readonly record struct EzSongSelectMetrics(
        double? StarRating,
        double? Performance,
        double? Bpm,
        int? NoteCount,
        double? LengthMs = null);

    /// <summary>
    /// Ordered clear/completion status for a song-select entry.
    /// Rulesets map their own clear status or lamp progression into this value.
    /// </summary>
    /// <param name="Rank">Monotonic status rank where higher values represent stronger clears (0 = unplayed).</param>
    /// <param name="Label">Human-readable label for grouping and display.</param>
    /// <param name="IsCleared">Whether this status counts as a clear in progress statistics.</param>
    public readonly record struct EzSongSelectClearStatus(int Rank, string Label, bool IsCleared)
    {
        /// <summary>Default unplayed clear status.</summary>
        public static readonly EzSongSelectClearStatus UNPLAYED = new EzSongSelectClearStatus(0, "No Play", false);
    }

    /// <summary>
    /// Ruleset-agnostic view of a song-select entry consumed by the generic query pipeline.
    /// </summary>
    public interface IEzSongSelectEntry
    {
        /// <summary>Display title of the entry.</summary>
        string Title { get; }

        /// <summary>Artist or creator name.</summary>
        string Artist { get; }

        /// <summary>Logical folder or group path.</summary>
        string GroupPath { get; }

        /// <summary>Ruleset-defined integer play level (0 if unset).</summary>
        int PlayLevel { get; }

        /// <summary>Column or mode key count (0 if not applicable).</summary>
        int KeyCount { get; }

        /// <summary>Whether the chart is locally owned/installed.</summary>
        bool IsOwned { get; }

        /// <summary>Whether an unowned entry exposes a download or source URL.</summary>
        bool HasDownloadSource { get; }

        /// <summary>Whether this entry represents a navigable directory/container rather than a playable chart.</summary>
        bool IsDirectory { get; }
    }
}
