// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osuTK;

namespace osu.Game.Overlays.SkinEditor
{
    /// <summary>
    /// Temporary previous/next page arrows for paginated skin-editor targets.
    /// Hidden unless the bound target currently exposes at least two pages.
    /// </summary>
    public partial class SkinEditorPageNavigation : FillFlowContainer
    {
        public const string PREVIOUS_BUTTON_NAME = "Previous results page";
        public const string NEXT_BUTTON_NAME = "Next results page";

        private readonly EzSceneBarButton previousButton;
        private readonly EzSceneBarButton nextButton;

        private ISkinEditorPaginatedTarget? target;

        public SkinEditorPageNavigation()
        {
            AutoSizeAxes = Axes.X;
            RelativeSizeAxes = Axes.Y;
            Direction = FillDirection.Horizontal;
            Spacing = new Vector2(EzUIStyleV1.SCENE_BAR_BUTTON_SPACING, 0);

            Children = new Drawable[]
            {
                previousButton = createArrowButton(PREVIOUS_BUTTON_NAME, EzEditorStrings.TOOLBAR_PREVIOUS_PAGE, goToPreviousPage),
                nextButton = createArrowButton(NEXT_BUTTON_NAME, EzEditorStrings.TOOLBAR_NEXT_PAGE, goToNextPage),
            };

            hideButtons();
        }

        public void Bind(ISkinEditorPaginatedTarget? nextTarget)
        {
            target = nextTarget;
            refresh();
        }

        protected override void Update()
        {
            base.Update();
            refresh();
        }

        private void goToPreviousPage()
        {
            if (target == null)
                return;

            target.GoToSkinEditorPage(target.SkinEditorCurrentPage.Value - 1);
            refresh();
        }

        private void goToNextPage()
        {
            if (target == null)
                return;

            target.GoToSkinEditorPage(target.SkinEditorCurrentPage.Value + 1);
            refresh();
        }

        private void refresh()
        {
            int pageCount = target?.SkinEditorPageCount ?? 0;

            if (target == null || pageCount < 2)
            {
                hideButtons();
                return;
            }

            int currentPage = Math.Clamp(target.SkinEditorCurrentPage.Value, 0, pageCount - 1);

            previousButton.Show();
            nextButton.Show();
            previousButton.Enabled.Value = currentPage > 0;
            nextButton.Enabled.Value = currentPage < pageCount - 1;
        }

        private void hideButtons()
        {
            previousButton.Hide();
            nextButton.Hide();
            previousButton.Enabled.Value = false;
            nextButton.Enabled.Value = false;
        }

        private static EzSceneBarButton createArrowButton(string name, LocalisableString text, Action action) => new EzSceneBarButton
        {
            Name = name,
            Text = text,
            Width = 36,
            TextMargin = new MarginPadding { Horizontal = 4 },
            Action = action,
        };
    }
}
