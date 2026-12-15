// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Audio
{
    /// <summary>
    /// Read-only access to an existing Backbeat store. Implementations must not mutate the Backbeat
    /// database, asset store, configuration, or download state.
    /// </summary>
    public interface IBackbeatStoreReader : IDisposable, IBackbeatCollectionReader
    {
        IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles();

        BackbeatBmsChart? TryOpenChart(string bundleId);
    }

    public sealed record BackbeatCollectionSummary(string Url, string Name, string Gamemode, string Updated, IReadOnlyDictionary<string, string> Tags);

    public sealed record BackbeatCollectionAsset(string Path, string Sha256);

    public sealed record BackbeatPackEntry(int Order, string BundleId, string Description, IReadOnlyDictionary<string, string> Tags);

    public sealed record BackbeatChartEntry(int Order, string ChartId, string Description, IReadOnlyDictionary<string, string> Tags);

    public sealed record BackbeatTableLevel(string Name, int Order, IReadOnlyDictionary<string, string> Tags, IReadOnlyList<BackbeatChartEntry> Charts);

    public sealed record BackbeatPack(BackbeatCollectionSummary Summary, IReadOnlyList<BackbeatCollectionAsset> Assets, IReadOnlyList<BackbeatPackEntry> Entries);

    public sealed record BackbeatCourse(BackbeatCollectionSummary Summary, IReadOnlyList<BackbeatCollectionAsset> Assets, IReadOnlyList<BackbeatChartEntry> Charts);

    public sealed record BackbeatDifficultyTable(BackbeatCollectionSummary Summary, IReadOnlyList<BackbeatCollectionAsset> Assets, string Symbol, IReadOnlyList<BackbeatTableLevel> Levels);

    /// <summary>
    /// Reads installed collection metadata using the managed read-only SQLite reader.
    /// </summary>
    public interface IBackbeatCollectionReader
    {
        IReadOnlyList<BackbeatCollectionSummary> ListPacks(IReadOnlyDictionary<string, string>? filters = null);
        BackbeatPack? GetPack(string url);
        IReadOnlyList<BackbeatCollectionSummary> ListCourses(IReadOnlyDictionary<string, string>? filters = null);
        BackbeatCourse? GetCourse(string url);
        IReadOnlyList<BackbeatCollectionSummary> ListDifficultyTables(IReadOnlyDictionary<string, string>? filters = null);
        BackbeatDifficultyTable? GetDifficultyTable(string url);
    }
}
