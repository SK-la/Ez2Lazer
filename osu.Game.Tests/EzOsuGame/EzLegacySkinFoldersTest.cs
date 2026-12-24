// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.EzOsuGame;

namespace osu.Game.Tests.EzOsuGame
{
    [TestFixture]
    public class EzLegacySkinFoldersTest
    {
        [Test]
        public void TestFolderNameIsShortenedToSafeLength()
        {
            string name = new string('a', 400);

            string folderName = EzLegacySkinFolders.GetSafeFolderName(name);

            Assert.That(folderName, Has.Length.EqualTo(120));
            Assert.That(name.StartsWith(folderName, StringComparison.Ordinal), Is.True);
        }

        [Test]
        public void TestFolderNameDoesNotEndWithUnpairedHighSurrogate()
        {
            string name = new string('a', 119) + char.ConvertFromUtf32(0x1f600) + new string('b', 200);

            string folderName = EzLegacySkinFolders.GetSafeFolderName(name);

            Assert.That(folderName, Has.Length.EqualTo(119));
            Assert.That(char.IsHighSurrogate(folderName[^1]), Is.False);
        }
    }
}
