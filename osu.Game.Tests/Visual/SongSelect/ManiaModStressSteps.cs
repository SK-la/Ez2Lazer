// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Lists;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Tests.Visual.SongSelect
{
    internal static class ManiaModStressSteps
    {
        public const int DEFAULT_CYCLE_COUNT = 12;
        public const int ANALYSIS_SETTLE_WAIT_STEPS = 30;

        /// <summary>
        /// Allow wedge + a few carousel panels to retain live bindables after stress.
        /// </summary>
        public const int MAX_LIVE_CACHE_BINDABLES_SLACK = 4;

        /// <summary>
        /// Full SongSelect carousel may retain multiple bindables per beatmap change.
        /// </summary>
        public const int SONG_SELECT_BINDABLE_SLACK_PER_CYCLE = 5;

        public static readonly IReadOnlyList<Mod> PATTERN_SHIFT_MODS = new Mod[] { new ManiaModPatternShift() };
        public static readonly IReadOnlyList<Mod> SPACE_BODY_MODS = new Mod[] { new ManiaModSpaceBody() };

        public static void PerformFullModCycle(Bindable<IReadOnlyList<Mod>> selectedMods)
        {
            selectedMods.SetDefault();
            selectedMods.Value = PATTERN_SHIFT_MODS;
            selectedMods.SetDefault();
            selectedMods.Value = SPACE_BODY_MODS;
            selectedMods.SetDefault();
        }

        public static int CountAlive<T>(WeakList<T> weakList)
            where T : class
        {
            int count = 0;

            foreach (var _ in weakList)
                count++;

            return count;
        }

        public static int CollectAndCount<T>(WeakList<T> weakList)
            where T : class
        {
            ForceCollectionAndGetManagedMemory();
            return CountAlive(weakList);
        }

        public static string FormatMemoryDelta(long delta)
        {
            double kiloBytes = delta / 1024.0;
            return $"{kiloBytes:+0.0;-0.0;0.0} KB";
        }

        public static long ForceCollectionAndGetManagedMemory()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return GC.GetTotalMemory(true);
        }
    }
}
