// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;

// 本目录命名空间叫 Storage，会遮蔽 osu.Framework.Platform.Storage 类型名，故用别名。
using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 独立 Course 的磁盘存储：卡组定义存于 <c>EzCourses/Definitions/&lt;course-guid&gt;.json</c>，
    /// 通关成绩委托至独立 SQLite（<c>EzCourses/courses.sqlite</c>），首次建库时幂等迁移旧版
    /// <c>EzCourses/Results/*.json</c> 历史成绩。
    /// </summary>
    /// <remarks>
    /// 卡组定义沿用 <see cref="Presets.EzSettingsPresetStore"/>（CreateFileSafely 原子写入 +
    /// 损坏文件跳过记日志）；成绩存储不触碰主 <c>client.realm</c> Schema。
    /// </remarks>
    public class CourseStore : IDisposable
    {
        /// <summary>根目录名，位于游戏数据目录（存放 <c>Ez2game.ini</c> 的同级）。</summary>
        public const string ROOT_DIRECTORY = "EzCourses";

        public const string DEFINITIONS_DIRECTORY = "Definitions";
        public const string RESULTS_DIRECTORY = "Results";

        private const string extension = ".json";

        private readonly FrameworkStorage definitionsStorage;
        private readonly FrameworkStorage resultsStorage;
        private readonly CourseDatabase? ownedDatabase;
        private readonly CourseSqliteStore sqliteStore;
        private readonly CourseScoreIndex? scoreIndex;

        public CourseStore(FrameworkStorage storage)
            : this(storage, new CourseDatabase(storage), null, ownsDatabase: true)
        {
        }

        public CourseStore(FrameworkStorage storage, CourseDatabase database, CourseScoreIndex? scoreIndex = null)
            : this(storage, database, scoreIndex, ownsDatabase: false)
        {
        }

        private CourseStore(FrameworkStorage storage, CourseDatabase database, CourseScoreIndex? scoreIndex, bool ownsDatabase)
        {
            ArgumentNullException.ThrowIfNull(storage);
            ArgumentNullException.ThrowIfNull(database);

            var root = storage.GetStorageForDirectory(ROOT_DIRECTORY);
            definitionsStorage = root.GetStorageForDirectory(DEFINITIONS_DIRECTORY);
            resultsStorage = root.GetStorageForDirectory(RESULTS_DIRECTORY);
            ownedDatabase = ownsDatabase ? database : null;
            sqliteStore = new CourseSqliteStore(database);
            this.scoreIndex = scoreIndex;
        }

        public void Dispose()
        {
            ownedDatabase?.Dispose();
        }

        /// <summary>底层 SQLite 成绩仓储（供两阶段事务与双 Hash 查询使用）。</summary>
        public CourseSqliteStore SqliteStore => sqliteStore;

        #region 卡组定义

        public void SaveDefinition(CourseDefinition definition)
        {
            writeJson(definitionsStorage, fileNameFor(definition.CourseId), definition);
        }

        /// <summary>读取单张卡组定义；文件缺失或损坏返回 <see langword="null"/>。</summary>
        public CourseDefinition? LoadDefinition(Guid courseId)
        {
            foreach (var definition in loadAll(definitionsStorage, CourseJson.Parse<CourseDefinition>))
            {
                if (definition.CourseId == courseId)
                    return definition;
            }

            return null;
        }

        public List<CourseDefinition> LoadAllDefinitions() => loadAll(definitionsStorage, CourseJson.Parse<CourseDefinition>);

        /// <summary>
        /// 删除指定段位定义文件，并在 SQLite 单事务内清理该段位的全部历史连打记录（含残留旧版结果 JSON），
        /// 同时刷新内存 <see cref="CourseScoreIndex"/>；绝不触碰主 Realm 单曲成绩与回放文件。
        /// </summary>
        public void DeleteCourse(Guid courseId)
        {
            sqliteStore.MigrateLegacyResultsIfNeeded(resultsStorage);

            deleteDefinitionFiles(courseId);

            var deletedRunIds = sqliteStore.DeleteRunsByCourse(courseId);
            deleteLegacyResultFilesByCourse(courseId);

            if (deletedRunIds.Count > 0)
                scoreIndex?.RemoveRuns(deletedRunIds);
        }

        #endregion

        #region 通关成绩

        public void SaveRunResult(CourseRunResult run)
        {
            sqliteStore.MigrateLegacyResultsIfNeeded(resultsStorage);
            sqliteStore.SaveRunResult(run);
            scoreIndex?.UpsertRun(run);
        }

        /// <summary>
        /// 删除单条段位历史成绩（含残留旧版结果 JSON）并同步刷新 <see cref="CourseScoreIndex"/>；
        /// 绝不触碰主 Realm 单曲成绩与回放文件。
        /// </summary>
        public void DeleteRun(Guid runId)
        {
            sqliteStore.MigrateLegacyResultsIfNeeded(resultsStorage);
            sqliteStore.DeleteRun(runId);
            deleteLegacyResultFileByRun(runId);
            scoreIndex?.RemoveRun(runId);
        }

        /// <summary>
        /// 读取某卡组的全部历史成绩（按时间倒序）。
        /// </summary>
        /// <param name="courseId">卡组标识。</param>
        /// <param name="currentContentHash">
        /// 当前卡组的 <see cref="CourseDefinition.ContentHash"/>；提供时给每条成绩标记
        /// <see cref="CourseRunResult.IsOutdatedVersion"/>（通关时版本 ≠ 当前版本）。
        /// </param>
        public List<CourseRunResult> LoadRunResults(Guid courseId, string? currentContentHash = null)
        {
            sqliteStore.MigrateLegacyResultsIfNeeded(resultsStorage);
            return sqliteStore.LoadRunResults(courseId, currentContentHash);
        }

        #endregion

        private static string fileNameFor(Guid id) => $"{id}{extension}";

        private void deleteDefinitionFiles(Guid courseId)
        {
            string exactFile = fileNameFor(courseId);
            tryDeleteFile(definitionsStorage, exactFile);

            foreach (string file in definitionsStorage.GetFiles(string.Empty, "*" + extension))
            {
                if (string.Equals(file, exactFile, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool matches = false;

                try
                {
                    using var stream = definitionsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var definition = CourseJson.Parse<CourseDefinition>(reader.ReadToEnd());
                    matches = definition.CourseId == courseId;
                }
                catch
                {
                    // 损坏的定义文件保持跳过，不影响正常删除流程。
                }

                if (matches)
                    tryDeleteFile(definitionsStorage, file);
            }
        }

        private void deleteLegacyResultFilesByCourse(Guid courseId)
        {
            foreach (string file in resultsStorage.GetFiles(string.Empty, "*" + extension))
            {
                bool matches = false;

                try
                {
                    using var stream = resultsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var run = CourseJson.Parse<CourseRunResult>(reader.ReadToEnd());
                    matches = run.CourseId == courseId;
                }
                catch
                {
                    // 损坏的历史成绩 JSON 跳过，不阻断删除。
                }

                if (matches)
                    tryDeleteFile(resultsStorage, file);
            }
        }

        private void deleteLegacyResultFileByRun(Guid runId)
        {
            string exactFile = fileNameFor(runId);

            if (tryDeleteFile(resultsStorage, exactFile))
                return;

            foreach (string file in resultsStorage.GetFiles(string.Empty, "*" + extension))
            {
                bool matches = false;

                try
                {
                    using var stream = resultsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var run = CourseJson.Parse<CourseRunResult>(reader.ReadToEnd());
                    matches = run.RunId == runId;
                }
                catch
                {
                    // 损坏的历史成绩 JSON 跳过，不阻断删除。
                }

                if (matches)
                {
                    tryDeleteFile(resultsStorage, file);
                    return;
                }
            }
        }

        private static bool tryDeleteFile(FrameworkStorage storage, string fileName)
        {
            if (!storage.Exists(fileName))
                return false;

            try
            {
                storage.Delete(fileName);
                return true;
            }
            catch (Exception e)
            {
                Logger.Log($"[Ez] Course 存档 {fileName} 删除失败：{e.Message}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return false;
            }
        }

        private void writeJson<T>(FrameworkStorage storage, string fileName, T value)
        {
            using (var stream = storage.CreateFileSafely(fileName))
            using (var writer = new StreamWriter(stream))
                writer.Write(CourseJson.Serialize(value));
        }

        private List<T> loadAll<T>(FrameworkStorage storage, Func<string, T> parse)
        {
            var loaded = new List<T>();

            foreach (string file in storage.GetFiles(string.Empty, "*" + extension))
            {
                try
                {
                    using (var stream = storage.GetStream(file))
                    {
                        if (stream == null)
                            continue;

                        using (var reader = new StreamReader(stream))
                            loaded.Add(parse(reader.ReadToEnd()));
                    }
                }
                catch (Exception e)
                {
                    Logger.Log($"[Ez] Course 存档 {file} 读取失败，已跳过：{e.Message}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                }
            }

            return loaded;
        }
    }
}
