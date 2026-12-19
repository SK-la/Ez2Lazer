// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Development;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input;
using osu.Framework.Input.Handlers;
using osu.Framework.Input.Handlers.Joystick;
using osu.Framework.Input.Handlers.Midi;
using osu.Framework.Input.Handlers.Mouse;
using osu.Framework.Input.Handlers.Pen;
using osu.Framework.Input.Handlers.Tablet;
using osu.Framework.Input.Handlers.Touch;
using osu.Framework.IO.Stores;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Timing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Background.Pixiv;
using osu.Game.EzOsuGame.Camera;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.ExternalRulesets;
using osu.Game.EzOsuGame.Fonts;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Mods;
using osu.Game.EzOsuGame.Online;
using osu.Game.EzOsuGame.Playback;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.PPP;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SkillTag.KeyPattern;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.Startup;
using osu.Game.EzOsuGame.WarmUp;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.IO;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.Chat;
using osu.Game.Online.Leaderboards;
using osu.Game.Online.Metadata;
using osu.Game.Online.Multiplayer;
using osu.Game.Online.RankedPlay;
using osu.Game.Online.Spectator;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.Settings.Sections;
using osu.Game.Overlays.Settings.Sections.Input;
using osu.Game.Resources;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Utils;
using Logger = osu.Framework.Logging.Logger;
using RuntimeInfo = osu.Framework.RuntimeInfo;

namespace osu.Game
{
    /// <summary>
    /// The most basic <see cref="Game"/> that can be used to host osu! components and systems.
    /// Unlike <see cref="OsuGame"/>, this class will not load any kind of UI, allowing it to be used
    /// for provide dependencies to test cases without interfering with them.
    /// </summary>
    [Cached(typeof(OsuGameBase))]
    public partial class OsuGameBase : Framework.Game, ICanAcceptFiles, IBeatSyncProvider
    {
#if DEBUG
        public const string GAME_NAME = "Ez2Lazer (development)";
#else
        public const string GAME_NAME = "Ez2Lazer";
#endif

        public const string OSU_PROTOCOL = "osu://";

        /// <summary>
        /// The filename of the main client database.
        /// </summary>
        public const string CLIENT_DATABASE_FILENAME = @"client.realm";

        public const int SAMPLE_CONCURRENCY = 6;

        public const double SFX_STEREO_STRENGTH = 0.6;

        /// <summary>
        /// Length of debounce (in milliseconds) for commonly occuring sample playbacks that could stack.
        /// </summary>
        public const int SAMPLE_DEBOUNCE_TIME = 20;

        /// <summary>
        /// The maximum volume at which audio tracks should play back at. This can be set lower than 1 to create some head-room for sound effects.
        /// </summary>
        private const double global_track_volume_adjust = 0.8;

        public virtual bool UseDevelopmentServer => DebugUtils.IsDebugBuild;

