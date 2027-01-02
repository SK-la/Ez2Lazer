// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Graphics.Containers;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Tests.Resources;
using osuTK;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneUpdateableBeatmapSetCover : OsuTestScene
    {
        private TestTextureStore textureStore;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            textureStore = new TestTextureStore(parent.Get<IRenderer>());
            dependencies.CacheAs<LargeTextureStore>(textureStore);
            return dependencies;
        }

        [BackgroundDependencyLoader]
        private void load(LargeTextureStore wrappedStore) => textureStore.AddStore(wrappedStore);

        [Test]
        public void TestLocal([Values] BeatmapSetCoverType coverType)
        {
            AddStep("setup cover", () => Child = new UpdateableOnlineBeatmapSetCover(coverType)
            {
                OnlineInfo = createBeatmap(1),
                RelativeSizeAxes = Axes.Both,
                Masking = true,
            });

            AddUntilStep("wait for load", () => this.ChildrenOfType<OnlineBeatmapSetCover>().SingleOrDefault()?.IsLoaded ?? false);
            AddAssert("texture loaded from local resource", () => this.ChildrenOfType<OnlineBeatmapSetCover>().Single().Texture != null);
        }

        [Test]
        public void TestUnloadAndReload()
        {
            OsuScrollContainer scroll = null;
            List<UpdateableOnlineBeatmapSetCover> covers = new List<UpdateableOnlineBeatmapSetCover>();

            AddStep("setup covers", () =>
            {
                var beatmapSet = createBeatmap(1);

                FillFlowContainer fillFlow;

                Child = scroll = new OsuScrollContainer
                {
                    Size = new Vector2(500f),
                    Child = fillFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(10),
                        Padding = new MarginPadding { Bottom = 550 }
                    }
                };

                var coverTypes = Enum.GetValues(typeof(BeatmapSetCoverType))
                                     .Cast<BeatmapSetCoverType>()
                                     .ToList();

                for (int i = 0; i < 25; i++)
                {
                    var coverType = coverTypes[i % coverTypes.Count];

                    var cover = new UpdateableOnlineBeatmapSetCover(coverType)
                    {
                        OnlineInfo = beatmapSet,
                        Height = 100,
                        Masking = true,
                    };

                    if (coverType == BeatmapSetCoverType.Cover)
                        cover.Width = 500;
                    else if (coverType == BeatmapSetCoverType.Card)
                        cover.Width = 400;
                    else if (coverType == BeatmapSetCoverType.List)
                        cover.Size = new Vector2(100, 50);

                    fillFlow.Add(cover);
                    covers.Add(cover);
                }
            });

            UpdateableOnlineBeatmapSetCover firstCover = null;

            AddStep("store boundary covers", () =>
            {
                firstCover = covers.First();
            });
            AddUntilStep("first texture loaded", () => getTexture(firstCover) != null);
            AddStep("scroll to end", () => scroll.ScrollToEnd());
            AddUntilStep("first texture unloaded", () => getTexture(firstCover) == null);
            AddUntilStep("all textures unloaded", () => covers.All(cover => getTexture(cover) == null));
            AddStep("scroll to start", () => scroll.ScrollToStart(false));
            AddUntilStep("first texture reloaded", () => getTexture(firstCover) != null);

            Texture getTexture(UpdateableOnlineBeatmapSetCover cover) => cover.ChildrenOfType<OnlineBeatmapSetCover>().SingleOrDefault()?.Texture;
        }

        [Test]
        public void TestSetNullBeatmapWhileLoading()
        {
            TestUpdateableOnlineBeatmapSetCover updateableCover = null;

            AddStep("setup cover", () => Child = updateableCover = new TestUpdateableOnlineBeatmapSetCover(400)
            {
                OnlineInfo = createBeatmap(1),
                RelativeSizeAxes = Axes.Both,
                Masking = true,
            });

            AddStep("change model to null", () => updateableCover.OnlineInfo = null);

            AddUntilStep("wait for load", () => updateableCover.DelayedLoadFinished);

            AddAssert("no cover added", () => !updateableCover.ChildrenOfType<TestOnlineBeatmapSetCover>().Any());
        }

        [Test]
        public void TestCoverChangeOnNewBeatmap()
        {
            TestUpdateableOnlineBeatmapSetCover updateableCover = null;
            OnlineBeatmapSetCover initialCover = null;

            AddStep("setup cover", () => Child = updateableCover = new TestUpdateableOnlineBeatmapSetCover(0)
            {
                OnlineInfo = createBeatmap(1),
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                Alpha = 0.4f
            });

            AddUntilStep("cover loaded", () => updateableCover.ChildrenOfType<OnlineBeatmapSetCover>().Any());
            AddStep("store initial cover", () => initialCover = updateableCover.ChildrenOfType<OnlineBeatmapSetCover>().Single());
            AddUntilStep("wait for fade complete", () => initialCover.Alpha == 1);
            AddAssert("initial texture loaded", () => initialCover.Texture != null);

            AddStep("switch beatmap",
                () => updateableCover.OnlineInfo = createBeatmap(2));
            AddUntilStep("new cover and texture loaded", () => updateableCover.ChildrenOfType<OnlineBeatmapSetCover>().Except(new[] { initialCover }).Any(cover => cover.Texture != null));
        }

        private static APIBeatmapSet createBeatmap(int onlineId) => new APIBeatmapSet
        {
            OnlineID = onlineId,
            Covers = new BeatmapSetOnlineCovers
            {
                Cover = "test-image",
                Card = "test-image",
                List = "test-image",
            },
        };

        private class TestTextureStore : LargeTextureStore
        {
            public TestTextureStore(IRenderer renderer)
                : base(renderer, new TextureLoaderStore(new NamespacedResourceStore<byte[]>(TestResources.GetStore(), "Resources/Textures")))
            {
            }
        }

        private partial class TestUpdateableOnlineBeatmapSetCover : UpdateableOnlineBeatmapSetCover
        {
            private readonly int loadDelay;

            public bool DelayedLoadFinished;

            public TestUpdateableOnlineBeatmapSetCover(int loadDelay = 10000)
            {
                this.loadDelay = loadDelay;
            }

            protected override void OnLoadFinished()
            {
                base.OnLoadFinished();
                DelayedLoadFinished = true;
            }

            protected override Drawable CreateDrawable(IBeatmapSetOnlineInfo model)
            {
                if (model == null)
                    return null;

                return new TestOnlineBeatmapSetCover(model, loadDelay)
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    FillMode = FillMode.Fill,
                };
            }
        }

        private partial class TestOnlineBeatmapSetCover : OnlineBeatmapSetCover
        {
            private readonly int loadDelay;

            public TestOnlineBeatmapSetCover(IBeatmapSetOnlineInfo set, int loadDelay)
                : base(set)
            {
                this.loadDelay = loadDelay;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Thread.Sleep(loadDelay);
            }
        }
    }
}
