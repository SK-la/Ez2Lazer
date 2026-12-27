// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Optional replacement for the song-select CS / keys chips.
    /// Song-select subclasses can supply labels, items, persistence and filter application.
    /// </summary>
    public sealed class FilterControlKeyModeOverride
    {
        public string Label { get; init; } = "CS";

        public IReadOnlyList<FilterControlKeyModeItem> Items { get; init; } = Array.Empty<FilterControlKeyModeItem>();

        /// <summary>
        /// Comma-separated selected item ids. When null, the override keeps selection in memory only.
        /// </summary>
        public Bindable<string>? PersistedSelection { get; init; }

        public Action<FilterCriteria, IReadOnlyCollection<string>> Apply { get; init; } = static (_, _) => { };
    }

    /// <summary>
    /// One chip in a <see cref="FilterControlKeyModeOverride"/>.
    /// </summary>
    /// <param name="Id">Stable persisted value.</param>
    /// <param name="Label">Text shown on the chip.</param>
    public readonly record struct FilterControlKeyModeItem(string Id, string Label);
}
