// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Results HUD graph host with a shared card background and a serialised visibility switch.
    /// </summary>
    public abstract partial class EzResultsGraphComponent : EzResultsAnalysisComponent
    {
        public const float DEFAULT_WIDTH = 480;
        public const float DEFAULT_HEIGHT = 220;

        [SettingSource("Show Background")]
        public BindableBool ShowBackground { get; } = new BindableBool(true);

        private readonly EzResultsGraphPanel panel;
        private readonly Container contentHost;

        protected EzResultsGraphComponent()
        {
            Width = DEFAULT_WIDTH;
            Height = DEFAULT_HEIGHT;
            Masking = true;

            InternalChildren = new Drawable[]
            {
                panel = new EzResultsGraphPanel(),
                contentHost = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
            };

            ShowBackground.BindValueChanged(visible => panel.BackgroundVisible = visible.NewValue, true);
        }

        protected override void ShowDataUnavailable()
        {
            if (IsLayoutEditorPreview)
            {
                ShowPreviewFallback();
                return;
            }

            ClearContent();
            ShowUnavailable();
        }

        protected override void ShowUnavailable()
        {
            if (IsLayoutEditorPreview)
                ShowPreviewFallback();
        }

        protected override void ClearContent()
        {
            contentHost.Clear(true);
        }

        protected override void ReplaceContent(Drawable content)
        {
            ClearContent();
            contentHost.Add(content);
        }

        protected static Container WrapPlot(Drawable content)
        {
            content.RelativeSizeAxes = Axes.Both;

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(EzResultsGraphPanel.PLOT_PADDING),
                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Vertical = EzResultsGraphPanel.PLOT_VERTICAL_PADDING },
                    Child = content,
                },
            };
        }
    }
}