        public virtual EndpointConfiguration CreateEndpoints()
        {
            // if (UseDevelopmentServer && GlobalConfigStore.UseDevelopmentEndpointsForTests)
            //     return new DevelopmentEndpointConfiguration();

            // 如果Ez2ConfigManager已初始化，根据服务器预设选择对应的配置
            if (Ez2ConfigManager != null)
            {
                var serverPreset = Ez2ConfigManager.Get<ServerPreset>(Ez2Setting.ServerPreset);
                Logger.Log($"[EzServer] Using server preset: {serverPreset}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);

                return serverPreset switch
                {
                    ServerPreset.g0v0 => new GuServerEndpointConfiguration(),
                    ServerPreset.Manual => new ManualServerEndpointConfiguration(Ez2ConfigManager),
                    _ => new ProductionEndpointConfiguration()
                };
            }

            Logger.Log("[EzServer] Switch server failed: Ez2ConfigManager not initialized. Falling back to default configuration.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);

            // 否则使用默认配置
            return new GuServerEndpointConfiguration();
            // return UseDevelopmentServer ? new DevelopmentEndpointConfiguration() : new ProductionEndpointConfiguration();
        }

        protected override OnlineStore CreateOnlineStore() => new TrustedDomainOnlineStore();

        public virtual Version AssemblyVersion => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version();

        /// <summary>
        /// MD5 representation of the game executable.
        /// </summary>
        public string VersionHash { get; private set; }

        public bool IsDeployedBuild => AssemblyVersion.Major > 0;

        /// <summary>
        /// When true, errors logged by the game may be submitted to Sentry.
        /// </summary>
        public virtual bool SubmitErrorsToSentry => false;

        public virtual string Version
        {
            get
            {
                if (!IsDeployedBuild)
                    return @"local " + (DebugUtils.IsDebugBuild ? @"debug" : @"release");

                string informationalVersion = Assembly.GetEntryAssembly()?
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                    .InformationalVersion;

                // Example: [assembly: AssemblyInformationalVersion("2025.613.0-tachyon+d934e574b2539e8787956c3c9ecce9dadebb10ee")]
                if (!string.IsNullOrEmpty(informationalVersion))
                    return informationalVersion.Split('+').First();

                Version version = AssemblyVersion;
                return $@"{version.Major}.{version.Minor}.{version.Build}-ez2lazer";
            }
        }

        /// <summary>
        /// The <see cref="Edges"/> that the game should be drawn over at a top level.
        /// Defaults to <see cref="Edges.None"/>.
        /// </summary>
        protected virtual Edges SafeAreaOverrideEdges => Edges.None;

        protected OsuConfigManager LocalConfig { get; private set; }

        protected SessionStatics SessionStatics { get; private set; }

        protected OsuColour Colours { get; private set; }

        protected BeatmapManager BeatmapManager { get; private set; }

        protected BeatmapModelDownloader BeatmapDownloader { get; private set; }

        protected ScoreManager ScoreManager { get; private set; }

        protected ScoreModelDownloader ScoreDownloader { get; private set; }

        protected SkinManager SkinManager { get; private set; }

        protected RealmRulesetStore RulesetStore { get; private set; }

        protected RealmKeyBindingStore KeyBindingStore { get; private set; }

        protected GlobalCursorDisplay GlobalCursorDisplay { get; private set; }

        protected MusicController MusicController { get; private set; }

        /// <summary>
        /// Functional-layer transport shared by playback UIs. Lives here with <see cref="MusicController"/> so all
        /// hosts provide it; the base resolves no gameplay target because only <see cref="OsuGame"/> has a screen stack.
        /// </summary>
        protected EzPlaybackController EzPlayback { get; private set; }

        /// <summary>
        /// The screen the playback transport should follow for a gameplay target, or <c>null</c> when the host has
        /// no screen stack (e.g. the test browser). Overridden by <see cref="OsuGame"/>.
        /// </summary>
        protected virtual IScreen CurrentScreen => null;

        protected IAPIProvider API { get; set; }

        protected Storage Storage { get; set; }

        protected Ez2ConfigManager Ez2ConfigManager { get; private set; }

        internal IRenderer FontRenderer => Host.Renderer;

        private EzCameraHost ezCameraHost;

        /// <summary>
        /// Desktop overrides this so the Windows capture assembly can be loaded after the camera HUD switch is turned on.
        /// The assembly is not loaded until that switch is on.
        /// </summary>
        protected virtual bool EnableWindowsCameraBackend => false;

        protected EzSkinInfo EzSkinInfo { get; private set; }

        protected EzResourceStore EzResourceStore { get; private set; }

        protected EzGameplayWarmUpService EzGameplayWarmUp { get; private set; }

        protected IEzReplaySession ReplaySession { get; private set; }

        private Bindable<FrameSync> ezUpdateFrameLimiter = null!;
        private Bindable<FrameSync> ezDrawFrameLimiter = null!;
        private Bindable<double> ezBaseFrameLimiter = null!;
        private Bindable<ExecutionMode> ezExecutionMode = null!;
        private bool ezFrameLimiterDisplayModeBound;

        private Bindable<bool> ezAnalysisSqliteEnabled = null!;

        /// <summary>
        /// The language in which the game is currently displayed in.
        /// </summary>
        public Bindable<Language> CurrentLanguage { get; } = new Bindable<Language>();

        protected Bindable<WorkingBeatmap> Beatmap { get; private set; } // cached via load() method

        /// <summary>
        /// The current ruleset selection for the local user.
        /// </summary>
        [Cached]
        [Cached(typeof(IBindable<RulesetInfo>))]
        protected internal readonly Bindable<RulesetInfo> Ruleset = new Bindable<RulesetInfo>();

        /// <summary>
        /// The current mod selection for the local user.
        /// </summary>
        /// <remarks>
        /// If a mod select overlay is present, mod instances set to this value are not guaranteed to remain as the provided instance and will be overwritten by a copy.
        /// In such a case, changes to settings of a mod will *not* propagate after a mod is added to this collection.
        /// As such, all settings should be finalised before adding a mod to this collection.
        /// </remarks>
        [Cached]
        [Cached(typeof(IBindable<IReadOnlyList<Mod>>))]
        protected readonly Bindable<IReadOnlyList<Mod>> SelectedMods = new Bindable<IReadOnlyList<Mod>>(Array.Empty<Mod>());

        /// <summary>
        /// Mods available for the current <see cref="Ruleset"/>.
        /// </summary>
        public readonly Bindable<Dictionary<ModType, IReadOnlyList<Mod>>> AvailableMods = new Bindable<Dictionary<ModType, IReadOnlyList<Mod>>>(new Dictionary<ModType, IReadOnlyList<Mod>>());

        private BeatmapDifficultyCache difficultyCache;
        private EzAnalysisPersistentStore ezAnalysisPersistentStore;
        private CourseDatabase courseDatabase;
        private EzAnalysisCache ezAnalysisCache;
        private EzChartSkillStore chartSkillStore;

        private LocalCachedBeatmapMetadataSource localMetadataCache;
        private IBeatmapUpdater beatmapUpdater;
        private OnlineAssetCachingStore onlineAssetStore;

        private UserLookupCache userCache;
        private BeatmapLookupCache beatmapCache;
        protected LeaderboardManager LeaderboardManager { get; private set; }

        private RulesetConfigCache rulesetConfigCache;

        private RankedPlayDivisionStore rankedPlayDivisionStore;

        private SessionAverageHitErrorTracker hitErrorTracker;

        protected SpectatorClient SpectatorClient { get; private set; }

        protected MultiplayerClient MultiplayerClient { get; private set; }

        private MetadataClient metadataClient;

        private RealmAccess realm;

        protected SafeAreaContainer SafeAreaContainer { get; private set; }

        /// <summary>
        /// For now, this is used as a source specifically for beat synced components.
        /// Going forward, it could potentially be used as the single source-of-truth for beatmap timing.
        /// </summary>
        private readonly FramedBeatmapClock beatmapClock = new FramedBeatmapClock(applyOffsets: true, requireDecoupling: false);

        protected override Container<Drawable> Content => content;

        private Container content;

        private DependencyContainer dependencies;

        private readonly BindableNumber<double> globalTrackVolumeAdjust = new BindableNumber<double>(global_track_volume_adjust);

        private Bindable<string> frameworkLocale = null!;

        private IBindable<LocalisationParameters> localisationParameters = null!;

        /// <summary>
        /// Number of unhandled exceptions to allow before aborting execution.
        /// </summary>
        /// <remarks>
        /// When an unhandled exception is encountered, an internal count will be decremented.
        /// If the count hits zero, the game will crash.
        /// Each second, the count is incremented until reaching the value specified.
        /// </remarks>
        protected virtual int UnhandledExceptionsBeforeCrash => DebugUtils.IsDebugBuild ? 0 : 1;

        public OsuGameBase()
        {
            Name = GAME_NAME;

            allowableExceptions = UnhandledExceptionsBeforeCrash;
        }

        [BackgroundDependencyLoader]
        private void load(ReadableKeyCombinationProvider keyCombinationProvider, FrameworkConfigManager frameworkConfig)
        {
            try
            {
                using (var str = File.OpenRead(typeof(OsuGameBase).Assembly.Location))
                    VersionHash = str.ComputeMD5Hash();
            }
            catch
            {
                // special case for android builds, which can't read DLLs from a packed apk.
                // should eventually be handled in a better way.
                VersionHash = $"{Version}-{RuntimeInfo.OS}".ComputeMD5Hash();
            }

            Resources.AddStore(new DllResourceStore(OsuResources.ResourceAssembly));

            // 初始化并注册EzSkinSettingsManager
            Ez2ConfigManager = new Ez2ConfigManager(Storage);
            GlobalConfigStore.Config = LocalConfig;
            GlobalConfigStore.EzConfig = Ez2ConfigManager;
            dependencies.Cache(Ez2ConfigManager);

            // 记录实际生效的 GC 形态。选择项的启动引导在 osu.Desktop 侧，之后仅靠本行即可确认是否已应用。
            EzStartupTrace.Log($"GC server={GCSettings.IsServerGC} latency={GCSettings.LatencyMode}");
            dependencies.Cache(new PixivBackgroundCoordinator(Storage, Ez2ConfigManager));
            // dependencies.Cache(new EzLogoBackdropSampler());

            Func<IEzCameraBackend> cameraFactory = null;

            if (EnableWindowsCameraBackend && OperatingSystem.IsWindows())
                cameraFactory = EzCameraBackendLoader.Create;

            ezCameraHost = new EzCameraHost(Ez2ConfigManager.GetBindable<bool>(Ez2Setting.EzHudCameraEnabled), cameraFactory);
            dependencies.Cache(ezCameraHost);

            bindFrameLimiter(Ez2ConfigManager, frameworkConfig);
            EzSkinInfo = new EzSkinInfo(Ez2ConfigManager);
            dependencies.CacheAs<IEzSkinInfo>(EzSkinInfo);
            dependencies.CacheAs(EzResourceStore = new EzResourceStore(Ez2ConfigManager, Host.Renderer, Audio, Storage, realm));
            dependencies.CacheAs<IStorageResourceProvider>(EzResourceStore);
            dependencies.Cache(new EzLocalTextureFactory(Ez2ConfigManager, EzResourceStore));
            var layoutThemeHost = new EzLayoutThemeHost(Storage, Ez2ConfigManager);
            dependencies.Cache(layoutThemeHost);
            dependencies.CacheAs<EzConfigLayoutStore>(layoutThemeHost.Store);
            dependencies.Cache(new EzConfigStore(Storage));
            dependencies.Cache(EzGameplayWarmUp = new EzGameplayWarmUpService());

            dependencies.Cache(realm = new RealmAccess(Storage, CLIENT_DATABASE_FILENAME, Host.UpdateThread));
            EzLegacySkinFolders.BindRoot(Storage);

            dependencies.CacheAs<RulesetStore>(RulesetStore = new EzRealmRulesetStore(realm, Storage));
            dependencies.CacheAs<IRulesetStore>(RulesetStore);
            dependencies.CacheAs<IEzExternalRulesetCatalog>((EzRealmRulesetStore)RulesetStore);

            Decoder.RegisterDependencies(RulesetStore);

            dependencies.CacheAs(Storage);

            var largeStore = new LargeTextureStore(Host.Renderer, Host.CreateTextureLoaderStore(new NamespacedResourceStore<byte[]>(Resources, @"Textures")));
            largeStore.AddTextureSource(Host.CreateTextureLoaderStore(CreateOnlineStore()));
            dependencies.Cache(largeStore);

            dependencies.Cache(onlineAssetStore = new OnlineAssetCachingStore(Host, realm));

            dependencies.CacheAs(LocalConfig);
            dependencies.CacheAs<IGameplaySettings>(LocalConfig);

            // The catalog scan opens every installed font; reuse the persisted name map when possible.
            EzSystemFontCatalog.AttachCache(Storage);
            InitialiseFonts();
            EzFontBootstrap.ApplySettings(this, Ez2ConfigManager);

            addFilesWarning();

            Audio.Samples.PlaybackConcurrency = SAMPLE_CONCURRENCY;

            // Process-level ASIO configuration, applied once as the audio manager becomes available.
            // Previously this ran from the settings panel's background load, which pulled audio init into
            // the settings preload window and depended on that panel ever being constructed.
            Audio.ApplyEzAsioDefaults();

            dependencies.Cache(SkinManager = new SkinManager(Storage, realm, Host, Resources, Audio, Scheduler, Ez2ConfigManager));
            dependencies.CacheAs<ISkinSource>(SkinManager);

            EndpointConfiguration endpoints = CreateEndpoints();

            MessageFormatter.WebsiteRootUrl = endpoints.WebsiteUrl;

            // Initialise localisation
            frameworkLocale = frameworkConfig.GetBindable<string>(FrameworkSetting.Locale);
            frameworkLocale.BindValueChanged(_ => updateLanguage());

            localisationParameters = Localisation.CurrentParameters.GetBoundCopy();
            localisationParameters.BindValueChanged(_ => updateLanguage(), true);

            CurrentLanguage.BindValueChanged(val => frameworkLocale.Value = val.NewValue.ToCultureCode());

            dependencies.CacheAs(API ??= new APIAccess(this, LocalConfig, endpoints, VersionHash));

            var defaultBeatmap = new DummyWorkingBeatmap(Audio, Textures);

            dependencies.Cache(difficultyCache = new BeatmapDifficultyCache());

            // ordering is important here to ensure foreign keys rules are not broken in ModelStore.Cleanup()
            dependencies.Cache(ScoreManager = new ScoreManager(RulesetStore, () => BeatmapManager, Storage, realm, API, LocalConfig));

            dependencies.Cache(BeatmapManager = new BeatmapManager(Storage, realm, API, Audio, Resources, Host, defaultBeatmap, difficultyCache, performOnlineLookups: true));
            dependencies.CacheAs<IWorkingBeatmapCache>(BeatmapManager);

            ezAnalysisSqliteEnabled = Ez2ConfigManager.GetBindable<bool>(Ez2Setting.EzAnalysisSqliteEnabled);
            ezAnalysisSqliteEnabled.BindValueChanged(v => EzAnalysisPersistentStore.Enabled = v.NewValue, true);
            // EzAnalysisPersistentStore.Enabled = ezAnalysisSqliteEnabled.Value;

            ezAnalysisPersistentStore = new EzAnalysisPersistentStore(Storage);
            var ezAnalysisDatabase = new EzAnalysisDatabase(ezAnalysisPersistentStore, BeatmapManager, RulesetStore, Ez2ConfigManager, realm);
            dependencies.Cache(ezAnalysisPersistentStore);
            dependencies.Cache(ezAnalysisDatabase);

            // One live layer for every read path: the analysis component schedules, this holds the values.
            var liveMetrics = new EzAnalysisLiveCache();
            dependencies.Cache(liveMetrics);
            dependencies.Cache(ezAnalysisCache = new EzAnalysisCache(liveMetrics));
            ReplaySession = new EzReplaySessionRouter(RulesetStore.AvailableRulesets, BeatmapManager);
            dependencies.CacheAs<IEzReplaySession>(ReplaySession);

            var localProfileDatabase = new EzLocalProfileDatabase(Storage);
            var localProfileStore = new EzLocalProfileStore(localProfileDatabase);
            var danCourseRelationStore = new DanCourseRelationStore(localProfileDatabase);
            dependencies.Cache(localProfileDatabase);
            dependencies.Cache(localProfileStore);
            dependencies.Cache(danCourseRelationStore);

            courseDatabase = new CourseDatabase(Storage);
            var courseSqliteStore = new CourseSqliteStore(courseDatabase);
            var courseScoreIndex = new CourseScoreIndex(danCourseRelationStore);
            foreach (var definition in new CourseStore(Storage, courseDatabase, null, danCourseRelationStore, realm).LoadAllDefinitions())
                courseScoreIndex.SetCourseName(definition.CourseId, definition.Name);
            courseScoreIndex.Reload(track => track.ScoreId.HasValue
                                                && realm.Run(r =>
                                                {
                                                    var score = r.Find<ScoreInfo>(track.ScoreId.Value);
                                                    return score != null
                                                           && string.Equals(score.Hash, track.ScoreHash, StringComparison.Ordinal)
                                                           && score.DanMode
                                                           && string.Equals(score.BeatmapInfo?.MD5Hash, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase);
                                                }));
            dependencies.Cache(courseDatabase);
            dependencies.Cache(courseSqliteStore);
            dependencies.Cache(courseScoreIndex);
            chartSkillStore = new EzChartSkillStore(realm);
            var playerSkillStore = new EzPlayerSkillStore(localProfileDatabase);
            EzPlayerSkillStore.Configure(playerSkillStore);
            var pppEngine = new EzPPPEngine();

            var msdUnit = new EzMinaUnit(BeatmapManager, chartSkillStore);
            var pppUnit = new EzPPPUnit(BeatmapManager, chartSkillStore, pppEngine);
            var danUnit = new EzDanUnit(ezAnalysisCache, chartSkillStore);
            var ssrUnit = new EzSSRUnit(BeatmapManager, chartSkillStore);
            var keyPatternUnit = new EzKeyPatternUnit(BeatmapManager, chartSkillStore);
            var csiUnit = new EzCSIUnit(BeatmapManager, chartSkillStore, liveMetrics);

            var playerPPPAggregator = new EzPlayerPPPAggregator(BeatmapManager, playerSkillStore, pppEngine);

            var playerRatingAggregator = new EzMinaPlayerSkillAggregator(BeatmapManager, playerSkillStore, chartSkillStore, localProfileStore);
            var playerDanAggregator = new EzPlayerDanAggregator(BeatmapManager, danUnit, playerSkillStore, chartSkillStore, localProfileStore);
            var skillProvider = new EzSkillProvider(chartSkillStore, playerSkillStore, danUnit, localProfileStore, BeatmapManager, liveMetrics);

            // Only the types something actually resolves through DI are cached. Aggregators are constructed here and
            // passed as arguments; the units are cached because the background backfill resolves them.
            dependencies.Cache(chartSkillStore);
            dependencies.Cache(playerSkillStore);
            dependencies.Cache(skillProvider);
            dependencies.Cache(msdUnit);
            dependencies.Cache(pppUnit);
            dependencies.Cache(ssrUnit);
            dependencies.Cache(keyPatternUnit);
            dependencies.Cache(csiUnit);
            dependencies.Cache(danUnit);

            dependencies.Cache(new EzLocalProfileService(Storage, realm, ezAnalysisPersistentStore, BeatmapManager, playerRatingAggregator, playerDanAggregator, localProfileStore,
                skillProvider, playerPPPAggregator, ezAnalysisCache));
            dependencies.Cache(new EzLocalProfileOnlinePullService(API, ScoreManager, BeatmapManager, realm, Storage));
            dependencies.Cache(new EzAnalysisPlayerSelection());

            if (Ez2ConfigManager.Get<bool>(Ez2Setting.EzScoreRaceServiceEnabled))
            {
                // TODO：Score Race Service
            }

            dependencies.Cache(BeatmapDownloader = new BeatmapModelDownloader(BeatmapManager, API));
            dependencies.Cache(ScoreDownloader = new ScoreModelDownloader(ScoreManager, API));

            // Add after all the above cache operations as it depends on them.
            base.Content.Add(difficultyCache);
            base.Content.Add(ezAnalysisCache);

            // TODO: OsuGame or OsuGameBase?
            dependencies.CacheAs(localMetadataCache = new LocalCachedBeatmapMetadataSource(Storage));
            dependencies.CacheAs(beatmapUpdater = CreateBeatmapUpdater());
            dependencies.CacheAs(SpectatorClient = new OnlineSpectatorClient(endpoints));
            dependencies.CacheAs(MultiplayerClient = new OnlineMultiplayerClient(endpoints));
            dependencies.CacheAs(metadataClient = new OnlineMetadataClient(endpoints));

            base.Content.Add(new BeatmapOnlineChangeIngest(beatmapUpdater, realm, metadataClient));

            BeatmapManager.ProcessBeatmap = (beatmapSet, scope) =>
            {
                beatmapUpdater.ProcessForRuntimeUpdate(beatmapSet, scope);
                beatmapUpdater.QueueRealtimeAnalysisBackfill(beatmapSet.ToLive(realm));
            };

            dependencies.Cache(userCache = new UserLookupCache());
            base.Content.Add(userCache);

            dependencies.Cache(beatmapCache = new BeatmapLookupCache());
            base.Content.Add(beatmapCache);

            dependencies.CacheAs<IRulesetConfigCache>(rulesetConfigCache = new RulesetConfigCache(realm, RulesetStore));

            dependencies.CacheAs<IRankedPlayDivisionStore>(rankedPlayDivisionStore = new RankedPlayDivisionStore());

            var powerStatus = CreateBatteryInfo();
            if (powerStatus != null)
                dependencies.CacheAs(powerStatus);

            dependencies.Cache(SessionStatics = new SessionStatics());
            dependencies.Cache(hitErrorTracker = new SessionAverageHitErrorTracker());
            dependencies.Cache(Colours = new OsuColour());

            RegisterImportHandler(BeatmapManager);
            RegisterImportHandler(ScoreManager);
            RegisterImportHandler(SkinManager);

            // drop track volume game-wide to leave some head-room for UI effects / samples.
            // this means that for the time being, gameplay sample playback is louder relative to the audio track, compared to stable.
            // we may want to revisit this if users notice or complain about the difference (consider this a bit of a trial).
            Audio.Tracks.AddAdjustment(AdjustableProperty.Volume, globalTrackVolumeAdjust);

            Beatmap = new NonNullableBindable<WorkingBeatmap>(defaultBeatmap);

            dependencies.CacheAs<IBindable<WorkingBeatmap>>(Beatmap);
            dependencies.CacheAs(Beatmap);

            dependencies.Cache(LeaderboardManager = new LeaderboardManager());
            base.Content.Add(LeaderboardManager);

            // add api components to hierarchy.
            if (API is APIAccess apiAccess)
                base.Content.Add(apiAccess);

            base.Content.Add(SpectatorClient);
            base.Content.Add(MultiplayerClient);
            base.Content.Add(metadataClient);

            base.Content.Add(rulesetConfigCache);

            base.Content.Add(rankedPlayDivisionStore);

            PreviewTrackManager previewTrackManager;
            dependencies.Cache(previewTrackManager = new PreviewTrackManager(BeatmapManager.BeatmapTrackStore));
            base.Content.Add(previewTrackManager);

            base.Content.Add(MusicController = new MusicController());
            dependencies.CacheAs(MusicController);

            // Functional-layer transport for playback UIs (editor progress bar, visualizer ring). Registered here
            // alongside MusicController so every host — the game and test runners alike — can resolve it.
            base.Content.Add(EzPlayback = new EzPlaybackController(() => CurrentScreen));
            dependencies.CacheAs(EzPlayback);

            MusicController.TrackChanged += onTrackChanged;
            base.Content.Add(beatmapClock);

            GlobalActionContainer globalBindings;

            OsuMenuSamples menuSamples;
            dependencies.Cache(menuSamples = new OsuMenuSamples());
            base.Content.Add(menuSamples);

            base.Content.Add(SafeAreaContainer = new SafeAreaContainer
            {
                SafeAreaOverrideEdges = SafeAreaOverrideEdges,
                RelativeSizeAxes = Axes.Both,
                Child = CreateScalingContainer().WithChild(globalBindings = new GlobalActionContainer(this)
                {
                    Children = new Drawable[]
                    {
                        (GlobalCursorDisplay = new GlobalCursorDisplay
                        {
                            RelativeSizeAxes = Axes.Both
                        }).WithChild(content = new OsuTooltipContainer(GlobalCursorDisplay.MenuCursor)
                        {
                            RelativeSizeAxes = Axes.Both
                        }),
                    }
                })
            });

            base.Content.Add(new TouchInputInterceptor());
            base.Content.Add(hitErrorTracker);

            var scratchAxisTracker = new ScratchAxisDeviceTracker();
            dependencies.Cache(scratchAxisTracker);
            base.Content.Add(scratchAxisTracker);

            KeyBindingStore = new RealmKeyBindingStore(realm, keyCombinationProvider);
            KeyBindingStore.Register(globalBindings, RulesetStore.AvailableRulesets);
            dependencies.Cache(KeyBindingStore);

            dependencies.Cache(globalBindings);

            Ruleset.BindValueChanged(onRulesetChanged);
            Beatmap.BindValueChanged(onBeatmapChanged);

            // make config aware of how to lookup skins for on-screen display purposes.
            // if this becomes a more common thing, tracked settings should be reconsidered to allow local DI.
            LocalConfig.LookupSkinName = id => SkinManager.Query(s => s.ID == id)?.ToString() ?? "Unknown";
            LocalConfig.LookupKeyBindings = l => KeyBindingStore.GetBindingsStringFor(l);
        }

        private void updateLanguage() => CurrentLanguage.Value = LanguageExtensions.GetLanguageFor(frameworkLocale.Value, localisationParameters.Value);

        private void addFilesWarning()
        {
            const string filename = "IMPORTANT READ ME.txt";

            if (!Storage.Exists(filename))
            {
                using (var stream = Storage.CreateFileSafely(filename))
                using (var textWriter = new StreamWriter(stream))
                {
                    textWriter.WriteLine(@"This folder contains all your user files and configuration.");
                    textWriter.WriteLine(@"Please DO NOT make manual changes to this folder.");
                    textWriter.WriteLine();
                    textWriter.WriteLine(@"- If you want to back up your game files, please back up THE ENTIRETY OF THIS DIRECTORY.");
                    textWriter.WriteLine(@"- If you want to delete all of your game files, please delete THE ENTIRETY OF THIS DIRECTORY.");
                    textWriter.WriteLine();
                    textWriter.WriteLine(@"To be very clear, the ""files/"" directory inside this directory stores all the raw pieces of your beatmaps, skins, and replays.");
                    textWriter.WriteLine(@"Importantly, it is NOT the only directory you need a backup of to avoid losing data. If you copy only the ""files/"" directory, YOU WILL LOSE DATA.");
                    textWriter.WriteLine();
                    textWriter.WriteLine(@"For more information on how these files are organised,");
                    textWriter.WriteLine(@"see https://github.com/ppy/osu/wiki/User-file-storage");
                }
            }
        }

        private void onTrackChanged(WorkingBeatmap beatmap, TrackChangeDirection direction) => beatmapClock.ChangeSource(beatmap.Track);

        protected virtual void InitialiseFonts()
        {
            EzFontBootstrap.Initialise(this, Ez2ConfigManager);
        }

        /// <summary>Whether an outline/bitmap font asset exists under <see cref="Resources"/> (probes common extensions).</summary>
        internal bool ResourcesContainFont(string assetName)
        {
            using var stream = TryOpenResourceFontStream(assetName);
            return stream != null;
        }

        /// <summary>Opens a packaged font stream from <see cref="Resources"/> if present.</summary>
        internal Stream TryOpenResourceFontStream(string assetName)
            => EzBundledFontMaterializer.OpenResourceFontStream(Resources, assetName);

        internal string MaterializeBundledFontToCache(string assetName)
            => EzBundledFontMaterializer.MaterializeToCache(Storage, Resources, assetName);

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var localeMappings = Enum.GetValues<Language>().Select(language =>
            {
#if DEBUG
                if (language == Language.debug)
                    return new LocaleMapping("debug", new DebugLocalisationStore());
#endif

                string cultureCode = language.ToCultureCode();

                try
                {
                    return new LocaleMapping(new ResourceManagerLocalisationStore(cultureCode));
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Could not load localisations for language \"{cultureCode}\"");
                    return null;
                }
            }).Where(m => m != null);

            Localisation.AddLocaleMappings(localeMappings);

            // 启动脚本皮肤文件监控
            var skinManager = Dependencies.Get<SkinManager>();
            skinManager.StartScriptWatching();

            ensureFrameLimiterDisplayModeBinding();
            scheduleFrameLimiterApply();

            // Nullable mod Seed writes must reach SettingsNumberBox on the update thread only.
            EzModSeed.BindUpdateScheduler(Host.UpdateThread.Scheduler);
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent) => dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

