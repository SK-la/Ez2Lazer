// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    public readonly record struct CourseScoreBadge(
        Guid RunId,
        string DanHash,
        int TrackOrder,
        string StatusMask,
        string CourseName,
        CourseRunStatus RunStatus,
        CourseTrackState TrackState);

    /// <summary>
    /// In-memory view of Course relationships whose ScoreInfo ID, Hash, DanMode, and beatmap identity were verified.
    /// </summary>
    public sealed class CourseScoreIndex
    {
        private readonly DanCourseRelationStore store;
        private readonly Dictionary<Guid, string> courseNames = new Dictionary<Guid, string>();
        private readonly Lock writeLock = new Lock();
        private volatile Dictionary<Guid, CourseScoreBadge> badges = new Dictionary<Guid, CourseScoreBadge>();

        public event Action? IndexChanged;

        public CourseScoreIndex(DanCourseRelationStore store)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        public void SetCourseName(Guid courseId, string name)
        {
            lock (writeLock)
                courseNames[courseId] = name;
        }

        public int Count => badges.Count;
        public bool IsCourseScore(Guid id) => badges.ContainsKey(id);
        public bool TryGetBadge(Guid id, out CourseScoreBadge badge) => badges.TryGetValue(id, out badge);

        /// <summary>Rebuilds the index from profile relationships and rechecks each referenced Realm score.</summary>
        public void Reload(Func<DanCourseTrackRelation, bool> scoreStillMatches)
        {
            ArgumentNullException.ThrowIfNull(scoreStillMatches);

            var grouped = store.LoadAllTracks().GroupBy(t => t.RunId).ToArray();
            var eligible = grouped.SelectMany(group => group)
                                  .Where(t => t.Status == DanCourseTrackStatus.Passed
                                              && t.RunStatus == DanCourseRunStatus.Cleared
                                              && t.ScoreId.HasValue
                                              && t.DanMode == true
                                              && scoreStillMatches(t))
                                  .ToArray();
            var ambiguousIds = eligible.GroupBy(t => t.ScoreId!.Value)
                                        .Where(g => g.Count() > 1)
                                        .Select(g => g.Key)
                                        .ToHashSet();
            var next = new Dictionary<Guid, CourseScoreBadge>();

            foreach (var runGroup in grouped)
            {
                var ordered = runGroup.OrderBy(t => t.Order).ToArray();
                string mask = BuildStatusMask(ordered.Select(t => t.Status));

                foreach (var track in ordered)
                {
                    if (!track.ScoreId.HasValue
                        || track.Status != DanCourseTrackStatus.Passed
                        || track.RunStatus != DanCourseRunStatus.Cleared
                        || track.DanMode != true
                        || ambiguousIds.Contains(track.ScoreId.Value)
                        || !scoreStillMatches(track))
                        continue;

                    next[track.ScoreId.Value] = new CourseScoreBadge(
                        track.RunId,
                        track.RunFingerprint,
                        track.Order,
                        mask,
                        getCourseName(track.CourseId),
                        toCourseRunStatus(track.RunStatus),
                        CourseTrackState.Passed);
                }
            }

            lock (writeLock)
                badges = next;

            IndexChanged?.Invoke();
        }

        public void RemoveRun(Guid runId) => RemoveRuns(new[] { runId });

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

        public static string BuildStatusMask(IEnumerable<DanCourseTrackStatus> states)
        {
            ArgumentNullException.ThrowIfNull(states);
            var builder = new StringBuilder();

            foreach (var state in states)
            {
                builder.Append(state switch
                {
                    DanCourseTrackStatus.Passed => "⭕",
                    DanCourseTrackStatus.Pending => "⏳",
                    DanCourseTrackStatus.Failed => "❌",
                    DanCourseTrackStatus.Invalid => "❌",
                    _ => "❌",
                });
            }

            return builder.ToString();
        }

        private static CourseRunStatus toCourseRunStatus(DanCourseRunStatus status) => status switch
        {
            DanCourseRunStatus.Cleared => CourseRunStatus.Cleared,
            DanCourseRunStatus.Failed => CourseRunStatus.Failed,
            DanCourseRunStatus.Aborted => CourseRunStatus.Aborted,
            _ => CourseRunStatus.Aborted,
        };

        private string getCourseName(Guid courseId)
        {
            lock (writeLock)
                return courseNames.GetValueOrDefault(courseId, string.Empty);
        }
    }
}
