// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Threading;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Beatmaps
{
    /// <summary>
    /// Read-only snapshot of the current global beatmap selection.
    /// </summary>
    public readonly struct CurrentBeatmapSelection
    {
        public WorkingBeatmap Working { get; init; }
        public RulesetInfo Ruleset { get; init; }
        public IReadOnlyList<Mod> Mods { get; init; }
    }

    /// <summary>
    /// Global read-only playable track for the current <see cref="WorkingBeatmap"/>, ruleset and mods.
    /// Gameplay keeps its own mutable conversion after the player leases the selection.
    /// </summary>
    public interface ICurrentBeatmapPlayable
    {
        CurrentBeatmapSelection Snapshot { get; }

        IWorkingBeatmap Working { get; }

        /// <summary>
        /// Shared read-only playable for the current selection. Callers must not mutate the result.
        /// </summary>
        IBeatmap GetReadOnly(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Default <see cref="ICurrentBeatmapPlayable"/> bound to the game-wide selection bindables.
    /// Does not write those bindables and does not own the music track.
    /// </summary>
    public class CurrentBeatmapPlayable : ICurrentBeatmapPlayable
    {
        private readonly IBindable<WorkingBeatmap> beatmap;
        private readonly IBindable<RulesetInfo> ruleset;
        private readonly IBindable<IReadOnlyList<Mod>> mods;

        public CurrentBeatmapPlayable(IBindable<WorkingBeatmap> beatmap, IBindable<RulesetInfo> ruleset, IBindable<IReadOnlyList<Mod>> mods)
        {
            this.beatmap = beatmap;
            this.ruleset = ruleset;
            this.mods = mods;
        }

        public CurrentBeatmapSelection Snapshot => new CurrentBeatmapSelection
        {
            Working = beatmap.Value,
            Ruleset = ruleset.Value,
            Mods = mods.Value,
        };

        public IWorkingBeatmap Working => beatmap.Value;

        public IBeatmap GetReadOnly(CancellationToken cancellationToken = default)
            => cancellationToken.CanBeCanceled
                ? beatmap.Value.GetSharedPlayableBeatmap(ruleset.Value, mods.Value, cancellationToken)
                : beatmap.Value.GetSharedPlayableBeatmap(ruleset.Value, mods.Value);
    }
}
