// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics.Containers;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select;
using osu.Game.Users;
using osu.Game.Utils;

namespace osu.Game.Overlays.SkinEditor
{
    /// <summary>
    /// A container which handles loading a skin editor on user request for a specified target.
    /// This also handles the scaling / positioning adjustment of the target.
    /// </summary>
    public partial class SkinEditorOverlay : OverlayContainer, IKeyBindingHandler<GlobalAction>
    {
        private readonly ScalingContainer scalingContainer;

        protected override bool BlockNonPositionalInput => true;

        protected SkinEditor? Editor;

        /// <summary>Official skin editor instance when loaded; used by Ez workspace for toolbox previews.</summary>
        internal SkinEditor? ToolboxSkinEditor => Editor;

        [Resolved]
        private IPerformFromScreenRunner? performer { get; set; }

        [Resolved]
        private IOverlayManager? overlayManager { get; set; }

        [Cached]
        public readonly EditorClipboard Clipboard = new EditorClipboard();

        [Cached]
        private readonly ExternalEditOverlay externalEditOverlay = new ExternalEditOverlay();

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved(canBeNull: true)]
        private EzSkinEditorOverlay? ezSkinEditor { get; set; }

        [Resolved]
        private MusicController music { get; set; } = null!;

        [Resolved]
        private Bindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private Bindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private ScoreManager? scores { get; set; }

        private EzSkinEditorBeatmapPicker? beatmapPicker;

        protected OsuScreen? LastTargetScreen;
        private InvokeOnDisposal? nestedInputManagerDisable;
        private IDisposable? externalEditOverlayRegistration;

        private readonly LayoutValue drawSizeLayout;

        public SkinEditorOverlay(ScalingContainer scalingContainer)
        {
            this.scalingContainer = scalingContainer;
            RelativeSizeAxes = Axes.Both;

            AddLayout(drawSizeLayout = new LayoutValue(Invalidation.DrawSize));
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            config.BindWith(OsuSetting.BeatmapSkins, beatmapSkins);
            config.BindWith(OsuSetting.HUDVisibilityMode, configVisibilityMode);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            externalEditOverlayRegistration = overlayManager?.RegisterBlockingOverlay(externalEditOverlay);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.Back:
                    if (Editor?.State.Value != Visibility.Visible)
                        break;

                    Editor.RequestEndSession(Hide);
                    return true;
            }

