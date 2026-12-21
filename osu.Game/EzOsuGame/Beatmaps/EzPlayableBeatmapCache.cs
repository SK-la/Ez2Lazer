// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Beatmaps
{
    /// <summary>
    /// Compatibility facade over <see cref="WorkingBeatmap"/> playable caching.
    /// </summary>
    public static class EzPlayableBeatmapCache
    {
        public const int SHARED_SCOPE = WorkingBeatmap.SHARED_PLAYABLE_SCOPE;

        public const int MAX_ENTRIES_PER_WORKING_BEATMAP = WorkingBeatmap.MAX_PLAYABLE_ENTRIES;

        public const long MAX_HIT_OBJECTS_PER_WORKING_BEATMAP = WorkingBeatmap.MAX_PLAYABLE_HIT_OBJECTS;

        public static IBeatmap GetShared(IWorkingBeatmap working, IRulesetInfo ruleset, IReadOnlyList<Mod>? mods = null, CancellationToken? token = null)
        {
            ArgumentNullException.ThrowIfNull(working);
            ArgumentNullException.ThrowIfNull(ruleset);

            return token is CancellationToken cancellation
                ? working.GetSharedPlayableBeatmap(ruleset, mods, cancellation)
                : working.GetSharedPlayableBeatmap(ruleset, mods);
        }

        public static IBeatmap GetBound(IWorkingBeatmap working, IRulesetInfo ruleset, IReadOnlyList<Mod>? mods, int bindingScope, Action<IBeatmap> bind,
                                       CancellationToken? token = null)
        {
            ArgumentNullException.ThrowIfNull(working);
            ArgumentNullException.ThrowIfNull(ruleset);
            ArgumentNullException.ThrowIfNull(bind);

            return working.GetBoundPlayableBeatmap(ruleset, mods, bindingScope, bind, token ?? CancellationToken.None);
        }

        public static bool IsSharedInstance(IBeatmap beatmap)
            => WorkingBeatmap.IsSharedPlayableInstance(beatmap);

        public static void Reset()
        {
            // Cache entries live on each working beatmap. Tests that reuse an instance should call
            // <see cref="WorkingBeatmap.InvalidatePlayableCache"/>.
        }
    }
}