        public override void SetHost(GameHost host)
        {
            base.SetHost(host);

            // may be non-null for certain tests
            Storage ??= host.Storage;

            LocalConfig ??= UseDevelopmentServer
                ? new DevelopmentOsuConfigManager(Storage)
                : new OsuConfigManager(Storage);

            host.ExternalFrameRateLimitControl = true;
            host.ExceptionThrown += onExceptionThrown;
        }

        private void bindFrameLimiter(Ez2ConfigManager ezConfig, FrameworkConfigManager frameworkConfig)
        {
            ezUpdateFrameLimiter = ezConfig.GetBindable<FrameSync>(Ez2Setting.UpdateFrameLimiter);
            ezDrawFrameLimiter = frameworkConfig.GetBindable<FrameSync>(FrameworkSetting.FrameSync);
            ezBaseFrameLimiter = ezConfig.GetBindable<double>(Ez2Setting.FrameLimiterBase);
            ezExecutionMode = frameworkConfig.GetBindable<ExecutionMode>(FrameworkSetting.ExecutionMode);

            ezUpdateFrameLimiter.BindValueChanged(_ => scheduleFrameLimiterApply(), true);
            ezDrawFrameLimiter.BindValueChanged(_ => scheduleFrameLimiterApply(), true);
            ezBaseFrameLimiter.BindValueChanged(_ => scheduleFrameLimiterApply(), true);
            ezExecutionMode.BindValueChanged(_ => scheduleFrameLimiterApply(), true);

            ensureFrameLimiterDisplayModeBinding();
        }

