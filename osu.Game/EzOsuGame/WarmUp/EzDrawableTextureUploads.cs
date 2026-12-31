// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Testing;

namespace osu.Game.EzOsuGame.WarmUp
{
    /// <summary>
    /// Collects gameplay textures from a drawable tree and reports whether GPU upload has finished.
    /// </summary>
    public static class EzDrawableTextureUploads
    {
        public static bool AllComplete(Drawable root)
        {
            foreach (var texture in collect(root))
            {
                if (!texture.UploadComplete)
                    return false;
            }

            return true;
        }

        public static List<Texture> Collect(Drawable root) => collect(root);

        private static List<Texture> collect(Drawable root)
        {
            var textures = new List<Texture>();

            if (root is Sprite selfSprite && selfSprite.Texture != null)
                textures.Add(selfSprite.Texture);

            if (root is not CompositeDrawable composite)
                return textures;

            foreach (var sprite in composite.ChildrenOfType<Sprite>())
            {
                if (sprite.Texture != null)
                    textures.Add(sprite.Texture);
            }

            foreach (var animation in composite.ChildrenOfType<TextureAnimation>())
            {
                foreach (var frame in animation.ChildrenOfType<Sprite>())
                {
                    if (frame.Texture != null)
                        textures.Add(frame.Texture);
                }
            }

            return textures;
        }
    }
}
