// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Audio;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Mania.Edit.Extension;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;

namespace osu.Game.Rulesets.Mania.Edit
{
    [Cached]
    public partial class ManiaHitObjectComposer : ScrollingHitObjectComposer<ManiaHitObject, ManiaAction>
    {
        public override Bindable<TernaryState>? SelectionNewComboState => null;

        private DrawableManiaEditorRuleset drawableRuleset = null!;

        [Resolved]
        private EditorScreenWithTimeline? screenWithTimeline { get; set; }

        [Resolved(CanBeNull = true)]
        private EzEditorColumnEditState? columnEditState { get; set; }

        [Resolved(CanBeNull = true)]
        private IEditorChangeHandler? changeHandler { get; set; }

        private ExtensionColumnSetStateContributor? extensionStateContributor;

        public ManiaHitObjectComposer(Ruleset ruleset)
            : base(ruleset)
        {
        }

        private Bindable<bool> limitPlacementToCurrentTime = null!;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            limitPlacementToCurrentTime = config.GetBindable<bool>(OsuSetting.EditorLimitedDistanceSnap);
        }

        public override SnapResult FindSnappedPositionAndTime(Vector2 screenSpacePosition)
        {
            if (limitPlacementToCurrentTime.Value
                && BlueprintContainer.CurrentHitObjectPlacement?.PlacementActive == PlacementBlueprint.PlacementState.Waiting)
            {
                if (PlayfieldAtScreenSpacePosition(screenSpacePosition) is ScrollingPlayfield playfield)
                {
                    double time = BeatSnapProvider.SnapTime(EditorClock.CurrentTime);
                    return base.FindSnappedPositionAndTime(playfield.ScreenSpacePositionAtTime(time));
                }
            }

            return base.FindSnappedPositionAndTime(screenSpacePosition);
        }

        public new ManiaPlayfield Playfield => drawableRuleset.Playfield;

        public IScrollingInfo ScrollingInfo => drawableRuleset.ScrollingInfo;

        public override bool CanCopyAdditionalContent => PlayfieldContent?.ExtensionOverlay.HasSelection == true;

        protected override Playfield PlayfieldAtScreenSpacePosition(Vector2 screenSpacePosition) =>
            Playfield.GetColumnByPosition(screenSpacePosition);

