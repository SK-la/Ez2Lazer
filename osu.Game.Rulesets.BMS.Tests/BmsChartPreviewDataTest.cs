// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Overlays.Preview;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsChartPreviewDataTest
    {
        private const string chart = """
                                     #TITLE Preview
                                     #BPM 150
                                     #00111:0101
                                     #00112:0002
                                     #00213:0300
                                     #00251:0404
                                     """;

        private string directory = null!;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "ez2lazer-bms-preview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "test.bms"), chart, Encoding.UTF8);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch
            {
                // not important for the test outcome
            }
        }

        [Test]
        public void TestPreviewBuildsNotesForBmsWorkingBeatmapUnderBmsRuleset()
        {
            var data = buildPreview(create(), new BMSRuleset().RulesetInfo);

            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Value.Notes, Is.Not.Empty);
        }

        [TestCase("mania")]
        [TestCase("osu")]
        public void TestPreviewBuildsNotesForBmsWorkingBeatmapUnderOtherRuleset(string rulesetName)
        {
            RulesetInfo ruleset = rulesetName == "mania" ? new ManiaRuleset().RulesetInfo : new OsuRuleset().RulesetInfo;

            var data = buildPreview(create(), ruleset);

            Assert.That(data, Is.Not.Null, "dedicated BMS song select can be opened while another ruleset is active");
            Assert.That(data!.Value.Notes, Is.Not.Empty);
        }

        private static ManiaPreviewData? buildPreview(BMSWorkingBeatmap working, RulesetInfo ruleset)
            => (ManiaPreviewData?)typeof(EzHUDChartPreview).GetMethod("BuildPreviewData", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object?[] { working, ruleset, null });

        private BMSWorkingBeatmap create()
        {
#pragma warning disable SYSLIB0050
            var audio = (AudioManager)FormatterServices.GetUninitializedObject(typeof(AudioManager));
#pragma warning restore SYSLIB0050
            return new BMSWorkingBeatmap(Path.Combine(directory, "test.bms"), audio);
        }
    }
}
