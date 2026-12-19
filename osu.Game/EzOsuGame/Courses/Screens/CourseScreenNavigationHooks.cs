// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Ranking;
using Realms;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 结算与历史页的可选导航工厂契约；供后续结算/历史模块按需注入，未注入时安全降级。
    /// </summary>
    public sealed class CourseScreenNavigationHooks
    {
        /// <summary>默认全局挂接点，便于外部模块在启动期一次性注册三类页面工厂。</summary>
        public static CourseScreenNavigationHooks Default { get; } = new CourseScreenNavigationHooks();

        /// <summary>单曲结算页工厂（透传给 <see cref="CourseCoordinator.TrackResultsScreenFactory"/>）。</summary>
        public Func<ScoreInfo, ResultsScreen>? TrackResultsScreenFactory { get; set; }

        /// <summary>全曲通关总成绩页工厂（由 <see cref="ICourseNavigation.EnterCourseResults"/> 消费）。</summary>
        public Func<CourseSession, CourseRunResult, OsuScreen>? CourseResultsScreenFactory { get; set; }

        /// <summary>历史成绩页工厂（由 Course 大厅「历史成绩」按钮消费；卡组可为 <see langword="null"/> 表示总览）。</summary>
        public Func<CourseDefinition?, CourseStore, OsuScreen>? HistoryScreenFactory { get; set; }
    }

    /// <summary>
    /// 本地 Mania 谱面与 Course 条目的查询、缺曲检测与快照构建工具。
    /// </summary>
    internal static class CourseBeatmapLookup
    {
        public const string MANIA_SHORT_NAME = "mania";

        /// <summary>按一组 MD5 批量查询当前未删除的本地谱面（键为小写 MD5）。</summary>
        public static Dictionary<string, BeatmapInfo> ResolveByMd5(RealmAccess realm, IEnumerable<string> md5List)
        {
            var requested = new HashSet<string>(
                md5List.Where(static m => !string.IsNullOrWhiteSpace(m)).Select(static m => m.Trim().ToLowerInvariant()),
                StringComparer.Ordinal);

            var result = new Dictionary<string, BeatmapInfo>(StringComparer.Ordinal);

            if (requested.Count == 0)
                return result;

            realm.Run(r =>
            {
                r.Refresh();

                foreach (string md5 in requested)
                {
                    var live = r.All<BeatmapInfo>()
                                .Filter($@"{nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.DeletePending)} == false")
                                .Filter($@"{nameof(BeatmapInfo.MD5Hash)} == $0", md5)
                                .FirstOrDefault();

                    if (live != null)
                        result[md5] = live.Detach();
                }
            });

            return result;
        }

        /// <summary>尝试解析单张谱面（优先小写匹配，再回退精确原串）。</summary>
        public static BeatmapInfo? TryFindLocal(BeatmapManager beatmaps, string? md5)
        {
            if (string.IsNullOrWhiteSpace(md5))
                return null;

            string trimmed = md5.Trim();
            string lower = trimmed.ToLowerInvariant();

            return beatmaps.QueryBeatmap($@"{nameof(BeatmapInfo.MD5Hash)} == $0", lower)
                   ?? (string.Equals(trimmed, lower, StringComparison.Ordinal)
                       ? null
                       : beatmaps.QueryBeatmap($@"{nameof(BeatmapInfo.MD5Hash)} == $0", trimmed));
        }

        /// <summary>解析卡组全部缺失谱面的有序条目列表。</summary>
        public static List<CourseTrackEntry> FindMissingTracks(CourseDefinition definition, IReadOnlyDictionary<string, BeatmapInfo> resolvedByMd5)
        {
            var missing = new List<CourseTrackEntry>();

            foreach (var track in definition.Tracks)
            {
                string key = track.BeatmapMd5.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(key) || !resolvedByMd5.ContainsKey(key))
                    missing.Add(track);
            }

            return missing;
        }

        /// <summary>格式化缺曲的快照名称列表，用于大厅与舞台阻断提示。</summary>
        public static string FormatMissingTrackSummary(IReadOnlyList<CourseTrackEntry> missingTracks)
        {
            var names = new List<string>(missingTracks.Count);

            foreach (var entry in missingTracks)
                names.Add(FormatSnapshotDisplayName(entry.Snapshot, entry.BeatmapMd5));

            return string.Join("、", names);
        }

        public static string FormatSnapshotDisplayName(CourseBeatmapSnapshot snapshot, string fallbackMd5)
        {
            string title = string.IsNullOrWhiteSpace(snapshot.Title) ? fallbackMd5 : snapshot.Title;
            string artistPrefix = string.IsNullOrWhiteSpace(snapshot.Artist) ? string.Empty : $"{snapshot.Artist} - ";
            string diffSuffix = string.IsNullOrWhiteSpace(snapshot.DifficultyName) ? string.Empty : $" [{snapshot.DifficultyName}]";
            return $"{artistPrefix}{title}{diffSuffix}";
        }

        /// <summary>为编组器异步加载本地全部可用 Mania 原生谱面的轻量投影，不阻塞 UI 线程。</summary>
        public static List<CourseBuilderChartItem> LoadAllLocalManiaCharts(RealmAccess realm)
        {
            return realm.Run(r =>
            {
                r.Refresh();

                var items = new List<CourseBuilderChartItem>();

                var query = r.All<BeatmapInfo>()
                             .Filter($@"{nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.DeletePending)} == false")
                             .Filter($@"{nameof(BeatmapInfo.Hidden)} == false")
                             .Filter($@"{nameof(BeatmapInfo.Ruleset)}.ShortName == $0", MANIA_SHORT_NAME);

                foreach (var beatmap in query)
                {
                    if (string.IsNullOrWhiteSpace(beatmap.MD5Hash))
                        continue;

                    string title = beatmap.Metadata.Title ?? string.Empty;
                    string titleUnicode = beatmap.Metadata.TitleUnicode ?? string.Empty;
                    string artist = beatmap.Metadata.Artist ?? string.Empty;
                    string artistUnicode = beatmap.Metadata.ArtistUnicode ?? string.Empty;
                    string author = beatmap.Metadata.Author.Username ?? string.Empty;
                    string diff = beatmap.DifficultyName ?? string.Empty;
                    double star = beatmap.GetPersistedSunnyStarRating() ?? beatmap.StarRating;
                    int keyCount = Math.Max(1, (int)Math.Round(beatmap.Difficulty.CircleSize));

                    string displayTitle = string.IsNullOrWhiteSpace(titleUnicode) ? title : titleUnicode;
                    string displayArtist = string.IsNullOrWhiteSpace(artistUnicode) ? artist : artistUnicode;
                    string searchIndex = $"{title} {titleUnicode} {artist} {artistUnicode} {author} {diff} {keyCount}k".ToLowerInvariant();

                    items.Add(new CourseBuilderChartItem(
                        Md5: beatmap.MD5Hash.Trim().ToLowerInvariant(),
                        Title: title,
                        DisplayTitle: displayTitle,
                        Artist: artist,
                        DisplayArtist: displayArtist,
                        Author: author,
                        DifficultyName: diff,
                        StarRating: star,
                        Length: beatmap.Length,
                        Bpm: beatmap.BPM,
                        KeyCount: keyCount,
                        SearchIndex: searchIndex));
                }

                return items;
            });
        }

        /// <summary>由编组器投影构造冻结快照条目。</summary>
        public static CourseTrackEntry CreateTrackEntry(CourseBuilderChartItem item) => new CourseTrackEntry
        {
            BeatmapMd5 = item.Md5,
            Snapshot = new CourseBeatmapSnapshot
            {
                RulesetShortName = MANIA_SHORT_NAME,
                Artist = string.IsNullOrWhiteSpace(item.DisplayArtist) ? item.Artist : item.DisplayArtist,
                Title = string.IsNullOrWhiteSpace(item.DisplayTitle) ? item.Title : item.DisplayTitle,
                Author = item.Author,
                DifficultyName = item.DifficultyName,
                StarRating = item.StarRating,
                Length = item.Length,
                Bpm = item.Bpm,
            },
        };
    }

    internal readonly record struct CourseBuilderChartItem(
        string Md5,
        string Title,
        string DisplayTitle,
        string Artist,
        string DisplayArtist,
        string Author,
        string DifficultyName,
        double StarRating,
        double Length,
        double Bpm,
        int KeyCount,
        string SearchIndex);
}
