// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.IO;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Utils;

namespace osu.Game.Skinning
{
    /// <summary>
    /// Handles the storage and retrieval of <see cref="Skin"/>s.
    /// </summary>
    /// <remarks>
    /// This is also exposed and cached as <see cref="ISkinSource"/> to allow for any component to potentially have skinning support.
    /// For gameplay components, see <see cref="RulesetSkinProvidingContainer"/> which adds extra legacy and toggle logic that may affect the lookup process.
    /// </remarks>
    public class SkinManager : ModelManager<SkinInfo>, ISkinSource, IStorageResourceProvider, IModelImporter<SkinInfo>
    {
        /// <summary>
        /// The default "classic" skin.
        /// </summary>
        public Skin DefaultClassicSkin { get; }

        /// <summary>
        /// Retro skin from the external legacy folder when installed; otherwise a placeholder entry.
        /// </summary>
        public Skin RetroSkin { get; private set; }

        /// <summary>
        /// <see cref="SkinInfo"/> for <see cref="RetroSkin"/>.
        /// </summary>
        public Live<SkinInfo> RetroSkinInfo { get; private set; }

        private readonly AudioManager audio;

        private readonly Scheduler scheduler;
        private readonly Storage gameStorage;

        private FileSystemWatcher legacyFolderWatcher;
        private int legacyWatchPause;
        private int legacyRefreshScheduled;

        private readonly GameHost host;

        private readonly IResourceStore<byte[]> resources;

        public readonly Bindable<Skin> CurrentSkin = new Bindable<Skin>();

        /// <summary>
        /// Whether <see cref="CurrentSkin"/> is the skin selected by <see cref="CurrentSkinInfo"/>.
        /// Scripted skins load asynchronously and may briefly expose a fallback instance.
        /// </summary>
        public bool IsCurrentSkinReady
        {
            get
            {
                Skin current = CurrentSkin.Value;

                if (current == null)
                    return false;

                if (!CurrentSkinInfo.Value.PerformRead(isScriptedSkin))
                    return true;

                return current is ScriptedSkinWrapper && current.SkinInfo.Value.ID == CurrentSkinInfo.Value.ID;
            }
        }

        public readonly Bindable<Live<SkinInfo>> CurrentSkinInfo = new Bindable<Live<SkinInfo>>(ArgonSkin.CreateInfo().ToLiveUnmanaged());

        private readonly SkinImporter skinImporter;

        private readonly LegacySkinExporter skinExporter;

        private readonly IResourceStore<byte[]> userFiles;

        private readonly SandboxedScriptRunner scriptRunner;

        [CanBeNull]
        private readonly HotReloadManager hotReloadManager;

        private readonly Lock scriptedCatalogLock = new Lock();
        private List<Live<SkinInfo>> scriptedSkinCatalog = new List<Live<SkinInfo>>();

        private readonly Lock legacyCatalogLock = new Lock();
        private List<Live<SkinInfo>> legacySkinCatalog = new List<Live<SkinInfo>>();

        private readonly Lock scriptedSkinInstanceLock = new Lock();
        private readonly Dictionary<Guid, Skin> scriptedSkinInstances = new Dictionary<Guid, Skin>();
        private readonly Dictionary<Guid, Task<Skin>> scriptedSkinLoadTasks = new Dictionary<Guid, Task<Skin>>();

        /// <summary>
        /// 脚本皮肤目录扫描/编译完成后触发（于更新线程调度）。
        /// </summary>
        public event Action ScriptedSkinsCatalogUpdated;

        public event Action LegacySkinsCatalogUpdated;

        /// <summary>
        /// 脚本皮肤总开关的启动期快照，来自 <see cref="Ez2Setting.EnableScriptedSkins"/>。
        /// 刻意不做响应式绑定：关闭时整个 <c>ScriptedSkin</c> 目录（扫描、文件监视、脚本编译）都不参与启动。
        /// </summary>
        public bool ScriptedSkinsEnabled { get; }

        private Skin ezProSkin { get; }
        private Skin sbiSkin { get; }
        private Skin argonSkin { get; }

        private Skin trianglesSkin { get; }

        private static readonly Live<SkinInfo> random_skin_info = new SkinInfo
        {
            ID = SkinInfo.RANDOM_SKIN,
            Name = "<Random Skin>",
            Protected = true,
        }.ToLiveUnmanaged();

        public override bool PauseImports
        {
            get => base.PauseImports;
            set
            {
                base.PauseImports = value;
                skinImporter.PauseImports = value;
            }
        }

