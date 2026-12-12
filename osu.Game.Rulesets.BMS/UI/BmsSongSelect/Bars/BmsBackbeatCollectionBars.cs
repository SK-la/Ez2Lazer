// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    internal enum BmsBackbeatCollectionKind
    {
        Pack,
        Course,
    }

    internal sealed class BmsBackbeatCollectionListBar : BmsDirectoryBar
    {
        private readonly BmsBackbeatCollectionKind kind;

        public BmsBackbeatCollectionListBar(BmsBackbeatCollectionKind kind)
        {
            this.kind = kind;
            Title = kind == BmsBackbeatCollectionKind.Pack ? "Packs" : "Courses";
        }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
        {
            if (context.BackbeatStore == null)
                return Array.Empty<BmsBar>();

            IReadOnlyList<BmsBackbeatCollectionHeader> headers = kind == BmsBackbeatCollectionKind.Pack
                ? context.BackbeatStore.GetPackHeaders()
                : context.BackbeatStore.GetCourseHeaders();

            return headers.Select(header => (BmsBar)new BmsBackbeatCollectionBar(kind, header.Url, header.Name)).ToList();
        }
    }

    internal sealed class BmsBackbeatCollectionBar : BmsDirectoryBar
    {
        private readonly BmsBackbeatCollectionKind kind;
        private readonly string url;
        private string title;

        public BmsBackbeatCollectionBar(BmsBackbeatCollectionKind kind, string url, string title)
        {
            this.kind = kind;
            this.url = url;
            this.title = title;
        }

        public override string Title => title;

        public override string Subtitle => kind == BmsBackbeatCollectionKind.Pack ? "Pack" : "Course";

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
        {
            if (context.BackbeatStore == null)
                return Array.Empty<BmsBar>();

            BmsBackbeatCollection? collection = kind == BmsBackbeatCollectionKind.Pack
                ? context.BackbeatStore.GetPack(url)
                : context.BackbeatStore.GetCourse(url);

            if (collection == null)
                return Array.Empty<BmsBar>();

            title = collection.Name;

            return collection.Entries
                             .Select(entry => (BmsBar)new BmsSongBar(BmsBackbeatChartSummaryFactory.FromBundle(
                                 entry.Bundle,
                                 string.IsNullOrWhiteSpace(entry.Description) ? null : entry.Description)))
                             .ToList();
        }
    }
}
