// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.EzOsuGame.Screens.Select
{
    [TestFixture]
    public class EzSongSelectHudComponentsTest
    {
        [Test]
        public void Title_wedge_and_chart_preview_expose_song_select_ez_hud_contracts()
        {
            var wedge = new EzHUDBeatmapTitleWedge();
            var preview = new EzHUDChartPreview();

            Assert.Multiple(() =>
            {
                Assert.That(wedge, Is.InstanceOf<ISerialisableDrawable>());
                Assert.That(wedge, Is.InstanceOf<IEzSceneHudComponent>());
                Assert.That(wedge.LayoutTarget, Is.EqualTo(GlobalSkinnableContainers.SongSelect));
                Assert.That(EzHudComponentFamilyResolver.Resolve(typeof(EzHUDBeatmapTitleWedge)), Is.EqualTo(EzHudComponentFamily.Ez));

                Assert.That(preview, Is.InstanceOf<ISerialisableDrawable>());
                Assert.That(preview, Is.InstanceOf<IEzSceneHudComponent>());
                Assert.That(preview.LayoutTarget, Is.EqualTo(GlobalSkinnableContainers.SongSelect));
                Assert.That(EzHudComponentFamilyResolver.Resolve(typeof(EzHUDChartPreview)), Is.EqualTo(EzHudComponentFamily.Ez));
            });
        }

        [Test]
        public void Chart_preview_builds_geometry_from_standalone_working_beatmap_and_sample()
        {
            var mania = new ManiaRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo = new BeatmapInfo
                {
                    Ruleset = mania.RulesetInfo,
                    Difficulty = new BeatmapDifficulty { CircleSize = 4, OverallDifficulty = 8 },
                },
            };

            for (int i = 0; i < 16; i++)
            {
                beatmap.HitObjects.Add(new Note
                {
                    StartTime = 1000 + i * 150,
                    Column = i % 4,
                });
            }

            var working = new TestWorkingBeatmap(beatmap);
            var data = EzHUDChartPreview.BuildPreviewData(working, mania.RulesetInfo, null);

            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Value.TotalColumns, Is.EqualTo(4));
            Assert.That(data.Value.Notes.Count, Is.EqualTo(16));

            var sample = EzHUDChartPreview.BuildSamplePreviewData();
            Assert.That(sample.TotalColumns, Is.EqualTo(4));
            Assert.That(sample.Notes.Count, Is.GreaterThan(0));
        }
    }
}