        protected override DrawableRuleset<ManiaHitObject> CreateDrawableRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod> mods) =>
            drawableRuleset = new DrawableManiaEditorRuleset(ruleset, beatmap, mods);

        protected override ComposeBlueprintContainer CreateBlueprintContainer()
            => new ManiaBlueprintContainer(this);

        protected override BeatSnapGrid CreateBeatSnapGrid() => new ManiaBeatSnapGrid();

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var container = new DependencyContainer(base.CreateChildDependencies(parent));
            parent.TryGet(out EzConfigStore? configStore);
            container.CacheAs(new ManiaEditorDivisorPaletteBinding(configStore));
            return container;
        }

        protected override Drawable CreatePlayfieldContentRoot(Drawable defaultContent)
            => PlayfieldContent = new ManiaEditorPlayfieldContent(defaultContent, Playfield, ScrollingInfo, TOOLBOX_EXPANDED_SIZE_RIGHT - TOOLBOX_CONTRACTED_SIZE_RIGHT,
                // Placement follows the active composition tool, like the playfield: note -> taps, hold -> holds.
                () => BlueprintContainer.CurrentTool switch
                {
                    NoteCompositionTool => ExtensionPlacementMode.Tap,
                    HoldNoteCompositionTool => ExtensionPlacementMode.Hold,
                    _ => ExtensionPlacementMode.None,
                },
                // Column insert/remove is its own mode, owned by the editor's switch rather than by the current tool.
                () => columnEditState?.ColumnEditMode.Value == true);

        /// <summary>
        /// The playfield content root, which also hosts the extension columns.
        /// </summary>
        internal ManiaEditorPlayfieldContent? PlayfieldContent { get; private set; }

        /// <summary>
        /// Hands the current selection over to the extension columns, when a completed drag ended on them.
        /// </summary>
        /// <returns>Whether the objects were moved out of the playfield.</returns>
        /// <remarks>
        /// The removal joins the ongoing drag transaction, so editor undo brings the notes back to the playfield and takes
        /// the extension notes out again, because the dock's state is part of the same snapshot.
        /// </remarks>
        internal bool TryDropSelectionIntoExtensionColumns(Vector2 screenSpacePosition)
        {
            if (PlayfieldContent == null || !PlayfieldContent.ContainsExtensionColumns(screenSpacePosition))
                return false;

            var dropped = EditorBeatmap.SelectedHitObjects.OfType<ManiaHitObject>().ToArray();

            if (dropped.Length == 0 || !PlayfieldContent.DropIntoExtensionColumns(dropped, screenSpacePosition))
                return false;

            foreach (var hitObject in dropped)
                EditorBeatmap.Remove(hitObject);

            return true;
        }

        internal void SelectPlayfieldCell(Column column, Vector2 screenSpacePosition)
        {
            double time = BeatSnapProvider.SnapTime(column.TimeAtScreenSpacePosition(screenSpacePosition));
            PlayfieldContent?.SetSelectedCell(new ManiaEditorPlayfieldContent.CellTarget(false, column.Index, time));
        }

        public override void CopyAdditionalContent(ClipboardContent content)
        {
            ManiaClipboardPayload? payload = createClipboardPayload();

            if (payload != null)
                content.RulesetSpecificContent = JsonConvert.SerializeObject(payload);
        }

        public override bool CutAdditionalContent()
        {
            if (PlayfieldContent?.ExtensionOverlay.HasSelection != true)
                return false;

            PlayfieldContent.ExtensionOverlay.DeleteSelection();
            PlayfieldContent.ExtensionOverlay.ClearSelection();
            NotifyClipboardAvailabilityChanged();
            return true;
        }

        public override bool PasteAdditionalContent(ClipboardContent content)
        {
            if (BlueprintContainer.CurrentTool is not SelectTool
                || string.IsNullOrEmpty(content.RulesetSpecificContent)
                || PlayfieldContent?.SelectedCell is not ManiaEditorPlayfieldContent.CellTarget selectedCell)
                return false;

            ManiaClipboardPayload? payload;

            try
            {
                payload = JsonConvert.DeserializeObject<ManiaClipboardPayload>(content.RulesetSpecificContent);
            }
            catch (JsonException)
            {
                return false;
            }

            if (payload == null || payload.Version != 1 || payload.ColumnCount <= 0 || payload.Notes.Count == 0)
                return false;

            if (payload.Notes.Any(note => note.ColumnOffset < 0
                                          || note.ColumnOffset >= payload.ColumnCount
                                          || !double.IsFinite(note.TimeOffset)
                                          || !double.IsFinite(note.Duration)
                                          || note.Duration < 0))
                return false;

            var targetCell = selectedCell;
            var inputManager = GetContainingInputManager();

            if (inputManager != null && PlayfieldContent.TryGetHoveredCell(inputManager.CurrentState.Mouse.Position, out var hoveredCell))
            {
                targetCell = hoveredCell;
                PlayfieldContent.SetSelectedCell(hoveredCell);
            }

            targetCell = targetCell with { Time = BeatSnapProvider.SnapTime(targetCell.Time) };

            if (targetCell.IsExtension)
                pasteIntoExtensionColumns(payload, targetCell);
            else
                pasteIntoPlayfield(payload, targetCell);

            return true;
        }

        private ManiaClipboardPayload? createClipboardPayload()
        {
            var sourceNotes = new List<ClipboardNoteSource>();
            var selectedExtensionNotes = PlayfieldContent?.ExtensionOverlay.SelectedNotes;

            if (selectedExtensionNotes is { Count: > 0 } && PlayfieldContent != null)
            {
                foreach (var note in selectedExtensionNotes)
                {
                    if (note.Column == null)
                        continue;

                    sourceNotes.Add(new ClipboardNoteSource(
                        PlayfieldContent.ColumnSet.Columns.IndexOf(note.Column),
                        note.Time,
                        note.Duration,
                        note.Samples));
                }
            }
            else
            {
                foreach (var hitObject in EditorBeatmap.SelectedHitObjects.OfType<ManiaHitObject>())
                {
                    sourceNotes.Add(new ClipboardNoteSource(
                        hitObject.Column,
                        hitObject.StartTime,
                        hitObject is HoldNote hold ? hold.Duration : 0,
                        hitObject.Samples));
                }
            }

            if (sourceNotes.Count == 0)
                return null;

            bool scrollsDown = ScrollingInfo.Direction.Value is ScrollingDirection.Down or ScrollingDirection.Right;
            int firstColumn = sourceNotes.Min(note => note.Column);
            int lastColumn = sourceNotes.Max(note => note.Column);
            double anchorTime = scrollsDown
                ? sourceNotes.Min(note => note.Time)
                : sourceNotes.Max(note => note.Time + note.Duration);

            return new ManiaClipboardPayload
            {
                ColumnCount = lastColumn - firstColumn + 1,
                Notes = sourceNotes.Select(note => new ManiaClipboardNote
                {
                    ColumnOffset = note.Column - firstColumn,
                    TimeOffset = note.Time - anchorTime,
                    Duration = note.Duration,
                    Samples = note.Samples.Select(ManiaClipboardSample.From).ToList(),
                }).ToList(),
            };
        }

        private void pasteIntoExtensionColumns(ManiaClipboardPayload payload, ManiaEditorPlayfieldContent.CellTarget targetCell)
        {
            if (PlayfieldContent == null)
                return;

            var columnSet = PlayfieldContent.ColumnSet;
            int firstColumn = Math.Clamp(targetCell.ColumnIndex, 0, ExtensionColumnSet.MAX_COLUMN_COUNT - 1);
            long requestedLastColumn = (long)firstColumn + payload.ColumnCount - 1;
            int lastColumn = (int)Math.Min(requestedLastColumn, ExtensionColumnSet.MAX_COLUMN_COUNT - 1);

            changeHandler?.BeginChange();

            while (columnSet.Columns.Count <= lastColumn)
                columnSet.Append();

            var addedNotes = new List<ExtensionNote>();

            foreach (var clipboardNote in payload.Notes)
            {
                long requestedColumn = (long)firstColumn + clipboardNote.ColumnOffset;

                if (requestedColumn > lastColumn)
                    continue;

                int columnIndex = (int)requestedColumn;
                var note = columnSet.AddNote(
                    columnSet.Columns[columnIndex],
                    targetCell.Time + clipboardNote.TimeOffset,
                    clipboardNote.Duration);

                foreach (var sample in clipboardNote.Samples)
                    note.Samples.Add(sample.ToHitSampleInfo());

                addedNotes.Add(note);
            }

            changeHandler?.EndChange();

            EditorBeatmap.SelectedHitObjects.Clear();
            PlayfieldContent.ExtensionOverlay.SelectNotes(addedNotes);
        }

        private void pasteIntoPlayfield(ManiaClipboardPayload payload, ManiaEditorPlayfieldContent.CellTarget targetCell)
        {
            var addedObjects = new List<ManiaHitObject>();

            EditorBeatmap.BeginChange();
            EditorBeatmap.SelectedHitObjects.Clear();

            foreach (var clipboardNote in payload.Notes)
            {
                long requestedColumn = (long)targetCell.ColumnIndex + clipboardNote.ColumnOffset;

                if (requestedColumn < 0 || requestedColumn >= Playfield.TotalColumns)
                    continue;

                int column = (int)requestedColumn;
                var note = new ExtensionNote(targetCell.Time + clipboardNote.TimeOffset, clipboardNote.Duration);

                foreach (var sample in clipboardNote.Samples)
                    note.Samples.Add(sample.ToHitSampleInfo());

                var hitObject = ExtensionNoteConversion.ToPlayfieldObject(note, column, note.Time);
                EditorBeatmap.Add(hitObject);
                addedObjects.Add(hitObject);
            }

            EditorBeatmap.SelectedHitObjects.AddRange(addedObjects);
            EditorBeatmap.EndChange();
        }

        protected override IReadOnlyList<CompositionTool<ManiaAction>> CompositionTools => new CompositionTool<ManiaAction>[]
        {
            new NoteCompositionTool(),
            new HoldNoteCompositionTool()
        };

        public override string ConvertSelectionToString()
            => string.Join(',', EditorBeatmap.SelectedHitObjects.Cast<ManiaHitObject>().OrderBy(h => h.StartTime)
                                             .Select(h => FormattableString.Invariant($"{Math.Round(h.StartTime)}|{h.Column}")));

        // 123|0,456|1,789|2 ...
        private static readonly Regex selection_regex = new Regex(@"^\d+\|\d+(,\d+\|\d+)*$", RegexOptions.Compiled);

        public override void SelectFromTimestamp(double timestamp, string objectDescription)
        {
            if (!selection_regex.IsMatch(objectDescription))
                return;

            List<ManiaHitObject> remainingHitObjects = EditorBeatmap.HitObjects.Cast<ManiaHitObject>().Where(h => h.StartTime >= timestamp).ToList();
            string[] objectDescriptions = objectDescription.Split(',');

            for (int i = 0; i < objectDescriptions.Length; i++)
            {
                string[] split = objectDescriptions[i].Split('|');
                if (split.Length != 2)
                    continue;

                if (!int.TryParse(split[0], out int time) || !int.TryParse(split[1], out int column))
                    continue;

                ManiaHitObject? current = remainingHitObjects.FirstOrDefault(h => Precision.AlmostEquals(h.StartTime, time, 0.5) && h.Column == column);

                if (current == null)
                    continue;

                EditorBeatmap.SelectedHitObjects.Add(current);

                if (i < objectDescriptions.Length - 1)
                    remainingHitObjects = remainingHitObjects.Where(h => h != current && h.StartTime >= current.StartTime).ToList();
            }
        }

        protected override void Update()
        {
            base.Update();

            if (screenWithTimeline?.TimelineArea.Timeline != null)
                drawableRuleset.TimelineTimeRange = EditorClock.TrackLength / screenWithTimeline.TimelineArea.Timeline.CurrentZoom.Value / 2;
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            // The dock draws its own beat lines (it cannot share the playfield's, which lives in a scaled space), so it
            // only needs to be told which range owns them.
            if (PlayfieldContent is { } playfieldContent)
                playfieldContent.ExtensionSelectionTimeRange = extensionSelectionTimeRange();

            // Leaving the selection tool drops the dock's selection, matching the playfield's own selection behaviour.
            if (PlayfieldContent is { } selectionPlayfieldContent && BlueprintContainer.CurrentTool is not SelectTool)
                selectionPlayfieldContent.ExtensionOverlay.ClearSelection();
        }

        /// <summary>
        /// The time range the dock's own beat lines should highlight, or <c>null</c> to leave them to the cursor.
        /// </summary>
        private (double start, double end)? extensionSelectionTimeRange()
        {
            var notes = PlayfieldContent?.ExtensionOverlay.SelectedNotes;

            if (notes is not { Count: > 0 })
                return null;

            double start = double.MaxValue;
            double end = double.MinValue;

            foreach (var note in notes)
            {
                start = Math.Min(start, note.Time);
                end = Math.Max(end, note.Time + note.Duration);
            }

            return (start, end);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Selection belongs to one region at a time. The columns report when they take it; the playfield is
            // observed through its own selection list, which also covers selections made without a click on it.
            if (PlayfieldContent != null)
                PlayfieldContent.ExtensionOverlay.SelectionChanged += onExtensionSelectionChanged;

            EditorBeatmap.SelectedHitObjects.CollectionChanged += onPlayfieldSelectionChanged;

            // The columns live outside the encoded beatmap, so they contribute their own block to the shared snapshots
            // and every undo step restores both regions together.
            if (PlayfieldContent is { } playfieldContent)
            {
                extensionStateContributor = new ExtensionColumnSetStateContributor(playfieldContent.ColumnSet, EditorBeatmap.Storyboard);
                extensionStateContributor.LoadStoryboardSamples();

                if (changeHandler is EditorChangeHandler handler)
                    handler.AddContributor(extensionStateContributor);
            }

            // Only a composer with extension columns shows the editor's column-edit switch.
            columnEditState?.Available.Value = true;
        }

        private void onExtensionSelectionChanged()
        {
            NotifyClipboardAvailabilityChanged();

            if (PlayfieldContent?.ExtensionOverlay.HasSelection != true)
                return;

            SetSelectTool();
            EditorBeatmap.SelectedHitObjects.Clear();
        }

        private readonly record struct ClipboardNoteSource(int Column, double Time, double Duration, IEnumerable<HitSampleInfo> Samples);

        private sealed class ManiaClipboardPayload
        {
            public int Version { get; set; } = 1;
            public int ColumnCount { get; set; }
            public List<ManiaClipboardNote> Notes { get; set; } = new List<ManiaClipboardNote>();
        }

        private sealed class ManiaClipboardNote
        {
            public int ColumnOffset { get; set; }
            public double TimeOffset { get; set; }
            public double Duration { get; set; }
            public List<ManiaClipboardSample> Samples { get; set; } = new List<ManiaClipboardSample>();
        }

        private sealed class ManiaClipboardSample
        {
            public int Type { get; set; }
            public string Name { get; set; } = string.Empty;
            public string Bank { get; set; } = string.Empty;
            public string? Suffix { get; set; }
            public int Volume { get; set; }
            public bool EditorAutoBank { get; set; }
            public bool UseBeatmapSamples { get; set; }
            public bool BankSpecified { get; set; }
            public int CustomSampleBank { get; set; }
            public bool IsLayered { get; set; }
            public string? Filename { get; set; }

            public static ManiaClipboardSample From(HitSampleInfo sample)
            {
                var data = new ManiaClipboardSample
                {
                    Name = sample.Name,
                    Bank = sample.Bank,
                    Suffix = sample.Suffix,
                    Volume = sample.Volume,
                    EditorAutoBank = sample.EditorAutoBank,
                    UseBeatmapSamples = sample.UseBeatmapSamples,
                };

                switch (sample)
                {
                    case ConvertHitObjectParser.FileHitSampleInfo fileSample:
                        data.Type = 2;
                        data.Filename = fileSample.Filename;
                        break;

                    case ConvertHitObjectParser.LegacyHitSampleInfo legacySample:
                        data.Type = 1;
                        data.BankSpecified = legacySample.BankSpecified;
                        data.CustomSampleBank = legacySample.CustomSampleBank;
                        data.IsLayered = legacySample.IsLayered;
                        break;
                }

                return data;
            }

            public HitSampleInfo ToHitSampleInfo()
            {
                switch (Type)
                {
                    case 2:
                        return new ConvertHitObjectParser.FileHitSampleInfo(Filename ?? string.Empty, Volume);

                    case 1:
                        return new ConvertHitObjectParser.LegacyHitSampleInfo(
                            Name,
                            BankSpecified ? Bank : null,
                            Volume,
                            EditorAutoBank,
                            CustomSampleBank,
                            IsLayered)
                        {
                            BankSpecified = BankSpecified,
                        };

                    default:
                        return new HitSampleInfo(Name, Bank, Suffix, Volume, EditorAutoBank, UseBeatmapSamples);
                }
            }
        }

        private void onPlayfieldSelectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (EditorBeatmap.SelectedHitObjects.Count > 0)
                PlayfieldContent?.ExtensionOverlay.ClearSelection();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (extensionStateContributor != null && changeHandler is EditorChangeHandler handler)
                handler.RemoveContributor(extensionStateContributor);

            if (PlayfieldContent.IsNotNull())
                PlayfieldContent.ExtensionOverlay.SelectionChanged -= onExtensionSelectionChanged;

            if (EditorBeatmap.IsNotNull())
                EditorBeatmap.SelectedHitObjects.CollectionChanged -= onPlayfieldSelectionChanged;

            columnEditState?.Available.Value = false;

            base.Dispose(isDisposing);
        }
    }
}
