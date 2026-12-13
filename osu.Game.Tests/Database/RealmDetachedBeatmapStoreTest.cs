// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Database;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public class RealmDetachedBeatmapStoreTest
    {
        [TestCase(false, 0, 0, 0, 1, 0, 1, false)]
        [TestCase(true, 1, 1, 0, 1, 0, 1, false)]
        [TestCase(true, 0, 1, 0, 1, 0, 1, false)]
        [TestCase(true, 0, 0, 1, 1, 0, 1, false)]
        [TestCase(true, 0, 0, 0, 1, 1, 1, false)]
        public void MoveAndReplaceFastPathRequiresSynchronizedLists(bool initialListLoaded,
                                                                    int pendingOperationCount,
                                                                    int pendingStructuralOperationCount,
                                                                    int deletedIndex,
                                                                    int detachedCount,
                                                                    int insertedIndex,
                                                                    int senderCount,
                                                                    bool expected)
        {
            Assert.That(
                RealmDetachedBeatmapStore.CanUseMoveAndReplaceFastPath(initialListLoaded, pendingOperationCount, pendingStructuralOperationCount, deletedIndex, detachedCount, insertedIndex,
                    senderCount), Is.EqualTo(expected));
        }

        [Test]
        public void MoveAndReplaceFastPathAllowsPendingUpdates()
        {
            Assert.That(RealmDetachedBeatmapStore.CanUseMoveAndReplaceFastPath(true, 5, 0, 0, 1, 0, 1), Is.True);
        }
    }
}
