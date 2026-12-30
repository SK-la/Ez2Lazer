// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsHierarchyThemeAdapterTest
    {
        private const string missing_sha256 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string missing_md5 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        private string root = null!;
        private string siblingFolder = null!;
        private string fiveKeyFolder = null!;

        private Guid beginnerId;
        private Guid normalId;
        private Guid hyperId;
        private Guid fiveKeyId;

        private BmsContentHashes hyperHashes;
        private BmsContentHashes fiveKeyHashes;

        private BMSBeatmapManager beatmapManager = null!;
        private BmsBarContext context = null!;
        private BmsBarManager barManager = null!;
        private BmsHierarchyThemeAdapter adapter = null!;

        private bool takeoverActive;
        private int takeoverChangedCount;
        private int effectiveSongChangedCount;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-hierarchy-adapter-{Guid.NewGuid():N}");
            siblingFolder = Path.Combine(root, "library", "AlphaSong");
            fiveKeyFolder = Path.Combine(root, "library", "FiveKeySong");
            Directory.CreateDirectory(siblingFolder);
            Directory.CreateDirectory(fiveKeyFolder);

            takeoverActive = false;
            takeoverChangedCount = 0;
            effectiveSongChangedCount = 0;

            beatmapManager = new BMSBeatmapManager(root);
            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));

            index.UpsertSong(new BMSSongCache { FolderPath = siblingFolder, Title = "AlphaSong" });
            index.UpsertSong(new BMSSongCache { FolderPath = fiveKeyFolder, Title = "FiveKeySong" });

            beginnerId = upsertLocalChart(index, siblingFolder, "01_beginner.bms", "Alpha [BEGINNER]", "Artist A", 2, 7, 140, 120, "#TITLE Alpha [BEGINNER]\n#PLAYER 1\n#00111:01\n").id;
            normalId = upsertLocalChart(index, siblingFolder, "02_normal.bms", "Alpha [NORMAL]", "Artist A", 5, 7, 140, 240, "#TITLE Alpha [NORMAL]\n#PLAYER 1\n#00111:0101\n").id;
            (hyperId, hyperHashes) = upsertLocalChart(index, siblingFolder, "03_hyper.bms", "Alpha [HYPER]", "Artist A", 8, 7, 140, 360, "#TITLE Alpha [HYPER]\n#PLAYER 1\n#00111:010101\n");
            (fiveKeyId, fiveKeyHashes) = upsertLocalChart(index, fiveKeyFolder, "01_five.bms", "FiveKey Alpha", "Artist B", 4, 5, 130, 180, "#TITLE FiveKey Alpha\n#PLAYER 1\n#00111:01010101\n");

            beatmapManager.LoadCache();

            var tableAlpha = new BmsDifficultyTable
            {
                Name = "AlphaTable",
                Tag = "at",
                Levels = new[]
                {
                    new BmsTableLevel
                    {
                        Name = "★1",
                        Entries = new[]
                        {
                            new BmsTableEntry
                            {
                                Title = "Dummy Chart",
                                Artist = "Dummy Artist",
                                Sha256 = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc",
                                Url = "https://example.invalid/dummy.zip",
                            },
                        },
                    },
                },
            };

            var tableTest = new BmsDifficultyTable
            {
                Name = "TestTable",
                Tag = "tt",
                Levels = new[]
                {
                    new BmsTableLevel
                    {
                        Name = "★1",
                        Entries = new[]
                        {
                            new BmsTableEntry
                            {
                                Title = "FiveKey Entry",
                                Artist = "Artist B",
                                Sha256 = fiveKeyHashes.Sha256,
                                Md5 = fiveKeyHashes.Md5,
                            },
                        },
                    },
                    new BmsTableLevel
                    {
                        Name = "★5",
                        Entries = new[]
                        {
                            new BmsTableEntry
                            {
                                Title = "Alpha [HYPER]",
                                Artist = "Artist A",
                                Sha256 = hyperHashes.Sha256,
                                Md5 = hyperHashes.Md5,
                            },
                            new BmsTableEntry
                            {
                                Title = "Unowned Chart",
                                Artist = "Unknown Artist",
                                Sha256 = missing_sha256,
                                Md5 = missing_md5,
                                Url = "https://example.invalid/unowned.zip",
                            },
                        },
                    },
                },
            };

            context = new BmsBarContext
            {
                BeatmapManager = beatmapManager,
                FolderTree = BmsFolderTree.Build(beatmapManager.RootPaths),
                SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), beatmapManager),
                FilterDatabasePath = Path.Combine(root, "filter.db"),
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(new BeatorajaLampScheme()),
                Realm = null!,
            };

            barManager = new BmsBarManager(context, new TestTableProvider(tableAlpha, tableTest));
            barManager.ResetToRoot();

            adapter = new BmsHierarchyThemeAdapter(
                context,
                barManager,
                schedule: action => action(),
                onTakeoverChanged: active =>
                {
                    takeoverActive = active;
                    takeoverChangedCount++;
                },
                onEffectiveSongChanged: () => effectiveSongChangedCount++,
                onStartSelectedChart: () => { },
                onOpenSelectedDownload: () => { },
                onRefreshLibrary: () => { },
                onSyncBuiltinTables: () => { },
                onPromptAddTableUrl: () => { },
                onOpenTablesFolder: () => { },
                onPreviewAudioSuppressedChanged: _ => { },
                onExitScreen: _ => { });
        }

        [TearDown]
        public void TearDown()
        {
            adapter.Dispose();

            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
                // SQLite handles may briefly outlive the fixture on Windows.
            }
        }

        [Test]
        public void TestRootTabsTableLevelMissingChartNavigationAndGoBackCursorRestore()
        {
            Assert.That(
                adapter.RootTabs.Select(t => t.Key).ToArray(),
                Is.EqualTo(new[] { "tables", "commands", "folders", "backbeat", "search" }));

            adapter.JumpToRootTab("tables");
            Assert.Multiple(() =>
            {
                Assert.That(adapter.ActiveRootTabKey, Is.EqualTo("tables"));
                Assert.That(adapter.Breadcrumb, Is.EqualTo("TABLES"));
                Assert.That(adapter.IsAtRoot, Is.False);
                Assert.That(adapter.CurrentNodes.Any(n => n.Kind == EzSongSelectHierarchyNodeKind.Table && n.Title == "TestTable"), Is.True);
            });

            int testTableIndex = findNodeIndex(n => n.Kind == EzSongSelectHierarchyNodeKind.Table && n.Title == "TestTable");
            Assert.That(testTableIndex, Is.GreaterThan(0), "TestTable should sit after AlphaTable to verify cursor restore");

            adapter.SelectIndex(testTableIndex);
            adapter.OpenSelected();
            Assert.Multiple(() =>
            {
                Assert.That(adapter.Breadcrumb, Is.EqualTo("TABLES > TestTable"));
                Assert.That(adapter.CurrentNodes.Count(n => n.Kind == EzSongSelectHierarchyNodeKind.Level), Is.EqualTo(2));
            });

            int starFiveIndex = findNodeIndex(n => n.Kind == EzSongSelectHierarchyNodeKind.Level && n.Title == "★5");
            Assert.That(starFiveIndex, Is.GreaterThan(0));

            adapter.SelectIndex(starFiveIndex);
            adapter.OpenSelected();
            Assert.Multiple(() =>
            {
                Assert.That(adapter.Breadcrumb, Is.EqualTo("TABLES > TestTable > ★5"));
                Assert.That(adapter.TotalChartsInCurrentView, Is.EqualTo(2));
            });

            EzSongSelectHierarchyNode? chartNode = adapter.CurrentNodes.FirstOrDefault(n => n.Kind == EzSongSelectHierarchyNodeKind.Chart);
            EzSongSelectHierarchyNode? missingNode = adapter.CurrentNodes.FirstOrDefault(n => n.Kind == EzSongSelectHierarchyNodeKind.MissingChart);

            Assert.Multiple(() =>
            {
                Assert.That(chartNode, Is.Not.Null);
                Assert.That(chartNode!.Title, Is.EqualTo("Alpha [HYPER]"));
                Assert.That(missingNode, Is.Not.Null);
                Assert.That(missingNode!.Title, Is.EqualTo("Unowned Chart"));
                Assert.That(missingNode.CanDownload, Is.True);
                Assert.That(missingNode.ContentHash, Is.EqualTo(missing_sha256));
            });

            // Pop Level -> Table (cursor restored on ★5)
            Assert.That(adapter.GoBack(), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(adapter.Breadcrumb, Is.EqualTo("TABLES > TestTable"));
                Assert.That(adapter.SelectedNode?.Title, Is.EqualTo("★5"));
                Assert.That(adapter.SelectedIndex, Is.EqualTo(starFiveIndex));
            });

            // Pop Table -> TABLES (cursor restored on TestTable)
            Assert.That(adapter.GoBack(), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(adapter.Breadcrumb, Is.EqualTo("TABLES"));
                Assert.That(adapter.SelectedNode?.Title, Is.EqualTo("TestTable"));
                Assert.That(adapter.SelectedIndex, Is.EqualTo(testTableIndex));
            });

            // Pop TABLES -> combined root
            Assert.That(adapter.GoBack(), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(adapter.IsAtRoot, Is.True);
                Assert.That(adapter.ActiveRootTabKey, Is.Empty);
            });

            // At root, GoBack returns false
            Assert.That(adapter.GoBack(), Is.False);
        }

        [Test]
        public void TestSiblingDifficultiesAndActiveOverride()
        {
            navigateToTestTableStarFiveAndSelectChart();

            EzSongSelectHierarchyChartDetail? detail = waitForDetail(d => d.SiblingDifficulties.Count == 3);
            Assert.That(detail, Is.Not.Null);

            Assert.Multiple(() =>
            {
                Assert.That(detail!.SiblingDifficulties.Select(s => s.LevelValue).ToArray(), Is.EqualTo(new[] { 2, 5, 8 }));
                Assert.That(detail.SiblingDifficulties.Single(s => s.IsCurrent).NodeId, Is.EqualTo($"song:{hyperId:N}"));
            });

            string beginnerNodeId = $"song:{beginnerId:N}";
            int beforeOverrideEvents = effectiveSongChangedCount;
            adapter.SelectSiblingDifficulty(beginnerNodeId);

            Assert.Multiple(() =>
            {
                Assert.That(adapter.GetEffectiveSelectedSong()?.BeatmapId, Is.EqualTo(beginnerId));
                Assert.That(effectiveSongChangedCount, Is.GreaterThan(beforeOverrideEvents));
            });

            EzSongSelectHierarchyChartDetail? overriddenDetail = waitForDetail(
                d => d.SiblingDifficulties.Any(s => s.NodeId == beginnerNodeId && s.IsCurrent));
            Assert.That(overriddenDetail, Is.Not.Null);
            Assert.That(overriddenDetail!.SiblingDifficulties.Single(s => s.IsCurrent).NodeId, Is.EqualTo(beginnerNodeId));

            // Moving main list selection resets the sibling override cleanly
            adapter.MoveSelection(1);
            Assert.That(adapter.GetEffectiveSelectedSong()?.BeatmapId, Is.Not.EqualTo(beginnerId));
        }

        [Test]
        public void TestReloadPreservingLocationKeepsDeepTableChartLocked()
        {
            navigateToTestTableStarFiveAndSelectChart();

            string expectedBreadcrumb = adapter.Breadcrumb;
            string expectedTabKey = adapter.ActiveRootTabKey;
            string[] expectedNodeIds = adapter.CurrentNodes.Select(n => n.NodeId).ToArray();
            string expectedSelectedNodeId = adapter.SelectedNode!.NodeId;

            adapter.ReloadPreservingLocation();

            Assert.Multiple(() =>
            {
                Assert.That(adapter.Breadcrumb, Is.EqualTo(expectedBreadcrumb));
                Assert.That(adapter.ActiveRootTabKey, Is.EqualTo(expectedTabKey));
                Assert.That(adapter.CurrentNodes.Select(n => n.NodeId).ToArray(), Is.EqualTo(expectedNodeIds));
                Assert.That(adapter.SelectedNode?.NodeId, Is.EqualTo(expectedSelectedNodeId));
            });
        }

        [Test]
        public void TestSameFolderSearchSortAndModeFilterCycling()
        {
            navigateToTestTableStarFiveAndSelectChart();

            // ShowSameFolder opens BmsSameFolderBar with all 3 sibling charts
            adapter.ShowSameFolder();
            Assert.Multiple(() =>
            {
                Assert.That(barManager.BreadcrumbSegments.LastOrDefault(), Is.EqualTo("同文件夹"));
                Assert.That(adapter.CurrentNodes.Count(n => n.Kind == EzSongSelectHierarchyNodeKind.Chart), Is.EqualTo(3));
            });

            // Search opens BmsSearchBar and records history count
            adapter.Search("Alpha");
            Assert.Multiple(() =>
            {
                Assert.That(adapter.SearchText, Is.EqualTo("Alpha"));
                Assert.That(adapter.CurrentNodes.Any(n => n.Kind == EzSongSelectHierarchyNodeKind.Chart && n.Title == "Alpha [NORMAL]"), Is.True);
                Assert.That(adapter.CurrentNodes.Any(n => n.Kind == EzSongSelectHierarchyNodeKind.Chart && n.Title == "FiveKey Alpha"), Is.True);
                Assert.That(adapter.RootTabs.First(t => t.Key == "search").ItemCount, Is.EqualTo(1));
            });

            // Sort cycling updates label and keeps search view active
            string sortBefore = adapter.CurrentSortLabel;
            adapter.CycleSort();
            Assert.Multiple(() =>
            {
                Assert.That(adapter.CurrentSortLabel, Is.Not.EqualTo(sortBefore));
                Assert.That(adapter.CurrentSortLabel, Is.EqualTo("LEVEL"));
                Assert.That(adapter.SearchText, Is.EqualTo("Alpha"));
            });

            // Mode filter cycling updates label cleanly and skips modes absent from the replayed parent stack (★5 has only 7K)
            string modeBefore = adapter.CurrentModeFilterLabel;
            adapter.CycleModeFilter();
            Assert.Multiple(() =>
            {
                Assert.That(adapter.CurrentModeFilterLabel, Is.Not.EqualTo(modeBefore));
                Assert.That(adapter.CurrentModeFilterLabel, Is.EqualTo("7K"));
                Assert.That(adapter.CurrentNodes.Any(n => n.Kind == EzSongSelectHierarchyNodeKind.Chart && n.KeyCount == 7), Is.True);
            });
        }

        [Test]
        public void TestTakeoverLeaseAndTransitionProvider()
        {
            Assert.That(adapter.IsThemeTakeoverActive, Is.False);
            Assert.That(adapter.CreatePlayerLoaderTransition(), Is.Null);

            EzSongSelectHierarchyNode? receivedNode = null;
            var expectedTransition = new FakePlayerLoaderTransition();
            adapter.SetPlayerLoaderTransitionProvider(node =>
            {
                receivedNode = node;
                return expectedTransition;
            });

            // Without takeover active, transition provider is not invoked
            Assert.That(adapter.CreatePlayerLoaderTransition(), Is.Null);
            Assert.That(receivedNode, Is.Null);

            using (IDisposable lease = adapter.BeginThemeTakeover())
            {
                Assert.Multiple(() =>
                {
                    Assert.That(adapter.IsThemeTakeoverActive, Is.True);
                    Assert.That(takeoverActive, Is.True);
                    Assert.That(takeoverChangedCount, Is.EqualTo(1));
                });

                ISongSelectPlayerLoaderTransition? transition = adapter.CreatePlayerLoaderTransition();
                Assert.Multiple(() =>
                {
                    Assert.That(transition, Is.SameAs(expectedTransition));
                    Assert.That(receivedNode, Is.Not.Null);
                    Assert.That(receivedNode!.NodeId, Is.EqualTo(adapter.SelectedNode!.NodeId));
                });

                // Disposing twice is idempotent
                lease.Dispose();
                Assert.That(adapter.IsThemeTakeoverActive, Is.False);
            }

            Assert.Multiple(() =>
            {
                Assert.That(adapter.IsThemeTakeoverActive, Is.False);
                Assert.That(takeoverActive, Is.False);
                Assert.That(takeoverChangedCount, Is.EqualTo(2));
            });
        }

        [Test]
        public void TestBmsScriptedHierarchySongSelectUsesUpstreamScriptSkinLayout()
        {
            var screen = ((IRulesetScriptedSongSelectHostFactory)new BMSRuleset()).CreateScriptedSoloSongSelect();

            Assert.Multiple(() =>
            {
                Assert.That(screen, Is.InstanceOf<BmsScriptedHierarchySongSelect>());
                Assert.That(screen, Is.InstanceOf<ScriptedSongSelectScreen>());
            });

            string scriptedLayout = IEzCustomSongSelectHudScreen.From(screen)!.SongSelectHudLayoutFile;
            Assert.Multiple(() =>
            {
                Assert.That(scriptedLayout, Is.EqualTo(EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT));
                Assert.That(new[] { EzLayoutFiles.SONG_SELECT, scriptedLayout, BmsBmsSongSelect.HUD_LAYOUT_FILE }.Distinct().Count(), Is.EqualTo(3));
            });
        }

        private void navigateToTestTableStarFiveAndSelectChart()
        {
            adapter.JumpToRootTab("tables");
            adapter.SelectIndex(findNodeIndex(n => n.Kind == EzSongSelectHierarchyNodeKind.Table && n.Title == "TestTable"));
            adapter.OpenSelected();
            adapter.SelectIndex(findNodeIndex(n => n.Kind == EzSongSelectHierarchyNodeKind.Level && n.Title == "★5"));
            adapter.OpenSelected();
            int chartIndex = findNodeIndex(n => n.Kind == EzSongSelectHierarchyNodeKind.Chart && n.Title == "Alpha [HYPER]");
            Assert.That(chartIndex, Is.GreaterThanOrEqualTo(0));
            adapter.SelectIndex(chartIndex);
        }

        private int findNodeIndex(Func<EzSongSelectHierarchyNode, bool> predicate)
        {
            for (int i = 0; i < adapter.CurrentNodes.Count; i++)
            {
                if (predicate(adapter.CurrentNodes[i]))
                    return i;
            }

            return -1;
        }

        private EzSongSelectHierarchyChartDetail? waitForDetail(Func<EzSongSelectHierarchyChartDetail, bool> predicate, int timeoutMs = 5000)
        {
            using var signal = new ManualResetEventSlim(false);
            EzSongSelectHierarchyChartDetail? captured = null;

            void check()
            {
                EzSongSelectHierarchyChartDetail? current = adapter.SelectedChartDetail;
                if (current != null && predicate(current))
                {
                    captured = current;
                    signal.Set();
                }
            }

            void onDetailChanged() => check();

            adapter.DetailChanged += onDetailChanged;
            try
            {
                check();
                signal.Wait(timeoutMs);
                return captured;
            }
            finally
            {
                adapter.DetailChanged -= onDetailChanged;
            }
        }

        private static (Guid id, BmsContentHashes hashes) upsertLocalChart(
            BmsLibraryIndexRepository index,
            string folderPath,
            string fileName,
            string title,
            string artist,
            int playLevel,
            int keyCount,
            double bpm,
            int totalNotes,
            string content)
        {
            string chartPath = Path.Combine(folderPath, fileName);
            File.WriteAllBytes(chartPath, Encoding.UTF8.GetBytes(content));
            BmsContentHashes hashes = BmsContentHash.ComputeFile(chartPath);
            Guid id = Guid.NewGuid();

            index.UpsertChart(new BMSChartCache
            {
                FolderPath = folderPath,
                FileName = fileName,
                Title = title,
                Artist = artist,
                PlayLevel = playLevel,
                KeyCount = keyCount,
                Bpm = bpm,
                TotalNotes = totalNotes,
                ContentMd5 = hashes.Md5,
                ContentSha256 = hashes.Sha256,
            }, id, BmsPathKeys.ComputeChartPathKey(chartPath));

            return (id, hashes);
        }

        private sealed class TestTableProvider : IBmsDifficultyTableProvider
        {
            private readonly IReadOnlyList<BmsTableBar> tables;

            public TestTableProvider(params BmsDifficultyTable[] tables)
            {
                this.tables = tables.Select(t => new BmsTableBar(t)).ToList();
            }

            public IReadOnlyList<BmsTableBar> GetTables() => tables;
        }

        private sealed class FakePlayerLoaderTransition : ISongSelectPlayerLoaderTransition
        {
            public Drawable Overlay { get; } = new Container();

            public bool IsReadyToEnterGameplay => true;

            public void OnPlayerReady()
            {
            }

            public void OnCancelled()
            {
            }
        }
    }
}
