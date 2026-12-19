// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.Models;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 把 Course 的本地存档还原为结算面板（ScorePanel）可直接渲染的完整内存态 <see cref="ScoreInfo"/>。
    /// </summary>
    /// <remarks>
    /// 同时服务单曲结算页（<see cref="Hydrate"/>）与总成绩页（<see cref="HydrateAggregate"/>）。
    /// 产物仅存在于内存（不写入 Realm），并统一预填 <c>PP = 0</c>，避免结算页的
    /// <c>PerformanceStatistic</c> 异步触发难度 / PP 计算。
    /// </remarks>
    public static class CourseScoreInfoHydrator
    {
        /// <summary>
        /// 按 MD5 从本地库查找谱面的委托；返回 <see langword="null"/>（或整体不提供）时使用快照构造离线替身。
        /// </summary>
        public delegate BeatmapInfo? BeatmapResolver(string beatmapMd5);

        /// <summary>缺曲时显示的占位用户名。</summary>
        private const string fallback_username = "Guest";

        /// <summary>把单曲明细还原为完整内存态 <see cref="ScoreInfo"/>。</summary>
        public static ScoreInfo Hydrate(CourseTrackResult track, BeatmapResolver? resolver = null, APIUser? user = null)
        {
            var rulesetInfo = resolveRulesetInfo(track.Snapshot.RulesetShortName);
            var beatmap = resolver?.Invoke(track.BeatmapMd5) ?? buildOfflineBeatmap(track.BeatmapMd5, track.Snapshot, rulesetInfo);

            var score = createCoreScore(track.TotalScore, track.Accuracy, track.Rank, track.MaxCombo, track.Date, track.Statistics, track.MaximumStatistics, beatmap, rulesetInfo, user);

            score.ModsJson = track.ModsJson;
            score.Position = track.Order;

            return score;
        }

        /// <summary>把一次通关的聚合统计还原为完整内存态 <see cref="ScoreInfo"/>（谱面替身取首曲快照）。</summary>
        public static ScoreInfo HydrateAggregate(CourseRunResult run, BeatmapResolver? resolver = null, APIUser? user = null)
        {
            var lead = run.TrackResults.OrderBy(t => t.Order).FirstOrDefault();
            var snapshot = lead?.Snapshot ?? new CourseBeatmapSnapshot();
            var rulesetInfo = resolveRulesetInfo(snapshot.RulesetShortName);
            var beatmap = lead != null
                ? resolver?.Invoke(lead.BeatmapMd5) ?? buildOfflineBeatmap(lead.BeatmapMd5, snapshot, rulesetInfo)
                : buildOfflineBeatmap(string.Empty, snapshot, rulesetInfo);

            var score = createCoreScore(run.Aggregate.TotalScore, run.Aggregate.OverallAccuracy, run.Aggregate.Rank, 0, run.Date, run.Aggregate.Statistics, run.Aggregate.MaximumStatistics, beatmap, rulesetInfo, user);

            // 聚合态跨曲，连击不延续，不填充 MaxCombo；无排名语义，Position 留空。

            return score;
        }

        private static ScoreInfo createCoreScore(long totalScore, double accuracy, ScoreRank rank, int maxCombo, DateTimeOffset date, IReadOnlyDictionary<HitResult, int> statistics, IReadOnlyDictionary<HitResult, int> maximumStatistics, BeatmapInfo beatmap, RulesetInfo rulesetInfo, APIUser? user)
        {
            return new ScoreInfo
            {
                BeatmapInfo = beatmap,
                BeatmapHash = beatmap.Hash,
                Ruleset = rulesetInfo,
                User = user ?? new APIUser { Username = fallback_username },
                TotalScore = totalScore,
                Accuracy = accuracy,
                Rank = rank,
                MaxCombo = maxCombo,
                Date = date,
                Statistics = new Dictionary<HitResult, int>(statistics),
                MaximumStatistics = new Dictionary<HitResult, int>(maximumStatistics),
                // 统一预填 0：防止结算页 PerformanceStatistic 异步触发难度 / PP 计算。
                PP = 0,
            };
        }

        /// <summary>
        /// 从规则集短名构造可实例化的 <see cref="RulesetInfo"/>。
        /// </summary>
        /// <remarks>
        /// Course 快照只保存短名，按内置规则集的程序集命名约定
        /// （<c>osu.Game.Rulesets.&lt;Short&gt;.&lt;Short&gt;Ruleset</c>）定位类型；
        /// 定位失败时降级为不可用规则集（<see cref="ScoreInfo.Mods"/> 的安全 catch 会把 Mods 置空，不崩溃）。
        /// </remarks>
        private static RulesetInfo resolveRulesetInfo(string shortName)
        {
            var info = new RulesetInfo
            {
                ShortName = shortName,
                OnlineID = -1,
            };

            if (string.IsNullOrWhiteSpace(shortName))
            {
                info.Name = string.Empty;
                return info;
            }

            // 内置规则集的命名空间 / 类型名一律首字母大写（mania → Mania），Type.GetType 是大小写敏感的。
            string capitalized = char.ToUpperInvariant(shortName[0]) + shortName[1..];
            string assemblyName = $"osu.Game.Rulesets.{capitalized}";

            try
            {
                // Type.GetType 只解析默认加载上下文；NUnitLite 等按程序集路径加载的宿主需要兜底扫描已加载程序集。
                var rulesetType = Type.GetType($"{assemblyName}.{capitalized}Ruleset, {assemblyName}")
                                  ?? AppDomain.CurrentDomain.GetAssemblies()
                                     .Where(assembly => assembly.GetName().Name == assemblyName)
                                     .SelectMany(assembly => { try { return assembly.GetTypes(); } catch { return Array.Empty<Type>(); } })
                                     .FirstOrDefault(type => typeof(Ruleset).IsAssignableFrom(type) && type.Name == $"{capitalized}Ruleset");

                if (rulesetType == null)
                    throw new RulesetLoadException(@"Type lookup failure");

                var ruleset = (Ruleset)Activator.CreateInstance(rulesetType)!;

                info.InstantiationInfo = rulesetType.AssemblyQualifiedName!;
                info.Name = ruleset.Description;
                info.Available = true;
            }
            catch (RulesetLoadException)
            {
                info.Name = shortName;
            }

            return info;
        }

        /// <summary>
        /// 缺曲时的安全离线替身：结算面板展开态强依赖的 Metadata.Author（RealmUser）、
        /// DifficultyName 等字段全部填为非空。
        /// </summary>
        private static BeatmapInfo buildOfflineBeatmap(string beatmapMd5, CourseBeatmapSnapshot snapshot, RulesetInfo rulesetInfo)
        {
            return new BeatmapInfo(rulesetInfo, new BeatmapDifficulty(), new BeatmapMetadata
            {
                Artist = snapshot.Artist,
                Title = snapshot.Title,
                Author = new RealmUser { Username = snapshot.Author },
            })
            {
                MD5Hash = beatmapMd5,
                // 替身哈希取 MD5：与本地真实谱面的自定义哈希不同值域，不会被误关联；内存态用，不落 Realm。
                Hash = beatmapMd5,
                DifficultyName = snapshot.DifficultyName,
                StarRating = snapshot.StarRating,
                Length = snapshot.Length,
                BPM = snapshot.Bpm,
            };
        }
    }
}
