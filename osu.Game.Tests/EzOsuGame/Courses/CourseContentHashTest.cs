// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseContentHashTest
    {
        private static CourseDefinition createDefinition() => new CourseDefinition
        {
            Name = "每日卡组",
            Description = "备注",
            CoverBeatmapMd5 = "cover-md5",
            Tracks =
            {
                new CourseTrackEntry
                {
                    BeatmapMd5 = "MD5-B",
                    Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" },
                },
                new CourseTrackEntry
                {
                    BeatmapMd5 = "md5-a",
                    Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" },
                },
            },
        };

        [Test]
        public void SameContentProducesSameHash()
        {
            string first = CourseContentHash.Compute(createDefinition());
            string second = CourseContentHash.Compute(createDefinition());

            Assert.That(second, Is.EqualTo(first));
        }

        [Test]
        public void NameDescriptionAndCoverDoNotAffectHash()
        {
            string baseline = CourseContentHash.Compute(createDefinition());

            var renamed = createDefinition();
            renamed.Name = "新名字";
            renamed.Description = "新备注";
            renamed.CoverBeatmapMd5 = "another-cover-md5";

            Assert.That(CourseContentHash.Compute(renamed), Is.EqualTo(baseline));
        }

        [Test]
        public void MembershipChangesChangeHash()
        {
            string baseline = CourseContentHash.Compute(createDefinition());

            var added = createDefinition();
            added.Tracks.Add(new CourseTrackEntry { BeatmapMd5 = "md5-c" });
            Assert.That(CourseContentHash.Compute(added), Is.Not.EqualTo(baseline));

            var removed = createDefinition();
            removed.Tracks.RemoveAt(1);
            Assert.That(CourseContentHash.Compute(removed), Is.Not.EqualTo(baseline));

            var replaced = createDefinition();
            replaced.Tracks[0] = new CourseTrackEntry { BeatmapMd5 = "MD5-B", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "osu" } };
            Assert.That(CourseContentHash.Compute(replaced), Is.Not.EqualTo(baseline));
        }

        [Test]
        public void ReorderingTracksChangesHash()
        {
            string baseline = CourseContentHash.Compute(createDefinition());

            var reordered = createDefinition();
            (reordered.Tracks[0], reordered.Tracks[1]) = (reordered.Tracks[1], reordered.Tracks[0]);

            Assert.That(CourseContentHash.Compute(reordered), Is.Not.EqualTo(baseline));
        }
    }
}
