// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsRajaRootCategoryBarTest
    {
        [Test]
        public void RootContainsFourIndependentCategoriesInOrder()
        {
            BmsFolderBar local = new BmsFolderBar("local", "Local root", @"C:\BMS");
            var backbeat = new BmsBackbeatLibraryBar();
            var table = new BmsTableBar(new BmsDifficultyTable { Name = "Table A" });
            var favourite = new BmsCommandBar("FAVORITE SONG", "favorite & 1 != 0", showInvisible: false);

            BmsRajaRootCategoryBar[] roots =
            {
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Library, "曲库", "本地歌曲", new BmsBar[] { local }),
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Backbeat, "Backbeat 曲库", "只读曲库", new BmsBar[] { backbeat }),
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Tables, "难度表集合", "1 张难度表", new BmsBar[] { table }),
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Collections, "收藏夹集合", "1 个收藏夹", new BmsBar[] { favourite }),
            };

            Assert.That(roots.Select(root => root.Title), Is.EqualTo(new[] { "曲库", "Backbeat 曲库", "难度表集合", "收藏夹集合" }));
            Assert.That(roots.Select(root => root.Category), Is.EqualTo(new[]
            {
                BmsRajaRootCategory.Library,
                BmsRajaRootCategory.Backbeat,
                BmsRajaRootCategory.Tables,
                BmsRajaRootCategory.Collections,
            }));
            Assert.That(roots.Select(root => root.GetChildren(null!).Single()), Is.EqualTo(new BmsBar[] { local, backbeat, table, favourite }));
        }
    }
}
