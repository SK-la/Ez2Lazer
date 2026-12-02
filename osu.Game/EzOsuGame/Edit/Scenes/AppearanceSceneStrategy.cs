// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.Edit.Settings.Sections;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;

namespace osu.Game.EzOsuGame.Edit.Scenes
{
    public class AppearanceSceneStrategy : IEzSkinEditorSceneStrategy
    {
        private EzSkinEditorSettingsGroup[]? sections;
        private StageColumnLayoutSaveFooter? footer;

        public EzEditorSceneType SceneType => EzEditorSceneType.Appearance;

        public EzEditorSceneGroup Group => EzEditorSceneGroup.Gameplay;

        public LocalisableString TabTitle => EzEditorStrings.TAB_APPEARANCE;

        public Drawable Footer => footer ??= new StageColumnLayoutSaveFooter();

        public void ReleaseCachedDrawables()
        {
            sections = null;
            footer = null;
        }

        public IReadOnlyList<EzSkinEditorSettingsGroup> Sections => sections ??= new EzSkinEditorSettingsGroup[]
        {
            new EzSkinEditorTextureSettingsSection(),
            new EzSkinEditorSizeSettingsSection(),
            new EzSkinEditorBaseColourSettingsSection(),
            new EzSkinEditorColumnColourSettingsSection(),
            new EzSkinEditorStageSettingsSection(),
            new EzStageColumnLayoutSettingsSection(),
            new EzSkinEditorSkinScopedSection(),
        };
    }

    internal partial class StageColumnLayoutSaveFooter : Container
    {
        private SaveButton button = null!;
        private EzStageColumnLayoutEditSession session = null!;
        private Action? saveAction;

        public StageColumnLayoutSaveFooter()
        {
            RelativeSizeAxes = Axes.X;
            Height = 40;
        }

        [BackgroundDependencyLoader]
        private void load(EzSkinEditorSidebarActions actions, EzStageColumnLayoutEditSession session, OsuColour colours)
        {
            this.session = session;
            saveAction = actions.SaveStageColumnLayout;

            Child = button = new SaveButton
            {
                Text = EzEditorStrings.STAGE_COLUMN_LAYOUT_SAVE,
                RelativeSizeAxes = Axes.X,
                Height = 40,
            };

            button.BackgroundColour = colours.Green3;
            session.Changed += updateButtonState;
            updateButtonState();
        }

        private void updateButtonState()
        {
            bool enabled = session.IsDirty;
            button.Action = enabled ? saveAction : null;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
                session.Changed -= updateButtonState;

            base.Dispose(isDisposing);
        }

        private partial class SaveButton : OsuButton
        {
            protected override void LoadComplete()
            {
                base.LoadComplete();
                Content.CornerRadius = 5;
            }
        }
    }
}
