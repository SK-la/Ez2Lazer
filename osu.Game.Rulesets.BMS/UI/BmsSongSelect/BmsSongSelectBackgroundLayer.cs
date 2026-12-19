// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Rulesets.BMS.Beatmaps;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Blurred and dimmed chart artwork used as the ambient Raja background.
    /// Hidden when the selected chart has no image so the regular screen background shows through.
    /// </summary>
    public partial class BmsSongSelectBackgroundLayer : CompositeDrawable
    {
        private const float blur_sigma = 22f;
        private const float dim_opacity = 0.44f;

        private readonly Sprite sprite;

        public BmsSongSelectBackgroundLayer()
        {
            RelativeSizeAxes = Axes.Both;
            Alpha = 0;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new BufferedContainer(cachedFrameBuffer: true)
                    {
                        RelativeSizeAxes = Axes.Both,
                        RedrawOnScale = false,
                        BlurSigma = new Vector2(blur_sigma),
                        Child = sprite = new Sprite
                        {
                            RelativeSizeAxes = Axes.Both,
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            FillMode = FillMode.Fill,
                        },
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Black.Opacity(dim_opacity),
                    },
                },
            };
        }

        public void SetFromWorking(BMSWorkingBeatmap? working) => SetTexture(working?.GetBackground());

        public void SetTexture(Texture? texture)
        {
            if (texture == null)
            {
                ClearChart();
                return;
            }

            sprite.Texture = texture;
            this.FadeIn(400, Easing.OutQuint);
        }

        public void ClearChart() => this.FadeOut(250, Easing.OutQuint);
    }
}
