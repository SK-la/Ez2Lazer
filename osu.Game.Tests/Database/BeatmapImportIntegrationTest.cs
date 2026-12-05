// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Overlays.Notifications;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public class BeatmapImportIntegrationTest : ImportTest
    {
        [Test]
        public async Task TestImportAspire19ZzWithPostProcessing()
        {
            using var host = new CleanRunHeadlessGameHost();

            try
            {
                var game = LoadOsuIntoHost(host);
                var beatmapManager = game.Dependencies.Get<BeatmapManager>();
                var notification = new ImportProgressNotification();
                using var archive = TestResources.OpenResource("Archives/19ZZ-Aspire.osz");

                var imported = await beatmapManager.Import(notification, new[] { new ImportTask(archive, "19ZZ-Aspire.osz") });

                Assert.That(notification.State, Is.EqualTo(ProgressNotificationState.Completed));
                var set = imported.Single();

                set.PerformRead(beatmapSet =>
                {
                    Assert.That(beatmapSet.Metadata.Title, Is.EqualTo("19ZZ"));
                    var beatmap = beatmapSet.Beatmaps.Single();
                    Assert.That(beatmap.DifficultyName, Is.EqualTo("Aspire"));
                    Assert.That(beatmap.TotalObjectCount, Is.EqualTo(4574));
                    Assert.That(beatmap.StarRating, Is.GreaterThan(0.0));
                    Assert.That(beatmap.HasStoryboard, Is.Not.Null);
                });
            }
            finally
            {
                host.Exit();
            }
        }
    }
}
