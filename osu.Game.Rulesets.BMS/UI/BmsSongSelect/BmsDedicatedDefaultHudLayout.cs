// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Game.EzOsuGame.HUD;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    internal sealed partial class BmsDedicatedHudLayoutContainer
    {
        private readonly Dictionary<Drawable, DefaultPlacement> defaultPlacements = new Dictionary<Drawable, DefaultPlacement>();
        private float lastLayoutWidth;

        /// <summary>
        /// Starts fitting a newly created default layout to narrower viewports.
        /// Components loaded from a saved layout are never tracked.
        /// </summary>
        public void TrackDefaultLayout()
        {
            defaultPlacements.Clear();
            lastLayoutWidth = 0;

            foreach (ISerialisableDrawable component in Components)
            {
                if (component is EzHUDBeatmapTitleWedge or EzHUDNpsProgress or EzHUDChartPreview or BmsGradeLampHudComponent
                    or BmsScoreDataHudComponent or BmsSkillAxisHudComponent or EzHUDRadarPanel or BmsSongSelectTitleHudComponent)
                {
                    var drawable = (Drawable)component;
                    defaultPlacements[drawable] = new DefaultPlacement(drawable);
                }
            }
        }

        protected override void Update()
        {
            base.Update();

            if (defaultPlacements.Count == 0 || !ComponentsLoaded)
                return;

            float? placedWidth = null;

            foreach (Drawable component in defaultPlacements.Keys)
            {
                if (component.Parent != null)
                {
                    placedWidth = component.Parent.DrawWidth;
                    break;
                }
            }

            float width = placedWidth ?? 0;

            foreach (DefaultPlacement placement in defaultPlacements.Values)
            {
                if (!placement.Customised && !placement.Applied.Matches(placement.Component))
                    placement.Customised = true;
            }

            if (width <= 0 || width == lastLayoutWidth)
                return;

            lastLayoutWidth = width;

            if (width >= BmsSongSelectShell.REFERENCE_WIDTH - 1)
            {
                foreach (DefaultPlacement placement in defaultPlacements.Values)
                {
                    if (placement.Customised)
                        continue;

                    placement.Original.Apply(placement.Component);
                    placement.Applied = new TransformState(placement.Component);
                }

                return;
            }

            const float gap = BmsSongSelectShell.HUD_GAP;
            float right = width * (1 - BmsSongSelectShell.LIST_WIDTH);
            float ratio = width / BmsSongSelectShell.REFERENCE_WIDTH;

            float upperWidth = floorToGrid(BmsSongSelectShell.TITLE_WEDGE_WIDTH * ratio);
            float previewWidth = floorToGrid(BmsSongSelectShell.CHART_PREVIEW_WIDTH * ratio);
            float middleX = upperWidth + gap;
            float bottomX = previewWidth + gap;

            float radarWidth = BmsSongSelectShell.RADAR_BASE_SIZE * BmsSongSelectShell.RADAR_SCALE;
            float analysisAvailable = right - gap - bottomX;
            float analysisScale = Math.Clamp((analysisAvailable - gap) / (BmsSongSelectShell.ANALYSIS_PANEL_WIDTH + radarWidth), 0.1f, 1f);
            float radarX = bottomX + BmsSongSelectShell.ANALYSIS_PANEL_WIDTH * analysisScale + gap;

            foreach (DefaultPlacement placement in defaultPlacements.Values)
            {
                if (placement.Customised)
                    continue;

                Drawable d = placement.Component;
                placement.Original.Apply(d);

                switch (d)
                {
                    case EzHUDBeatmapTitleWedge:
                        d.Width = upperWidth;
                        break;

                    case EzHUDNpsProgress:
                        d.Width = upperWidth / d.Scale.X;
                        break;

                    case BmsGradeLampHudComponent:
                        d.X = middleX;
                        d.Width = Math.Min(d.Width, Math.Max(0, (right - gap - middleX) / width));
                        break;

                    case EzHUDChartPreview:
                        d.Width = previewWidth;
                        break;

                    case BmsScoreDataHudComponent:
                        d.X = bottomX;
                        d.Width = Math.Min(d.Width, Math.Max(0, (right - gap - bottomX) / width));
                        break;

                    case BmsSkillAxisHudComponent:
                        d.Scale = new Vector2(analysisScale);
                        d.X = bottomX + BmsSongSelectShell.ANALYSIS_PANEL_WIDTH * analysisScale / 2 - width / 2;
                        break;

                    case EzHUDRadarPanel:
                        d.Scale = new Vector2(BmsSongSelectShell.RADAR_SCALE * analysisScale);
                        d.X = radarX + radarWidth * analysisScale / 2 - width / 2;
                        break;

                    case BmsSongSelectTitleHudComponent:
                        // Keep the title strip clear of the title wedge when the available space is narrower.
                        float titleLeft = Math.Max(width / 2 - BmsSongSelectShell.TITLE_WIDTH * width, middleX);
                        d.Width = Math.Max(0, (width / 2 - titleLeft) / width);
                        break;
                }

                placement.Applied = new TransformState(d);
            }
        }

        private static float floorToGrid(float value) => MathF.Floor(value / 4) * 4;

        private sealed class DefaultPlacement
        {
            public readonly Drawable Component;
            public readonly TransformState Original;
            public TransformState Applied;
            public bool Customised;

            public DefaultPlacement(Drawable component)
            {
                Component = component;
                Original = new TransformState(component);
                Applied = Original;
            }
        }

        private readonly struct TransformState
        {
            private readonly Anchor anchor;
            private readonly Anchor origin;
            private readonly Vector2 position;
            private readonly Vector2 size;
            private readonly Vector2 scale;
            private readonly float rotation;

            public TransformState(Drawable d)
            {
                anchor = d.Anchor;
                origin = d.Origin;
                position = d.Position;
                size = d.Size;
                scale = d.Scale;
                rotation = d.Rotation;
            }

            public bool Matches(Drawable d) =>
                d.Anchor == anchor && d.Origin == origin && d.Position == position && d.Scale == scale && d.Rotation == rotation
                && (d is EzHUDRadarPanel || d.Size == size);

            public void Apply(Drawable d)
            {
                d.Anchor = anchor;
                d.Origin = origin;
                d.Position = position;
                d.Scale = scale;
                d.Rotation = rotation;

                if (d is not EzHUDRadarPanel)
                    d.Size = size;
            }
        }
    }
}
