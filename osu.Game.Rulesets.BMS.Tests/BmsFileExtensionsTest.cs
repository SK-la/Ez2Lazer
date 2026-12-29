// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsFileExtensionsTest
    {
        [Test]
        public void TestOrderedExtensionLists()
        {
            Assert.That(BmsFileExtensions.CHART_EXTENSIONS, Is.EqualTo(new[] { ".bms", ".bme", ".bml", ".pms" }));
            Assert.That(BmsFileExtensions.CHART_EXTENSIONS_WITHOUT_DOT, Is.EqualTo(new[] { "bms", "bme", "bml", "pms" }));
            Assert.That(BmsFileExtensions.AUDIO_EXTENSIONS, Is.EqualTo(new[] { ".wav", ".ogg", ".mp3", ".flac" }));
            Assert.That(BmsFileExtensions.SAMPLE_LOOKUP_EXTENSIONS, Is.EqualTo(new[] { string.Empty, ".wav", ".ogg", ".mp3", ".flac" }));
            Assert.That(BmsFileExtensions.RESOURCE_AUDIO_EXTENSIONS, Is.EqualTo(new[] { ".wav", ".flac", ".ogg", ".mp3" }));
            Assert.That(BmsFileExtensions.FOLDER_AUDIO_SEARCH_PATTERNS, Is.EqualTo(new[] { "*.ogg", "*.mp3", "*.wav", "*.flac" }));
            Assert.That(BmsFileExtensions.IMAGE_EXTENSIONS, Is.EqualTo(new[] { ".png", ".jpg", ".jpeg", ".bmp" }));
            Assert.That(BmsFileExtensions.BGA_IMAGE_EXTENSIONS, Is.EqualTo(new[] { ".bmp", ".png", ".jpg", ".jpeg", ".gif", ".tga" }));
            Assert.That(BmsFileExtensions.VIDEO_EXTENSIONS, Is.EqualTo(new[] { ".mp4", ".wmv", ".m4v", ".webm", ".mpg", ".mpeg", ".m1v", ".m2v", ".avi" }));
            Assert.That(BmsFileExtensions.BGA_FALLBACK_EXTENSIONS, Is.EqualTo(new[]
            {
                ".mp4", ".wmv", ".m4v", ".webm", ".mpg", ".mpeg", ".m1v", ".m2v", ".avi", ".bmp", ".png", ".jpg", ".jpeg", ".gif", ".tga"
            }));
            Assert.That(BmsFileExtensions.TABLE_EXTENSIONS, Is.EqualTo(new[] { ".bmt", ".json" }));
            Assert.That(BmsFileExtensions.BACKBEAT_DATABASE_EXTENSIONS, Is.EqualTo(new[] { ".db" }));
        }

        [Test]
        public void TestLookupSetsMatchOrderedLists()
        {
            Assert.That(BmsFileExtensions.CHART_EXTENSION_SET, Is.EquivalentTo(BmsFileExtensions.CHART_EXTENSIONS));
            Assert.That(BmsFileExtensions.AUDIO_EXTENSION_SET, Is.EquivalentTo(BmsFileExtensions.AUDIO_EXTENSIONS));
            Assert.That(BmsFileExtensions.RESOURCE_AUDIO_EXTENSIONS, Is.EquivalentTo(BmsFileExtensions.AUDIO_EXTENSIONS));
            Assert.That(BmsFileExtensions.FOLDER_AUDIO_SEARCH_PATTERNS.Select(p => p.Substring(1)), Is.EquivalentTo(BmsFileExtensions.AUDIO_EXTENSIONS));

            foreach (string extension in BmsFileExtensions.CHART_EXTENSIONS)
                Assert.That(BmsFileExtensions.CHART_EXTENSION_SET.Contains(extension.ToUpperInvariant()), Is.True);

            foreach (string extension in BmsFileExtensions.AUDIO_EXTENSIONS)
                Assert.That(BmsFileExtensions.AUDIO_EXTENSION_SET.Contains(extension.ToUpperInvariant()), Is.True);
        }

        [TestCase("song.bms", true)]
        [TestCase("song.BME", true)]
        [TestCase("folder/song.bml", true)]
        [TestCase("song.PMS", true)]
        [TestCase("song.bmson", false)]
        [TestCase("song.osu", false)]
        [TestCase("song.bms.bak", false)]
        [TestCase("song", false)]
        [TestCase("", false)]
        public void TestChartPaths(string path, bool expected)
        {
            Assert.That(BmsFileExtensions.IsChartPath(path), Is.EqualTo(expected));
            Assert.That(BmsFileExtensions.HasChartExtensionSuffix(path), Is.EqualTo(expected));
            Assert.That(BmsChartTextEncoding.IsChartPath(path), Is.EqualTo(expected));
        }

        [Test]
        public void TestNullPaths()
        {
            Assert.That(BmsFileExtensions.IsChartPath(null), Is.False);
            Assert.That(BmsFileExtensions.IsAudioPath(null), Is.False);
            Assert.That(BmsFileExtensions.IsAudioExtension(null), Is.False);
            Assert.That(BmsFileExtensions.IsPmsExtension(null), Is.False);
        }

        [TestCase(".pms", true)]
        [TestCase("PMS", true)]
        [TestCase("..Pms", true)]
        [TestCase(".bms", false)]
        [TestCase("", false)]
        public void TestPmsExtensions(string extension, bool expected)
        {
            Assert.That(BmsFileExtensions.IsPmsExtension(extension), Is.EqualTo(expected));
        }

        [TestCase("song.PMS", true)]
        [TestCase("song.bms", false)]
        public void TestPmsPaths(string path, bool expected)
            => Assert.That(BmsFileExtensions.IsPmsPath(path), Is.EqualTo(expected));

        [TestCase("hit.wav", true)]
        [TestCase("hit.OGG", true)]
        [TestCase("hit.mp3", true)]
        [TestCase("hit.FLAC", true)]
        [TestCase("hit.png", false)]
        [TestCase("hit", false)]
        [TestCase("   ", false)]
        public void TestAudioPaths(string path, bool expected)
        {
            Assert.That(BmsFileExtensions.IsAudioPath(path), Is.EqualTo(expected));

            if (!string.IsNullOrWhiteSpace(path))
                Assert.That(BmsFileExtensions.IsAudioExtension(Path.GetExtension(path)), Is.EqualTo(expected));
        }

        [TestCase("movie.MPG", true)]
        [TestCase("movie.mp4", true)]
        [TestCase("movie.avi", true)]
        [TestCase("image.gif", false)]
        [TestCase("movie", false)]
        public void TestVideoPaths(string path, bool expected)
            => Assert.That(BmsFileExtensions.IsVideoPath(path), Is.EqualTo(expected));

        [TestCase("table.bmt", true)]
        [TestCase("table.JSON", true)]
        [TestCase("table.html", false)]
        [TestCase("table.json.bak", false)]
        public void TestDifficultyTablePaths(string path, bool expected)
            => Assert.That(BmsFileExtensions.IsDifficultyTablePath(path), Is.EqualTo(expected));

        [Test]
        public void TestRulesetDoesNotRedefineExtensions()
        {
            string root = getRepositoryRoot();
            string ruleset = Path.Combine(root, "osu.Game.Rulesets.BMS");
            string canonical = Path.Combine(ruleset, nameof(BmsFileExtensions) + ".cs");
            Assert.That(File.Exists(canonical), Is.True);

            IEnumerable<string> extensions = BmsFileExtensions.CHART_EXTENSIONS
                                                              .Concat(BmsFileExtensions.AUDIO_EXTENSIONS)
                                                              .Concat(BmsFileExtensions.BGA_IMAGE_EXTENSIONS)
                                                              .Concat(BmsFileExtensions.VIDEO_EXTENSIONS)
                                                              .Concat(BmsFileExtensions.TABLE_EXTENSIONS)
                                                              .Concat(BmsFileExtensions.BACKBEAT_DATABASE_EXTENSIONS)
                                                              .Distinct(StringComparer.OrdinalIgnoreCase);

            string alternatives = string.Join("|", extensions.Select(e => Regex.Escape(e.TrimStart('.'))));
            var literal = new Regex("""["'](?:\*\.)?\.?(?:""" + alternatives + """)["']""", RegexOptions.IgnoreCase);
            var duplicated = new List<string>();

            foreach (string file in Directory.EnumerateFiles(ruleset, "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(ruleset, file);
                string[] parts = relative.Split(Path.DirectorySeparatorChar);

                if (parts.Contains("bin") || parts.Contains("obj") || string.Equals(file, canonical, StringComparison.OrdinalIgnoreCase))
                    continue;

                string[] lines = File.ReadAllLines(file);

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();

                    if (line.StartsWith("//", StringComparison.Ordinal))
                        continue;

                    foreach (Match match in literal.Matches(line))
                    {
                        string value = match.Value.Substring(1, match.Length - 2);

                        // Bare names also identify ruleset tags and BMS commands; only dotted extensions and SQL lists are definitions.
                        if (value.StartsWith('.') || value.StartsWith('*')
                            || line.Contains("lower(extension)", StringComparison.OrdinalIgnoreCase))
                        {
                            duplicated.Add(relative + ":" + (i + 1) + ": " + match.Value);
                        }
                    }
                }
            }

            Assert.That(duplicated, Is.Empty, "File extension definitions must be declared in " + nameof(BmsFileExtensions) + ".");
        }

        private static string getRepositoryRoot([CallerFilePath] string testSourceFile = "")
            => Path.GetDirectoryName(Path.GetDirectoryName(testSourceFile))!;
    }
}
