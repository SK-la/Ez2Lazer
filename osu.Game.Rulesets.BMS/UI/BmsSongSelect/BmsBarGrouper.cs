// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Groups song-select bars by clear lamp, key mode, or play level with section header bars,
    /// delegating grouping logic to <see cref="EzSongSelectQueryPipeline.Group{TItem}"/>.
    /// </summary>
    public static class BmsBarGrouper
    {
        public static IReadOnlyList<BmsBar> Group(IReadOnlyList<BmsBar> bars, BmsGroupMode mode, BmsBarContext context)
        {
            if (mode == BmsGroupMode.None || bars.Count == 0)
                return bars;

            var directories = bars.Where(static b => b.IsDirectory).ToList();
            var entries = bars
                .Where(static b => !b.IsDirectory && b is not BmsSectionLabelBar)
                .Select(BmsSongSelectEntry.FromBar)
                .ToList();

            if (entries.Count == 0)
                return bars;

            EzSongSelectGroupDescriptor<BmsSongSelectEntry> descriptor = CreateDescriptor(mode, context);
            IReadOnlyList<EzSongSelectGroup<BmsSongSelectEntry>> groups = EzSongSelectQueryPipeline.Group(entries, descriptor);

            var result = new List<BmsBar>(bars.Count + groups.Count);
            result.AddRange(directories);

            foreach (var group in groups)
            {
                result.Add(new BmsSectionLabelBar(group.Label));

                foreach (var entry in group.Items)
                    result.Add(entry.Bar!);
            }

            return result;
        }

        public static EzSongSelectGroupDescriptor<BmsSongSelectEntry> CreateDescriptor(BmsGroupMode mode, BmsBarContext context)
        {
            var providers = new BmsSongSelectProviders(context);

            return new EzSongSelectGroupDescriptor<BmsSongSelectEntry>(
                mode.ToString(),
                mode.GetDescription(),
                entry =>
                {
                    if (!entry.IsOwned)
                        return (int.MaxValue, "UNOWNED");

                    return mode switch
                    {
                        BmsGroupMode.ClearLamp => createLampKey(providers.GetClearStatus(entry)),
                        BmsGroupMode.KeyCount => entry.KeyCount > 0 ? (entry.KeyCount, $"{entry.KeyCount}K") : (int.MaxValue, "OTHER"),
                        BmsGroupMode.Level => entry.PlayLevel > 0 ? (entry.PlayLevel, $"LV.{entry.PlayLevel}") : (int.MaxValue, "LV.-"),
                        _ => (0, string.Empty),
                    };
                });
        }

        private static (int Order, string Label) createLampKey(EzSongSelectClearStatus status)
            => (-status.Rank, status.Label.ToUpperInvariant());
    }
}
