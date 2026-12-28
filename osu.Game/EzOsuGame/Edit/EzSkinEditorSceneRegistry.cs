// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Edit.Scenes;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Visualizer;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select;

namespace osu.Game.EzOsuGame.Edit
{
    public static class EzSkinEditorSceneRegistry
    {
        /// <summary>
        /// Secondary scenes in display order. The order also drives the left scene rail within each group.
        /// </summary>
        public static IReadOnlyList<IEzSkinEditorSceneStrategy> All { get; } = new IEzSkinEditorSceneStrategy[]
        {
            new SongSelectSceneStrategy(),
            new BeatmapPreviewSceneStrategy(),
            new ResultsSceneStrategy(),
            new MusicPlayerSceneStrategy(),
            new GameplaySceneStrategy(),
            new AppearanceSceneStrategy(),
            new StagePanelSceneStrategy(),
            new NoteSceneStrategy(),
            new SkinIniSceneStrategy(),
            new SkinSpecificSceneStrategy(),
            new EditorColouringSceneStrategy(),
        };

        /// <summary>
        /// Top-level groups in scene-bar order.
        /// </summary>
        public static IReadOnlyList<EzEditorSceneGroup> Groups { get; } = new[]
        {
            EzEditorSceneGroup.SongSelect,
            EzEditorSceneGroup.Gameplay,
            EzEditorSceneGroup.BeatmapEditor
        };

        public static IEnumerable<IEzSkinEditorSceneStrategy> ForGroup(EzEditorSceneGroup group) => All.Where(s => s.Group == group);

        public static IEzSkinEditorSceneStrategy Get(EzEditorSceneType sceneType) =>
            All.First(s => s.SceneType == sceneType);

        public static EzEditorSceneGroup GroupOf(EzEditorSceneType sceneType) => Get(sceneType).Group;

        /// <summary>
        /// Whether a scene presents an inserted screen whose skinnable HUD containers can be edited.
        /// Single source for the editor HUD layer's capability check.
        /// </summary>
        public static bool SupportsHudLayer(EzEditorSceneType sceneType) => Get(sceneType).SupportsHudLayer;

        public static EzLayoutRoot LayoutRootOf(EzEditorSceneType sceneType) => Get(sceneType).LayoutRoot;

        public static EzEditorSceneType ResolveCurrentScene(IScreen? currentScreen) => ResolveCurrentScene(currentScreen?.GetType());

        public static EzEditorSceneType ResolveCurrentScene(Type? screenType)
        {
            if (screenType != null && typeof(SoloSongSelect).IsAssignableFrom(screenType))
                return EzEditorSceneType.SongSelectHud;

            // A custom song select screen that owns its own song select HUD is edited as the song select scene.
            if (screenType != null && typeof(IEzCustomSongSelectHudScreen).IsAssignableFrom(screenType))
                return EzEditorSceneType.SongSelectHud;

            if (IsResultsScreen(screenType))
                return EzEditorSceneType.ResultsHud;

            if (screenType != null && typeof(EzVisualizerScreen).IsAssignableFrom(screenType))
                return EzEditorSceneType.MusicPlayerHud;

            if (screenType != null && typeof(Player).IsAssignableFrom(screenType))
                return EzEditorSceneType.GameplayHud;

            return EzEditorSceneType.GameplayHud;
        }

        public static bool IsResultsScreen(Type? screenType) => screenType != null
                                                                 && (typeof(ResultsScreen).IsAssignableFrom(screenType)
                                                                     || typeof(IResultsScreenV2).IsAssignableFrom(screenType));
    }
}
