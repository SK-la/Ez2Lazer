// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    internal static class BmsBackbeatRealmBeatmapStore
    {
        public static BeatmapInfo Ensure(RealmAccess realm, BmsChartSummary summary, RulesetInfo bmsRulesetInfo, string chartMd5)
        {
            BmsChartSourceReference source = summary.Source
                                            ?? throw new ArgumentException("A Backbeat source reference is required.", nameof(summary));

            if (source.Kind != BmsChartSourceKind.Backbeat)
                throw new ArgumentException("The chart source is not Backbeat.", nameof(summary));

            return realm.Write(r =>
            {
                RulesetInfo? managedRuleset = r.All<RulesetInfo>().FirstOrDefault(info => info.ShortName == bmsRulesetInfo.ShortName);

                if (managedRuleset == null)
                    throw new InvalidOperationException("BMS ruleset is not available in Realm.");

                BeatmapInfo? beatmap = r.Find<BeatmapInfo>(source.BeatmapId);

                if (beatmap == null)
                {
                    beatmap = new BeatmapInfo(managedRuleset)
                    {
                        ID = source.BeatmapId,
                    };
                }

                beatmap.Ruleset = managedRuleset;
                beatmap.Hash = source.ScoreHash;
                beatmap.MD5Hash = chartMd5;
                beatmap.Status = BeatmapOnlineStatus.LocallyModified;
                beatmap.DifficultyName = string.IsNullOrWhiteSpace(summary.Title) ? summary.FileName : summary.Title;
                beatmap.BPM = summary.Bpm;
                beatmap.Length = 0;
                beatmap.TotalObjectCount = summary.TotalNotes;
                beatmap.EndTimeObjectCount = summary.TotalNotes;
                beatmap.Metadata.Title = string.IsNullOrWhiteSpace(summary.Title) ? summary.FileName : summary.Title;
                beatmap.Metadata.TitleUnicode = beatmap.Metadata.Title;
                beatmap.Metadata.Artist = summary.Artist;
                beatmap.Metadata.ArtistUnicode = summary.Artist;
                beatmap.Metadata.Source = "Backbeat";
                beatmap.Difficulty.CircleSize = summary.KeyCount > 0 ? summary.KeyCount : 7;
                beatmap.BeatmapSet = null;

                r.Add(beatmap, update: true);
                return beatmap.Detach();
            });
        }
    }
}
