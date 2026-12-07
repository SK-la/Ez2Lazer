// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 供排行榜与成绩面板展示的 Course 徽章摘要。
    /// </summary>
    public readonly record struct CourseScoreBadge(
        Guid RunId,
        string DanHash,
        int TrackOrder,
        string StatusMask,
        string CourseName,
        CourseRunStatus RunStatus,
        CourseTrackState TrackState);

    /// <summary>
    /// 主 Realm 单曲成绩 ID → Course 连打徽章的内存索引。
    /// </summary>
    /// <remarks>
    /// 读路径（UI / 排行榜线程）无锁直读不可变快照；写路径（<c>ImportScore</c> 后台线程或启动加载）在锁内重建快照并触发 <see cref="IndexChanged"/>。
    /// </remarks>
    public sealed class CourseScoreIndex
    {
        private readonly CourseSqliteStore store;
        private readonly Lock writeLock = new Lock();
        private volatile Dictionary<Guid, CourseScoreBadge> badges = new Dictionary<Guid, CourseScoreBadge>();

        /// <summary>索引内容发生变化时触发（用于通知展示层如排行榜面板热刷新）。</summary>
        public event Action? IndexChanged;

        public CourseScoreIndex(CourseSqliteStore store)
        {
            ArgumentNullException.ThrowIfNull(store);
            this.store = store;
        }

        public int Count => badges.Count;

        public bool IsCourseScore(Guid id) => badges.ContainsKey(id);

        public bool TryGetBadge(Guid id, out CourseScoreBadge badge) => badges.TryGetValue(id, out badge);

        /// <summary>
        /// 从 SQLite 全量重建内存索引：加载全部 <c>passed</c> 轨道，以及在主 Realm 中已实际存在的 <c>pending</c> 孤儿轨道。
        /// </summary>
        /// <param name="realmScoreExists">
        /// 判定某 <c>score_id</c> 是否已存在于主 Realm 的回调；仅当 SQLite 中存在 <c>pending</c> 行时才会调用。
        /// </param>
        public void Reload(Func<Guid, bool>? realmScoreExists = null)
        {
            var rows = store.LoadIndexTrackRows();
            var next = new Dictionary<Guid, CourseScoreBadge>();

            foreach (var runGroup in rows.GroupBy(r => r.RunId))
            {
                var ordered = runGroup.OrderBy(r => r.TrackOrder).ToList();
                string mask = BuildStatusMask(ordered.Select(r => r.State));

                foreach (var row in ordered)
                {
                    if (!row.ScoreId.HasValue)
                        continue;

                    if (!shouldIndex(row.State, row.ScoreId.Value, realmScoreExists))
                        continue;

                    next[row.ScoreId.Value] = new CourseScoreBadge(
                        row.RunId,
                        row.DanHash,
                        row.TrackOrder,
                        mask,
                        row.CourseName,
                        row.RunStatus,
                        row.State);
                }
            }

            lock (writeLock)
                badges = next;

            IndexChanged?.Invoke();
        }

        /// <summary>增量刷新单次连打在内存索引中的映射。</summary>
        public void UpsertRun(CourseRunResult run, Func<Guid, bool>? realmScoreExists = null)
        {
            ArgumentNullException.ThrowIfNull(run);

            var ordered = run.TrackResults.OrderBy(t => t.Order).ToList();
            string mask = BuildStatusMask(ordered.Select(t => t.State));

            lock (writeLock)
            {
                var next = new Dictionary<Guid, CourseScoreBadge>(badges.Count + ordered.Count);

                foreach (var (scoreId, badge) in badges)
                {
                    if (badge.RunId != run.RunId)
                        next[scoreId] = badge;
                }

                foreach (var track in ordered)
                {
                    if (!track.ScoreId.HasValue)
                        continue;

                    if (!shouldIndex(track.State, track.ScoreId.Value, realmScoreExists))
                        continue;

                    next[track.ScoreId.Value] = new CourseScoreBadge(
                        run.RunId,
                        string.IsNullOrWhiteSpace(track.DanHash) ? run.DanHash : track.DanHash,
                        track.Order,
                        mask,
                        run.CourseName,
                        run.Status,
                        track.State);
                }

                badges = next;
            }

            IndexChanged?.Invoke();
        }

        /// <summary>从内存索引中移除指定连打的所有单曲映射。</summary>
        public void RemoveRun(Guid runId)
        {
            bool changed = false;

            lock (writeLock)
            {
                var next = new Dictionary<Guid, CourseScoreBadge>(badges.Count);

                foreach (var (scoreId, badge) in badges)
                {
                    if (badge.RunId == runId)
                    {
                        changed = true;
                        continue;
                    }

                    next[scoreId] = badge;
                }

                if (changed)
                    badges = next;
            }

            if (changed)
                IndexChanged?.Invoke();
        }

        /// <summary>批量从内存索引中移除多条连打的所有单曲映射，仅触发一次变更事件。</summary>
        public void RemoveRuns(IEnumerable<Guid> runIds)
        {
            ArgumentNullException.ThrowIfNull(runIds);

            var idSet = runIds as HashSet<Guid> ?? new HashSet<Guid>(runIds);

            if (idSet.Count == 0)
                return;

            bool changed = false;

            lock (writeLock)
            {
                var next = new Dictionary<Guid, CourseScoreBadge>(badges.Count);

                foreach (var (scoreId, badge) in badges)
                {
                    if (idSet.Contains(badge.RunId))
                    {
                        changed = true;
                        continue;
                    }

                    next[scoreId] = badge;
                }

                if (changed)
                    badges = next;
            }

            if (changed)
                IndexChanged?.Invoke();
        }

        /// <summary>按曲目顺序生成状态掩码（如 <c>⭕⭕❌⭕</c>）。</summary>
        public static string BuildStatusMask(IEnumerable<CourseTrackState> states)
        {
            ArgumentNullException.ThrowIfNull(states);

            var builder = new StringBuilder();

            foreach (var state in states)
            {
                builder.Append(state switch
                {
                    CourseTrackState.Passed => "⭕",
                    CourseTrackState.Pending => "⏳",
                    CourseTrackState.Failed => "❌",
                    CourseTrackState.ImportFailed => "❌",
                    _ => "❌",
                });
            }

            return builder.ToString();
        }

        private static bool shouldIndex(CourseTrackState state, Guid scoreId, Func<Guid, bool>? realmScoreExists) => state switch
        {
            CourseTrackState.Passed => true,
            CourseTrackState.Pending => realmScoreExists?.Invoke(scoreId) == true,
            _ => false,
        };
    }
}