        private void ensureFrameLimiterDisplayModeBinding()
        {
            if (ezFrameLimiterDisplayModeBound || Host.Window == null)
                return;

            Host.Window.CurrentDisplayMode.BindValueChanged(_ => scheduleFrameLimiterApply());
            ezFrameLimiterDisplayModeBound = true;
        }

        private void scheduleFrameLimiterApply()
        {
            // Defer to the update thread so we apply after GameHost.updateFrameSyncMode() during startup.
            Host?.UpdateThread.Scheduler.Add(applyFrameLimiter);
        }

        private void applyFrameLimiter()
        {
            if (Host == null)
                return;

            EzFrameLimiter.Apply(Host, ezUpdateFrameLimiter.Value, ezDrawFrameLimiter.Value, ezBaseFrameLimiter);
        }

        #region Exit handling

        /// <summary>
        /// Whether a confirmed in-process restart was requested for this game instance.
        /// </summary>
        public bool SoftRestartConfirmed { get; private set; }

        /// <summary>
        /// Whether an in-process restart is currently waiting for the normal exit confirmation flow.
        /// </summary>
        public bool SoftRestartPending { get; private set; }

        /// <summary>
        /// Starts the normal exit flow with the intent to restart the game in-process.
        /// </summary>
        public void RequestSoftRestart()
        {
            if (SoftRestartPending || SoftRestartConfirmed)
                return;

            SoftRestartPending = true;
            AttemptExit();
        }

