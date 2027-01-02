// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Mods;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Replays;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Mods
{
    public class BMSModEasy : ModEasy, IApplicableHealthProcessor
    {
        public override LocalisableString Description => "Wider hit windows and the Easy gauge.";

        public HealthProcessor CreateHealthProcessor(double drainStartTime)
            => new BMSNoFailHealthProcessor(drainStartTime, BmsGaugeType.Easy);
    }

    public class BMSModNoFail : ModNoFail
    {
        public override LocalisableString Description => "You can't fail, no matter what.";
    }

    public class BMSModHardRock : ModHardRock
    {
        public override LocalisableString Description => "Tighter hit windows for a more challenging experience.";
    }

    public class BMSModSuddenDeath : ModSuddenDeath
    {
        public override LocalisableString Description => "Miss and fail.";
    }

    public class BMSModAutoplay : ModAutoplay
    {
        public override LocalisableString Description => "Watch a perfect automated play through the song.";

        public override ModReplayData CreateReplayData(IBeatmap beatmap, IReadOnlyList<Mod> mods)
        {
            if (BmsRuntimeAudioContext.PreferNativeAutoplayReplay)
                return new ModReplayData(new BMSAutoGenerator(beatmap).Generate(), new ModCreatedUser { Username = @"bms topus" });

            ManiaBeatmap mania = beatmap as ManiaBeatmap ?? ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(beatmap);
            return new ManiaModAutoplay().CreateReplayData(mania, mods);
        }
    }

    public class BMSModRandom : ModRandom, IApplicableAfterBeatmapConversion
    {
        public override LocalisableString Description => "Randomize the lane positions of notes.";

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            int seed = EzModSeed.Resolve(Seed);

            var rng = new Random(seed);

            foreach (int[] group in BMSStageModHelper.GetRegularLaneGroups(beatmap))
            {
                int[] shuffledColumns = group.OrderBy(_ => rng.Next()).ToArray();

                foreach (var hitObject in beatmap.HitObjects)
                    randomiseColumn(hitObject, group, shuffledColumns);
            }
        }

        private static void randomiseColumn(HitObject hitObject, int[] group, int[] shuffledColumns)
        {
            if (BMSStageModHelper.HasColumn(hitObject))
            {
                int columnIndex = Array.IndexOf(group, BMSStageModHelper.GetColumn(hitObject));

                if (columnIndex >= 0)
                    BMSStageModHelper.SetColumn(hitObject, shuffledColumns[columnIndex]);
            }

            foreach (var nested in hitObject.NestedHitObjects)
                randomiseColumn(nested, group, shuffledColumns);
        }
    }

    /// <summary>
    /// Horizontal mirror for BMS. Lane groups are split at scratch columns so non-scratch lanes can mirror without moving scratch.
    /// </summary>
    public class BMSModMirror : ModMirror, IApplicableAfterBeatmapConversion
    {
        public override LocalisableString Description => "Flip the playfield horizontally.";

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            foreach (int[] group in BMSStageModHelper.GetRegularLaneGroups(beatmap))
            {
                foreach (var hitObject in beatmap.HitObjects)
                    mirrorColumn(hitObject, group);
            }
        }

        private static void mirrorColumn(HitObject hitObject, int[] group)
        {
            if (BMSStageModHelper.HasColumn(hitObject))
            {
                int columnIndex = Array.IndexOf(group, BMSStageModHelper.GetColumn(hitObject));

                if (columnIndex >= 0)
                    BMSStageModHelper.SetColumn(hitObject, group[group.Length - 1 - columnIndex]);
            }

            foreach (var nested in hitObject.NestedHitObjects)
                mirrorColumn(nested, group);
        }
    }

    /// <summary>
    /// Move 1P scratch from the default left column (0) to the right (7) without mirroring key lanes.
    /// Applies only to native <see cref="BMSHitObject"/> maps: 8 columns, single scratch at column 0.
    /// </summary>
    public class BMSModScratchLaneRight : Mod, IApplicableAfterBeatmapConversion
    {
        public override string Name => "Scratch right";
        public override string Acronym => "SR";
        public override ModType Type => ModType.Conversion;

        public override LocalisableString Description => "Places the scratch lane on the right (7K + 1S). Key order is unchanged; only the scratch column moves.";

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            int totalColumns = BMSStageModHelper.GetTotalColumns(beatmap);
            IReadOnlyList<int> scratchCols = BMSStageModHelper.GetScratchColumns(beatmap);

            if (totalColumns != 8 || scratchCols.Count != 1 || scratchCols[0] != 0)
                return;

            foreach (var ho in beatmap.HitObjects)
                remapScratchRightRecursive(ho, scratchCols[0]);
        }

        private static void remapScratchRightRecursive(HitObject hitObject, int scratchColumn)
        {
            if (BMSStageModHelper.HasColumn(hitObject))
            {
                int column = BMSStageModHelper.GetColumn(hitObject);

                if (column == scratchColumn)
                    BMSStageModHelper.SetColumn(hitObject, 7);
                else if (column >= 1 && column <= 7)
                    BMSStageModHelper.SetColumn(hitObject, column - 1);
            }

            foreach (var nested in hitObject.NestedHitObjects)
                remapScratchRightRecursive(nested, scratchColumn);
        }
    }

    /// <summary>
    /// Splits columns into contiguous segments separated by scratch lanes for mirror/random.
    /// Supports native <see cref="BMSHitObject"/> and mania-converted <see cref="BmsManiaNote"/> charts.
    /// </summary>
    internal static class BMSStageModHelper
    {
        public static IEnumerable<int[]> GetRegularLaneGroups(IBeatmap beatmap)
        {
            var scratchColumns = GetScratchColumns(beatmap);

            int totalColumns = GetTotalColumns(beatmap);

            if (scratchColumns.Count == 0)
            {
                if (totalColumns > 0)
                    yield return Enumerable.Range(0, totalColumns).ToArray();

                yield break;
            }

            int start = 0;

            foreach (int scratchColumn in scratchColumns)
            {
                if (scratchColumn > start)
                    yield return Enumerable.Range(start, scratchColumn - start).ToArray();

                start = scratchColumn + 1;
            }

            if (start < totalColumns)
                yield return Enumerable.Range(start, totalColumns - start).ToArray();
        }

        public static IReadOnlyList<int> GetScratchColumns(IBeatmap beatmap)
        {
            var set = new HashSet<int>();

            foreach (var ho in beatmap.HitObjects)
                collectScratchColumnsRecursive(ho, set);

            return set.OrderBy(c => c).ToArray();
        }

        private static void collectScratchColumnsRecursive(HitObject hitObject, HashSet<int> set)
        {
            if (IsScratch(hitObject))
                set.Add(GetColumn(hitObject));

            foreach (var nested in hitObject.NestedHitObjects)
                collectScratchColumnsRecursive(nested, set);
        }

        public static int GetTotalColumns(IBeatmap beatmap)
        {
            if (beatmap is ManiaBeatmap mb)
                return mb.TotalColumns;

            int declaredColumns = beatmap is BMSBeatmap bmsBeatmap
                ? bmsBeatmap.TotalColumns
                : Math.Max(0, (int)Math.Round(beatmap.Difficulty.CircleSize));

            return Math.Max(declaredColumns, maxColumn(beatmap) + 1);
        }

        private static int maxColumn(IBeatmap beatmap)
        {
            int max = -1;

            foreach (var ho in beatmap.HitObjects)
                max = Math.Max(max, maxColumnRecursive(ho));

            return max;
        }

        private static int maxColumnRecursive(HitObject hitObject)
        {
            int m = HasColumn(hitObject) ? GetColumn(hitObject) : -1;

            foreach (var nested in hitObject.NestedHitObjects)
                m = Math.Max(m, maxColumnRecursive(nested));

            return m;
        }

        public static bool IsScratch(HitObject hitObject) => hitObject switch
        {
            BMSHitObject b => b.IsScratch,
            BmsManiaNote n => n.IsScratch,
            BmsManiaHoldNote h => h.IsScratch,
            _ => false,
        };

        public static bool HasColumn(HitObject hitObject) => hitObject is ManiaHitObject or BMSHitObject;

        public static int GetColumn(HitObject hitObject) => hitObject switch
        {
            ManiaHitObject m => m.Column,
            BMSHitObject b => b.Column,
            _ => 0,
        };

        public static void SetColumn(HitObject hitObject, int column)
        {
            switch (hitObject)
            {
                case ManiaHitObject m:
                    m.Column = column;
                    break;

                case BMSHitObject b:
                    b.Column = column;
                    break;
            }
        }
    }
}
