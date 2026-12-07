// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.IO.Stores;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    internal sealed class BmsBackbeatResourceStore : IResourceStore<byte[]>
    {
        private static readonly string[] audio_extensions = { ".wav", ".ogg", ".mp3", ".flac" };
        private static readonly string[] background_stems = { "stagefile", "stage", "bg", "backbmp", "back" };
        private static readonly string[] image_extensions = { ".png", ".jpg", ".jpeg", ".bmp" };

        private readonly BmsBackbeatStoreRepository repository;
        private readonly string bundleId;
        private readonly string[] resourcePaths;
        private readonly Dictionary<string, string> pathLookup;

        public BmsBackbeatResourceStore(BmsBackbeatStoreRepository repository, string bundleId)
        {
            this.repository = repository;
            this.bundleId = bundleId;
            resourcePaths = repository.GetAssetPaths(bundleId).ToArray();
            pathLookup = buildPathLookup(resourcePaths);
        }

        public IEnumerable<string> GetAvailableResources() => resourcePaths;

        public byte[] Get(string name)
        {
            using Stream? stream = GetStream(name);

            if (stream == null)
                return null!;

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        public async Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using Stream? stream = GetStream(name);

            if (stream == null)
                return null!;

            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
            return memory.ToArray();
        }

        public Stream? GetStream(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            string? resolved = ResolvePath(name);
            return resolved == null ? null : repository.TryOpenAsset(bundleId, resolved);
        }

        public string? ResolvePath(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return resolvePath(name);
        }

        public string? ResolveBackground(string? declaredPath)
        {
            if (!string.IsNullOrWhiteSpace(declaredPath) && ResolvePath(declaredPath) is { } declared)
                return declared;

            foreach (string stem in background_stems)
            {
                foreach (string extension in image_extensions)
                {
                    string? candidate = resourcePaths.FirstOrDefault(path =>
                    {
                        string fileName = Path.GetFileName(path);
                        return fileName.Contains(stem, StringComparison.OrdinalIgnoreCase)
                               && fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
                    });

                    if (candidate != null)
                        return candidate;
                }
            }

            return null;
        }

        public void Dispose()
        {
        }

        private string? resolvePath(string name)
        {
            string normalised = normalisePath(name);

            if (pathLookup.TryGetValue(normalised, out string? exact))
                return exact;

            string fileName = Path.GetFileName(normalised);

            if (string.IsNullOrEmpty(fileName))
                return null;

            if (pathLookup.TryGetValue(fileName, out string? byFileName))
                return byFileName;

            string baseName = Path.GetFileNameWithoutExtension(fileName);

            if (pathLookup.TryGetValue(baseName, out string? byBaseName))
                return byBaseName;

            foreach (string extension in audio_extensions)
            {
                if (pathLookup.TryGetValue(baseName + extension, out string? byExtension))
                    return byExtension;
            }

            return resourcePaths.FirstOrDefault(path => string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase));
        }

        private static Dictionary<string, string> buildPathLookup(IEnumerable<string> paths)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string rawPath in paths)
            {
                string path = normalisePath(rawPath);
                result.TryAdd(path, path);
                result.TryAdd(Path.GetFileName(path), path);
                result.TryAdd(Path.GetFileNameWithoutExtension(path), path);
            }

            return result;
        }

        private static string normalisePath(string path)
        {
            string normalised = path.Trim().Replace('\\', '/');

            while (normalised.StartsWith("./", StringComparison.Ordinal))
                normalised = normalised[2..];

            return normalised;
        }
    }
}