        /// <summary>
        /// Confirms the pending in-process restart.
        /// </summary>
        public void ConfirmSoftRestart()
        {
            if (!SoftRestartPending)
                return;

            SoftRestartPending = false;
            SoftRestartConfirmed = true;
        }

        /// <summary>
        /// Cancels a pending in-process restart.
        /// </summary>
        public void CancelSoftRestart()
        {
            SoftRestartPending = false;
        }

        /// <summary>
        /// Use to programatically exit the game as if the user was triggering via alt-f4.
        /// By default, will keep persisting until an exit occurs (exit may be blocked multiple times).
        /// May be interrupted (see <see cref="OsuGame"/>'s override).
        /// </summary>
        public virtual void AttemptExit()
        {
            if (!OnExiting())
                Exit();
            else
                Scheduler.AddDelayed(AttemptExit, 2000);
        }

        /// <summary>
        /// An action that restarts the application after it has exited.
        /// </summary>
        [CanBeNull]
        public Action RestartOnExitAction { private get; set; }

        /// <summary>
        /// Signals that the application should not be restarted after it is exited.
        /// </summary>
        public void CancelRestartOnExit()
        {
            RestartOnExitAction = null;
        }

        /// <summary>
        /// If supported by the platform, the game will automatically restart after the next exit.
        /// </summary>
        /// <returns>Whether a restart operation was queued.</returns>
        public virtual bool RestartAppWhenExited() => false;

