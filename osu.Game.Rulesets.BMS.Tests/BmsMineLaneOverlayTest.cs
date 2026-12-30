// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.UI;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class BmsMineLaneOverlayTest : OsuTestScene
    {
        [Test]
        public void TestPlayfieldAttachesMineOverlaysToMatchingColumnsOnly()
        {
            var beatmap = new BMSBeatmap
            {
                TotalColumns = 8,
            };
            beatmap.HitObjects.Add(new BMSNote { StartTime = 1000, Column = 0 });
            beatmap.MineNotes.Add(new BmsMineNote(1200, column: 1, damage: 10));
            beatmap.MineNotes.Add(new BmsMineNote(1800, column: 1, damage: 20));
            beatmap.MineNotes.Add(new BmsMineNote(1500, column: 3, damage: 15));

            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(beatmap);

            Assert.That(converted, Is.InstanceOf<BmsManiaBeatmap>());
            Assert.That(converted.HitObjects, Has.Count.EqualTo(1), "mines must not be added as playable hit objects");

            var bmsMania = (BmsManiaBeatmap)converted;
            Assert.That(bmsMania.MineNotes, Has.Count.EqualTo(3));

            DrawableRuleset drawableRuleset = null!;

            AddStep("create BMS mania drawable ruleset", () =>
            {
                Child = drawableRuleset = new BMSRuleset().CreateDrawableRulesetWith(bmsMania);
            });

            AddUntilStep("playfield loaded", () => drawableRuleset.IsLoaded);

            AddAssert("mine overlays attached only to columns with mines", () =>
            {
                var overlays = drawableRuleset.Playfield.ChildrenOfType<BmsMineLaneOverlay>().ToList();
                int[] counts = overlays.Select(o => o.MineCount).OrderBy(c => c).ToArray();
                return overlays.Count == 2 && counts.SequenceEqual(new[] { 1, 2 });
            });
        }
    }
}
