// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Mania drawable used by the BMS ManiaCompatibility route, with BMS <c>#STOP</c> freezing applied.
    /// </summary>
    internal partial class BmsDrawableManiaRuleset : DrawableManiaRuleset
    {
        public BmsDrawableManiaRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
        }

        private IReadOnlyList<BmsStopEvent>? stopEvents => (Beatmap as BmsManiaBeatmap)?.StopEvents;

        protected override Playfield CreatePlayfield() => new BmsLr2ManiaPlayfield(Beatmap.Stages);

        protected override void LoadComplete()
        {
            base.LoadComplete();
            BmsStopScrollInstaller.Ensure(ScrollingInfo, ControlPoints, stopEvents);
        }

        protected override void Update()
        {
            base.Update();

            // A visualisation-method change rebuilds the framework algorithm; put the stop-aware one back.
            BmsStopScrollInstaller.Ensure(ScrollingInfo, ControlPoints, stopEvents);
        }
    }
}
