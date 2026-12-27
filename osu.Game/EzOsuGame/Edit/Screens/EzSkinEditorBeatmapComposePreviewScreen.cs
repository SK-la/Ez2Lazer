// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Edit.Settings.Sections;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Overlays.Preview;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Edit;
using osu.Game.Screens;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Menu;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Edit.Screens
{
    /// <summary>
    /// Beatmap-editor group compose preview: in-memory chart copy, read-only mania compose with beat snap grid.
    /// </summary>
    public partial class EzSkinEditorBeatmapComposePreviewScreen : OsuScreen
    {
        public override bool AllowExternalScreenChange => true;

        public override bool HideOverlaysOnEnter => false;

        public override bool? AllowGlobalTrackControl => false;

        protected override BackgroundScreen? CreateBackground()
        {
            if (EzSkinEditorActiveState.Active || workingBeatmap is not WorkingBeatmap concrete)
                return null;

            return new BackgroundScreenBeatmap(concrete);
        }

        /// <summary>
        /// Clock driving audio and the playback bar while this screen is current.
        /// </summary>
        public EditorClock? ComposeClock { get; private set; }

        private IWorkingBeatmap? workingBeatmap;
        private RulesetInfo? rulesetInfo;
        private readonly BindableBeatDivisor previewGridBeatDivisor;

        private Container viewport = null!;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved]
        private IRulesetStore rulesets { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private MusicController? musicController { get; set; }

        private EditorPreviewAudioController? previewAudioController;

        public EzSkinEditorBeatmapComposePreviewScreen(IWorkingBeatmap? workingBeatmap, RulesetInfo? rulesetInfo, BindableBeatDivisor previewGridBeatDivisor)
        {
            this.workingBeatmap = workingBeatmap;
            this.rulesetInfo = rulesetInfo;
            this.previewGridBeatDivisor = previewGridBeatDivisor;

            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        protected override void LogoArriving(OsuLogo? logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);
            logo?.FadeOut();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(viewport = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            rebuild();
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (ComposeClock == null)
                return false;

            if (e.ScrollDelta.Y > 0)
                ComposeClock.SeekBackward(true);
            else
                ComposeClock.SeekForward(true);

            return true;
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            ComposeClock?.Stop();
            previewAudioController?.SetActive(false);

            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, previewAudioController))
                music.SetPreviewPlaybackSource(null);

            return base.OnExiting(e);
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            ComposeClock?.Stop();
            previewAudioController?.SetActive(false);

            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, previewAudioController))
                music.SetPreviewPlaybackSource(null);

            base.OnSuspending(e);
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);

            if (previewAudioController != null)
            {
                previewAudioController.SetActive(true);
                musicController?.SetPreviewPlaybackSource(previewAudioController);
            }
        }

        public void SetSource(IWorkingBeatmap? beatmap, RulesetInfo? ruleset)
        {
            bool unchanged = workingBeatmap?.BeatmapInfo.Hash == beatmap?.BeatmapInfo.Hash
                             && rulesetInfo?.ShortName == ruleset?.ShortName;

            if (unchanged)
                return;

            workingBeatmap = beatmap;
            rulesetInfo = ruleset;

            if (IsLoaded)
                rebuild();
        }

        private void rebuild()
        {
            ComposeClock?.Stop();
            ComposeClock = null;
            previewAudioController = null;
            viewport.Clear();

            RulesetInfo? ruleset = resolveRulesetForRender(rulesetInfo, workingBeatmap);

            if (workingBeatmap == null || ruleset == null || !EzBeatmapPreviewModes.IsManiaRuleset(ruleset))
            {
                viewport.Add(createPlaceholder(ManiaBeatmapPreviewStrings.BEATMAP_NOT_MANIA));
                return;
            }

            IBeatmap playableBeatmap;

            try
            {
                playableBeatmap = workingBeatmap.GetPlayableBeatmap(ruleset);
                playableBeatmap.ControlPointInfo = playableBeatmap.ControlPointInfo.DeepClone();
            }
            catch
            {
                viewport.Add(createPlaceholder(EzEditorStrings.PLACEHOLDER_BEATMAP_LOAD_FAILED));
                return;
            }

            if (playableBeatmap.HitObjects.Count == 0)
            {
                viewport.Add(createPlaceholder(EzEditorStrings.PLACEHOLDER_BEATMAP_NOT_LOADED));
                return;
            }

            var root = new ComposePreviewRoot(workingBeatmap, playableBeatmap, ruleset, previewGridBeatDivisor, colourProvider);
            root.OnClockReady = clock => ComposeClock = clock;
            root.OnPreviewAudioControllerReady = controller => previewAudioController = controller;
            viewport.Add(root);
        }

        private RulesetInfo? resolveRulesetForRender(RulesetInfo? ruleset, IWorkingBeatmap? beatmap)
        {
            if (beatmap?.BeatmapInfo.Ruleset is not RulesetInfo beatmapRuleset)
                return ruleset;

            return EzSkinEditorBeatmapPicker.ResolveRulesetForPreview(rulesets, beatmapRuleset, ruleset) ?? ruleset;
        }

        private static OsuSpriteText createPlaceholder(LocalisableString text) => new OsuSpriteText
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Text = text,
            Colour = Color4.White,
        };

        private partial class ComposePreviewRoot : CompositeDrawable
        {
            public Action<EditorClock>? OnClockReady { get; set; }

            public Action<EditorPreviewAudioController>? OnPreviewAudioControllerReady { get; set; }

            public EditorClock EditorClock { get; private set; } = null!;

            private readonly IWorkingBeatmap workingBeatmap;
            private readonly IBeatmap playableBeatmap;
            private readonly RulesetInfo rulesetInfo;
            private readonly BindableBeatDivisor previewGridBeatDivisor;
            private readonly OverlayColourProvider colourProvider;

            private EditorBeatmap editorBeatmap = null!;
            private EditorPreviewAudioController previewAudioController = null!;

            public ComposePreviewRoot(
                IWorkingBeatmap workingBeatmap,
                IBeatmap playableBeatmap,
                RulesetInfo rulesetInfo,
                BindableBeatDivisor previewGridBeatDivisor,
                OverlayColourProvider colourProvider)
            {
                this.workingBeatmap = workingBeatmap;
                this.playableBeatmap = playableBeatmap;
                this.rulesetInfo = rulesetInfo;
                this.previewGridBeatDivisor = previewGridBeatDivisor;
                this.colourProvider = colourProvider;
                RelativeSizeAxes = Axes.Both;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

                var concrete = (WorkingBeatmap)workingBeatmap;

                // LoadTrack() 会换成新实例。音乐控制器仍持有旧实例并继续播放，播放条够不着。
                if (!concrete.TrackLoaded)
                    concrete.LoadTrack();

                if (dependencies.TryGet(out MusicController music))
                    music.Stop();

                previewGridBeatDivisor.SetArbitraryDivisor(concrete.BeatmapInfo.BeatDivisor);

                EditorClock = new EditorClock(playableBeatmap, previewGridBeatDivisor);
                EditorClock.ChangeSource(concrete.Track);
                EditorClock.Stop();

                editorBeatmap = new EditorBeatmap(
                    playableBeatmap,
                    concrete.GetSkin(),
                    concrete.Storyboard,
                    concrete.BeatmapInfo);

                dependencies.Cache(previewGridBeatDivisor);
                dependencies.CacheAs(EditorClock);
                dependencies.CacheAs(editorBeatmap);
                dependencies.CacheAs<IBeatmap>(editorBeatmap);
                dependencies.CacheAs<IBeatSnapProvider>(editorBeatmap);
                dependencies.CacheAs(colourProvider);
                dependencies.CacheAs<IBindable<WorkingBeatmap>>(new Bindable<WorkingBeatmap>(concrete));
                dependencies.CacheAs(previewAudioController = new EditorPreviewAudioController());

                return dependencies;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                var ruleset = rulesetInfo.CreateInstance();
                var composer = ruleset.CreateSkinEditorComposePreview();

                if (composer != null)
                {
                    AddInternal(new EditorSkinProvidingContainer(editorBeatmap).WithChild(new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            previewAudioController,
                            composer,
                        },
                    }));
                    OnPreviewAudioControllerReady?.Invoke(previewAudioController);
                }

                AddInternal(EditorClock);
                AddInternal(new OsuSpriteText
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    Margin = new MarginPadding(12),
                    Text = EzEditorStrings.BEATMAP_EDITOR_COMPOSE_READONLY_WATERMARK,
                    Colour = Color4.White,
                    Font = OsuFont.GetFont(size: 14),
                });

                OnClockReady?.Invoke(EditorClock);
            }
        }
    }
}
