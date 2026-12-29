// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace osu.Game.Rulesets.BMS.Audio
{
    /// <summary>
    /// A downloaded Backbeat file that has been validated but has not been installed.
    /// Creating one never writes to the Backbeat store.
    /// </summary>
    public sealed record BackbeatUninstalledBundle(string BundleId, string Filename, string Description, byte[] ChartBytes, IReadOnlyDictionary<string, string> Assets);

    /// <summary>
    /// Pure HTTP download/validation client for Backbeat data servers and collection endpoints.
    /// It does not install files or mutate the Backbeat store.
    /// </summary>
    public sealed class BackbeatHttpClient : IDisposable
    {
        private const long max_bundle_json_bytes = 64L * 1024 * 1024;
        private const long max_chart_bytes = BackbeatLimits.MAX_CHART_BYTES;
        private const long max_asset_bytes = BackbeatLimits.MAX_ASSET_BYTES;
        private readonly HttpClient http;
        private readonly bool ownsClient;

        public BackbeatHttpClient(HttpMessageHandler handler)
        {
            http = new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromMinutes(3) };
            ownsClient = true;
        }

        public BackbeatHttpClient(HttpClient? httpClient = null)
        {
            http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            ownsClient = httpClient == null;
        }

        public async Task<BackbeatUninstalledBundle> DownloadBundleAsync(Uri serverBase, string bundleId, CancellationToken cancellationToken = default)
        {
            validateBundleId(bundleId);
            Uri uri = new Uri(ensureTrailingSlash(serverBase) + $"bundles/{bundleId}");
            using HttpResponseMessage response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is > max_bundle_json_bytes)
                throw new InvalidDataException("Backbeat bundle response exceeds the supported limit.");

            Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var _ = responseStream.ConfigureAwait(false);
            byte[] jsonBytes = await readLimitedAsync(responseStream, max_bundle_json_bytes, cancellationToken).ConfigureAwait(false);
            using JsonDocument document = JsonDocument.Parse(jsonBytes);
            JsonElement root = document.RootElement;
            ensureProperties(root, "filename", "assets", "desc", "chart");
            string filename = requiredString(root, "filename");
            string description = requiredString(root, "desc");
            string encodedChart = requiredString(root, "chart");
            IReadOnlyDictionary<string, string> assets = parseAssetMap(root.GetProperty("assets"));

            byte[] compressed;

            try
            {
                compressed = Convert.FromBase64String(encodedChart);
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException("Backbeat chart field is not valid base64.", ex);
            }

            if (compressed.LongLength > BackbeatLimits.MAX_COMPRESSED_CHART_BYTES)
                throw new InvalidDataException("Backbeat compressed chart exceeds the supported limit.");

            byte[] chart = decompressLimited(compressed, max_chart_bytes);
            string actualBundleId = computeBundleId(filename, chart, assets);
            if (!string.Equals(actualBundleId, bundleId, StringComparison.Ordinal))
                throw new InvalidDataException($"Downloaded bundle ID mismatch: expected {bundleId}, got {actualBundleId}.");

            return new BackbeatUninstalledBundle(bundleId, filename, description, chart, assets);
        }

        public async Task<byte[]> DownloadAssetAsync(Uri serverBase, string sha256, CancellationToken cancellationToken = default)
        {
            validateSha256(sha256);
            Uri uri = new Uri(ensureTrailingSlash(serverBase) + $"assets/{sha256}");
            using HttpResponseMessage response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is > max_asset_bytes)
                throw new InvalidDataException("Backbeat asset response exceeds the supported limit.");

            Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var _ = responseStream.ConfigureAwait(false);
            byte[] bytes = await readLimitedAsync(responseStream, max_asset_bytes, cancellationToken).ConfigureAwait(false);
            if (!matchesSha256(bytes, sha256))
                throw new InvalidDataException("Downloaded Backbeat asset SHA-256 did not match its requested ID.");

            return bytes;
        }

        public async Task<BackbeatCollectionDocument> DownloadCollectionAsync(Uri collectionUrl, CancellationToken cancellationToken = default)
        {
            Uri headerUri = new Uri(ensureTrailingSlash(collectionUrl) + "header.json");
            using HttpResponseMessage headerResponse = await http.GetAsync(headerUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            headerResponse.EnsureSuccessStatusCode();
            byte[] headerBytes = await readResponseLimitedAsync(headerResponse, 1024 * 1024, cancellationToken).ConfigureAwait(false);
            using JsonDocument headerDocument = JsonDocument.Parse(headerBytes);
            JsonElement header = headerDocument.RootElement;
            string kind = requiredString(header, "kind");
            string timestamp = requiredString(header, "timestamp");
            if (!DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                throw new InvalidDataException("Backbeat collection timestamp is invalid.");

            string extension = kind switch
            {
                "table" => BmsFileExtensions.BACKBEAT_TABLE,
                "pack" => BmsFileExtensions.BACKBEAT_PACK,
                "course" => BmsFileExtensions.BACKBEAT_COURSE,
                _ => throw new InvalidDataException($"Unsupported Backbeat collection kind '{kind}'."),
            };

            Uri dataUri = new Uri(ensureTrailingSlash(collectionUrl) + $"data.{extension}");
            using HttpResponseMessage dataResponse = await http.GetAsync(dataUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            dataResponse.EnsureSuccessStatusCode();
            byte[] data = await readResponseLimitedAsync(dataResponse, max_bundle_json_bytes, cancellationToken).ConfigureAwait(false);

            using (JsonDocument.Parse(data))
            {
            }

            return new BackbeatCollectionDocument(collectionUrl, kind, timestamp, data);
        }

        public void Dispose()
        {
            if (ownsClient)
                http.Dispose();
        }

        private static byte[] decompressLimited(byte[] compressed, long limit)
        {
            using var input = new MemoryStream(compressed, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            return readLimited(gzip, limit);
        }

        private static async Task<byte[]> readResponseLimitedAsync(HttpResponseMessage response, long maxBytes, CancellationToken cancellationToken)
        {
            if (response.Content.Headers.ContentLength is long length && length > maxBytes)
                throw new InvalidDataException("Backbeat response exceeds the supported limit.");

            Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var _ = stream.ConfigureAwait(false);
            return await readLimitedAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<byte[]> readLimitedAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
        {
            using var output = new MemoryStream(64 * 1024);
            byte[] buffer = new byte[64 * 1024];
            long total = 0;

            while (true)
            {
                int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    return output.ToArray();

                total += read;
                if (total > maxBytes)
                    throw new InvalidDataException("Backbeat response exceeds the supported limit.");

                output.Write(buffer, 0, read);
            }
        }

        private static byte[] readLimited(Stream stream, long maxBytes)
        {
            using var output = new MemoryStream(64 * 1024);
            byte[] buffer = new byte[64 * 1024];
            long total = 0;

            while (true)
            {
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read == 0)
                    return output.ToArray();

                total += read;
                if (total > maxBytes)
                    throw new InvalidDataException("Backbeat chart expanded beyond the supported limit.");

                output.Write(buffer, 0, read);
            }
        }

        private static IReadOnlyDictionary<string, string> parseAssetMap(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Backbeat assets must be an object.");

            var result = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (JsonProperty property in value.EnumerateObject())
            {
                string path = property.Name;
                string sha256 = property.Value.GetString() ?? throw new InvalidDataException("Backbeat asset hash must be a string.");
                validateRelativeAssetPath(path);
                validateSha256(sha256);
                if (!result.TryAdd(path, sha256))
                    throw new InvalidDataException("Backbeat assets contain a duplicate path.");
            }

            return result;
        }

        private static string computeBundleId(string filename, byte[] chart, IReadOnlyDictionary<string, string> assets)
        {
            byte[] filenameBytes = Encoding.UTF8.GetBytes(filename);
            using var frame = new MemoryStream();
            frame.Write("b1"u8);
            writeLengthPrefixed(frame, filenameBytes);
            frame.Write(SHA256.HashData(chart));
            writeUInt32(frame, checked((uint)assets.Count));

            foreach ((string path, string hash) in assets.OrderBy(pair => Encoding.UTF8.GetBytes(pair.Key), ByteArrayComparer.INSTANCE))
            {
                writeLengthPrefixed(frame, Encoding.UTF8.GetBytes(path));
                frame.Write(Convert.FromHexString(hash));
            }

            return "b-" + Convert.ToHexString(SHA256.HashData(frame.ToArray())).ToLowerInvariant();
        }

        private static void writeLengthPrefixed(Stream stream, byte[] data)
        {
            writeUInt32(stream, checked((uint)data.Length));
            stream.Write(data);
        }

        private static void writeUInt32(Stream stream, uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            stream.Write(bytes);
        }

        private static void ensureProperties(JsonElement root, params string[] required)
        {
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Backbeat bundle must be a JSON object.");

            var properties = root.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);

            foreach (string name in required)
            {
                if (!properties.Contains(name))
                    throw new InvalidDataException($"Backbeat bundle is missing '{name}'.");
            }

            if (properties.Count != required.Length)
                throw new InvalidDataException("Backbeat bundle contains unknown fields.");
        }

        private static string requiredString(JsonElement root, string name)
        {
            if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"Backbeat field '{name}' must be a string.");

            return value.GetString()!;
        }

        private static string ensureTrailingSlash(Uri uri)
        {
            if (!uri.IsAbsoluteUri || uri.Scheme is not ("http" or "https"))
                throw new ArgumentException("Backbeat URLs must be absolute HTTP(S) URIs.", nameof(uri));

            string text = uri.AbsoluteUri;
            return text.EndsWith('/') ? text : text + '/';
        }

        private static void validateBundleId(string value)
        {
            if (!Regex.IsMatch(value, "^b-[a-f0-9]{64}$", RegexOptions.CultureInvariant))
                throw new ArgumentException("Invalid Backbeat bundle ID.", nameof(value));
        }

        private static void validateSha256(string value)
        {
            if (!Regex.IsMatch(value, "^[a-f0-9]{64}$", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Invalid Backbeat SHA-256.");
        }

        private static void validateRelativeAssetPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.StartsWith('/') || path.Contains('\\') || path.Contains('\0') || Path.IsPathRooted(path)
                || path.Split('/').Any(segment => segment is "" or "." or ".."))
                throw new InvalidDataException("Backbeat asset path is not a normalized relative path.");
        }

        private static bool matchesSha256(ReadOnlySpan<byte> bytes, string hash)
            => CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(hash));

        private sealed class ByteArrayComparer : IComparer<byte[]>
        {
            public static readonly ByteArrayComparer INSTANCE = new ByteArrayComparer();
            public int Compare(byte[]? x, byte[]? y) => x == null ? y == null ? 0 : -1 : y == null ? 1 : x.AsSpan().SequenceCompareTo(y);
        }
    }

    /// <summary>
    /// Collection bytes downloaded and validated from a Backbeat collection endpoint. No local install
    /// or persistent store mutation is performed.
    /// </summary>
    public sealed record BackbeatCollectionDocument(Uri Url, string Kind, string Timestamp, byte[] JsonBytes);
}
