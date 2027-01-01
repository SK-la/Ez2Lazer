// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsDifficultyTableStoreTest
    {
        private string root = string.Empty;
        private NativeStorage storage = null!;
        private BmsDifficultyTableStore store = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-table-store-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            storage = new NativeStorage(root);
            store = new BmsDifficultyTableStore(storage);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
            }
        }

        [Test]
        public void ReloadLocalFileWithUrlWritesBackToOriginalPathWithoutDuplicates()
        {
            using var server = TableHttpServer.Start("Reloaded Local Table");

            string source = Path.Combine(root, "local-url-table.json");
            File.WriteAllText(source, tableJson("Local Url Table", server.TableUrl));

            var imported = store.ImportLocalFile(source);
            Assert.That(imported, Is.Not.Null);
            Assert.That(imported!.Url, Is.EqualTo(server.TableUrl));

            string originalPath = imported.SourcePath;
            string hashedLeftover = hashedTablePath(store.TablesDirectory, server.TableUrl);
            BmsDifficultyTableParser.WriteBmt(hashedLeftover, tableJson("Stale Hash Table", server.TableUrl));

            var reloaded = store.ReloadTableAsync(imported).GetAwaiter().GetResult();

            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded!.Name, Is.EqualTo("Reloaded Local Table"));
            Assert.That(Path.GetFullPath(reloaded.SourcePath), Is.EqualTo(Path.GetFullPath(originalPath)));
            Assert.That(File.Exists(originalPath), Is.True);
            Assert.That(File.Exists(hashedLeftover), Is.False);
            Assert.That(Directory.EnumerateFiles(store.TablesDirectory).Count(BmsFileExtensions.IsDifficultyTablePath), Is.EqualTo(1));

            var tables = store.GetTables(forceReload: true);
            Assert.That(tables, Has.Count.EqualTo(1));
            Assert.That(tables[0].Name, Is.EqualTo("Reloaded Local Table"));
            Assert.That(Path.GetFullPath(tables[0].SourcePath), Is.EqualTo(Path.GetFullPath(originalPath)));
        }

        [Test]
        public void ReloadTableAsyncRethrowsCancellationInsteadOfReturningNull()
        {
            var table = new BmsDifficultyTable
            {
                Name = "Cancel Table",
                Url = "http://127.0.0.1:1/table.json",
                SourcePath = Path.Combine(store.TablesDirectory, "cancel-table.json"),
            };

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            bool cancelled = false;

            try
            {
                store.ReloadTableAsync(table, cancellation.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            Assert.That(cancelled, Is.True);
        }

        [Test]
        public void ReloadUrlImportedTableOverwritesHashedCacheInPlace()
        {
            using var server = TableHttpServer.Start("Remote Table v2");

            var imported = store.ImportFromUrlAsync(server.TableUrl).GetAwaiter().GetResult();
            Assert.That(imported, Is.Not.Null);

            string originalPath = imported!.SourcePath;
            var reloaded = store.ReloadTableAsync(imported).GetAwaiter().GetResult();

            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded!.Name, Is.EqualTo("Remote Table v2"));
            Assert.That(Path.GetFullPath(reloaded.SourcePath), Is.EqualTo(Path.GetFullPath(originalPath)));
            Assert.That(store.GetTables(forceReload: true), Has.Count.EqualTo(1));
        }

        private static string hashedTablePath(string tablesDirectory, string url)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
            return Path.Combine(tablesDirectory, Convert.ToHexString(hash).ToLowerInvariant() + BmsFileExtensions.BMT);
        }

        private static string tableJson(string name, string url) => $$"""
                                                                    {
                                                                      "name": "{{name}}",
                                                                      "url": "{{url}}",
                                                                      "tag": "T",
                                                                      "folder": [
                                                                        {
                                                                          "name": "T1",
                                                                          "song": [ { "md5": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "title": "Song", "artist": "Artist" } ]
                                                                        }
                                                                      ]
                                                                    }
                                                                    """;

        private sealed class TableHttpServer : IDisposable
        {
            private readonly HttpListener listener;
            private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
            private readonly Task loop;

            private TableHttpServer(HttpListener listener, string tableUrl, string tableName)
            {
                this.listener = listener;
                TableUrl = tableUrl;
                loop = Task.Run(() => serveAsync(tableJson(tableName, tableUrl)));
            }

            public string TableUrl { get; }

            public static TableHttpServer Start(string tableName)
            {
                int port = freePort();
                string prefix = $"http://127.0.0.1:{port}/";
                var listener = new HttpListener();
                listener.Prefixes.Add(prefix);
                listener.Start();
                return new TableHttpServer(listener, prefix + "table.json", tableName);
            }

            public void Dispose()
            {
                cancellation.Cancel();
                listener.Stop();
                listener.Close();

                try
                {
                    loop.GetAwaiter().GetResult();
                }
                catch (Exception)
                {
                }

                cancellation.Dispose();
            }

            private async Task serveAsync(string body)
            {
                byte[] payload = Encoding.UTF8.GetBytes(body);

                while (!cancellation.IsCancellationRequested)
                {
                    HttpListenerContext context;

                    try
                    {
                        context = await listener.GetContextAsync().ConfigureAwait(false);
                    }
                    catch (Exception)
                    {
                        return;
                    }

                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = payload.Length;
                    await context.Response.OutputStream.WriteAsync(payload).ConfigureAwait(false);
                    context.Response.Close();
                }
            }

            private static int freePort()
            {
                var tcp = new TcpListener(IPAddress.Loopback, 0);
                tcp.Start();
                int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
                tcp.Stop();
                return port;
            }
        }
    }
}