        public SkinManager(Storage storage, RealmAccess realm, GameHost host, IResourceStore<byte[]> resources, AudioManager audio, Scheduler scheduler, Ez2ConfigManager ezConfig)
            : base(storage, realm)
        {
            this.audio = audio;
            this.scheduler = scheduler;
            gameStorage = storage;
            this.host = host;
            this.resources = resources;

            ScriptedSkinsEnabled = ezConfig.Get<bool>(Ez2Setting.EnableScriptedSkins);

            userFiles = new StorageBackedResourceStore(storage.GetStorageForDirectory("files"));

            scriptRunner = new SandboxedScriptRunner();

            if (ScriptedSkinsEnabled)
                Logger.Log($"{SandboxedScriptRunner.LOGGER_PREFIX} scripted skins execute as full-trust code in this process.", LoggingTarget.Information);

            // 初始化热重载管理器
            hotReloadManager = new HotReloadManager(scriptRunner);
            hotReloadManager.SkinReloaded += onScriptReloaded;

            skinImporter = new SkinImporter(storage, realm, this)
            {
                PostNotification = obj => PostNotification?.Invoke(obj),
            };

            var defaultSkins = new[]
            {
                DefaultClassicSkin = new DefaultLegacySkin(this),
                trianglesSkin = new TrianglesSkin(this),
                argonSkin = new ArgonSkin(this),
                new ArgonProSkin(this),
                new Ez2Skin(this),
                ezProSkin = new EzStyleProSkin(this),
                sbiSkin = new SbISkin(this),
            };

            // Ensure the default entries are present.
            // 同时对部分内置皮肤（如 Ez/EzStylePro/SBI）做一次轻量同步，
            // 在数据库中该条目为受保护（Protected）且未被用户变更时，
            // 将代码中的 Name/InstantiationInfo 覆盖到 Realm 中以保持显示一致性。
            realm.Write(r =>
            {
                foreach (var skin in defaultSkins)
                {
                    var existing = r.Find<SkinInfo>(skin.SkinInfo.ID);

                    if (existing == null)
                    {
                        r.Add(skin.SkinInfo.Value);
                        continue;
                    }

                    // 仅在条目仍为受保护（默认内置）时进行同步，避免覆盖用户修改的皮肤。
                    if (!existing.Protected)
                        continue;

                    var codeInfo = skin.SkinInfo.Value;

                    if (existing.Name != codeInfo.Name)
                        existing.Name = codeInfo.Name;

                    if (existing.InstantiationInfo != codeInfo.InstantiationInfo)
                        existing.InstantiationInfo = codeInfo.InstantiationInfo;
                }

                SkinInfo retro = r.Find<SkinInfo>(SkinInfo.RETRO_SKIN);

                retro?.DeletePending = true;
            });

            CurrentSkinInfo.ValueChanged += skin =>
            {
                CurrentSkin.Value = skin.NewValue.PerformRead(GetSkin);
            };

            CurrentSkin.Value = argonSkin;
            CurrentSkin.ValueChanged += skin =>
            {
                if (!skin.NewValue.SkinInfo.Equals(CurrentSkinInfo.Value))
                    throw new InvalidOperationException($"Setting {nameof(CurrentSkin)}'s value directly is not supported. Use {nameof(CurrentSkinInfo)} instead.");

                SourceChanged?.Invoke();
            };

            skinExporter = new LegacySkinExporter(storage)
            {
                PostNotification = obj => PostNotification?.Invoke(obj)
            };

            EzLegacySkinFolders.BindRoot(storage);
            RefreshLegacySkinCatalog();
            startLegacyFolderWatch();

            // Config restore runs before LoadComplete, so the directory catalog must already be queryable.
            if (ScriptedSkinsEnabled)
                BeginScriptedSkinCatalogRefresh();
        }

        /// <summary>
        /// Returns the dropdown ordering for use mainly by the skin selection UI.
        /// Inserts the defaults first, then 'random skin', then custom ones.
        /// Returns a list of <see cref="Live{SkinInfo}"/> items.
        /// </summary>
        public IList<Live<SkinInfo>> GetAllUsableSkins()
        {
            var skins = new List<Live<SkinInfo>>();

            Realm.Run(realm =>
            {
                skins.Add(realm.Find<SkinInfo>(SkinInfo.ARGON_SKIN).ToLive(Realm));
                skins.Add(realm.Find<SkinInfo>(SkinInfo.ARGON_PRO_SKIN).ToLive(Realm));
                skins.Add(realm.Find<SkinInfo>(SkinInfo.TRIANGLES_SKIN).ToLive(Realm));
                skins.Add(realm.Find<SkinInfo>(SkinInfo.CLASSIC_SKIN).ToLive(Realm));
                skins.Add(realm.Find<SkinInfo>(SkinInfo.EZ2_SKIN).ToLive(Realm));
                skins.Add(realm.Find<SkinInfo>(SkinInfo.EZ_STYLE_PRO_SKIN).ToLive(Realm));
                skins.Add(realm.Find<SkinInfo>(SkinInfo.SBI_SKIN).ToLive(Realm));
                skins.Add(random_skin_info);

                // 脚本皮肤：使用缓存目录列表，避免在 UI 线程同步编译
                lock (scriptedCatalogLock)
                    skins.AddRange(scriptedSkinCatalog);

                lock (legacyCatalogLock)
                    skins.AddRange(legacySkinCatalog);

                var userSkins = realm.All<SkinInfo>()
                                     .Where(s => !s.DeletePending && !s.Protected)
                                     .AsEnumerable()
                                     .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                                     .Select(s => s.ToLive(Realm));

                foreach (var s in userSkins)
                    skins.Add(s);
            });

            return DistinctSkins(skins);
        }

        internal static List<Live<SkinInfo>> DistinctSkins(IEnumerable<Live<SkinInfo>> skins) => skins.Distinct().ToList();

        public void SelectRandomSkin()
        {
            Realm.Run(r =>
            {
                // can be the case when the current skin is externally mounted for editing
                if (CurrentSkinInfo.Disabled)
                    return;

                // Required local for iOS. Will cause runtime crash if inlined.
                Guid currentSkinId = CurrentSkinInfo.Value.ID;

                // choose from only user skins, removing the current selection to ensure a new one is chosen.
                var randomChoices = r.All<SkinInfo>()
                                     .Where(s => !s.DeletePending && s.ID != currentSkinId)
                                     .ToArray();

                Live<SkinInfo>[] folderChoices;

                lock (legacyCatalogLock)
                    folderChoices = legacySkinCatalog.Where(s => s.ID != currentSkinId).ToArray();

                if (randomChoices.Length == 0 && folderChoices.Length == 0)
                {
                    CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged();
                    return;
                }

                int index = RNG.Next(0, randomChoices.Length + folderChoices.Length);

                CurrentSkinInfo.Value = index < randomChoices.Length
                    ? randomChoices[index].ToLive(Realm)
                    : folderChoices[index - randomChoices.Length];
            });
        }

