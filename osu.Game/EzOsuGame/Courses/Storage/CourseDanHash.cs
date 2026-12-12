// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 参与 <see cref="CourseDanHash.Compute(Guid, string, string, string, IReadOnlyList{CourseDanHashTrackInput})"/> 计算的单曲输入切片。
    /// </summary>
    public readonly record struct CourseDanHashTrackInput(
        int TrackOrder,
        string BeatmapMd5,
        string ScoreHash,
        double StartHealth,
        double EndHealth);

    /// <summary>
    /// Course 双 Hash（<c>ScoreHash</c> + <c>DanHash</c>）计算与核验器。
    /// </summary>
    /// <remarks>
    /// <c>dan_hash</c> 由 <c>run_id</c> + <c>course_content_hash</c> + 冻结环境/Mod + 有序
    /// <c>(track_order, beatmap_md5, score_hash, start_health, end_health)</c> 确定性计算，
    /// 证明该组单曲归属同一次段位连打，并与主 Realm 的 <c>ScoreInfo.Hash</c> 构成防篡改双校验。
    /// </remarks>
    public static class CourseDanHash
    {
        /// <summary>哈希输入格式版本：输入结构变化时递增，保证跨版本哈希必然不同。</summary>
        public const int ALGORITHM_VERSION = 1;

        public static string Compute(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);

            var inputs = new CourseDanHashTrackInput[run.TrackResults.Count];

            for (int i = 0; i < run.TrackResults.Count; i++)
            {
                var track = run.TrackResults[i];
                inputs[i] = new CourseDanHashTrackInput(
                    track.Order,
                    track.BeatmapMd5,
                    track.ScoreHash,
                    track.StartHealth,
                    track.EndHealth);
            }

            return Compute(run.RunId, run.ContentHash, run.EnvironmentSnapshotJson, run.ModsJson, inputs);
        }

        public static string Compute(
            Guid runId,
            string? courseContentHash,
            string? environmentSnapshotJson,
            string? modsJson,
            IReadOnlyList<CourseDanHashTrackInput> tracks)
        {
            ArgumentNullException.ThrowIfNull(tracks);

            var ordered = tracks.OrderBy(t => t.TrackOrder).ToList();
            var builder = new StringBuilder(128 + ordered.Count * 96);

            builder.Append("ezdan|v").Append(ALGORITHM_VERSION);
            builder.Append('|').Append(runId.ToString("N"));
            builder.Append('|').Append(normaliseToken(courseContentHash));
            builder.Append('|').Append(normaliseToken(environmentSnapshotJson));
            builder.Append('|').Append(normaliseToken(modsJson));

            foreach (var track in ordered)
            {
                builder.Append('|').Append(track.TrackOrder.ToString(CultureInfo.InvariantCulture));
                builder.Append(':').Append(normaliseHash(track.BeatmapMd5));
                builder.Append(':').Append(normaliseHash(track.ScoreHash));
                builder.Append(':').Append(formatHealth(track.StartHealth));
                builder.Append(':').Append(formatHealth(track.EndHealth));
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        }

        /// <summary>
        /// 双 Hash 匹配校验：核验主 Realm 成绩 <paramref name="realmScoreHash"/> 与单曲 <c>score_hash</c> 一致，
        /// 且整局 <c>dan_hash</c> 与单曲 <c>dan_hash</c> 及重算值完全一致。
        /// </summary>
        public static bool VerifyTrack(CourseRunResult run, CourseTrackResult track, string? realmScoreHash)
        {
            ArgumentNullException.ThrowIfNull(run);
            ArgumentNullException.ThrowIfNull(track);

            if (string.IsNullOrWhiteSpace(realmScoreHash) || string.IsNullOrWhiteSpace(track.ScoreHash))
                return false;

            if (!string.Equals(normaliseHash(realmScoreHash), normaliseHash(track.ScoreHash), StringComparison.Ordinal))
                return false;

            if (string.IsNullOrWhiteSpace(run.DanHash) || string.IsNullOrWhiteSpace(track.DanHash))
                return false;

            if (!string.Equals(run.DanHash.Trim(), track.DanHash.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;

            string expectedDanHash = Compute(run);
            return string.Equals(expectedDanHash, run.DanHash.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 按主 Realm <paramref name="scoreId"/> 查找对应单曲并执行双 Hash 校验。
        /// </summary>
        public static bool VerifyScore(CourseRunResult run, Guid scoreId, string? realmScoreHash)
        {
            ArgumentNullException.ThrowIfNull(run);

            var track = run.TrackResults.FirstOrDefault(t => t.ScoreId == scoreId);
            return track != null && VerifyTrack(run, track, realmScoreHash);
        }

        private static string normaliseToken(string? value) => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();

        private static string normaliseHash(string? value) => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();

        private static string formatHealth(double value) => Math.Round(value, 6, MidpointRounding.AwayFromZero).ToString("F6", CultureInfo.InvariantCulture);
    }
}
