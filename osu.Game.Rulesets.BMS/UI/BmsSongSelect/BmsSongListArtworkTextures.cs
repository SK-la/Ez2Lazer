// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Texture cache for dedicated song-list artwork, owned by the song-select shell.
    /// <see cref="LargeTextureStore"/> hands out reference-counted wrappers and releases the GPU texture
    /// when the last sprite using it is disposed, so scrolling a large library does not keep every
    /// banner that has been shown. The store is tied to the renderer that created those textures and
    /// is disposed with the shell.
    /// </summary>
    internal sealed class BmsSongListArtworkTextures : IDisposable
    {
        private readonly LargeTextureStore store;
        private readonly Lock storeLock = new Lock();
        private bool disposed;

        public BmsSongListArtworkTextures(IRenderer renderer)
        {
            store = new LargeTextureStore(renderer, new TextureLoaderStore(new AbsoluteFileStore()));
        }

        /// <summary>
        /// Loads the artwork at an absolute path, or returns another reference to the texture already loaded for it.
        /// Each returned texture must be disposed by its consumer, which <see cref="osu.Framework.Graphics.Sprites.Sprite"/> does.
        /// Returns null after <see cref="Dispose"/>.
        /// <see cref="Get"/> runs on background loader threads while <see cref="Dispose"/> runs on the update thread,
        /// so both take the same lock and a load can neither use nor outlive a disposed store.
        /// </summary>
        public Texture? Get(string path)
        {
            lock (storeLock)
            {
                if (disposed)
                    return null;

                try
                {
                    return store.Get(path);
                }
                catch
                {
                    return null;
                }
            }
        }

        public void Dispose()
        {
            lock (storeLock)
            {
                if (disposed)
                    return;

                disposed = true;
                store.Dispose();
            }
        }

        /// <summary>
        /// Opens artwork by its absolute file path. Song folders are unrelated roots, so the lookup name is the full path.
        /// </summary>
        private sealed class AbsoluteFileStore : IResourceStore<byte[]>
        {
            public byte[] Get(string name)
            {
                using Stream? stream = GetStream(name);

                if (stream == null)
                    return null!;

                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return memory.ToArray();
            }

            public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(Get(name));
            }

            public Stream? GetStream(string name)
            {
                if (string.IsNullOrWhiteSpace(name))
                    return null;

                try
                {
                    return File.Exists(name) ? File.OpenRead(name) : null;
                }
                catch
                {
                    return null;
                }
            }

            public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

            public void Dispose()
            {
            }
        }
    }
}