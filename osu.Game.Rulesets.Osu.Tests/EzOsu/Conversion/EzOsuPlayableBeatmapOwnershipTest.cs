// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.EzOsu.Conversion
{
    [TestFixture]
    public class EzOsuPlayableBeatmapOwnershipTest
    {
        [Test]
        public void TestConvertedObjectsAreDetachedFromSource()
        {
            var source = createSourceBeatmap();
            IBeatmap converted = new OsuBeatmapConverter(source, new OsuRuleset()).Convert();

            foreach (HitObject original in source.HitObjects)
            {
                HitObject copy = converted.HitObjects.Single(h => h.StartTime == original.StartTime);

                Assert.That(copy, Is.Not.SameAs(original));
                Assert.That(copy.SamplesBindable, Is.Not.SameAs(original.SamplesBindable));
            }
        }

        [Test]
        public void TestSharedPlayableDoesNotAliasSourceOrMutableConversion()
        {
            var source = createSourceBeatmap();
            var working = new TestWorkingBeatmap(source);
            var ruleset = working.BeatmapInfo.Ruleset;

            IBeatmap shared = working.GetSharedPlayableBeatmap(ruleset);
            IBeatmap mutable = working.GetPlayableBeatmap(ruleset);

            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(shared), Is.True);
            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(mutable), Is.False);
            Assert.That(mutable, Is.Not.SameAs(shared));

            foreach (HitObject original in source.HitObjects)
            {
                Assert.That(shared.HitObjects.Any(h => ReferenceEquals(h, original)), Is.False);
                Assert.That(mutable.HitObjects.Any(h => ReferenceEquals(h, original)), Is.False);
            }

            Assert.That(shared.HitObjects[0], Is.Not.SameAs(mutable.HitObjects[0]));
        }

        [Test]
        public void TestGetPlayableBeatmapStillReturnsFreshMutableInstances()
        {
            var working = new TestWorkingBeatmap(createSourceBeatmap());
            var ruleset = working.BeatmapInfo.Ruleset;

            IBeatmap first = working.GetPlayableBeatmap(ruleset);
            IBeatmap second = working.GetPlayableBeatmap(ruleset);

            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(first), Is.False);
        }

        private static OsuBeatmap createSourceBeatmap()
        {
            return new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                HitObjects =
                {
                    new HitCircle
                    {
                        StartTime = 1000,
                        Position = new Vector2(100, 100),
                    },
                    new Slider
                    {
                        StartTime = 2000,
                        Position = new Vector2(50, 50),
                        Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
                    },
                },
            };
        }
    }
}
