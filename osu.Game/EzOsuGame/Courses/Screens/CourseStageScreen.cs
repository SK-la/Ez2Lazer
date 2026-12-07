// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Screens.Rotation;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Footer;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Card;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Hand;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 统一卡片舞台：从左向右横向展示卡组谱面卡（重点适配 4 曲横排并兼容任意 N &gt;= 1），
    /// 展示当前余血与推进进度，支持单曲完成后置灰且自动推进下一首；
    /// 任意进行中退出均经 <see cref="CourseCoordinator.NotifyAborted"/> 重置会话与血量。
    /// </summary>
    [Cached]
    public partial class CourseStageScreen : ScreenWithBeatmapBackground, ICourseNavigation, IKeyBindingHandler<GlobalAction>, IPreviewTrackOwner
    {
        private readonly CourseDefinition definition;
        private readonly CourseStore courseStore;
        private readonly CourseScreenNavigationHooks hooks;
        private readonly CourseCoordinator coordinator;

        private readonly Bindable<IReadOnlyList<Mod>> stageMods = new Bindable<IReadOnlyList<Mod>>(Array.Empty<Mod>());

        private Dictionary<string, BeatmapInfo> resolvedByMd5 = new Dictionary<string, BeatmapInfo>(StringComparer.Ordinal);
        private List<CourseTrackEntry> missingTracks = new List<CourseTrackEntry>();
        private RulesetInfo? maniaRuleset;
        private float lastStageWidth;
        private bool isShowingClearedBanner;

        private CourseStageHandOfCards cardHand = null!;
        private Container handScaleContainer = null!;
        private UserModSelectOverlay modSelectOverlay = null!;
        private IDisposable? modOverlayRegistration;
        private Sample? cardAddSample;

        private OsuSpriteText progressText = null!;
        private OsuSpriteText healthValueText = null!;
        private Box healthFillBar = null!;
        private OsuSpriteText activeModsText = null!;
        private OsuSpriteText nextTrackText = null!;
        private Container bannerContainer = null!;
        private Box bannerBackground = null!;
        private OsuSpriteText bannerText = null!;
        private RoundedButton clearDisabledModsButton = null!;
        private RoundedButton modsButton = null!;
        private RoundedButton playButton = null!;

        [Cached]
        private readonly CardDetailsOverlayContainer cardDetailsOverlay = new CardDetailsOverlayContainer();

        [Cached]
        private readonly SongPreviewParticleContainer particleContainer = new SongPreviewParticleContainer();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesetStore { get; set; } = null!;

        [Resolved]
        private PreviewTrackManager previewTrackManager { get; set; } = null!;

        [Resolved]
        private MusicController musicController { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private IOverlayManager? overlayManager { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        public CourseStageScreen(
            CourseDefinition definition,
            CourseStore courseStore,
            CourseScreenNavigationHooks? hooks = null)
        {
            this.definition = definition ?? throw new ArgumentNullException(nameof(definition));
            this.courseStore = courseStore ?? throw new ArgumentNullException(nameof(courseStore));
            this.hooks = hooks ?? CourseScreenNavigationHooks.Default;

            coordinator = new CourseCoordinator(runPersister: this.courseStore.SaveRunResult)
            {
                Navigation = this,
                TrackResultsScreenFactory = this.hooks.TrackResultsScreenFactory,
            };

            FooterContent.Value = ScreenFooterContent.Argon();
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            cardAddSample = audio.Samples.Get(@"Multiplayer/Matchmaking/Ranked/card-add-1");
            maniaRuleset = rulesetStore.GetRuleset(CourseBeatmapLookup.MANIA_SHORT_NAME);

            resolveCourseBeatmaps();

            modSelectOverlay = new UserModSelectOverlay(OverlayColourScheme.Blue)
            {
                IsValidMod = mod => !CourseModValidator.IsDisabled(mod),
            };

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.55f),
                },
                cardDetailsOverlay,
                particleContainer,
                new PopoverContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new OsuContextMenuContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                            Child = new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 28, Top = 20, Bottom = 14 },
                                RowDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.AutoSize),
                                    new Dimension(GridSizeMode.AutoSize),
                                    new Dimension(GridSizeMode.Distributed),
                                    new Dimension(GridSizeMode.AutoSize),
                                },
                                ColumnDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                                Content = new[]
                                {
                                    new Drawable[] { createStageHeader() },
                                    new Drawable[] { createBanner() },
                                    new Drawable[] { createCardStage() },
                                    new Drawable[] { createBottomDock() },
                                },
                            },
                        },
                    },
                },
                modSelectOverlay,
            };

            cardHand.StateChanged += enforceSingleActivePreview;
            cardHand.SelectionChanged += onCardSelectionChanged;
            stageMods.BindValueChanged(_ => updateModsAndBanner());
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            modOverlayRegistration = overlayManager?.RegisterBlockingOverlay(modSelectOverlay);

            if (maniaRuleset != null)
                Ruleset.Value = maniaRuleset;

            applyStageBackground();

            modSelectOverlay.Beatmap.BindTo(Beatmap);
            modSelectOverlay.Ruleset.BindTo(Ruleset);
            modSelectOverlay.SelectedMods.BindTo(stageMods);
            stageMods.Value = Mods.Value.Select(static m => m.DeepClone()).ToArray();

            populateTrackCards();
            refreshStageUi();
        }

        private Drawable createStageHeader() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Margin = new MarginPadding { Bottom = 10 },
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4Extensions.FromHex(@"121624").Opacity(0.84f),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = new MarginPadding { Horizontal = 20, Vertical = 14 },
                    ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Distributed),
                        new Dimension(GridSizeMode.AutoSize),
                    },
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 4),
                                Padding = new MarginPadding { Right = 16 },
                                Children = new Drawable[]
                                {
                                    new TruncatingSpriteText
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Text = string.IsNullOrWhiteSpace(definition.Name) ? "未命名段位" : definition.Name,
                                        Font = OsuFont.GetFont(size: 26, weight: FontWeight.Bold),
                                        Colour = Color4.White,
                                    },
                                    progressText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                                        Colour = Color4Extensions.FromHex(@"93C5FD"),
                                    },
                                    activeModsText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 13),
                                        Colour = Color4.White.Opacity(0.72f),
                                    },
                                },
                            },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 6),
                                Children = new Drawable[]
                                {
                                    new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Anchor = Anchor.TopRight,
                                        Origin = Anchor.TopRight,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(8, 0),
                                        Children = new Drawable[]
                                        {
                                            new OsuSpriteText
                                            {
                                                Text = "当前余血",
                                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Medium),
                                                Colour = Color4.White.Opacity(0.75f),
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                            },
                                            healthValueText = new OsuSpriteText
                                            {
                                                Text = "100%",
                                                Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                                                Colour = Color4Extensions.FromHex(@"4ADE80"),
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                            },
                                        },
                                    },
                                    new Container
                                    {
                                        Width = 220,
                                        Height = 12,
                                        Anchor = Anchor.TopRight,
                                        Origin = Anchor.TopRight,
                                        Masking = true,
                                        CornerRadius = 6,
                                        Children = new Drawable[]
                                        {
                                            new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Colour = Color4.White.Opacity(0.14f),
                                            },
                                            healthFillBar = new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Width = 1f,
                                                Colour = Color4Extensions.FromHex(@"4ADE80"),
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };

        private Drawable createBanner()
        {
            bannerContainer = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Margin = new MarginPadding { Bottom = 8 },
                Masking = true,
                CornerRadius = 8,
                Alpha = 0,
                Children = new Drawable[]
                {
                    bannerBackground = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"5C1B22").Opacity(0.95f),
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding { Horizontal = 14, Vertical = 9 },
                        ColumnDimensions = new[]
                        {
                            new Dimension(GridSizeMode.Distributed),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                bannerText = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                                    Colour = Color4.White,
                                },
                                clearDisabledModsButton = new RoundedButton
                                {
                                    Width = 118,
                                    Height = 30,
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Text = "移除禁用 Mod",
                                    BackgroundColour = Color4Extensions.FromHex(@"B91C1C"),
                                    Alpha = 0,
                                    Action = stripDisabledMods,
                                },
                            },
                        },
                    },
                },
            };

            return bannerContainer;
        }

        private Drawable createCardStage() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Child = handScaleContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = cardHand = new CourseStageHandOfCards
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Height = 0.78f,
                    SelectionMode = HandSelectionMode.Single,
                    PlayCardAction = onCardPlayTriggered,
                },
            },
        };

        private Drawable createBottomDock() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Margin = new MarginPadding { Top = 10 },
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4Extensions.FromHex(@"121624").Opacity(0.86f),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = new MarginPadding { Horizontal = 20, Vertical = 14 },
                    ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Distributed),
                        new Dimension(GridSizeMode.AutoSize),
                    },
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 3),
                                Padding = new MarginPadding { Right = 16 },
                                Children = new Drawable[]
                                {
                                    nextTrackText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                        Colour = Color4.White,
                                    },
                                    new OsuSpriteText
                                    {
                                        Text = "已完成曲目将置灰且不可重打 · 进行中按 Esc / 返回将中止会话并重置血量为 100%",
                                        Font = OsuFont.GetFont(size: 12),
                                        Colour = Color4.White.Opacity(0.62f),
                                    },
                                },
                            },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(10, 0),
                                Children = new Drawable[]
                                {
                                    modsButton = new RoundedButton
                                    {
                                        Width = 110,
                                        Height = 46,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "Mods",
                                        BackgroundColour = Color4Extensions.FromHex(@"2F3D5E"),
                                        Action = () => modSelectOverlay.ToggleVisibility(),
                                    },
                                    playButton = new RoundedButton
                                    {
                                        Width = 220,
                                        Height = 46,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "Play",
                                        BackgroundColour = Color4Extensions.FromHex(@"3B82F6"),
                                        Action = tryStartNextTrack,
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };

        private void resolveCourseBeatmaps()
        {
            var md5s = new List<string>(definition.Tracks.Count + 1);

            if (!string.IsNullOrWhiteSpace(definition.CoverBeatmapMd5))
                md5s.Add(definition.CoverBeatmapMd5);

            foreach (var track in definition.Tracks)
            {
                if (!string.IsNullOrWhiteSpace(track.BeatmapMd5))
                    md5s.Add(track.BeatmapMd5);
            }

            resolvedByMd5 = CourseBeatmapLookup.ResolveByMd5(realm, md5s);
            missingTracks = CourseBeatmapLookup.FindMissingTracks(definition, resolvedByMd5);
        }

        private void applyStageBackground()
        {
            BeatmapInfo? coverBeatmap = null;

            if (!string.IsNullOrWhiteSpace(definition.CoverBeatmapMd5))
                resolvedByMd5.TryGetValue(definition.CoverBeatmapMd5.Trim().ToLowerInvariant(), out coverBeatmap);

            // 若自选封面谱面已删，优雅降级为默认背景（不抛异常）。
            if (coverBeatmap != null)
            {
                var working = beatmaps.GetWorkingBeatmap(coverBeatmap);
                Beatmap.Value = working;
            }
            else
            {
                Beatmap.SetDefault();
            }
        }

        private void populateTrackCards()
        {
            cardHand.Clear();

            const double stagger = 45;
            double delay = 0;

            for (int i = 0; i < definition.Tracks.Count; i++)
            {
                var entry = definition.Tracks[i];
                string key = entry.BeatmapMd5.Trim().ToLowerInvariant();
                resolvedByMd5.TryGetValue(key, out var localBeatmap);

                var cardRuleset = rulesetStore.GetRuleset(entry.Snapshot.RulesetShortName) ?? localBeatmap?.Ruleset ?? maniaRuleset;
                var card = new CourseStageTrackCard(i, entry, localBeatmap, cardRuleset);
                card.SongPreviewEnabled.Value = false;

                double currentDelay = delay;
                cardHand.AddCard(card, handCard =>
                {
                    handCard.Position = cardHand.BottomCardInsertPosition;
                    handCard.DelayMovementOnEntering(currentDelay);
                });

                Scheduler.AddDelayed(() => SamplePlaybackHelper.PlayWithRandomPitch(cardAddSample), delay);
                delay += stagger;
            }

            updateHandScale();
        }

        protected override void Update()
        {
            base.Update();

            if (Math.Abs(DrawWidth - lastStageWidth) > 1f)
            {
                lastStageWidth = DrawWidth;
                updateHandScale();
            }
        }

        private void updateHandScale()
        {
            if (DrawWidth <= 0)
                return;

            int count = Math.Max(1, definition.Tracks.Count);
            float rawWidth = count * (RankedPlayCard.SIZE.X - 15f) + 15f + 120f;
            float targetScale = Math.Clamp((DrawWidth - 120f) / rawWidth, 0.58f, 1.32f);
            handScaleContainer.Scale = new Vector2(targetScale);
        }

        private void refreshStageUi()
        {
            var session = coordinator.Session;
            int total = definition.Tracks.Count;
            int completedCount = session?.CompletedTrackIndexes.Count ?? 0;
            bool isCleared = session?.State == CourseSessionState.CourseCleared;
            bool inProgress = session != null && session.State == CourseSessionState.StageReady && completedCount > 0;
            int currentIndex = session?.CurrentTrackIndex ?? 0;
            double health = session?.CarriedHealth ?? 1.0;

            progressText.Text = isCleared
                ? $"全曲通关 · 已完成 {total} / {total} 首"
                : $"进度：已完成 {completedCount} / {total} 首 · 待打第 {Math.Min(currentIndex + 1, Math.Max(1, total))} 首";

            int healthPercent = (int)Math.Round(Math.Clamp(health, 0.0, 1.0) * 100.0);
            healthValueText.Text = $"{healthPercent}%";

            Color4 healthColour = healthPercent > 60
                ? Color4Extensions.FromHex(@"4ADE80")
                : healthPercent > 30
                    ? Color4Extensions.FromHex(@"FACC15")
                    : Color4Extensions.FromHex(@"F87171");

            healthValueText.Colour = healthColour;
            healthFillBar.Colour = healthColour;
            healthFillBar.ResizeWidthTo((float)Math.Clamp(health, 0.0, 1.0), 250, Easing.OutQuint);

            // 开打第一曲后锁定 Mods，维持整场 Course 冻结一致性。
            modsButton.Enabled.Value = !inProgress;

            if (total == 0)
            {
                nextTrackText.Text = "当前段位没有曲目。";
                playButton.Text = "无法开始";
                playButton.Enabled.Value = false;
            }
            else if (isCleared)
            {
                nextTrackText.Text = "本轮 Course 已全部通关，点击下方按钮可重新开局挑战。";
                playButton.Text = "再次挑战";
                playButton.BackgroundColour = Color4Extensions.FromHex(@"2E8B57");
                playButton.Enabled.Value = missingTracks.Count == 0;
            }
            else if (missingTracks.Count > 0)
            {
                nextTrackText.Text = $"存在 {missingTracks.Count} 首缺失谱面，无法启动。";
                playButton.Text = "缺曲阻断";
                playButton.BackgroundColour = Color4Extensions.FromHex(@"B91C1C");
                playButton.Enabled.Value = true;
            }
            else
            {
                var nextTrack = definition.Tracks[Math.Clamp(currentIndex, 0, total - 1)];
                string nextTitle = CourseBeatmapLookup.FormatSnapshotDisplayName(nextTrack.Snapshot, nextTrack.BeatmapMd5);
                nextTrackText.Text = $"下一首（#{currentIndex + 1} / {total}）：{nextTitle}";
                playButton.Text = completedCount == 0
                    ? $"Play — 第 1 / {total} 首"
                    : $"Play — 下一首 ({currentIndex + 1}/{total})";
                playButton.BackgroundColour = Color4Extensions.FromHex(@"3B82F6");
                playButton.Enabled.Value = true;
            }

            IReadOnlyCollection<int> completedSet = session?.CompletedTrackIndexes ?? Array.Empty<int>();
            IReadOnlyList<CourseTrackResult> trackResults = session?.TrackResults ?? Array.Empty<CourseTrackResult>();
            cardHand.ApplyProgress(currentIndex, completedSet, trackResults, isCleared);

            updateModsAndBanner();
        }

        private void updateModsAndBanner()
        {
            var session = coordinator.Session;
            bool frozen = session != null && session.State == CourseSessionState.StageReady && session.CompletedTrackIndexes.Count > 0;
            IReadOnlyList<Mod> displayMods = frozen ? session!.FrozenMods : stageMods.Value;

            activeModsText.Text = displayMods.Count == 0
                ? (frozen ? "Mods：无（已锁定）" : "Mods：无")
                : $"Mods：{string.Join(", ", displayMods.Select(static m => m.Acronym))}{(frozen ? "（已锁定）" : string.Empty)}";

            if (missingTracks.Count > 0)
            {
                showBanner(
                    $"缺曲阻断：缺少 {missingTracks.Count} 首谱面（{CourseBeatmapLookup.FormatMissingTrackSummary(missingTracks)}）",
                    Color4Extensions.FromHex(@"5C1B22").Opacity(0.95f),
                    showStripModsButton: false);
                return;
            }

            Mod? disabledMod = frozen ? null : CourseModValidator.FindDisabled(stageMods.Value);

            if (disabledMod != null)
            {
                showBanner(
                    $"Course 禁用的 Mod：{disabledMod.Name}（{disabledMod.Acronym}），请移除后再开始。",
                    Color4Extensions.FromHex(@"6B3A12").Opacity(0.95f),
                    showStripModsButton: true);
                return;
            }

            if (!isShowingClearedBanner)
                hideBanner();
        }

        private void stripDisabledMods()
        {
            stageMods.Value = stageMods.Value.Where(static m => !CourseModValidator.IsDisabled(m)).ToArray();
        }

        private void onCardSelectionChanged()
        {
            // 已通关的卡片不允许再次选中。
            foreach (var handCard in cardHand.Cards)
            {
                if (handCard is PlayerHandOfCards.PlayerHandCard playerHandCard && handCard.Card is CourseStageTrackCard trackCard && trackCard.IsCompleted)
                    playerHandCard.Selected = false;
            }

            enforceSingleActivePreview();
        }

        private void onCardPlayTriggered()
        {
            var selectedCard = cardHand.Cards.FirstOrDefault(static c => c is PlayerHandOfCards.PlayerHandCard { Selected: true })?.Card as CourseStageTrackCard;

            if (selectedCard == null || selectedCard.IsCompleted)
                return;

            int expectedIndex = coordinator.Session?.State == CourseSessionState.StageReady
                ? coordinator.Session.CurrentTrackIndex
                : 0;

            if (selectedCard.TrackIndex != expectedIndex)
                return;

            tryStartNextTrack();
        }

        private void tryStartNextTrack()
        {
            if (definition.Tracks.Count == 0)
                return;

            // 启动前复核本地谱面，防止停留在舞台期间删谱导致崩溃。
            resolveCourseBeatmaps();

            if (missingTracks.Count > 0)
            {
                string summary = CourseBeatmapLookup.FormatMissingTrackSummary(missingTracks);
                string message = $"无法启动 Course：缺少 {missingTracks.Count} 首谱面（{summary}）";
                isShowingClearedBanner = false;
                showBanner(message, Color4Extensions.FromHex(@"5C1B22").Opacity(0.95f), showStripModsButton: false);
                postNotification(message, FontAwesome.Solid.ExclamationTriangle, Color4Extensions.FromHex(@"FF7B7F"));
                refreshStageUi();
                return;
            }

            if (coordinator.Session == null
                || coordinator.Session.State is CourseSessionState.CourseCleared or CourseSessionState.CourseFailed or CourseSessionState.Aborted)
            {
                Mod? offending = CourseModValidator.FindDisabled(stageMods.Value);

                if (offending != null)
                {
                    string message = $"无法启动：Course 禁用的 Mod 为 {offending.Name}（{offending.Acronym}）。";
                    isShowingClearedBanner = false;
                    showBanner(message, Color4Extensions.FromHex(@"6B3A12").Opacity(0.95f), showStripModsButton: true);
                    postNotification(message, FontAwesome.Solid.Ban, Color4Extensions.FromHex(@"FBBF24"));
                    return;
                }

                isShowingClearedBanner = false;
                hideBanner();
                coordinator.BeginSession(definition, stageMods.Value, maniaRuleset);
            }

            var session = coordinator.Session!;

            if (session.State != CourseSessionState.StageReady)
                return;

            if (session.CompletedTrackIndexes.Contains(session.CurrentTrackIndex))
                return;

            modSelectOverlay.Hide();
            coordinator.RequestStartTrack(session.CurrentTrackIndex);
        }

        public void LoadTrack(CourseSession session, int trackIndex)
        {
            stopCardPreviews();
            EzQuickRotationAudio.StopGameplayAndMenuAudio(musicController, Beatmap);

            var entry = session.Definition.Tracks[trackIndex];
            BeatmapInfo? localBeatmap = CourseBeatmapLookup.TryFindLocal(beatmaps, entry.BeatmapMd5);

            if (localBeatmap == null || localBeatmap.BeatmapSet == null)
            {
                coordinator.NotifyAborted();
                string missingName = CourseBeatmapLookup.FormatSnapshotDisplayName(entry.Snapshot, entry.BeatmapMd5);
                string message = $"谱面缺失，已中止本轮 Course：{missingName}";
                showBanner(message, Color4Extensions.FromHex(@"5C1B22").Opacity(0.95f), showStripModsButton: false);
                postNotification(message, FontAwesome.Solid.ExclamationTriangle, Color4Extensions.FromHex(@"FF7B7F"));
                refreshStageUi();
                return;
            }

            var working = beatmaps.GetWorkingBeatmap(localBeatmap);

            if (working.BeatmapInfo == null)
            {
                coordinator.NotifyAborted();
                refreshStageUi();
                return;
            }

            var trackRuleset = rulesetStore.GetRuleset(entry.Snapshot.RulesetShortName)
                               ?? localBeatmap.Ruleset
                               ?? maniaRuleset;

            Beatmap.Value = working;

            if (trackRuleset != null)
                Ruleset.Value = trackRuleset;

            Mods.Value = session.FrozenMods.Select(static m => m.DeepClone()).ToArray();

            this.Push(new CoursePlayerLoader(() => new CoursePlayer(session, coordinator)));
        }

        public void EnterCourseResults(CourseSession session, CourseRunResult run)
        {
            if (hooks.CourseResultsScreenFactory != null)
            {
                Schedule(() => this.Push(hooks.CourseResultsScreenFactory(session, run)));
                return;
            }

            isShowingClearedBanner = true;
            string clearedMessage = $"Course 通关！总分 {run.Aggregate.TotalScore:N0} · 总准度 {run.Aggregate.OverallAccuracy:P2} · 评级 {run.Aggregate.Rank}（成绩已保存）";
            showBanner(clearedMessage, Color4Extensions.FromHex(@"1B4D36").Opacity(0.95f), showStripModsButton: false);
            postNotification(clearedMessage, FontAwesome.Solid.Trophy, Color4Extensions.FromHex(@"4ADE80"));
            refreshStageUi();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            EzQuickRotationAudio.StopGameplayAndMenuAudio(musicController, Beatmap);
            stopCardPreviews();
            base.OnEntering(e);
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            stopCardPreviews();
            modSelectOverlay.Hide();
            base.OnSuspending(e);
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            stopCardPreviews();

            var session = coordinator.Session;

            if (session == null)
            {
                refreshStageUi();
                return;
            }

            switch (session.State)
            {
                case CourseSessionState.TrackResults:
                    // 单曲结算返回：推进至下一首或触发全通聚合落盘与总成绩页导航。
                    coordinator.NotifyTrackResultsReturned();
                    refreshStageUi();
                    break;

                case CourseSessionState.LoadingTrack:
                {
                    bool hadProgress = session.CompletedTrackIndexes.Count > 0;
                    coordinator.NotifyAborted();

                    if (hadProgress)
                    {
                        postNotification("加载中途取消，Course 会话已中止并重置血量为 100%。", FontAwesome.Solid.InfoCircle, Color4Extensions.FromHex(@"93C5FD"));
                        this.Exit();
                    }
                    else
                    {
                        refreshStageUi();
                    }

                    break;
                }

                case CourseSessionState.CourseFailed:
                    postNotification("Course 挑战失败（血量归零），会话已结束并重置血量为 100%。", FontAwesome.Solid.TimesCircle, Color4Extensions.FromHex(@"FF7B7F"));
                    this.Exit();
                    break;

                case CourseSessionState.Aborted:
                    postNotification("已退出当前 Course 游玩，会话已中止并重置血量为 100%。", FontAwesome.Solid.InfoCircle, Color4Extensions.FromHex(@"93C5FD"));
                    this.Exit();
                    break;

                default:
                    refreshStageUi();
                    break;
            }
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            stopCardPreviews();
            modSelectOverlay.Hide();

            // 重置点 4：进行中退出舞台必须中止会话并归位血量 1.0，绝不残留残血或已灰状态。
            coordinator.NotifyAborted();

            return base.OnExiting(e);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat)
                return false;

            if (e.Action == GlobalAction.Select && modSelectOverlay.State.Value != Visibility.Visible)
            {
                tryStartNextTrack();
                return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private void enforceSingleActivePreview()
        {
            var activeCard = cardHand.GetHoveredCard();

            foreach (var card in cardHand.GetTrackCards())
                card.SongPreviewEnabled.Value = card == activeCard && !card.IsCompleted && !card.IsMissing;
        }

        private void stopCardPreviews()
        {
            previewTrackManager.StopAnyPlaying(this);

            foreach (var card in cardHand.GetTrackCards())
                card.SongPreviewEnabled.Value = false;
        }

        private void showBanner(string message, Color4 colour, bool showStripModsButton)
        {
            bannerBackground.Colour = colour;
            bannerText.Text = message;
            clearDisabledModsButton.Alpha = showStripModsButton ? 1 : 0;
            bannerContainer.FadeIn(140, Easing.OutQuint);
        }

        private void hideBanner()
        {
            clearDisabledModsButton.Alpha = 0;
            bannerContainer.FadeOut(120);
        }

        private void postNotification(string text, IconUsage icon, Color4 iconColour)
        {
            notifications?.Post(new SimpleNotification
            {
                Text = text,
                Icon = icon,
                IconColour = iconColour,
            });
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                modOverlayRegistration?.Dispose();
                modOverlayRegistration = null;

                if (IsLoaded)
                {
                    cardHand.StateChanged -= enforceSingleActivePreview;
                    cardHand.SelectionChanged -= onCardSelectionChanged;
                }
            }

            base.Dispose(isDisposing);
        }
    }
}
