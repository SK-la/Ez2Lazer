// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Security.Cryptography;
using System.Text;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// Course 卡组的内容版本哈希：仅对<strong>有序</strong>曲目（MD5 + 规则集短名）计算。
    /// </summary>
    /// <remarks>
    /// 改名称、备注或 <see cref="CourseDefinition.CoverBeatmapMd5"/> 不改变哈希（同一份卡组内容）；
    /// 增删曲、换曲或调整顺序必然改变哈希（历史成绩据此标记 <see cref="CourseRunResult.IsOutdatedVersion"/>）。
    /// </remarks>
    public static class CourseContentHash
    {
        /// <summary>哈希输入格式版本：输入结构变化时递增，保证跨版本哈希必然不同。</summary>
        public const int ALGORITHM_VERSION = 1;

        public static string Compute(CourseDefinition definition)
        {
            var builder = new StringBuilder(64 + definition.Tracks.Count * 48);

            builder.Append("ezcourse|v").Append(ALGORITHM_VERSION);

            foreach (var track in definition.Tracks)
            {
                builder.Append('|').Append(track.BeatmapMd5.Trim().ToLowerInvariant());
                builder.Append('|').Append(track.Snapshot.RulesetShortName.Trim());
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        }
    }
}
