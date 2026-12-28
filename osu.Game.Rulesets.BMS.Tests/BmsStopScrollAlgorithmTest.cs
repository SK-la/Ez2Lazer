// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.Timing;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsStopScrollAlgorithmTest
    {
        [Test]
        public void TestScrollPositionDoesNotAdvanceDuringStop()
        {
            var points = new List<MultiplierControlPoint>
            {
                new MultiplierControlPoint(0),
            };

            var stops = new List<BmsStopEvent>
            {
                new BmsStopEvent(1000, 500),
            };

            var algorithm = new BmsStopScrollAlgorithm(points, stops);

            const double time_range = 1000;
            const float scroll_length = 100;

            float before = algorithm.PositionAt(1000, 0, time_range, scroll_length);
            float during = algorithm.PositionAt(1250, 0, time_range, scroll_length);
            float atEnd = algorithm.PositionAt(1500, 0, time_range, scroll_length);
            float after = algorithm.PositionAt(1600, 0, time_range, scroll_length);

            Assert.That(before, Is.EqualTo(100).Within(0.01));
            Assert.That(during, Is.EqualTo(before).Within(0.01));
            Assert.That(atEnd, Is.EqualTo(before).Within(0.01));
            Assert.That(after, Is.EqualTo(110).Within(0.01));
        }

        [Test]
        public void TestWithoutStopsMatchesConstantScroll()
        {
            var points = new List<MultiplierControlPoint>
            {
                new MultiplierControlPoint(0),
            };

            var algorithm = new BmsStopScrollAlgorithm(points, new List<BmsStopEvent>());
            Assert.That(algorithm.PositionAt(500, 0, 1000, 100), Is.EqualTo(50).Within(0.01));
        }
    }
}
