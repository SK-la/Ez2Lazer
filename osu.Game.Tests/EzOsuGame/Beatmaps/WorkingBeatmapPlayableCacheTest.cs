// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.Rulesets.Osu;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.EzOsuGame.Beatmaps
{
    [TestFixture]
    public class WorkingBeatmapPlayableCacheTest
    {
        [Test]
        public void TestSharedLookupConvertsOnceAndMutableStaysFresh()
        {
            var working = new TestWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo));
            var ruleset = working.BeatmapInfo.Ruleset;

            IBeatmap shared = working.GetSharedPlayableBeatmap(ruleset);
            IBeatmap sharedAgain = working.GetSharedPlayableBeatmap(ruleset);
            IBeatmap mutable = working.GetPlayableBeatmap(ruleset);

            Assert.That(sharedAgain, Is.SameAs(shared));
            Assert.That(mutable, Is.Not.SameAs(shared));
            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(shared), Is.True);
            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(mutable), Is.False);
        }

        [Test]
        public void TestBoundScopeReusesBoundInstance()
        {
            var working = new TestWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo));
            var ruleset = working.BeatmapInfo.Ruleset;
            int binds = 0;

            IBeatmap first = working.GetBoundPlayableBeatmap(ruleset, null, 1, _ => binds++);
            IBeatmap second = working.GetBoundPlayableBeatmap(ruleset, null, 1, _ => binds++);
            IBeatmap otherScope = working.GetBoundPlayableBeatmap(ruleset, null, 2, _ => binds++);

            Assert.That(second, Is.SameAs(first));
            Assert.That(otherScope, Is.Not.SameAs(first));
            Assert.That(binds, Is.EqualTo(2));
            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(first), Is.False);
        }

        [Test]
        public void TestInvalidateDropsSharedEntry()
        {
            var working = new TestWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo));
            var ruleset = working.BeatmapInfo.Ruleset;

            IBeatmap first = working.GetSharedPlayableBeatmap(ruleset);
            working.InvalidatePlayableCache();
            IBeatmap second = working.GetSharedPlayableBeatmap(ruleset);

            Assert.That(second, Is.Not.SameAs(first));
        }

        [Test]
        public void TestLiveAdapterIsNotStoredInSharedCache()
        {
            var live = new TestWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo)).GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            var adapter = new LiveWorkingBeatmap(live);

            IBeatmap first = adapter.GetSharedPlayableBeatmap(adapter.BeatmapInfo.Ruleset);
            IBeatmap second = adapter.GetSharedPlayableBeatmap(adapter.BeatmapInfo.Ruleset);

            Assert.That(first, Is.SameAs(live));
            Assert.That(second, Is.SameAs(live));
            Assert.That(WorkingBeatmap.IsSharedPlayableInstance(first), Is.False);
        }

        [Test]
        public void TestCurrentBeatmapPlayableReadsSharedTrack()
        {
            var working = new TestWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo));
            var beatmap = new osu.Framework.Bindables.Bindable<WorkingBeatmap>(working);
            var ruleset = new osu.Framework.Bindables.Bindable<osu.Game.Rulesets.RulesetInfo>(working.BeatmapInfo.Ruleset);
            var mods = new osu.Framework.Bindables.Bindable<System.Collections.Generic.IReadOnlyList<osu.Game.Rulesets.Mods.Mod>>(System.Array.Empty<osu.Game.Rulesets.Mods.Mod>());

            var facade = new CurrentBeatmapPlayable(beatmap, ruleset, mods);
            IBeatmap readOnly = facade.GetReadOnly();
            IBeatmap gameplay = working.GetPlayableBeatmap(ruleset.Value);

            Assert.That(readOnly, Is.SameAs(working.GetSharedPlayableBeatmap(ruleset.Value)));
            Assert.That(gameplay, Is.Not.SameAs(readOnly));
            Assert.That(facade.Working, Is.SameAs(working));
        }

        private sealed class LiveWorkingBeatmap : WorkingBeatmap
        {
            private readonly IBeatmap live;

            public LiveWorkingBeatmap(IBeatmap live)
                : base(live.BeatmapInfo, null)
            {
                this.live = live;
            }

            protected override bool CanCachePlayableBeatmap => false;

            public override IBeatmap GetPlayableBeatmap(osu.Game.Rulesets.IRulesetInfo ruleset, System.Collections.Generic.IReadOnlyList<osu.Game.Rulesets.Mods.Mod> mods, CancellationToken token)
                => live;

            protected override IBeatmap GetBeatmap() => live;

            public override osu.Framework.Graphics.Textures.Texture GetBackground() => null!;

            protected override osu.Framework.Audio.Track.Track GetBeatmapTrack() => null!;

            protected internal override osu.Game.Skinning.ISkin GetSkin() => null!;

            public override System.IO.Stream GetStream(string storagePath) => null!;
        }
    }
}