            return false;
        }

        protected virtual bool PresentsGameplayFromMainMenu => true;

        protected virtual SkinEditor CreateEditor() => new SkinEditor();

        protected override void PopIn()
        {
            EzSkinEditorHostScope.Enter(EzSkinEditorHostScope.Host.OfficialHud);
            OnEditorOpening();
            overrideSkinEditorRelevantSettings();

            if (Editor != null)
            {
                disableNestedInputManagers();
                Editor.Show();

                if (PresentsGameplayFromMainMenu && LastTargetScreen is MainMenu)
                    PresentGameplay();

                return;
            }

            var editor = CreateEditor();

            editor.State.BindValueChanged(_ => updateComponentVisibility());

            Editor = editor;

            LoadComponentAsync(editor, _ =>
            {
                if (editor != Editor)
                    return;

                AddInternal(editor);

                if (PresentsGameplayFromMainMenu && LastTargetScreen is MainMenu)
                    PresentGameplay();

                Debug.Assert(LastTargetScreen != null);

                SetTarget(LastTargetScreen);
            });
        }

        protected virtual void OnEditorOpening()
        {
        }

        protected override void PopOut()
        {
            if (Editor != null)
            {
                bool hadUnsaved = Editor.HasUnsavedLayoutChanges();
                Editor.Save(false);

                if (hadUnsaved && Editor.LastLayoutSaveAttempted && !Editor.LastLayoutSaveSucceeded)
                    Editor.PostLayoutNotice(EzEditorStrings.NOTIFY_SKIN_LAYOUT_EXIT_SAVE_FAILED);
                else if (hadUnsaved && !Editor.LastLayoutSaveAttempted)
                    Editor.PostLayoutNotice(EzEditorStrings.NOTIFY_SKIN_LAYOUT_EXIT_CONTAINERS_LOADING);
            }

            Editor?.Hide();
            nestedInputManagerDisable?.Dispose();
            nestedInputManagerDisable = null;

            restoreSkinEditorRelevantSettings();
            EzSkinEditorHostScope.Exit(EzSkinEditorHostScope.Host.OfficialHud);
        }

        /// <summary>
        /// 关闭官方 HUD 编辑器并打开 Ez 皮肤编辑器盖层（缩放插拔当前屏，不 Push）。
        /// </summary>
        public void RequestEndEditorSession(Action onContinued)
        {
            if (State.Value != Visibility.Visible || Editor == null)
            {
                onContinued();
                return;
            }

            Editor.RequestEndSession(onContinued);
        }

        public override void Show()
        {
            if (State.Value == Visibility.Visible)
                return;

            if (ezSkinEditor?.State.Value == Visibility.Visible && ezSkinEditor.Workspace != null)
            {
                EzSkinEditorHostScope.BeginTransition();
                ezSkinEditor.Workspace.RequestEndSession(() =>
                {
                    try
                    {
                        ezSkinEditor.Hide();
                        base.Show();
                    }
                    finally
                    {
                        EzSkinEditorHostScope.EndTransition();
                    }
                });
                return;
            }

            base.Show();
        }

        public void ToggleEzSkinEditor()
        {
            if (ezSkinEditor == null)
                return;

            void openEzEditor()
            {
                try
                {
                    if (State.Value == Visibility.Visible)
                        Hide();

                    ezSkinEditor.Toggle();
                }
                finally
                {
                    EzSkinEditorHostScope.EndTransition();
                }
            }

            if (State.Value != Visibility.Visible || Editor == null)
            {
                openEzEditor();
                return;
            }

            EzSkinEditorHostScope.BeginTransition();
            Editor.RequestEndSession(openEzEditor);
        }

        public void PresentGameplay() => presentGameplay(false);

        /// <summary>
        /// Switch global ruleset (and a matching preview beatmap), then open / restart endless gameplay for skin editing.
        /// </summary>
        public void PresentGameplayForRuleset(RulesetInfo rulesetInfo)
        {
            if (ruleset is Bindable<RulesetInfo> writable && !writable.Disabled)
                writable.Value = rulesetInfo;

            if (!tryUseBeatmapForActiveRuleset())
                return;

            performer?.PerformFromScreen(screen =>
            {
                if (State.Value != Visibility.Visible)
                    return;

                if (screen is Player player)
                    player.Exit();

                Schedule(() => presentGameplay(false));
            }, new[] { typeof(Player), typeof(SoloSongSelect) });
        }

        private void presentGameplay(bool attemptedBeatmapSwitch)
        {
            performer?.PerformFromScreen(screen =>
            {
                if (State.Value != Visibility.Visible)
                    return;

                if (screen is Player)
                    return;

                // Song select already holds a valid beatmap and ruleset pair, including converts.
                // Anywhere else, the global track may still be the intro, so choose a beatmap for the active ruleset.
                if (screen is not SoloSongSelect)
                {
                    if (!tryUseBeatmapForActiveRuleset())
                        return;
                }
                else if (!ensureCurrentBeatmapPlayable(attemptedBeatmapSwitch))
                    return;

                if (ruleset.Value?.Available != true)
                    return;

                ModAutoplay? replayGeneratingMod;

                try
                {
                    replayGeneratingMod = ruleset.Value.CreateInstance().GetAutoplayMod();
                }
                catch (Exception e)
                {
                    Logger.Log($"Skin editor skipped gameplay for ruleset '{ruleset.Value.ShortName}': {e.Message}");
                    return;
                }

                if (replayGeneratingMod == null)
                    return;

                IReadOnlyList<Mod> usableMods = mods.Value.Append(replayGeneratingMod).ToArray();

                if (!ModUtils.CheckCompatibleSet(usableMods, out var invalid))
                    mods.Value = mods.Value.Except(invalid).ToArray();

                screen.Push(new EndlessPlayer(replayGeneratingMod.CreateScoreFromReplayData));
            }, new[] { typeof(Player), typeof(SoloSongSelect) });
        }

        private bool tryUseBeatmapForActiveRuleset()
        {
            if (ruleset.Value is not RulesetInfo active || !active.Available)
                return false;

            if (isPlayableForRuleset(beatmap.Value, active))
                return true;

            beatmapPicker ??= new EzSkinEditorBeatmapPicker(realm, beatmaps);

            if (!beatmapPicker.TryPickRandom(active, out var working) || working is not WorkingBeatmap picked)
                return false;

            if (beatmap is not Bindable<WorkingBeatmap> writable || writable.Disabled)
                return false;

            writable.Value = picked;
            return isPlayableForRuleset(picked, active);
        }

        private bool ensureCurrentBeatmapPlayable(bool attemptedBeatmapSwitch)
        {
            if (beatmap.Value is DummyWorkingBeatmap)
                return false;

            if (!beatmap.Value.BeatmapSetInfo.Protected)
                return true;

            if (!attemptedBeatmapSwitch)
            {
                music.NextTrack();
                Schedule(() => presentGameplay(true));
            }

            return false;
        }

        private static bool isPlayableForRuleset(WorkingBeatmap working, RulesetInfo active)
        {
            if (working is DummyWorkingBeatmap)
                return false;

            if (working.BeatmapSetInfo.Protected)
                return false;

            if (!active.Equals(working.BeatmapInfo.Ruleset))
                return false;

            return working.BeatmapInfo.TotalObjectCount != 0;
        }

        public void PresentResults() => performer?.PerformFromScreen(screen =>
        {
            if (State.Value != Visibility.Visible)
                return;

            if (screen is IResultsScreenV2)
                return;

            var anyScore = scores?.Query(s => !s.DeletePending && !string.IsNullOrEmpty(s.Hash));
            if (anyScore == null)
                return;

            game?.PresentScore(anyScore, ScorePresentType.Results);
        }, [typeof(IResultsScreenV2)]);

        protected override void Update()
        {
            base.Update();

            if (!drawSizeLayout.IsValid)
            {
                updateScreenSizing();
                drawSizeLayout.Validate();
            }
        }

        private void updateScreenSizing()
        {
            if (Editor?.State.Value != Visibility.Visible) return;

            const float padding = 10;

            float relativeSidebarWidth = (EditorSidebar.WIDTH + padding) / DrawWidth;
            float relativeToolbarHeight = (SkinEditorSceneLibrary.HEIGHT + SkinEditor.MENU_HEIGHT + padding) / DrawHeight;
            // 宽度方向保持原样填满。
            float relativeWidth = 1 - relativeSidebarWidth * 2;

            // 保持场景与游戏窗口相同的宽高比。
            float targetHeight = relativeWidth;

            // 工具栏和边距后的可用垂直空间（高度的分数）。
            float spaceHeight = 1f - relativeToolbarHeight - padding / DrawHeight;

            // 如果目标高度（保持宽高比）大于可用空间，则限制它；否则在可用空间中垂直居中。
            float offsetY;

            if (targetHeight > spaceHeight)
            {
                targetHeight = spaceHeight;
                offsetY = 0f;
            }
            else
            {
                offsetY = (spaceHeight - targetHeight) / 2f;
            }

            var rect = new RectangleF(
                relativeSidebarWidth,
                relativeToolbarHeight + offsetY,
                relativeWidth,
                targetHeight);

            scalingContainer.SetCustomRect(rect, true);
        }

        private void updateComponentVisibility()
        {
            Debug.Assert(Editor != null);

            if (Editor.State.Value == Visibility.Visible)
            {
                Scheduler.AddOnce(updateScreenSizing);

                game?.Toolbar.Hide();
                if (externalEditOverlay.State.Value != Visibility.Visible)
                    game?.CloseAllOverlays();
            }
            else
            {
                scalingContainer.SetCustomRect(null);

                if (LastTargetScreen?.HideOverlaysOnEnter != true)
                    game?.Toolbar.Show();
            }
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        /// <summary>
        /// Set a new target screen which will be used to find skinnable components.
        /// </summary>
        public virtual void SetTarget(OsuScreen screen)
        {
            nestedInputManagerDisable?.Dispose();
            nestedInputManagerDisable = null;

            LastTargetScreen = screen;

            if (Editor == null) return;

            // ensure the toolbar is re-hidden even if a new screen decides to try and show it.
            updateComponentVisibility();

            // AddOnce with parameter will ensure the newest target is loaded if there is any overlap.
            Scheduler.AddOnce(setTarget, screen);
        }

        protected virtual Drawable GetEditorTarget(OsuScreen screen) => screen;

        private void setTarget(OsuScreen? target)
        {
            if (target == null)
                return;

            Debug.Assert(Editor != null);

            if (!target.IsLoaded || !Editor.IsLoaded)
            {
                Scheduler.AddOnce(setTarget, target);
                return;
            }

            if (Editor.State.Value == Visibility.Visible)
            {
                if (externalEditOverlay.State.Value != Visibility.Visible)
                    Editor.Save(false);
                Editor.UpdateTargetScreen(GetEditorTarget(target));
                disableNestedInputManagers();
            }
            else
            {
                Editor.Hide();
                Editor.Expire();
                Editor = null;
            }
        }

        private void disableNestedInputManagers()
        {
            if (LastTargetScreen == null)
                return;

            var nestedInputManagers = LastTargetScreen.ChildrenOfType<PassThroughInputManager>().Where(manager => manager.UseParentInput).ToArray();
            foreach (var inputManager in nestedInputManagers)
                inputManager.UseParentInput = false;
            nestedInputManagerDisable = new InvokeOnDisposal(() =>
            {
                foreach (var inputManager in nestedInputManagers)
                    inputManager.UseParentInput = true;
            });
        }

        private readonly Bindable<bool> beatmapSkins = new Bindable<bool>();
        private LeasedBindable<bool>? leasedBeatmapSkins;

        private readonly Bindable<HUDVisibilityMode> configVisibilityMode = new Bindable<HUDVisibilityMode>();
        private LeasedBindable<HUDVisibilityMode>? leasedVisibilityMode;

        private void overrideSkinEditorRelevantSettings()
        {
            if (!beatmapSkins.Disabled)
            {
                // The skin editor doesn't work well if beatmap skins are being applied to the player screen.
                // To keep things simple, disable the setting game-wide while using the skin editor.
                //
                // This causes a full reload of the skin, which is pretty ugly.
                // TODO: Investigate if we can avoid this when a beatmap skin is not being applied by the current beatmap.
                leasedBeatmapSkins = beatmapSkins.BeginLease(true);
                leasedBeatmapSkins.Value = false;
            }

            leasedVisibilityMode = configVisibilityMode.BeginLease(true);
            leasedVisibilityMode.Value = HUDVisibilityMode.Always;
        }

        private void restoreSkinEditorRelevantSettings()
        {
            leasedBeatmapSkins?.Return();
            leasedBeatmapSkins = null;

            leasedVisibilityMode?.Return();
            leasedVisibilityMode = null;
        }

        public new void ToggleVisibility()
        {
            if (Editor?.ExternalEditInProgress == true)
                return;

            if (State.Value == Visibility.Visible)
                Hide();
            else
                Show();
        }

        protected override void Dispose(bool isDisposing)
        {
            restoreSkinEditorRelevantSettings();

            base.Dispose(isDisposing);

            externalEditOverlayRegistration?.Dispose();
            externalEditOverlayRegistration = null;
        }

        private partial class EndlessPlayer : ReplayPlayer
        {
            private bool awaitingLoopRewind;

            protected override UserActivity? InitialActivity => null;

            public override bool DisallowExternalBeatmapRulesetChanges => true;

            public override bool? AllowGlobalTrackControl => false;

            public EndlessPlayer(Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore)
                : base(createScore, new PlayerConfiguration
                {
                    ShowResults = false,
                    AutomaticallySkipIntro = true,
                })
            {
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (!LoadedBeatmapSuccessfully)
                    Scheduler.AddDelayed(this.Exit, 1000);
            }

            protected override void Update()
            {
                base.Update();

                if (!LoadedBeatmapSuccessfully)
                    return;

                if (awaitingLoopRewind)
                {
                    if (!GameplayState.HasPassed)
                        awaitingLoopRewind = false;

                    return;
                }

                if (!GameplayState.HasPassed)
                    return;

                awaitingLoopRewind = true;
                GameplayState.HasPassed = false;
                GameplayClockContainer.Seek(0);
            }
        }
    }
}
