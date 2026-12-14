// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Database;
using osu.Game.EzOsuGame;
using osu.Game.Skinning;

namespace osu.Game.Tests.NonVisual.Skinning
{
    [TestFixture]
    public class SkinManagerTest
    {
        [Test]
        public void TestDistinctSkinsKeepsFirstEntryForDuplicateId()
        {
            Guid duplicateId = Guid.NewGuid();
            var preferred = new SkinInfo("folder skin") { ID = duplicateId }.ToLiveUnmanaged();
            var realmEntry = new SkinInfo("realm skin") { ID = duplicateId }.ToLiveUnmanaged();
            var other = new SkinInfo("other skin").ToLiveUnmanaged();

            var result = SkinManager.DistinctSkins(new[] { preferred, realmEntry, other });

            Assert.That(result, Has.Count.EqualTo(2));
            Assert.That(result[0], Is.SameAs(preferred));
            Assert.That(result[1], Is.SameAs(other));
        }

        [Test]
        public void TestCopiedFolderSkinGetsUniqueId()
        {
            Guid originalId = Guid.NewGuid();
            string root = Path.Combine(Path.GetTempPath(), $"skin-manager-{Guid.NewGuid():N}");
            string originalDirectory = Path.Combine(root, "Shared Skin");
            string copiedDirectory = Path.Combine(root, "A Copy of Shared Skin");

            try
            {
                createSkinFolder(originalDirectory, originalId);

                var initialSkin = EzLegacySkinFolders.Scan(root).Single();
                Assert.That(initialSkin.ID, Is.EqualTo(originalId));

                Directory.CreateDirectory(copiedDirectory);
                File.Copy(Path.Combine(originalDirectory, "skin.ini"), Path.Combine(copiedDirectory, "skin.ini"));
                File.Copy(Path.Combine(originalDirectory, "skininfo.json"), Path.Combine(copiedDirectory, "skininfo.json"));

                var skins = EzLegacySkinFolders.Scan(root);
                var originalSkin = skins.Single(s => s.Hash == "Shared Skin");
                var copiedSkin = skins.Single(s => s.Hash == "A Copy of Shared Skin");

                Assert.That(originalSkin.ID, Is.EqualTo(originalId));
                Assert.That(copiedSkin.ID, Is.Not.EqualTo(originalId));
                Assert.That(SkinManager.DistinctSkins(skins.Select(s => s.ToLiveUnmanaged())), Has.Count.EqualTo(2));

                var copiedMetadata = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(Path.Combine(copiedDirectory, "skininfo.json")))!;
                Assert.That(Guid.Parse(copiedMetadata[nameof(SkinInfo.ID)]), Is.EqualTo(copiedSkin.ID));
                Assert.That(copiedMetadata["ContentHash"], Is.EqualTo("existing-content-hash"));
                Assert.That(copiedMetadata["ImportFastHash"], Is.EqualTo("existing-import-hash"));

                var rescanned = EzLegacySkinFolders.Scan(root);
                var rescannedOriginal = rescanned.Single(s => s.Hash == "Shared Skin");
                var rescannedCopy = rescanned.Single(s => s.Hash == "A Copy of Shared Skin");

                Assert.That(rescannedOriginal.ID, Is.EqualTo(originalId));
                Assert.That(rescannedCopy.ID, Is.EqualTo(copiedSkin.ID));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [Test]
        public void TestInitialDuplicateIdsPreferMatchingFolderNameWhenCopySortsFirst()
        {
            Guid originalId = idForFolder("Shared Skin");
            string root = Path.Combine(Path.GetTempPath(), $"skin-manager-{Guid.NewGuid():N}");
            string originalDirectory = Path.Combine(root, "Shared Skin");
            string copiedDirectory = Path.Combine(root, "A Copy of Shared Skin");

            try
            {
                createSkinFolder(originalDirectory, originalId);
                createSkinFolder(copiedDirectory, originalId);

                var skins = EzLegacySkinFolders.Scan(root);
                var originalSkin = skins.Single(s => s.Hash == "Shared Skin");
                var copiedSkin = skins.Single(s => s.Hash == "A Copy of Shared Skin");

                Assert.That(originalSkin.ID, Is.EqualTo(originalId));
                Assert.That(copiedSkin.ID, Is.Not.EqualTo(originalId));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [Test]
        public void TestRenamedFoldersKeepTheirMetadataIdsWhenNamesAreReused()
        {
            Guid firstId = Guid.NewGuid();
            Guid secondId = Guid.NewGuid();
            string root = Path.Combine(Path.GetTempPath(), $"skin-manager-{Guid.NewGuid():N}");
            string firstDirectory = Path.Combine(root, "Foo");
            string secondDirectory = Path.Combine(root, "Baz");
            string renamedDirectory = Path.Combine(root, "Bar");

            try
            {
                createSkinFolder(firstDirectory, firstId);
                createSkinFolder(secondDirectory, secondId);
                EzLegacySkinFolders.Scan(root);

                Directory.Move(firstDirectory, renamedDirectory);
                Directory.Move(secondDirectory, firstDirectory);

                var skins = EzLegacySkinFolders.Scan(root);

                Assert.That(skins.Single(s => s.Hash == "Bar").ID, Is.EqualTo(firstId));
                Assert.That(skins.Single(s => s.Hash == "Foo").ID, Is.EqualTo(secondId));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        private static Guid idForFolder(string name) => new Guid(MD5.HashData(Encoding.UTF8.GetBytes("legacyfolder:" + name)).AsSpan(0, 16));

        private static void createSkinFolder(string directory, Guid id)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "skin.ini"), "[General]\nName: Shared Skin\nAuthor: Same Author\n");
            File.WriteAllText(Path.Combine(directory, "skininfo.json"), JsonConvert.SerializeObject(new
            {
                ID = id,
                Name = "Shared Skin",
                Creator = "Same Author",
                InstantiationInfo = string.Empty,
                ContentHash = "existing-content-hash",
                ImportFastHash = "existing-import-hash",
            }));
        }
    }
}
