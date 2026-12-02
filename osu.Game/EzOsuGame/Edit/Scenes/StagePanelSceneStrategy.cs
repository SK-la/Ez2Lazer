// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.Localization;

namespace osu.Game.EzOsuGame.Edit.Scenes
{
    public sealed class StagePanelSceneStrategy : IEzSkinEditorSceneStrategy
    {
        public EzEditorSceneType SceneType => EzEditorSceneType.Panel;

        public EzEditorSceneGroup Group => EzEditorSceneGroup.Gameplay;

        public LocalisableString TabTitle => EzEditorStrings.TAB_PANEL;

        public bool IsAvailable => false;

        public IReadOnlyList<EzSkinEditorSettingsGroup> Sections => Array.Empty<EzSkinEditorSettingsGroup>();

        public void ReleaseCachedDrawables()
        {
        }
    }
}