        #endregion

        /// <summary>
        /// Perform migration of user data to a specified path.
        /// </summary>
        /// <param name="path">The path to migrate to.</param>
        /// <returns>Whether migration succeeded to completion. If <c>false</c>, some files were left behind.</returns>
        /// <exception cref="TimeoutException"></exception>
        public bool MigrateUserData(string path)
        {
            Logger.Log($@"Migrating Ez2Lazer data from ""{Storage.GetFullPath(string.Empty)}"" to ""{path}""...");

            IDisposable realmBlocker = null;

            try
            {
                ManualResetEventSlim readyToRun = new ManualResetEventSlim();

                bool success = false;

                Scheduler.Add(() =>
                {
                    try
                    {
                        realmBlocker = realm.BlockAllOperations("migration");
                        success = true;
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"Attempting to block all operations failed: {ex}", LoggingTarget.Database);
                    }

                    readyToRun.Set();
                }, false);

                if (!readyToRun.Wait(30000) || !success)
                    throw new TimeoutException("Attempting to block for migration took too long.");

                bool? cleanupSucceeded = (Storage as OsuStorage)?.Migrate(Host.GetStorage(path));

                Logger.Log(@"Migration complete!");
                return cleanupSucceeded != false;
            }
            finally
            {
                realmBlocker?.Dispose();
            }
        }

