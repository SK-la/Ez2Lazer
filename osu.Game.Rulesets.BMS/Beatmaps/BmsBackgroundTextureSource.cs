// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Textures;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Holds a resolved background texture store/key pair so every consumer can acquire its own
    /// reference-counted <see cref="Texture"/> wrapper. Sprites dispose the texture they are given,
    /// so sharing a single wrapper between multiple sprites (or caching it) would release the
    /// underlying native texture while another sprite is still drawing it.
    /// </summary>
    public sealed class BmsBackgroundTextureSource
    {
        private readonly LargeTextureStore store;
        private readonly string key;
        private Texture? warmTexture;
        private bool prepared;

        internal BmsBackgroundTextureSource(LargeTextureStore store, string key)
        {
            this.store = store;
            this.key = key;
        }

        public string Key => key;

        public bool HasTexture => warmTexture != null;

        /// <summary>
        /// Decodes/prepares the texture once. Call from a background thread so UI consumers can
        /// acquire cached reference-counted wrappers without decoding on the update thread.
        /// </summary>
        public Texture? Prepare()
        {
            if (!prepared)
            {
                prepared = true;
                warmTexture = store.Get(key);
            }

            return warmTexture;
        }

        /// <summary>
        /// Returns an independent reference-counted wrapper for a sprite to own and dispose.
        /// The caller must not use the same wrapper for more than one sprite.
        /// </summary>
        public Texture? Acquire()
        {
            if (!prepared)
                Prepare();

            return warmTexture == null ? null : store.Get(key);
        }
    }
}
