// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatHttpClientTest
    {
        [Test]
        public async Task TestBundleDownloadValidatesBundleIdAndReturnsUninstalledBytes()
        {
            byte[] chart = Encoding.UTF8.GetBytes("#TITLE Downloaded\n");
            const string filename = "downloaded.bms";
            byte[] assetsFrame = Array.Empty<byte>();
            string bundleId = computeBundleId(filename, chart, assetsFrame);
            string json = $$"""
                            {"filename":"{{filename}}","assets":{},"desc":"Downloaded chart","chart":"{{Convert.ToBase64String(gzip(chart))}}"}
                            """;

            using var handler = new FakeHandler(_ => json);
            using var http = new HttpClient(handler);
            using var client = new BackbeatHttpClient(http);
            BackbeatUninstalledBundle result = await client.DownloadBundleAsync(new Uri("https://data.test/"), bundleId).ConfigureAwait(false);

            Assert.That(result.BundleId, Is.EqualTo(bundleId));
            Assert.That(result.ChartBytes, Is.EqualTo(chart));
            Assert.That(result.Description, Is.EqualTo("Downloaded chart"));
        }

        [Test]
        public void TestBundleDownloadRejectsIdMismatch()
        {
            const string json = "{\"filename\":\"x.bms\",\"assets\":{},\"desc\":\"x\",\"chart\":\"H4sIAAAAAAAC/8tIzcnJBwCGphA2BQAAAA==\"}";
            Assert.ThrowsAsync<InvalidDataException>(async () =>
            {
                using var handler = new FakeHandler(_ => json);
                using var http = new HttpClient(handler);
                using var client = new BackbeatHttpClient(http);

                await client.DownloadBundleAsync(new Uri("https://data.test/"), "b-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa").ConfigureAwait(false);
            });
        }

        [Test]
        public void TestBundleDownloadRejectsInvalidGzipChart()
        {
            string invalidCompressedChart = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 });
            string json = $$"""
                          {"filename":"broken.bms","assets":{},"desc":"Broken chart","chart":"{{invalidCompressedChart}}"}
                          """;
            Assert.ThrowsAsync<InvalidDataException>(async () =>
            {
                using var handler = new FakeHandler(_ => json);
                using var http = new HttpClient(handler);
                using var client = new BackbeatHttpClient(http);

                await client.DownloadBundleAsync(
                    new Uri("https://data.test/"),
                    "b-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa").ConfigureAwait(false);
            });
        }

        [Test]
        public async Task TestAssetDownloadValidatesSha256()
        {
            byte[] asset = { 9, 8, 7, 6 };
            string hash = Convert.ToHexString(SHA256.HashData(asset)).ToLowerInvariant();
            using var client = new BackbeatHttpClient(new HttpClient(new FakeHandler(_ => string.Empty, _ => asset)));

            Assert.That(await client.DownloadAssetAsync(new Uri("https://data.test"), hash).ConfigureAwait(false), Is.EqualTo(asset));
        }

        [Test]
        public void TestAssetDownloadRejectsBadSha256()
        {
            Assert.ThrowsAsync<InvalidDataException>(async () =>
            {
                using var client = new BackbeatHttpClient(new HttpClient(new FakeHandler(_ => string.Empty, _ => new byte[] { 1, 2, 3 })));
                await client.DownloadAssetAsync(new Uri("https://data.test"), new string('a', 64)).ConfigureAwait(false);
            });
        }

        [Test]
        public async Task TestCollectionDownloadUsesHeaderKindAndDoesNotInstall()
        {
            var handler = new FakeHandler(uri => uri.EndsWith("header.json", StringComparison.Ordinal)
                ? "{\"timestamp\":\"2026-10-01T00:00:00Z\",\"kind\":\"pack\"}"
                : "{\"name\":\"Demo\",\"gamemode\":\"bms-7k\",\"updated\":\"2026-10-01T00:00:00Z\",\"tags\":{},\"assets\":{},\"bundles\":[]}");
            using var client = new BackbeatHttpClient(new HttpClient(handler));

            BackbeatCollectionDocument result = await client.DownloadCollectionAsync(new Uri("https://collections.test/packs/demo")).ConfigureAwait(false);

            Assert.That(result.Kind, Is.EqualTo("pack"));
            Assert.That(Encoding.UTF8.GetString(result.JsonBytes), Does.Contain("Demo"));
            Assert.That(handler.Requests, Is.EqualTo(new[]
            {
                "https://collections.test/packs/demo/header.json",
                "https://collections.test/packs/demo/data.bbpack",
            }));
        }

        private static string computeBundleId(string filename, byte[] chart, byte[] assetFrame)
        {
            using var frame = new MemoryStream();
            frame.Write("b1"u8);
            byte[] name = Encoding.UTF8.GetBytes(filename);
            writeLength(frame, name);
            frame.Write(SHA256.HashData(chart));
            frame.Write(new byte[] { 0, 0, 0, 0 });
            return "b-" + Convert.ToHexString(SHA256.HashData(frame.ToArray())).ToLowerInvariant();
        }

        private static void writeLength(Stream stream, byte[] bytes)
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)bytes.Length);
            stream.Write(length);
            stream.Write(bytes);
        }

        private static byte[] gzip(byte[] data)
        {
            using var output = new MemoryStream();
            using (var stream = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                stream.Write(data);
            return output.ToArray();
        }

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<string, string> jsonResponse;
            private readonly Func<string, byte[]>? byteResponse;

            public FakeHandler(Func<string, string> jsonResponse, Func<string, byte[]>? byteResponse = null)
            {
                this.jsonResponse = jsonResponse;
                this.byteResponse = byteResponse;
            }

            public List<string> Requests { get; } = new List<string>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string uri = request.RequestUri!.AbsoluteUri;
                Requests.Add(uri);

                HttpContent content = byteResponse != null && uri.Contains("/assets/", StringComparison.Ordinal)
                    ? new ByteArrayContent(byteResponse(uri))
                    : new StringContent(jsonResponse(uri), Encoding.UTF8, "application/json");

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
            }
        }
    }
}