        protected virtual IBeatmapUpdater CreateBeatmapUpdater() => new BeatmapUpdater(BeatmapManager, difficultyCache, ezAnalysisCache, chartSkillStore, API, localMetadataCache);

        protected override UserInputManager CreateUserInputManager() => new OsuUserInputManager();

        protected virtual BatteryInfo CreateBatteryInfo() => null;

        protected virtual Container CreateScalingContainer() => new DrawSizePreservingFillContainer();

        protected override Storage CreateStorage(GameHost host, Storage defaultStorage) => new OsuStorage(host, defaultStorage);

        /// <summary>
        /// Creates an input settings subsection for an <see cref="InputHandler"/>.
        /// </summary>
        /// <remarks>Should be overriden per-platform to provide settings for platform-specific handlers.</remarks>
        public virtual SettingsSubsection CreateSettingsSubsectionFor(InputHandler handler)
        {
            // One would think that this could be moved to the `OsuGameDesktop` class, but doing so means that
            // OsuGameTestScenes will not show any input options (as they are based on OsuGame not OsuGameDesktop).
            //
            // This in turn makes it hard for ruleset creators to adjust input settings while testing their ruleset
            // within the test browser interface.
            if (RuntimeInfo.IsDesktop)
            {
                switch (handler)
                {
                    case ITabletHandler th:
                        return new TabletSettings(th);
                }
            }

            switch (handler)
            {
                case MouseHandler mh:
                    return new MouseSettings(mh);

                case JoystickHandler jh:
                    return new JoystickSettings(jh);

                case TouchHandler th:
                    return new TouchSettings(th);

                case PenHandler ph:
                    return new PenSettings(ph);

                case MidiHandler:
                    return new InputSubsection(handler);

                // return null for handlers that shouldn't have settings.
                default:
                    return null;
            }
        }

