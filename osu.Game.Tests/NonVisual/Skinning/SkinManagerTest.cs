// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Newtonsoft.Json;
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
            string copiedDirectory = Path.Combine(root, "Shared Skin Copy");

            try
            {
                foreach (string directory in new[] { originalDirectory, copiedDirectory })
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory, "skin.ini"), "[General]\nName: Shared Skin\nAuthor: Same Author\n");
                    File.WriteAllText(Path.Combine(directory, "skininfo.json"), JsonConvert.SerializeObject(new
                    {
                        ID = originalId,
                        Name = "Shared Skin",
                        Creator = "Same Author",
                        InstantiationInfo = string.Empty,
                        ContentHash = "existing-content-hash",
                        ImportFastHash = "existing-import-hash",
                    }));
                }

                var skins = EzLegacySkinFolders.Scan(root);
                var originalSkin = skins.Single(s => s.Hash == "Shared Skin");
                var copiedSkin = skins.Single(s => s.Hash == "Shared Skin Copy");

                Assert.That(originalSkin.ID, Is.EqualTo(originalId));
                Assert.That(copiedSkin.ID, Is.Not.EqualTo(originalId));
                Assert.That(SkinManager.DistinctSkins(skins.Select(s => s.ToLiveUnmanaged())), Has.Count.EqualTo(2));

                var copiedMetadata = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(Path.Combine(copiedDirectory, "skininfo.json")))!;
                Assert.That(Guid.Parse(copiedMetadata[nameof(SkinInfo.ID)]), Is.EqualTo(copiedSkin.ID));
                Assert.That(copiedMetadata["ContentHash"], Is.EqualTo("existing-content-hash"));
                Assert.That(copiedMetadata["ImportFastHash"], Is.EqualTo("existing-import-hash"));

                var rescannedCopy = EzLegacySkinFolders.Scan(root).Single(s => s.Hash == "Shared Skin Copy");
                Assert.That(rescannedCopy.ID, Is.EqualTo(copiedSkin.ID));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }
    }
}