        private void cycleSkins(int direction)
        {
            Debug.Assert(direction != 0);

            // don't change selection if current skin is externally disabled/mounted for editing.
            if (CurrentSkinInfo.Disabled)
                return;

            var skins = GetAllUsableSkins();

            int i = skins.IndexOf(CurrentSkinInfo.Value);

            // If the current skin isn't selectable anymore, start from the top.
            if (i < 0 && direction < 0)
                i = 0;

            do
            {
                i = (i + direction + skins.Count) % skins.Count;
            } while (skins[i].ID == SkinInfo.RANDOM_SKIN);

            CurrentSkinInfo.Value = skins[i];
        }

        /// <summary>
        /// Cycle one skin backward.
        /// </summary>
        public void SelectPreviousSkin() => cycleSkins(-1);

        /// <summary>
        /// Cycle one skin forward.
        /// </summary>
        public void SelectNextSkin() => cycleSkins(1);

        /// <summary>
        /// Retrieve a <see cref="Skin"/> instance for the provided <see cref="SkinInfo"/>
        /// </summary>
        /// <param name="skinInfo">The skin to lookup.</param>
        /// <returns>A <see cref="Skin"/> instance correlating to the provided <see cref="SkinInfo"/>.</returns>
        public Skin GetSkin(SkinInfo skinInfo)
        {
            // 检查是否为脚本皮肤（通过查找 .csx 文件）
            if (isScriptedSkin(skinInfo))
                return getOrLoadScriptedSkin(skinInfo);

            if (!skinInfo.IsManaged
                && skinInfo.InstantiationInfo == typeof(LegacySkin).GetInvariantInstantiationInfo()
                && !EzLegacySkinFolders.TryGetDirectory(skinInfo, out _))
                return trianglesSkin;

            return skinInfo.CreateInstance(this);
        }