        private void onBeatmapChanged(ValueChangedEvent<WorkingBeatmap> beatmap)
        {
            if (IsLoaded && !ThreadSafety.IsUpdateThread)
                throw new InvalidOperationException("Global beatmap bindable must be changed from update thread.");

            Logger.Log($"Game-wide working beatmap updated to {beatmap.NewValue}");
        }

        private void onRulesetChanged(ValueChangedEvent<RulesetInfo> r)
        {
            if (IsLoaded && !ThreadSafety.IsUpdateThread)
                throw new InvalidOperationException("Global ruleset bindable must be changed from update thread.");

            Ruleset instance = null;

            if (r.NewValue?.Available == true)
            {
                try
                {
                    instance = r.NewValue.CreateInstance();
                }
                catch (Exception e)
                {
                    Rulesets.RulesetStore.LogRulesetFailure(r.NewValue, e);
                }
            }

            if (instance == null)
            {
                // reject the change if the ruleset is not available.
                revertRulesetChange();
                return;
            }

            var dict = new Dictionary<ModType, IReadOnlyList<Mod>>();

            try
            {
                foreach (ModType type in Enum.GetValues<ModType>())
                {
                    dict[type] = instance.GetModsFor(type)
                                         // Rulesets should never return null mods, but let's be defensive just in case.
                                         // ReSharper disable once ConditionIsAlwaysTrueOrFalse
                                         .Where(mod => mod != null)
                                         .ToList();
                }
            }
            catch (Exception e)
            {
                Rulesets.RulesetStore.LogRulesetFailure(r.NewValue, e);
                revertRulesetChange();
                return;
            }

            AvailableMods.Value = dict;

            if (SelectedMods.Disabled)
                return;

            var convertedMods = SelectedMods.Value.Select(mod =>
            {
                var newMod = instance.CreateModFromAcronym(mod.Acronym);
                newMod?.CopyCommonSettingsFrom(mod);
                return newMod;
            }).Where(newMod => newMod != null).ToList();

            if (!ModUtils.CheckValidForGameplay(convertedMods, out var invalid))
                invalid.ForEach(newMod => convertedMods.Remove(newMod));

            SelectedMods.Value = convertedMods;

            void revertRulesetChange() => Ruleset.Value = r.OldValue?.Available == true ? r.OldValue : RulesetStore.AvailableRulesets.First();
        }

        private int allowableExceptions;

        /// <summary>
        /// Allows a maximum of one unhandled exception, per second of execution.
        /// </summary>
        /// <returns>Whether to ignore the exception and continue running.</returns>
        private bool onExceptionThrown(Exception ex)
        {
            if (Interlocked.Decrement(ref allowableExceptions) < 0)
            {
                Logger.Log("Too many unhandled exceptions, crashing out.");
                RulesetStore?.TryDisableCustomRulesetsCausing(ex);
                return false;
            }

            Logger.Log($"Unhandled exception has been allowed with {allowableExceptions} more allowable exceptions.");
            // restore the stock of allowable exceptions after a short delay.
            Task.Delay(1000).ContinueWith(_ => Interlocked.Increment(ref allowableExceptions));

            return true;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            EzResourceStore?.Dispose();
            ezAnalysisPersistentStore?.Dispose();
            courseDatabase?.Dispose();
            ezCameraHost?.Dispose();

            RulesetStore?.Dispose();
            LocalConfig?.Dispose();

            beatmapUpdater?.Dispose();

            onlineAssetStore?.Dispose();

            realm?.Dispose();

            if (Host != null)
                Host.ExceptionThrown -= onExceptionThrown;

            RestartOnExitAction?.Invoke();
        }

        ControlPointInfo IBeatSyncProvider.ControlPoints => Beatmap.Value.BeatmapLoaded ? Beatmap.Value.Beatmap.ControlPointInfo : null;
        IClock IBeatSyncProvider.Clock => beatmapClock;
        ChannelAmplitudes IHasAmplitudes.CurrentAmplitudes => Beatmap.Value.TrackLoaded ? Beatmap.Value.Track.CurrentAmplitudes : ChannelAmplitudes.Empty;
    }
}
