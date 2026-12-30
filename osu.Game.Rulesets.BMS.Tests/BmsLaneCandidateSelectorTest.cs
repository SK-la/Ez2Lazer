// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsLaneCandidateSelectorTest
    {
        private static BmsLaneCandidate normalNote(int id, double time)
            => new BmsLaneCandidate(id, time, IsLongNote: false, GoodEarlyWindow: 100, GoodLateWindow: 100, BadEarlyWindow: 200, BadLateWindow: 200);

        private static BmsLaneCandidate longNote(int id, double time)
            => new BmsLaneCandidate(id, time, IsLongNote: true, GoodEarlyWindow: 100, GoodLateWindow: 100, BadEarlyWindow: 200, BadLateWindow: 200);

        [Test]
        public void TestPrecedenceAlgorithmsDifferOnOverlappingSameLaneNotes()
        {
            // Note A at t=1000, Note B at t=1180. Input at t=1105:
            // offsetA = +105 (past GOOD late 100ms, still in BAD 200ms)
            // offsetB = -75 (inside GOOD early 100ms, and closer: |75| < |105|)
            var candidates = new[] { normalNote(1, 1000), normalNote(2, 1180) };

            Assert.That(BmsLaneCandidateSelector.SelectPrimary(candidates, 1105, EzEnumJudgePrecedence.Combo)?.Id, Is.EqualTo(2));
            Assert.That(BmsLaneCandidateSelector.SelectPrimary(candidates, 1105, EzEnumJudgePrecedence.Duration)?.Id, Is.EqualTo(2));
            Assert.That(BmsLaneCandidateSelector.SelectPrimary(candidates, 1105, EzEnumJudgePrecedence.Earliest)?.Id, Is.EqualTo(1));

            // Input at t=1095:
            // offsetA = +95 (STILL inside GOOD late 100ms!), offsetB = -85 (closer: |85| < |95|).
            // Combo keeps A (still in GOOD); Duration switches to closer B; Earliest keeps A.
            Assert.That(BmsLaneCandidateSelector.SelectPrimary(candidates, 1095, EzEnumJudgePrecedence.Combo)?.Id, Is.EqualTo(1));
            Assert.That(BmsLaneCandidateSelector.SelectPrimary(candidates, 1095, EzEnumJudgePrecedence.Duration)?.Id, Is.EqualTo(2));
            Assert.That(BmsLaneCandidateSelector.SelectPrimary(candidates, 1095, EzEnumJudgePrecedence.Earliest)?.Id, Is.EqualTo(1));
        }

        [Test]
        public void TestMultiBadCollectorWhenPrimaryIsGoodOnlyCollectsEarlierBadNotes()
        {
            var n1 = normalNote(1, 1000);
            var n2 = normalNote(2, 1180);
            var n3 = normalNote(3, 1350);

            var bads = BmsLaneCandidateSelector.CollectMultiBads(new[] { n1, n2, n3 }, n2, inputTime: 1180);

            Assert.That(bads.Select(b => b.Id).ToArray(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void TestMultiBadCollectorWhenPrimaryIsNormalBadCollectsEarlierAndLaterBadNotes()
        {
            var n1 = normalNote(1, 980);
            var n2 = normalNote(2, 1010);
            var n3 = normalNote(3, 1320);

            var bads = BmsLaneCandidateSelector.CollectMultiBads(new[] { n1, n2, n3 }, n2, inputTime: 1150);

            Assert.That(bads.Select(b => b.Id).ToArray(), Is.EqualTo(new[] { 1, 3 }));
        }

        [Test]
        public void TestMultiBadCollectorStripsLeadingLongNotePrefixBeforePrimary()
        {
            var ln1 = longNote(1, 990);
            var n2 = normalNote(2, 1010);
            var n3 = normalNote(3, 1180);

            var bads = BmsLaneCandidateSelector.CollectMultiBads(new[] { ln1, n2, n3 }, n3, inputTime: 1180);

            Assert.That(bads.Select(b => b.Id).ToArray(), Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void TestMultiBadCollectorWhenPrimaryIsLongNoteDropsLaterBadNotes()
        {
            var n1 = normalNote(1, 980);
            var ln2 = longNote(2, 1010);
            var n3 = normalNote(3, 1320);

            var bads = BmsLaneCandidateSelector.CollectMultiBads(new[] { n1, ln2, n3 }, ln2, inputTime: 1150);

            Assert.That(bads.Select(b => b.Id).ToArray(), Is.EqualTo(new[] { 1 }));
        }
    }
}