        /// <summary>
        /// 检查皮肤是否为脚本皮肤（包含 .csx 文件）。
        /// </summary>
        private bool isScriptedSkin(SkinInfo skinInfo)
        {
            try
            {
                string scriptPath = getScriptPath(skinInfo);
                return !string.IsNullOrEmpty(scriptPath) && File.Exists(scriptPath);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 刷新脚本皮肤目录列表。只做目录名扫描，不编译脚本：脚本声明的元数据（<c>CreateInfo()</c>）与脚本实例
        /// 都要等到首次选中该皮肤时才编译，避免启动期为列表显示付出整轮 Roslyn 编译（并因此编译两次）。
        /// 代价是列表显示目录名而非脚本声明的显示名。
        /// </summary>
        public void BeginScriptedSkinCatalogRefresh()
        {
            if (!ScriptedSkinsEnabled)
                return;

            lock (scriptedCatalogLock)
                scriptedSkinCatalog = scanScriptedSkinDirectories();

            ensureCurrentScriptedSkinStillAvailable();
            scheduler.Add(() => ScriptedSkinsCatalogUpdated?.Invoke());
        }

        /// <summary>
        /// 仅根据目录结构生成脚本皮肤条目（不编译）。
        /// </summary>
        private List<Live<SkinInfo>> scanScriptedSkinDirectories()
        {
            var scriptedSkins = new List<Live<SkinInfo>>();

            string scriptBasePath = Path.Combine(getEzResourcesBasePath(), "ScriptedSkin");

            if (!Directory.Exists(scriptBasePath))
                return scriptedSkins;

            foreach (string skinDir in Directory.GetDirectories(scriptBasePath))
            {
                string skinName = Path.GetFileName(skinDir);

                if (string.IsNullOrEmpty(findPrimaryScriptPath(skinDir)))
                    continue;

                scriptedSkins.Add(createScriptedSkinInfo(skinName).ToLiveUnmanaged());
            }

            return scriptedSkins;
        }

        private static SkinInfo createScriptedSkinInfo(string skinName) => new SkinInfo
        {
            Name = skinName,
            Creator = string.Empty,
            Protected = false,
            ID = generateScriptedSkinId(skinName),
            Hash = skinName,
            InstantiationInfo = typeof(ScriptedSkinWrapper).GetInvariantInstantiationInfo(),
        };

        private Skin getOrLoadScriptedSkin(SkinInfo skinInfo)
        {
            lock (scriptedSkinInstanceLock)
            {
                if (scriptedSkinInstances.TryGetValue(skinInfo.ID, out Skin cached))
                    return cached;

                if (scriptedSkinLoadTasks.TryGetValue(skinInfo.ID, out Task<Skin> existingTask))
                {
                    if (scriptedSkinInstances.TryGetValue(skinInfo.ID, out cached))
                        return cached;

                    if (existingTask.IsFaulted)
                        scriptedSkinLoadTasks.Remove(skinInfo.ID);
                    else
                        return getScriptedSkinLoadingFallback();
                }
            }

            string scriptPath = getScriptPath(skinInfo);

            if (string.IsNullOrEmpty(scriptPath))
            {
                fallbackFromUnavailableScriptedSkin(skinInfo.ID);
                return trianglesSkin;
            }

            beginScriptedSkinLoad(skinInfo, scriptPath);
            return getScriptedSkinLoadingFallback();
        }

        private void beginScriptedSkinLoad(SkinInfo skinInfo, string scriptPath)
        {
            Task<Skin> loadTask;

            lock (scriptedSkinInstanceLock)
            {
                if (scriptedSkinLoadTasks.TryGetValue(skinInfo.ID, out loadTask))
                    return;

                loadTask = loadScriptedSkinAsync(skinInfo, scriptPath);
                scriptedSkinLoadTasks[skinInfo.ID] = loadTask;
            }

            loadTask.ContinueWith(task =>
            {
                lock (scriptedSkinInstanceLock)
                    scriptedSkinLoadTasks.Remove(skinInfo.ID);

                if (task.IsCompletedSuccessfully)
                {
                    Skin loadedSkin;

                    lock (scriptedSkinInstanceLock)
                    {
                        if (!scriptedSkinInstances.TryGetValue(skinInfo.ID, out loadedSkin))
                            return;
                    }

                    scheduler.Add(() =>
                    {
                        if (CurrentSkinInfo.Value.PerformRead(s => s.ID) == skinInfo.ID)
                            CurrentSkin.Value = loadedSkin;
                    });

                    return;
                }

                if (task.Exception != null)
                    Logger.Log($"Failed to load scripted skin '{skinInfo.Name}': {task.Exception.GetBaseException().Message}", LoggingTarget.Runtime, LogLevel.Error);

                fallbackFromUnavailableScriptedSkin(skinInfo.ID);
            }, TaskScheduler.Default);
        }

        private async Task<Skin> loadScriptedSkinAsync(SkinInfo skinInfo, string scriptPath)
        {
            IScriptedSkin scriptedSkin = await scriptRunner.LoadScriptAsync<IScriptedSkin>(scriptPath, skinInfo, this).ConfigureAwait(false);
            var wrapper = new ScriptedSkinWrapper(this, this, scriptedSkin, scriptRunner, skinInfo, scriptPath);

            lock (scriptedSkinInstanceLock)
                scriptedSkinInstances[skinInfo.ID] = wrapper;

            return wrapper;
        }

        private Skin getScriptedSkinLoadingFallback()
        {
            Skin current = CurrentSkin.Value;

            if (current != null && !isScriptedSkin(current.SkinInfo.Value))
                return current;

            return trianglesSkin;
        }

        private void invalidateScriptedSkinCaches(string scriptPath = null)
        {
            Guid? targetId = null;

            if (scriptPath != null)
            {
                lock (scriptedCatalogLock)
                {
                    foreach (var liveSkinInfo in scriptedSkinCatalog)
                    {
                        if (getScriptPath(liveSkinInfo.Value) == scriptPath)
                        {
                            targetId = liveSkinInfo.Value.ID;
                            break;
                        }
                    }
                }
            }

            lock (scriptedSkinInstanceLock)
            {
                if (scriptPath == null)
                {
                    scriptedSkinInstances.Clear();
                    scriptedSkinLoadTasks.Clear();
                }
                else if (targetId.HasValue)
                {
                    scriptedSkinInstances.Remove(targetId.Value);
                    scriptedSkinLoadTasks.Remove(targetId.Value);
                }
            }

            if (scriptPath != null)
                scriptRunner.ClearCache(scriptPath);
            else
                scriptRunner.ClearAllCache();
        }

        /// <summary>
        /// 基于皮肤名称生成稳定的 GUID。
        /// </summary>
        private static Guid generateScriptedSkinId(string skinName)
        {
            // 使用 MD5 哈希生成稳定的 GUID
            byte[] hash = MD5.HashData(
                Encoding.UTF8.GetBytes($"scripted_{skinName}")
            );
            return new Guid(hash.Take(16).ToArray());
        }

        /// <summary>
        /// 获取脚本文件的路径。
        /// </summary>
        private string getScriptPath(SkinInfo skinInfo) => ScriptedSkinSupport.GetScriptPath(skinInfo, getEzResourcesBasePath());

        /// <summary>
        /// Ensure that the current skin is in a state it can accept user modifications.
        /// This will create a copy of any internal skin and being tracking in the database if not already.
        /// </summary>
        /// <returns>
        /// Whether a new skin was created to allow for mutation.
        /// </returns>
        public bool EnsureMutableSkin()
        {
            return CurrentSkinInfo.Value.PerformRead(s =>
            {
                if (EzLegacySkinFolders.TryGetDirectory(s, out _))
                    return false;

                if (ScriptedSkinSupport.IsScriptedSkin(s))
                    return false;

                if (!s.Protected)
                    return false;

                string[] existingSkinNames = Realm.Run(r => r.All<SkinInfo>()
                                                             .Where(skin => !skin.DeletePending)
                                                             .AsEnumerable()
                                                             .Select(skin => skin.Name).ToArray());

                // if the user is attempting to save one of the default skin implementations, create a copy first.
                var skinInfo = new SkinInfo
                {
                    Creator = s.Creator,
                    InstantiationInfo = s.InstantiationInfo,
                    Name = NamingUtils.GetNextBestName(existingSkinNames, $@"{s.Name} (modified)")
                };

                var result = skinImporter.ImportModel(skinInfo, parameters: new ImportParameters
                {
                    ImportImmediately = true // to avoid possible deadlocks when editing skin during gameplay.
                });

                if (result != null)
                {
                    // save once to ensure the required json content is populated.
                    // currently this only happens on save.
                    result.PerformRead(skin =>
                    {
                        Save(skin.CreateInstance(this));
                        Logger.Log(EzSkinStrings.NOTIFY_MUTABLE_SKIN_COPY_CREATED.Format(skin.Name), LoggingTarget.Runtime, LogLevel.Important);
                    });
                    CurrentSkinInfo.Value = result;
                    return true;
                }

                return false;
            });
        }

        /// <summary>
        /// Save a skin, serialising any changes to skin layouts to relevant JSON structures.
        /// </summary>
        /// <returns>Whether any change actually occurred.</returns>
        public bool Save(Skin skin)
        {
            if (EzSkinEditorHostScope.TransitionInProgress)
                return false;

            if (skin is ScriptedSkinWrapper || ScriptedSkinSupport.IsScriptedSkin(skin.SkinInfo))
                return SaveScriptedSkinLayout(skin);

            return skin.SkinInfo.PerformRead(info =>
            {
                if (EzLegacySkinFolders.TryGetDirectory(info, out string legacyDirectory))
                {
                    bool written = skinImporter.Save(skin);

                    if (written)
                    {
                        Logger.Log($"Wrote legacy skin layout to {legacyDirectory} (skin {info.ID}, name {info.Name}).",
                            LoggingTarget.Runtime, LogLevel.Debug);
                    }

                    return written;
                }

                if (!skin.SkinInfo.IsManaged)
                    throw new InvalidOperationException($"Attempting to save a skin which is not yet tracked. Call {nameof(EnsureMutableSkin)} first.");

                return skinImporter.Save(skin);
            });
        }

        /// <summary>
        /// Save HUD layout JSON files for a scripted skin into its on-disk script directory.
        /// </summary>
        public bool SaveScriptedSkinLayout(Skin skin) => ScriptedSkinSupport.SaveLayoutToScriptDirectory(skin, getEzResourcesBasePath());

        /// <summary>
        /// Reload the current scripted skin from disk after external file edits.
        /// </summary>
        public void ReloadCurrentScriptedSkinIfActive()
        {
            CurrentSkinInfo.Value.PerformRead(skinInfo =>
            {
                if (!ScriptedSkinSupport.IsScriptedSkin(skinInfo))
                    return;

                string scriptPath = getScriptPath(skinInfo);

                if (string.IsNullOrEmpty(scriptPath))
                    return;

                invalidateScriptedSkinCaches(scriptPath);
                CurrentSkin.Value = getOrLoadScriptedSkin(skinInfo);
            });

            SourceChanged?.Invoke();
        }

        public void ReloadCurrentLegacyFolderSkinIfActive()
        {
            if (CurrentSkinInfo.Disabled)
                return;

            CurrentSkinInfo.Value.PerformRead(skinInfo =>
            {
                if (!EzLegacySkinFolders.TryGetDirectory(skinInfo, out _))
                    return;

                Skin previous = CurrentSkin.Value;
                CurrentSkin.Value = GetSkin(skinInfo);

                if (!ReferenceEquals(previous, CurrentSkin.Value))
                    previous?.Dispose();
            });

            SourceChanged?.Invoke();
        }

        public void RefreshLegacySkinCatalog()
        {
            var scanned = EzLegacySkinFolders.Scan()
                                             .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                                             .Select(s => s.ToLiveUnmanaged())
                                             .ToList();

            lock (legacyCatalogLock)
                legacySkinCatalog = scanned;

            refreshRetroSkinReference();
            scheduler.Add(() => LegacySkinsCatalogUpdated?.Invoke());
        }

        private void refreshRetroSkinReference()
        {
            if (EzLegacySkinFolders.TryFindById(SkinInfo.RETRO_SKIN, out SkinInfo info))
                RetroSkinInfo = info.ToLiveUnmanaged();
            else
                RetroSkinInfo = global::osu.Game.Skinning.RetroSkin.CreateInfo().ToLiveUnmanaged();

            var previous = RetroSkin;
            RetroSkin = GetSkin(RetroSkinInfo.Value);

            if (previous != null && !ReferenceEquals(previous, RetroSkin)
                                 && previous != trianglesSkin && previous != argonSkin && previous != DefaultClassicSkin)
                previous.Dispose();
        }

        public void IntroduceLegacySkinStorage(IDialogOverlay dialogs)
        {
            string path;

            try
            {
                path = gameStorage.GetFullPath(EzModifyPath.LEGACY_SKIN_PATH);
            }
            catch (Exception e)
            {
                Logger.Error(e, "无法解析传统皮肤目录。");
                path = EzModifyPath.LEGACY_SKIN_PATH;
            }

            var body = new EzLocalizationManager.EzLocalisableString(
                $"已导入的传统皮肤会迁到这个目录：\n{path}\n之后新导入的传统皮肤，以及 .osk 解压，都会写到这里。Classic 仍是内置皮肤。",
                $"Imported legacy skins will move to:\n{path}\nNew imports and extracted .osk files will be written there. Classic stays built in.");

            EzFirstUse.ShowOnce(gameStorage, dialogs, EzFirstUseNotice.legacy_skin_storage, EzSkinStrings.LEGACY_SKIN_STORAGE_HEADER, body, beginLegacySkinMigration);
        }

        private void beginLegacySkinMigration()
        {
            if (EzLegacySkinFolders.IsMigrationFinished)
                return;

            Interlocked.Increment(ref legacyWatchPause);
            var posted = new ProgressNotification[1];

            Task.Run(() =>
            {
                bool finished = false;

                try
                {
                    finished = EzLegacySkinFolders.Migrate(Realm, gameStorage, (done, total, name) =>
                    {
                        if (total == 0)
                            return;

                        scheduler.Add(() =>
                        {
                            posted[0] ??= postMigrationNotification();

                            if (posted[0].State == ProgressNotificationState.Cancelled)
                                return;

                            posted[0].Progress = (float)done / total;
                            posted[0].Text = string.IsNullOrEmpty(name)
                                ? EzSkinStrings.LEGACY_SKIN_MIGRATION_PROGRESS
                                : new EzLocalizationManager.EzLocalisableString(
                                    $"正在迁移传统皮肤（{done + 1}/{total}）{name}",
                                    $"Migrating legacy skins ({done + 1}/{total}) {name}");
                        });
                    }, () => posted[0]?.State == ProgressNotificationState.Cancelled);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "传统皮肤迁移中断。");
                }
                finally
                {
                    scheduler.Add(() =>
                    {
                        try
                        {
                            RefreshLegacySkinCatalog();
                        }
                        catch (Exception e)
                        {
                            Logger.Error(e, "迁移后刷新传统皮肤列表失败。");
                        }

                        Interlocked.Decrement(ref legacyWatchPause);

                        ProgressNotification notification = posted[0];

                        if (notification == null || notification.State == ProgressNotificationState.Cancelled)
                            return;

                        notification.Progress = 1;
                        notification.CompletionText = finished
                            ? EzSkinStrings.LEGACY_SKIN_MIGRATION_DONE
                            : EzSkinStrings.LEGACY_SKIN_MIGRATION_INCOMPLETE;
                        notification.State = ProgressNotificationState.Completed;
                    });
                }
            });
        }

        private ProgressNotification postMigrationNotification()
        {
            var notification = new ProgressNotification
            {
                Progress = 0,
                Text = EzSkinStrings.LEGACY_SKIN_MIGRATION_PROGRESS,
                CompletionText = EzSkinStrings.LEGACY_SKIN_MIGRATION_DONE,
                State = ProgressNotificationState.Active,
            };

            PostNotification?.Invoke(notification);
            return notification;
        }

        private void startLegacyFolderWatch()
        {
            string directory = EzLegacySkinFolders.RootDirectory;

            if (string.IsNullOrEmpty(directory))
                return;

            try
            {
                if (!Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                legacyFolderWatcher = new FileSystemWatcher(directory)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                };

                legacyFolderWatcher.Created += (_, _) => queueLegacyFolderRefresh();
                legacyFolderWatcher.Deleted += (_, _) => queueLegacyFolderRefresh();
                legacyFolderWatcher.Renamed += (_, _) => queueLegacyFolderRefresh();
                legacyFolderWatcher.Changed += (_, _) => queueLegacyFolderRefresh();
                legacyFolderWatcher.Error += (_, _) => Logger.Log(EzSkinStrings.LEGACY_SKIN_FOLDER_WATCH_INTERRUPTED, LoggingTarget.Runtime, LogLevel.Important);
                legacyFolderWatcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                Logger.Error(e, "无法监视传统皮肤目录，可以在设置里重扫。");
            }
        }

        private void queueLegacyFolderRefresh()
        {
            if (Volatile.Read(ref legacyWatchPause) > 0)
                return;

            if (Interlocked.Exchange(ref legacyRefreshScheduled, 1) == 1)
                return;

            scheduler.AddDelayed(() =>
            {
                Interlocked.Exchange(ref legacyRefreshScheduled, 0);

                if (Volatile.Read(ref legacyWatchPause) > 0)
                    return;

                try
                {
                    RefreshLegacySkinCatalog();

                    if (EzSkinEditorHostScope.CanWriteSkinLayout)
                    {
                        CurrentSkinInfo.Value.PerformRead(skinInfo =>
                        {
                            if (EzLegacySkinFolders.TryGetDirectory(skinInfo, out _))
                                ReloadCurrentLegacyFolderSkinIfActive();
                        });
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "刷新传统皮肤列表失败。");
                }
            }, 400);
        }

        /// <summary>
        /// Resolves the on-disk directory for a scripted skin.
        /// </summary>
        public string GetScriptDirectory(SkinInfo skinInfo) => ScriptedSkinSupport.GetScriptDirectory(skinInfo, getEzResourcesBasePath());

        /// <summary>
        /// Perform a lookup query on available <see cref="SkinInfo"/>s.
        /// </summary>
        /// <param name="query">The query.</param>
        /// <returns>The first result for the provided query, or null if no results were found.</returns>
        public Live<SkinInfo> Query(Expression<Func<SkinInfo, bool>> query)
        {
            Live<SkinInfo> realmMatch = Realm.Run(r =>
            {
                SkinInfo match = r.All<SkinInfo>().FirstOrDefault(query);

                if (match == null || match.DeletePending)
                    return null;

                return match.ToLive(Realm);
            });

            if (realmMatch != null)
                return realmMatch;

            Func<SkinInfo, bool> predicate = query.Compile();

            lock (legacyCatalogLock)
            {
                foreach (Live<SkinInfo> skin in legacySkinCatalog)
                {
                    if (skin.PerformRead(predicate))
                        return skin;
                }
            }

            lock (scriptedCatalogLock)
            {
                foreach (Live<SkinInfo> skin in scriptedSkinCatalog)
                {
                    if (skin.PerformRead(predicate))
                        return skin;
                }
            }

            return null;
        }

#nullable enable
        public event Action? SourceChanged;
#nullable disable

        public Drawable GetDrawableComponent(ISkinComponentLookup lookup) => lookupWithFallback(s => s.GetDrawableComponent(lookup));

        public Texture GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => lookupWithFallback(s => s.GetTexture(componentName, wrapModeS, wrapModeT));

        public ISample GetSample(ISampleInfo sampleInfo) => lookupWithFallback(s => s.GetSample(sampleInfo));

        public IBindable<TValue> GetConfig<TLookup, TValue>(TLookup lookup) => lookupWithFallback(s => s.GetConfig<TLookup, TValue>(lookup));

        public ISkin FindProvider(Func<ISkin, bool> lookupFunction)
        {
            foreach (var source in AllSources)
            {
                if (lookupFunction(source))
                    return source;
            }

            return null;
        }

        public IEnumerable<ISkin> AllSources
        {
            get
            {
                yield return CurrentSkin.Value;

                // Skin manager provides default fallbacks.
                // This handles cases where a user skin doesn't have the required resources for complete display of
                // certain elements.

                if (CurrentSkin.Value is LegacySkin && CurrentSkin.Value != DefaultClassicSkin)
                    yield return DefaultClassicSkin;

                if (CurrentSkin.Value != trianglesSkin)
                    yield return trianglesSkin;
            }
        }

        private T lookupWithFallback<T>(Func<ISkin, T> lookupFunction)
            where T : class
        {
            try
            {
                Skin.LogLookupDebug(this, lookupFunction, Skin.LookupDebugType.Enter);

                foreach (var source in AllSources)
                {
                    if (lookupFunction(source) is T skinSourced)
                        return skinSourced;
                }

                return null;
            }
            finally
            {
                Skin.LogLookupDebug(this, lookupFunction, Skin.LookupDebugType.Exit);
            }
        }

        #region IResourceStorageProvider

        IRenderer IStorageResourceProvider.Renderer => host.Renderer;
        AudioManager IStorageResourceProvider.AudioManager => audio;
        IResourceStore<byte[]> IStorageResourceProvider.Resources => resources;
        IResourceStore<byte[]> IStorageResourceProvider.Files => userFiles;
        RealmAccess IStorageResourceProvider.RealmAccess => Realm;
        IResourceStore<TextureUpload> IStorageResourceProvider.CreateTextureLoaderStore(IResourceStore<byte[]> underlyingStore) => host.CreateTextureLoaderStore(underlyingStore);

        #endregion

        #region Implementation of IModelImporter<SkinInfo>

        public Action<IEnumerable<Live<SkinInfo>>> PresentImport
        {
            set => skinImporter.PresentImport = value;
        }

        public Task Import(params string[] paths) => importThenRefresh(skinImporter.Import(paths));

        public Task Import(ImportTask[] imports, ImportParameters parameters = default) => importThenRefresh(skinImporter.Import(imports, parameters));

        public IEnumerable<string> HandledExtensions => skinImporter.HandledExtensions;

        public async Task<IEnumerable<Live<SkinInfo>>> Import(ProgressNotification notification, ImportTask[] tasks, ImportParameters parameters = default)
        {
            Interlocked.Increment(ref legacyWatchPause);

            try
            {
                return await skinImporter.Import(notification, tasks, parameters).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref legacyWatchPause);
                RefreshLegacySkinCatalog();
            }
        }

