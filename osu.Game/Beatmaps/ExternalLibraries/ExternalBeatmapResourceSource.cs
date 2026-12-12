// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.IO.Stores;

namespace osu.Game.Beatmaps.ExternalLibraries
{
    /// <summary>
    /// Supplies resource stores for external library content that does not live on disk.
    /// Implementations recognise one or more content-root values and return a store covering
    /// the chart file and all assets that root references.
    /// </summary>
    public interface IExternalBeatmapResourceSource
    {
        bool TryCreateStore(string contentRoot, out IResourceStore<byte[]> store);
    }

    /// <summary>
    /// Marks an external resource store as the authoritative source for its content root.
    /// Consumers must not fall back to unrelated disk or Realm resources after a miss.
    /// </summary>
    public interface IAuthoritativeExternalBeatmapResourceStore : IResourceStore<byte[]>
    {
    }

    /// <summary>
    /// Process-wide registry consulted before falling back to <see cref="ExternalBeatmapFileStore"/>.
    /// Keeps osu.Game independent of ruleset assemblies that provide virtual libraries.
    /// </summary>
    public static class ExternalBeatmapResourceSourceRegistry
    {
        private static readonly object syncRoot = new object();
        private static readonly List<IExternalBeatmapResourceSource> sources = new List<IExternalBeatmapResourceSource>();

        public static void Register(IExternalBeatmapResourceSource source)
        {
            ArgumentNullException.ThrowIfNull(source);

            lock (syncRoot)
            {
                if (!sources.Contains(source))
                    sources.Add(source);
            }
        }

        public static void Unregister(IExternalBeatmapResourceSource source)
        {
            lock (syncRoot)
                sources.Remove(source);
        }

        public static IResourceStore<byte[]>? TryCreateStore(string contentRoot)
        {
            IExternalBeatmapResourceSource[] snapshot;

            lock (syncRoot)
                snapshot = sources.ToArray();

            foreach (IExternalBeatmapResourceSource source in snapshot)
            {
                if (source.TryCreateStore(contentRoot, out IResourceStore<byte[]> store))
                    return store;
            }

            return null;
        }
    }
}
