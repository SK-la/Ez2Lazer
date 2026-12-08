// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Database;
using osu.Game.IO.Serialization;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Mania.Edit;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Edit.Extension;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Mania.Tests.Editor
{
    public partial class TestSceneManiaComposeScreen : EditorClockTestScene
    {
        private EditorBeatmap editorBeatmap = null!;
        private ComposeScreen composeScreen = null!;
        private BeatmapEditorChangeHandler changeHandler = null!;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Cached]
        private EditorClipboard clipboard = new EditorClipboard();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("setup compose screen", () =>
            {
                var beatmap = new ManiaBeatmap(new StageDefinition(4))
                {
                    BeatmapInfo = { Ruleset = new ManiaRuleset().RulesetInfo },
                };

                beatmap.ControlPointInfo.Add(0, new TimingControlPoint());

                editorBeatmap = new EditorBeatmap(beatmap, new LegacyBeatmapSkin(beatmap.BeatmapInfo, null));
                changeHandler = new BeatmapEditorChangeHandler(editorBeatmap);

                Beatmap.Value = CreateWorkingBeatmap(editorBeatmap.PlayableBeatmap);

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(EditorBeatmap), editorBeatmap),
                        (typeof(IBeatSnapProvider), editorBeatmap),
                        (typeof(IEditorChangeHandler), changeHandler),
                        (typeof(OverlayColourProvider), new OverlayColourProvider(OverlayColourScheme.Green)),
                    },
                    Children = new Drawable[]
                    {
                        editorBeatmap,
                        composeScreen = new ComposeScreen { State = { Value = Visibility.Visible } },
                    }
                };
            });

            AddUntilStep("wait for composer", () => this.ChildrenOfType<HitObjectComposer>().SingleOrDefault()?.IsLoaded == true);
        }

        [Test]
        public void TestDefaultSkin()
        {
            AddStep("set default skin", () => skins.CurrentSkinInfo.Value = TrianglesSkin.CreateInfo().ToLiveUnmanaged());
        }

        [Test]
        public void TestLegacySkin()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = DefaultLegacySkin.CreateInfo().ToLiveUnmanaged());
        }

        [Test]
        public void TestExtensionBlockPastePreservesGapsAndSamples()
        {
            var sourceNotes = new List<ExtensionNote>();
            double targetTime = 0;

            AddStep("prepare extension block", () =>
            {
                targetTime = editorBeatmap.SnapTime(5000, null);
                var composer = getComposer();
                var set = composer.PlayfieldContent!.ColumnSet;

                while (set.Columns.Count < 7)
                    set.Append();

                sourceNotes.Add(set.AddNote(set.Columns[1], 1000));
                sourceNotes[0].Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo("block.wav", 73));
                sourceNotes.Add(set.AddNote(set.Columns[2], 1250, 250));
                sourceNotes.Add(set.AddNote(set.Columns[4], 1500));
                sourceNotes.Add(set.AddNote(set.Columns[5], 1750));
                sourceNotes.Add(set.AddNote(set.Columns[6], 2000));

                composer.PlayfieldContent.ExtensionOverlay.SelectNotes(sourceNotes);
            });

            AddAssert("extension selection can be copied", () => composeScreen.CanCopy.Value);
            AddStep("copy extension block", copyToEditorClipboard);
            AddAssert("block payload is serialized", () => clipboard.Content.Value.Contains("ruleset_specific_content"));
            AddAssert("paste is available", () => composeScreen.CanPaste.Value);
            AddStep("select destination cell", () =>
            {
                getComposer().PlayfieldContent!.SetSelectedCell(new ManiaEditorPlayfieldContent.CellTarget(true, 9, targetTime));
                InputManager.MoveMouseTo(new osuTK.Vector2(-100));
            });
            AddAssert("destination cell is recorded", () => getComposer().PlayfieldContent?.SelectedCell?.ColumnIndex == 9);
            AddStep("paste extension block", () => composeScreen.Paste());

            AddAssert("keeps block width and empty cells", () =>
            {
                var columns = getComposer().PlayfieldContent!.ColumnSet.Columns;
                return columns.Count == 15
                       && columns[9].Notes.Count == 1
                       && columns[10].Notes.Count == 1
                       && columns[11].Notes.Count == 0
                       && columns[12].Notes.Count == 1
                       && columns[13].Notes.Count == 1
                       && columns[14].Notes.Count == 1;
            });

            AddAssert("aligns the lower-left cell and keeps audio", () =>
            {
                bool scrollsDown = getComposer().ScrollingInfo.Direction.Value is osu.Game.Rulesets.UI.Scrolling.ScrollingDirection.Down
                                                                                  or osu.Game.Rulesets.UI.Scrolling.ScrollingDirection.Right;
                double anchorTime = scrollsDown ? 1000 : 2000;
                var columns = getComposer().PlayfieldContent!.ColumnSet.Columns;
                var first = columns[9].Notes.Single();
                var hold = columns[10].Notes.Single();

                return first.Time == targetTime + 1000 - anchorTime
                       && first.Samples.Single() is ConvertHitObjectParser.FileHitSampleInfo sample
                       && sample.Filename == "block.wav"
                       && sample.Volume == 73
                       && hold.Time == targetTime + 1250 - anchorTime
                       && hold.Duration == 250;
            });

            AddStep("undo block paste", () => changeHandler.RestoreState(-1));
            AddAssert("undo removes appended columns and pasted notes", () =>
            {
                var columns = getComposer().PlayfieldContent!.ColumnSet.Columns;

                return columns.Count == 7
                       && columns.SelectMany(column => column.Notes).Count() == 5
                       && columns.Skip(1).SelectMany(column => column.Notes).All(note => note.Time < targetTime);
            });
        }

        [Test]
        public void TestPlayfieldBlockPastesIntoExtensionColumns()
        {
            var first = new Note { Column = 0, StartTime = 1000 };
            first.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo("playfield.wav", 68));
            var second = new Note { Column = 2, StartTime = 1500 };
            double targetTime = 0;

            AddStep("prepare playfield selection", () =>
            {
                targetTime = editorBeatmap.SnapTime(4000, null);
                editorBeatmap.AddRange(new[] { first, second });
                editorBeatmap.SelectedHitObjects.AddRange(new[] { first, second });
            });

            AddAssert("playfield selection can be copied", () => composeScreen.CanCopy.Value);
            AddStep("copy playfield block", copyToEditorClipboard);
            AddAssert("playfield block payload is serialized", () => clipboard.Content.Value.Contains("ruleset_specific_content"));
            AddStep("select extension destination", () =>
            {
                getComposer().PlayfieldContent!.SetSelectedCell(new ManiaEditorPlayfieldContent.CellTarget(true, 4, targetTime));
                InputManager.MoveMouseTo(new osuTK.Vector2(-100));
            });
            AddAssert("extension destination is recorded", () => getComposer().PlayfieldContent?.SelectedCell?.ColumnIndex == 4);
            AddStep("paste playfield block", () => composeScreen.Paste());

            AddAssert("appends destination columns and preserves sample", () =>
            {
                var set = getComposer().PlayfieldContent!.ColumnSet;
                bool scrollsDown = getComposer().ScrollingInfo.Direction.Value is osu.Game.Rulesets.UI.Scrolling.ScrollingDirection.Down
                                                                                  or osu.Game.Rulesets.UI.Scrolling.ScrollingDirection.Right;
                double firstTime = scrollsDown ? targetTime : targetTime - 500;
                double secondTime = scrollsDown ? targetTime + 500 : targetTime;

                return set.Columns.Count >= 7
                       && set.Columns[4].Notes.Single().Time == firstTime
                       && set.Columns[6].Notes.Single().Time == secondTime
                       && set.Columns[4].Notes.Single().Samples.Single() is ConvertHitObjectParser.FileHitSampleInfo sample
                       && sample.Filename == "playfield.wav"
                       && sample.Volume == 68;
            });
        }

        [Test]
        public void TestExtensionBlockPastesIntoPlayfieldAndDropsOverflow()
        {
            double targetTime = 0;

            AddStep("prepare extension selection", () =>
            {
                targetTime = editorBeatmap.SnapTime(5000, null);
                var composer = getComposer();
                var set = composer.PlayfieldContent!.ColumnSet;

                while (set.Columns.Count < 7)
                    set.Append();

                var first = set.AddNote(set.Columns[1], 1000);
                first.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo("extension.wav", 82));
                var second = set.AddNote(set.Columns[3], 1500);
                var third = set.AddNote(set.Columns[6], 2000);

                composer.PlayfieldContent.ExtensionOverlay.SelectNotes(new[] { first, second, third });
            });

            AddStep("copy extension block", copyToEditorClipboard);
            AddAssert("extension block payload is serialized", () => clipboard.Content.Value.Contains("ruleset_specific_content"));
            AddStep("select playfield destination", () =>
            {
                getComposer().PlayfieldContent!.SetSelectedCell(new ManiaEditorPlayfieldContent.CellTarget(false, 1, targetTime));
                InputManager.MoveMouseTo(new osuTK.Vector2(-100));
            });
            AddAssert("playfield destination is recorded", () => getComposer().PlayfieldContent?.SelectedCell?.ColumnIndex == 1);
            AddStep("paste extension block", () => composeScreen.Paste());

            AddAssert("two in-range playfield notes are created", () =>
            {
                var notes = editorBeatmap.HitObjects.OfType<ManiaHitObject>().ToArray();
                return notes.Length == 2;
            });

            AddAssert("out-of-range columns are dropped", () =>
            {
                var notes = editorBeatmap.HitObjects.OfType<ManiaHitObject>().ToArray();
                return notes.Any(note => note.Column == 1) && notes.Any(note => note.Column == 3);
            });

            AddStep("check relative times", () =>
            {
                var notes = editorBeatmap.HitObjects.OfType<ManiaHitObject>().OrderBy(note => note.Column).ToArray();
                bool scrollsDown = getComposer().ScrollingInfo.Direction.Value is osu.Game.Rulesets.UI.Scrolling.ScrollingDirection.Down
                                                                                  or osu.Game.Rulesets.UI.Scrolling.ScrollingDirection.Right;
                double firstTime = scrollsDown ? targetTime : targetTime - 1000;
                double secondTime = scrollsDown ? targetTime + 500 : targetTime - 500;

                Assert.That(notes.Select(note => (note.Column, note.StartTime)), Is.EqualTo(new[] { (1, firstTime), (3, secondTime) }));
            });

            AddAssert("audio sample is preserved", () =>
            {
                var note = editorBeatmap.HitObjects.OfType<ManiaHitObject>().SingleOrDefault(hitObject => hitObject.Column == 1);
                return note?.Samples.SingleOrDefault() is ConvertHitObjectParser.FileHitSampleInfo sample
                       && sample.Filename == "extension.wav"
                       && sample.Volume == 82;
            });
        }

        [Test]
        public void TestRelativePasteWithoutSelectedCellFallsBackToDefault()
        {
            var first = new Note { Column = 0, StartTime = 1000 };
            var second = new Note { Column = 2, StartTime = 1500 };

            AddStep("prepare playfield selection", () =>
            {
                editorBeatmap.AddRange(new[] { first, second });
                editorBeatmap.SelectedHitObjects.AddRange(new[] { first, second });
            });
            AddStep("copy playfield notes", copyToEditorClipboard);
            AddAssert("legacy payload is serialized", () => clipboard.Content.Value.Contains("hit_objects"));
            AddAssert("paste is available", () => composeScreen.CanPaste.Value);
            AddStep("move cursor away from cells", () => InputManager.MoveMouseTo(new osuTK.Vector2(-100)));
            AddStep("paste with default behaviour", () => composeScreen.Paste());

            AddAssert("default paste still creates both notes", () => editorBeatmap.HitObjects.Count == 4);
        }

        [Test]
        public void TestClickingCellsStoresPasteAnchor()
        {
            AddStep("add extension columns", () =>
            {
                var playfieldContent = getComposer().PlayfieldContent!;
                var columns = playfieldContent.ColumnSet.Columns;

                while (columns.Count < 2)
                    playfieldContent.ColumnSet.Append();
            });
            AddUntilStep("wait for extension column", () => this.ChildrenOfType<DrawableExtensionColumn>().Count() == 2);
            AddStep("click extension cell", () =>
            {
                var lane = this.ChildrenOfType<DrawableExtensionColumn>().Single(column => column.Column.Number.Value == 2).Lane;
                InputManager.MoveMouseTo(lane.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddAssert("extension cell is the paste anchor", () =>
            {
                var cell = getComposer().PlayfieldContent?.SelectedCell;
                return cell is { IsExtension: true, ColumnIndex: 1 };
            });

            AddStep("click playfield cell", () =>
            {
                var column = getComposer().Playfield.Stages.SelectMany(stage => stage.Columns).First();
                InputManager.MoveMouseTo(column.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });
            AddAssert("playfield cell replaces the anchor", () =>
            {
                var cell = getComposer().PlayfieldContent?.SelectedCell;
                return cell is { IsExtension: false, ColumnIndex: 0 };
            });
        }

        private ManiaHitObjectComposer getComposer() => this.ChildrenOfType<ManiaHitObjectComposer>().Single();

        private void copyToEditorClipboard()
        {
            var content = new ClipboardContent(editorBeatmap);
            getComposer().CopyAdditionalContent(content);
            clipboard.Content.Value = content.Serialize();
        }
    }
}
