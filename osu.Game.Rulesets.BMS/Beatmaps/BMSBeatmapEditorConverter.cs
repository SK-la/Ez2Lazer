// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    internal class BMSBeatmapEditorConverter : IBeatmapConverter
    {
        private Action<HitObject, IEnumerable<HitObject>>? objectConverted;

        public event Action<HitObject, IEnumerable<HitObject>> ObjectConverted
        {
            add => objectConverted += value;
            remove => objectConverted -= value;
        }

        public IBeatmap Beatmap { get; }

        public BMSBeatmapEditorConverter(IBeatmap beatmap)
        {
            Beatmap = beatmap;
        }

        public bool CanConvert()
        {
            if (Beatmap is BMSBeatmap)
                return true;

            return Beatmap.HitObjects.Count > 0 && Beatmap.HitObjects.All(hitObject => hitObject is BMSHitObject);
        }

        public IBeatmap Convert(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            BMSHitObject[] sourceObjects = Beatmap.HitObjects.OfType<BMSHitObject>().ToArray();
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(Beatmap);
            converted.BeatmapInfo = Beatmap.BeatmapInfo.Clone();

            cancellationToken.ThrowIfCancellationRequested();

            for (int i = 0; i < sourceObjects.Length; i++)
                objectConverted?.Invoke(sourceObjects[i], new[] { converted.HitObjects[i] });

            return converted;
        }
    }
}
