// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Database;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Resources;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.EzOsuGame
{
    public partial class TestSceneEzHUDNpsProgress : OsuManualInputManagerTestScene
    {
        private EzHUDNpsProgress chart = null!;
        private EzDisplayKpsGraph lineGraph = null!;
        private Drawable progressFill = null!;
        private Drawable playhead = null!;
        private OsuSpriteText npsText = null!;
        private OsuSpriteText timeText = null!;

        [Resolved]
        private OsuGameBase osuGame { get; set; } = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset chart", () =>
            {
                chart.Clear();
                MusicController.SetPreviewPlaybackSource(null);
                Ruleset.Value = new ManiaRuleset().RulesetInfo;
                Beatmap.Value = new TestWorkingBeatmap(createBeatmap(), audioManager: Audio);
                MusicController.AllowTrackControl.Value = true;
            });

            AddUntilStep("timing settled", () => chart.HasScrollVelocityData);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            chart = new EzHUDNpsProgress
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            };

            Child = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black,
                    },
                    chart,
                }
            };

            lineGraph = chart.ChildrenOfType<EzDisplayKpsGraph>().Single();
            progressFill = chart.ChildrenOfType<Drawable>().Single(drawable => drawable.Name == "NPS progress fill");
            playhead = chart.ChildrenOfType<Drawable>().Single(drawable => drawable.Name == "NPS playhead");
            npsText = chart.ChildrenOfType<OsuSpriteText>().Single(drawable => drawable.Name == "NPS readout");
            timeText = chart.ChildrenOfType<OsuSpriteText>().Single(drawable => drawable.Name == "NPS time readout");
        }

        [Test]
        public void TestSkinnableHudDefaults()
        {
            AddAssert("is skinnable HUD", () => typeof(ISerialisableDrawable).IsAssignableFrom(typeof(EzHUDNpsProgress)));
            AddAssert("is a song-select Ez HUD component", () => typeof(IEzSceneHudComponent).IsAssignableFrom(typeof(EzHUDNpsProgress)));
            AddAssert("default width", () => chart.Width, () => Is.EqualTo(380));
            AddAssert("default height", () => chart.Height, () => Is.EqualTo(100));
            AddAssert("uses a fixed default size", () => chart.RelativeSizeAxes, () => Is.EqualTo(Axes.None));
        }

        [Test]
        public void TestGraphAndDisplayToggles()
        {
            AddStep("feed sample data", () => chart.SetKps(
                new double[] { 1, 4, 2, 0, 3, 5, 1 },
                new double[] { 0, 2, 1, 0, 1, 3, 0 },
                6000d / 7,
                6000,
                6000));
            AddStep("switch to line graph", () => chart.GraphType.Value = EzNpsGraphType.Line);
            AddAssert("line graph selected", () => chart.GraphType.Value, () => Is.EqualTo(EzNpsGraphType.Line));
            AddAssert("line graph visible", () => lineGraph.Alpha, () => Is.EqualTo(1));
            AddAssert("progress fill draws over the graph", () => progressFill.Depth, () => Is.LessThan(lineGraph.Depth));
            AddAssert("progress marker draws over the fill", () => playhead.Depth, () => Is.LessThan(progressFill.Depth));
            AddAssert("dotted grid enabled by default", () => chart.ShowDottedGrid.Value, () => Is.True);
            AddUntilStep("dotted grid is drawn", () => chart.HasDottedGrid);
            AddStep("hide dotted grid", () => chart.ShowDottedGrid.Value = false);
            AddUntilStep("dotted grid is hidden", () => !chart.HasDottedGrid);
            AddStep("show dotted grid", () => chart.ShowDottedGrid.Value = true);
            AddUntilStep("dotted grid is restored", () => chart.HasDottedGrid);

            Colour4 pressColour = Colour4.FromHex("e07821");
            Colour4 releaseColour = Colour4.FromHex("22aadd");
            Colour4 svColour = Colour4.FromHex("44cc88");
            AddStep("change plot colours", () =>
            {
                chart.PressColour.Value = pressColour;
                chart.ReleaseColour.Value = releaseColour;
                chart.SVColour.Value = svColour;
            });
            AddAssert("tap line colour updates", () => coloursMatch(lineGraph.LineColour, chart.PressColour.Value));
            AddAssert("tap legend colour updates", () => coloursMatch(chart.ChildrenOfType<Box>().Single(drawable => drawable.Name == "Tap legend swatch").Colour, chart.PressColour.Value));
            AddAssert("release legend colour updates", () => coloursMatch(chart.ChildrenOfType<Box>().Single(drawable => drawable.Name == "Release legend swatch").Colour, chart.ReleaseColour.Value));
            AddAssert("SV legend colour updates", () => coloursMatch(chart.ChildrenOfType<Box>().Single(drawable => drawable.Name == "SV legend swatch").Colour, chart.SVColour.Value));
            AddStep("restore plot colours", () =>
            {
                chart.PressColour.Value = Colour4.IndianRed.Opacity(0.78f);
                chart.ReleaseColour.Value = Colour4.CornflowerBlue.Opacity(0.55f);
                chart.SVColour.Value = Colour4.Yellow;
            });

            AddStep("switch to bars", () => chart.GraphType.Value = EzNpsGraphType.Bars);
            AddAssert("bars selected", () => chart.GraphType.Value, () => Is.EqualTo(EzNpsGraphType.Bars));
            AddAssert("line graph hidden for bars", () => lineGraph.Alpha, () => Is.EqualTo(0));

            AddStep("disable labels", () => chart.ShowLabels.Value = false);
            AddAssert("legend hidden with labels", () => chart.ChildrenOfType<Drawable>().Single(drawable => drawable.Name == "NPS legend").Alpha, () => Is.EqualTo(0));
            AddAssert("axis labels hidden", () => chart.ChildrenOfType<OsuSpriteText>().Where(drawable => drawable.Name == "KPS axis label").All(drawable => drawable.Alpha == 0));
            AddStep("enable labels", () => chart.ShowLabels.Value = true);
            AddAssert("legend shown with labels", () => chart.ChildrenOfType<Drawable>().Single(drawable => drawable.Name == "NPS legend").Alpha, () => Is.EqualTo(1));

            AddStep("disable SV", () => chart.ShowSV.Value = false);
            AddAssert("SV plot disabled", () => chart.HasVisibleScrollVelocity, () => Is.False);
            AddAssert("SV legend hidden", () => chart.ChildrenOfType<Drawable>().Single(drawable => drawable.Name == "SV legend").Alpha, () => Is.EqualTo(0));
            AddAssert("SV labels hidden", () => chart.ChildrenOfType<OsuSpriteText>().Where(drawable => drawable.Name == "SV axis label").All(drawable => drawable.Alpha == 0));
            AddStep("enable SV", () => chart.ShowSV.Value = true);
            AddAssert("SV plot shown", () => chart.HasVisibleScrollVelocity, () => Is.True);
        }

        [Test]
        public void TestNeutralScrollVelocityIsHidden()
        {
            AddStep("set neutral SV", () => chart.SetScrollVelocity(new[] { new EzScrollVelocitySegment(0, 6000, 1) }, 6000));
            AddAssert("neutral SV plot hidden", () => chart.HasVisibleScrollVelocity, () => Is.False);
            AddAssert("neutral SV legend hidden", () => chart.ChildrenOfType<Drawable>().Single(drawable => drawable.Name == "SV legend").Alpha, () => Is.EqualTo(0));

            AddStep("set varying SV", () => chart.SetScrollVelocity(new[]
            {
                new EzScrollVelocitySegment(0, 3000, 1),
                new EzScrollVelocitySegment(3000, 6000, 2),
            }, 6000));
            AddAssert("varying SV plot shown", () => chart.HasVisibleScrollVelocity, () => Is.True);
        }

        [Test]
        public void TestLoadedSongPlaybackProgressAndSeek()
        {
            AddStep("load test song and audio", () =>
            {
                var importedSet = osuGame.Dependencies.Get<BeatmapManager>().Import(new ImportTask(TestResources.GetTestBeatmapForImport())).GetResultSafely();
                Assert.That(importedSet, Is.Not.Null);
                importedSet!.PerformRead(set =>
                    Beatmap.Value = osuGame.Dependencies.Get<BeatmapManager>().GetWorkingBeatmap(set.Beatmaps.First()));
                MusicController.AllowTrackControl.Value = true;
            });

            AddAssert("test song selected", () => Beatmap.Value.BeatmapInfo.Metadata.Title, () => Is.EqualTo("Renatus"));
            AddUntilStep("music track is seekable", () => MusicController.TrackLoaded && MusicController.CurrentTrack.Length > 0);
            AddUntilStep("PR chart data loaded", () => chart.HasKpsData && chart.HasScrollVelocityData);
            AddUntilStep("direct L3 NPS data loaded", () => chart.HasLiveNpsData);

            AddStep("start song preview", () => MusicController.Play(restart: true));
            AddUntilStep("song preview is playing", () => MusicController.IsPlaying);

            double initialProgress = 0;
            AddStep("move preview to 20 percent", () => initialProgress = seekTrackToProgress(0.2));
            AddUntilStep("playhead follows preview", () => Math.Abs(playhead.X - (lineGraph.X + lineGraph.DrawWidth * initialProgress)) < 3);
            AddUntilStep("progress fill follows preview", () => Math.Abs(progressFill.DrawWidth - lineGraph.DrawWidth * initialProgress) < 3);
            AddStep("hover at current position", () => moveToProgress(lineGraph, (float)initialProgress));
            AddUntilStep("hover readout is visible", () => chart.ChildrenOfType<OsuSpriteText>().Single(drawable => drawable.Name == "NPS hover readout").Text.ToString().Length > 0);
            AddAssert("NPS readout uses the selected timeline", () => Regex.IsMatch(npsText.Text.ToString(), @"^NPS: \d+ / s$"));
            AddAssert("time readout uses elapsed and total time", () => Regex.IsMatch(timeText.Text.ToString(), @"^\d+:\d{2} / \d+:\d{2}$"));
            AddAssert("timeline uses the longer chart or audio duration", () =>
                Math.Abs(chart.TimelineLengthMs - Math.Max(chart.KpsCoverageLengthMs, MusicController.CurrentTrack.Length)) < 1);

            AddStep("switch to line chart", () => chart.GraphType.Value = EzNpsGraphType.Line);
            AddStep("drag line chart to 75 percent", () =>
            {
                moveToProgress(lineGraph, 0.2f);
                InputManager.PressButton(MouseButton.Left);
                moveToProgress(lineGraph, 0.75f);
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddUntilStep("line chart drag seeks preview",
                () => Math.Abs(MusicController.CurrentTrack.CurrentTime - Math.Min(chart.TimelineLengthMs * 0.75, MusicController.CurrentTrack.Length)) < 500);

            AddStep("switch to bars", () => chart.GraphType.Value = EzNpsGraphType.Bars);
            AddStep("click bar chart at 35 percent", () =>
            {
                moveToProgress(lineGraph, 0.35f);
                InputManager.PressButton(MouseButton.Left);
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddUntilStep("bar chart click seeks preview",
                () => Math.Abs(MusicController.CurrentTrack.CurrentTime - Math.Min(chart.TimelineLengthMs * 0.35, MusicController.CurrentTrack.Length)) < 500);
        }

        [Test]
        public void TestExternalPreviewPlaybackProgressAndSeek()
        {
            var previewSource = new TestPreviewPlaybackSource(8000);

            AddStep("use external preview transport with track controls disabled", () =>
            {
                MusicController.AllowTrackControl.Value = false;
                MusicController.SetPreviewPlaybackSource(previewSource);
                previewSource.Seek(2000);
            });

            AddUntilStep("progress follows external preview position",
                () => Math.Abs(progressFill.DrawWidth - lineGraph.DrawWidth * (2000d / chart.TimelineLengthMs)) < 3);

            AddStep("advance external preview position", () => previewSource.Seek(5000));
            AddUntilStep("progress follows external clock updates",
                () => Math.Abs(playhead.X - (lineGraph.X + lineGraph.DrawWidth * (5000d / chart.TimelineLengthMs))) < 3);

            AddStep("seek through NPS HUD", () =>
            {
                moveToProgress(lineGraph, 0.75f);
                InputManager.PressButton(MouseButton.Left);
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddUntilStep("NPS HUD seeks external preview transport",
                () => Math.Abs(previewSource.CurrentTime - Math.Min(chart.TimelineLengthMs * 0.75, previewSource.EndTime)) < 1);

            AddStep("release external preview transport", () =>
            {
                MusicController.SetPreviewPlaybackSource(null);
                MusicController.AllowTrackControl.Value = true;
            });
        }

        private void moveToProgress(Drawable graph, float fraction)
        {
            Vector2 position = graph.ToScreenSpace(new Vector2(graph.DrawWidth * fraction, graph.DrawHeight / 2));
            InputManager.MoveMouseTo(position);
        }

        private static bool coloursMatch(Colour4 first, Colour4 second)
        {
            const float tolerance = 0.005f;
            return Math.Abs(first.R - second.R) < tolerance
                   && Math.Abs(first.G - second.G) < tolerance
                   && Math.Abs(first.B - second.B) < tolerance
                   && Math.Abs(first.A - second.A) < tolerance;
        }

        private double seekTrackToProgress(double fraction)
        {
            double targetTime = Math.Min(chart.TimelineLengthMs * fraction, MusicController.CurrentTrack.Length);
            MusicController.CurrentTrack.Seek(targetTime);
            return targetTime / chart.TimelineLengthMs;
        }

        private static Beatmap createBeatmap()
        {
            var beatmap = new Beatmap
            {
                ControlPointInfo = new LegacyControlPointInfo(),
                BeatmapInfo =
                {
                    Ruleset = new ManiaRuleset().RulesetInfo,
                    BPM = 120,
                },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.ControlPointInfo.Add(1000, new TimingControlPoint { BeatLength = 250 });
            beatmap.ControlPointInfo.Add(1500, new DifficultyControlPoint { SliderVelocity = 2 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 500, Duration = 1500, Column = 0 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 4000, Duration = 2000, Column = 1 });

            return beatmap;
        }

        private sealed class TestPreviewPlaybackSource : IExternalPreviewPlaybackSource
        {
            public double CurrentTime { get; private set; }

            public double EndTime { get; }

            public bool IsRunning { get; private set; } = true;

            public TestPreviewPlaybackSource(double endTime)
            {
                EndTime = endTime;
            }

            public void Seek(double time) => CurrentTime = Math.Clamp(time, 0, EndTime);

            public void SetPlaying(bool playing) => IsRunning = playing;
        }
    }
}
