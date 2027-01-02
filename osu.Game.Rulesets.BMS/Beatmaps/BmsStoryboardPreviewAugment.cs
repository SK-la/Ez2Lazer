// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Runtime.CompilerServices;
using osu.Game.IO;
using osu.Game.Storyboards;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Merges BMS non-note BGM events into a <see cref="Storyboard"/> so the standard
    /// osu! preview / storyboard sample scheduling can see them.
    ///
    /// Called only from inside the BMS ruleset assembly (e.g. <see cref="BMSWorkingBeatmap.GetStoryboard"/>).
    /// </summary>
    public static class BmsStoryboardPreviewAugment
    {
        public const string SAMPLE_LAYER_NAME = "BMSBackgroundSamples";

        private static readonly ConditionalWeakTable<Storyboard, AugmentationState> augmentedStoryboards = new ConditionalWeakTable<Storyboard, AugmentationState>();

        /// <summary>
        /// Re-decode a BMS chart file from disk and augment <paramref name="storyboard"/> with its BGM events.
        /// Useful for callers that hold a chart path but no parsed <see cref="BMSBeatmap"/> instance.
        /// </summary>
        public static void Augment(Storyboard storyboard, string chartFilePath, IReadOnlyList<int>? selectedRandoms = null)
        {
            if (!File.Exists(chartFilePath))
                return;

            using var stream = File.OpenRead(chartFilePath);
            using var reader = new LineBufferedReader(stream);
            var decoder = new BMSBeatmapDecoder(isPms: false, selectedRandoms: selectedRandoms).ConfigureForPath(chartFilePath);

            if (decoder.Decode(reader) is not BMSBeatmap bms || bms.BackgroundSoundEvents.Count == 0)
                return;

            Augment(storyboard, bms.BackgroundSoundEvents);
        }

        /// <summary>
        /// Augment <paramref name="storyboard"/> with the supplied background sound events.
        /// </summary>
        public static void Augment(Storyboard storyboard, IEnumerable<BmsBackgroundSoundEvent> backgroundSoundEvents)
        {
            var events = backgroundSoundEvents
                         .Where(e => !string.IsNullOrEmpty(e.Filename))
                         .Select(e => new BackgroundSoundEventKey(e.Time, e.Filename.Replace('\\', '/')))
                         .ToArray();

            if (events.Length == 0)
                return;

            BackgroundSoundEventKey[] signature = events.OrderBy(e => e.Time).ThenBy(e => e.Filename, StringComparer.Ordinal).ToArray();
            var state = augmentedStoryboards.GetValue(storyboard, _ => new AugmentationState());

            lock (state)
            {
                if (state.EventSets.Any(existing => existing.SequenceEqual(signature)))
                    return;

                var sampleLayer = storyboard.GetLayer(SAMPLE_LAYER_NAME);

                foreach (var e in events)
                    sampleLayer.Add(new StoryboardSampleInfo(StoryboardElementSource.Beatmap, e.Filename, e.Time, 100));

                state.EventSets.Add(signature);
            }
        }

        private sealed class AugmentationState
        {
            public List<BackgroundSoundEventKey[]> EventSets { get; } = new List<BackgroundSoundEventKey[]>();
        }

        private readonly record struct BackgroundSoundEventKey(double Time, string Filename);
    }
}
