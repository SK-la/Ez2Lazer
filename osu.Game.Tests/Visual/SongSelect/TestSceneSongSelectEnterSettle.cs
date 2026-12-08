// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Framework.Screens;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    /// <summary>
    /// Headless stand-in for cold song-select entry: preload to <see cref="osu.Framework.Graphics.LoadState.Ready"/>,
    /// push, then record update/draw spikes until the carousel titles stay quiet.
    /// Not a D3D11 reproduction.
    /// </summary>
    [TestFixture]
    public partial class TestSceneSongSelectEnterSettle : SongSelectTestScene
    {
        private const int map_count = 24;
        private const double record_cap_ms = 15_000;
        private const double minimum_window_ms = 1_500;
        private const double hitch_ms = 32;
        private const int stable_frames = 45;

        [Resolved]
        private GameHost host { get; set; } = null!;

        private SoloSongSelect? preloaded;
        private SoloSongSelect? entered;
        private bool recording;
        private readonly Stopwatch clock = new Stopwatch();
        private readonly List<FrameSample> frames = new List<FrameSample>();
        private string report = string.Empty;

        private static readonly PropertyInfo? awaiting_presentation = typeof(Screen).GetProperty(
            "IsAwaitingFirstPresentation",
            BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly PropertyInfo? glyph_ready = typeof(SpriteText).GetProperty(
            "IsGlyphDrawReady",
            BindingFlags.Instance | BindingFlags.NonPublic);

        [Test]
        public void TestColdEnterFrameWaves()
        {
            AddStep("import cold titles", importColdTitles);
            AddUntilStep("library imported", () => Beatmaps.GetAllUsableBeatmapSets().Count >= map_count);

            AddStep("preload song select", () =>
            {
                preloaded = new SoloSongSelect();
                LoadComponentAsync(preloaded);
            });

            AddUntilStep("preload ready", () => preloaded?.LoadState >= Framework.Graphics.LoadState.Ready);

            AddStep("push preloaded", () =>
            {
                frames.Clear();
                report = string.Empty;
                clock.Restart();
                recording = true;
                Stack.Push(entered = preloaded!);
            });

            AddUntilStep("enter settle recorded", () => !recording);
            AddStep("write enter report", () =>
            {
                Logger.Log(report, LoggingTarget.Runtime, LogLevel.Important);
                TestContext.WriteLine(report);

                string? path = Environment.GetEnvironmentVariable("EZ_SONG_SELECT_ENTER_REPORT");

                if (!string.IsNullOrEmpty(path))
                    File.WriteAllText(path, report);
            });

            AddAssert("report written", () => report.Contains("[SS-ENTER]", StringComparison.Ordinal));
            AddStep("require framework presentation hooks", () =>
            {
                Assert.That(awaiting_presentation, Is.Not.Null,
                    "Screen.IsAwaitingFirstPresentation was not found. This test cannot see first presentation.");
                Assert.That(glyph_ready, Is.Not.Null,
                    "SpriteText.IsGlyphDrawReady was not found. This test cannot see glyph readiness.");
            });
            AddAssert("titles glyph-ready when first presented", () =>
            {
                var presented = frames.FirstOrDefault(frame => frame.AwaitingPresentation == false);
                return presented.Panels > 0 && presented.GlyphReadyTitles > 0 && presented.GlyphReadyTitles == presented.LaidOutTitles;
            });
        }

        protected override void Update()
        {
            base.Update();

            if (!recording)
                return;

            double now = clock.Elapsed.TotalMilliseconds;
            int panels = 0;
            int laidOut = 0;
            int glyphReady = 0;
            bool? awaiting = null;

            if (entered != null)
            {
                foreach (var panel in entered.ChildrenOfType<Panel>())
                {
                    if (panel.Item == null)
                        continue;

                    panels++;

                    foreach (var text in panel.ChildrenOfType<OsuSpriteText>())
                    {
                        string value = text.Text.ToString();

                        if (value.Length == 0 || value[0] != '冷')
                            continue;

                        if (text.Width > 1)
                            laidOut++;

                        if (glyph_ready?.GetValue(text) is true)
                            glyphReady++;
                    }
                }

                if (awaiting_presentation?.GetValue(entered) is bool waiting)
                    awaiting = waiting;
            }

            frames.Add(new FrameSample(
                now,
                host.UpdateThread.Clock.ElapsedFrameTime,
                host.DrawThread.Clock.ElapsedFrameTime,
                panels,
                laidOut,
                glyphReady,
                awaiting,
                entered?.IsLoaded == true));

            if (now < record_cap_ms && !isStable())
                return;

            recording = false;
            report = buildReport();
        }

        private bool isStable()
        {
            if (frames.Count < stable_frames)
                return false;

            FrameSample? loaded = first(f => f.Loaded);

            if (loaded == null || frames[^1].TimeMs - loaded.Value.TimeMs < minimum_window_ms)
                return false;

            int start = frames.Count - stable_frames;

            if (!frames.Skip(start).All(f => f.UpdateMs < hitch_ms && f.DrawMs < hitch_ms))
                return false;

            return frames.Take(start).Any(f => f.LaidOutTitles > 0);
        }

        private string buildReport()
        {
            FrameSample? loaded = first(f => f.Loaded);
            FrameSample? panels = first(f => f.Panels > 0);
            FrameSample? laid = first(f => f.LaidOutTitles > 0);
            FrameSample? glyphs = first(f => f.GlyphReadyTitles > 0);
            FrameSample? presented = first(f => f.AwaitingPresentation == false);
            FrameSample last = frames.Count == 0 ? default : frames[^1];

            var afterPresent = presented == null
                ? frames
                : frames.Where(f => f.TimeMs >= presented.Value.TimeMs).ToList();

            string waves = describeWaves(afterPresent);
            string allWaves = describeWaves(frames);

            return string.Create(CultureInfo.InvariantCulture,
                $"[SS-ENTER] maps={map_count} frames={frames.Count} cap={(clock.Elapsed.TotalMilliseconds >= record_cap_ms)} "
                + $"loadedMs={ms(loaded)} panelsMs={ms(panels)} laidOutMs={ms(laid)} glyphReadyMs={ms(glyphs)} presentedMs={ms(presented)} "
                + $"settleMs={last.TimeMs:F0} "
                + $"panelsAtPresent={presented?.Panels.ToString(CultureInfo.InvariantCulture) ?? "-"} "
                + $"laidAtPresent={presented?.LaidOutTitles.ToString(CultureInfo.InvariantCulture) ?? "-"} "
                + $"glyphAtPresent={presented?.GlyphReadyTitles.ToString(CultureInfo.InvariantCulture) ?? "-"} "
                + $"afterPresent n={afterPresent.Count} "
                + $"updP95={percentile(afterPresent.Select(f => f.UpdateMs)):F1} updMax={max(afterPresent.Select(f => f.UpdateMs)):F1} "
                + $"drawP95={percentile(afterPresent.Select(f => f.DrawMs)):F1} drawMax={max(afterPresent.Select(f => f.DrawMs)):F1} "
                + $"frameP95={percentile(afterPresent.Select(frameMs)):F1} frameMax={max(afterPresent.Select(frameMs)):F1} "
                + $"hitchWaves={waves} allWaves={allWaves} "
                + $"panelTrace={panelTrace()} "
                + $"awaitingApi={(awaiting_presentation != null)} glyphApi={(glyph_ready != null)}");
        }

        private FrameSample? first(Func<FrameSample, bool> match)
        {
            for (int i = 0; i < frames.Count; i++)
            {
                if (match(frames[i]))
                    return frames[i];
            }

            return null;
        }

        private string panelTrace()
        {
            var parts = new List<string>();
            int previous = -1;

            foreach (var frame in frames)
            {
                if (frame.Panels == previous)
                    continue;

                previous = frame.Panels;
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{frame.TimeMs:F0}:{frame.Panels}"));

                if (parts.Count == 12)
                    break;
            }

            return string.Join(",", parts);
        }

        private static string describeWaves(IReadOnlyList<FrameSample> samples)
        {
            if (samples.Count == 0)
                return "none";

            var parts = new List<string>();
            int index = 0;

            while (index < samples.Count)
            {
                if (frameMs(samples[index]) < hitch_ms)
                {
                    index++;
                    continue;
                }

                int start = index;
                int end = index;
                double peak = frameMs(samples[index]);
                int quiet = 0;

                for (int i = index + 1; i < samples.Count; i++)
                {
                    if (frameMs(samples[i]) >= hitch_ms)
                    {
                        end = i;
                        peak = Math.Max(peak, frameMs(samples[i]));
                        quiet = 0;
                        continue;
                    }

                    quiet++;

                    if (quiet > 2)
                        break;
                }

                parts.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{samples[start].TimeMs:F0}+{end - start + 1}f/{peak:F0}ms"));

                index = end + 1;

                if (parts.Count == 8)
                    break;
            }

            return parts.Count == 0 ? "none" : string.Join(" | ", parts);
        }

        private static double frameMs(FrameSample sample) => Math.Max(sample.UpdateMs, sample.DrawMs);

        private static double ms(FrameSample? sample) => sample?.TimeMs ?? -1;

        private static double max(IEnumerable<double> values)
        {
            double peak = 0;

            foreach (double value in values)
                peak = Math.Max(peak, value);

            return peak;
        }

        private static double percentile(IEnumerable<double> values)
        {
            double[] sorted = values.Order().ToArray();

            if (sorted.Length == 0)
                return 0;

            return sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1];
        }

        private void importColdTitles()
        {
            var osu = Rulesets.AvailableRulesets.First(r => r.OnlineID == 0);

            for (int i = 0; i < map_count; i++)
            {
                var set = TestResources.CreateTestBeatmapSetInfo(1, new[] { osu });
                string title = coldTitle(i);
                string artist = coldArtist(i);

                foreach (var beatmap in set.Beatmaps)
                {
                    beatmap.Metadata.Title = title;
                    beatmap.Metadata.TitleUnicode = title;
                    beatmap.Metadata.Artist = artist;
                    beatmap.Metadata.ArtistUnicode = artist;
                }

                Beatmaps.Import(set);
            }
        }

        private static string coldTitle(int index)
        {
            int start = 0x5000 + index * 4;
            return string.Create(CultureInfo.InvariantCulture, $"冷{(char)start}{(char)(start + 1)}{(char)(start + 2)}{(char)(start + 3)}");
        }

        private static string coldArtist(int index)
        {
            int start = 0x5600 + index * 2;
            return string.Create(CultureInfo.InvariantCulture, $"艺{(char)start}{(char)(start + 1)}");
        }

        private readonly struct FrameSample
        {
            public readonly double TimeMs;
            public readonly double UpdateMs;
            public readonly double DrawMs;
            public readonly int Panels;
            public readonly int LaidOutTitles;
            public readonly int GlyphReadyTitles;
            public readonly bool? AwaitingPresentation;
            public readonly bool Loaded;

            public FrameSample(double timeMs, double updateMs, double drawMs, int panels, int laidOutTitles, int glyphReadyTitles, bool? awaitingPresentation, bool loaded)
            {
                TimeMs = timeMs;
                UpdateMs = updateMs;
                DrawMs = drawMs;
                Panels = panels;
                LaidOutTitles = laidOutTitles;
                GlyphReadyTitles = glyphReadyTitles;
                AwaitingPresentation = awaitingPresentation;
                Loaded = loaded;
            }
        }
    }
}