        public Task<Live<SkinInfo>> ImportAsUpdate(ProgressNotification notification, ImportTask task, SkinInfo original) => skinImporter.ImportAsUpdate(notification, task, original);

        public Task<ExternalEditOperation<SkinInfo>> BeginExternalEditing(SkinInfo model) => skinImporter.BeginExternalEditing(model);

        public Task<Live<SkinInfo>> Import(ImportTask task, ImportParameters parameters = default, CancellationToken cancellationToken = default) =>
            importThenRefresh(skinImporter.Import(task, parameters, cancellationToken));

        private async Task importThenRefresh(Task import)
        {
            Interlocked.Increment(ref legacyWatchPause);

            try
            {
                await import.ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref legacyWatchPause);
                RefreshLegacySkinCatalog();
            }
        }

        private async Task<T> importThenRefresh<T>(Task<T> import)
        {
            Interlocked.Increment(ref legacyWatchPause);

            try
            {
                return await import.ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref legacyWatchPause);
                RefreshLegacySkinCatalog();
            }
        }

        public Task ExportCurrentSkin() => ExportSkin(CurrentSkinInfo.Value);

        public Task ExportSkin(Live<SkinInfo> skin) => skinExporter.ExportAsync(skin);

        #endregion

        public void Delete(SkinInfo skin, bool silent = false)
        {
            if (EzLegacySkinFolders.TryGetDirectory(skin, out _))
            {
                Guid id = skin.ID;
                EzLegacySkinFolders.Delete(skin);
                RefreshLegacySkinCatalog();

                if (CurrentSkinInfo.Value.ID == id)
                    scheduler.Add(() => CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged());

                return;
            }

            Delete(s => s.ID == skin.ID, silent);
        }

        public void Delete([CanBeNull] Expression<Func<SkinInfo, bool>> filter = null, bool silent = false)
        {
            Realm.Run(r =>
            {
                var items = r.All<SkinInfo>()
                             .Where(s => !s.Protected && !s.DeletePending);
                if (filter != null)
                    items = items.Where(filter);

                // check the removed skin is not the current user choice. if it is, switch back to default.
                Guid currentUserSkin = CurrentSkinInfo.Value.ID;

                if (items.Any(s => s.ID == currentUserSkin))
                    scheduler.Add(() => CurrentSkinInfo.Value = ArgonSkin.CreateInfo().ToLiveUnmanaged());

                Delete(items.ToList(), silent);
            });
        }

        public void Rename(Live<SkinInfo> skin, string newName)
        {
            if (skin.PerformRead(s => EzLegacySkinFolders.TryGetDirectory(s, out _)))
            {
                skin.PerformRead(s => EzLegacySkinFolders.Rename(s, newName, this));
                RefreshLegacySkinCatalog();

                if (CurrentSkinInfo.Value.ID == skin.ID)
                {
                    Live<SkinInfo> updated = Query(s => s.ID == skin.ID);

                    if (updated != null)
                        CurrentSkinInfo.Value = updated;
                }

                return;
            }

            UpdateMetadata(skin, s => s.Name = newName);
        }

        public void UpdateMetadata(Live<SkinInfo> skin, Action<SkinInfo> performUpdate)
        {
            skin.PerformWrite(s =>
            {
                performUpdate(s);
                skinImporter.UpdateSkinIniMetadata(s, s.Realm!);
            });
        }

        public void SetSkinFromConfiguration(string guidString)
        {
            Live<SkinInfo> skinInfo = null;

            if (Guid.TryParse(guidString, out var guid))
                skinInfo = Query(s => s.ID == guid);

            if (skinInfo == null)
            {
                if (guid == SkinInfo.CLASSIC_SKIN)
                    skinInfo = DefaultClassicSkin.SkinInfo;

                // 此处为匹配皮肤换版的信息同步
                if (guid == SkinInfo.EZ_STYLE_PRO_SKIN)
                    skinInfo = ezProSkin.SkinInfo;

                if (guid == SkinInfo.SBI_SKIN)
                    skinInfo = sbiSkin.SkinInfo;
            }

            CurrentSkinInfo.Value = skinInfo ?? trianglesSkin.SkinInfo;
        }

        /// <summary>
        /// 启动脚本文件监控（在游戏启动时调用）。<see cref="ScriptedSkinsEnabled"/> 关闭时不装监视、不扫描目录。
        /// </summary>
        public void StartScriptWatching()
        {
            if (!ScriptedSkinsEnabled)
            {
                Logger.Log("脚本皮肤未启用（EzSkinSettings.ini: EnableScriptedSkins），跳过目录监视与扫描。", LoggingTarget.Information);
                return;
            }

            if (hotReloadManager == null)
                return;

            string scriptPath = Path.Combine(getEzResourcesBasePath(), "ScriptedSkin");

            if (Directory.Exists(scriptPath))
            {
                hotReloadManager.StartWatching(scriptPath);
                Logger.Log($"开始监控脚本目录: {scriptPath}", LoggingTarget.Information);
            }

            BeginScriptedSkinCatalogRefresh();
        }

        /// <summary>
        /// 获取指定皮肤的脚本文件路径。
        /// </summary>
        /// <param name="skinInfo">皮肤信息</param>
        /// <returns>脚本文件路径，如果不是脚本皮肤则返回 null</returns>
        public string GetScriptPath(SkinInfo skinInfo)
        {
            return getScriptPath(skinInfo);
        }

        /// <summary>
        /// 获取指定皮肤的脚本文件路径（静态方法）。
        /// </summary>
        /// <param name="skinInfo">皮肤信息</param>
        /// <returns>脚本文件路径，如果不是脚本皮肤则返回 null</returns>
        public static string GetScriptPathStatic(SkinInfo skinInfo) =>
            ScriptedSkinSupport.GetScriptPath(skinInfo, Path.GetFullPath(EzModifyPath.RESOURCES_PATH));

        private string getEzResourcesBasePath()
        {
            string basePath = host.Storage?.GetFullPath(EzModifyPath.RESOURCES_PATH);
            return string.IsNullOrWhiteSpace(basePath) ? EzModifyPath.RESOURCES_PATH : basePath;
        }

        public async Task<int> ReloadAllScriptedSkins()
        {
            if (!ScriptedSkinsEnabled || hotReloadManager == null)
                return 0;

            string scriptBasePath = Path.Combine(getEzResourcesBasePath(), "ScriptedSkin");

            if (!Directory.Exists(scriptBasePath))
                return 0;

            int reloaded = 0;

            foreach (string skinDir in Directory.GetDirectories(scriptBasePath))
            {
                string scriptPath = findPrimaryScriptPath(skinDir);
                if (string.IsNullOrEmpty(scriptPath))
                    continue;

                if (await hotReloadManager.TriggerReload(scriptPath).ConfigureAwait(false))
                    reloaded++;
            }

            if (reloaded > 0)
                scheduler.Add(BeginScriptedSkinCatalogRefresh);

            return reloaded;
        }

        private void ensureCurrentScriptedSkinStillAvailable()
        {
            var current = CurrentSkinInfo.Value;

            if (!current.PerformRead(ScriptedSkinSupport.IsScriptedSkin))
                return;

            Guid currentId = current.ID;
            bool present;

            lock (scriptedCatalogLock)
                present = scriptedSkinCatalog.Any(s => s.ID == currentId);

            if (!present)
                fallbackFromUnavailableScriptedSkin(currentId);
        }

        private void fallbackFromUnavailableScriptedSkin(Guid skinId)
        {
            scheduler.Add(() =>
            {
                if (CurrentSkinInfo.Value.ID == skinId)
                    CurrentSkinInfo.Value = trianglesSkin.SkinInfo;
            });
        }

        private static string findPrimaryScriptPath(string scriptDirectory) => ScriptedSkinSupport.FindPrimaryScriptPath(scriptDirectory);

        /// <summary>
        /// 手动触发指定脚本的重载。
        /// </summary>
        /// <param name="scriptPath">脚本文件路径</param>
        /// <returns>是否成功重载</returns>
        public async Task<bool> TriggerScriptReload(string scriptPath)
        {
            if (!ScriptedSkinsEnabled || hotReloadManager == null)
                return false;

            return await hotReloadManager.TriggerReload(scriptPath).ConfigureAwait(false);
        }

        /// <summary>
        /// 脚本重载完成时的回调。
        /// </summary>
        private void onScriptReloaded(string scriptPath, bool success)
        {
            if (success)
            {
                Logger.Log($"脚本重载成功: {Path.GetFileName(scriptPath)}", LoggingTarget.Information);

                invalidateScriptedSkinCaches(scriptPath);

                scheduler.Add(() =>
                {
                    CurrentSkinInfo.Value.PerformRead(skinInfo =>
                    {
                        if (isScriptedSkin(skinInfo) && getScriptPath(skinInfo) == scriptPath)
                            CurrentSkin.Value = getOrLoadScriptedSkin(skinInfo);
                    });

                    SourceChanged?.Invoke();
                });
            }
            else
            {
                Logger.Log($"脚本重载失败: {Path.GetFileName(scriptPath)}", LoggingTarget.Runtime, LogLevel.Error);
            }
        }
    }
}
