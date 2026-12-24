// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Tests.EzOsuGame
{
    [TestFixture]
    public class VisibleBeatmapZipExporterTest
    {
        [Test]
        public void TestCancelledExportDoesNotThrowAndDeletesPartialFile()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"ez2lazer-export-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var storage = new NativeStorage(tempDir);
                var exporter = new VisibleBeatmapZipExporter(storage, null!, null!);
                ProgressNotification? posted = null;

                exporter.PostNotification = notification =>
                {
                    if (notification is ProgressNotification progress)
                    {
                        posted = progress;
                        var cts = (CancellationTokenSource?)typeof(ProgressNotification)
                            .GetField("cancellationTokenSource", BindingFlags.Instance | BindingFlags.NonPublic)?
                            .GetValue(progress);
                        cts?.Cancel();
                    }
                };

                Assert.DoesNotThrow(() => exporter.Export("cancelled-export", new[] { new BeatmapInfo() }));
                Assert.That(posted, Is.Not.Null);
                Assert.That(posted!.State, Is.EqualTo(ProgressNotificationState.Cancelled));
                Assert.That(storage.GetStorageForDirectory("exports").GetFiles(string.Empty, "*.zip"), Is.Empty);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }
    }
}
