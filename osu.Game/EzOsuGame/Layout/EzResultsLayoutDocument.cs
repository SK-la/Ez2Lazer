// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using Newtonsoft.Json;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Layout
{
    public enum EzResultsPageType
    {
        EzV1,
        EzV2,
    }

    public enum EzResultsPageDirection
    {
        Horizontal,
        Vertical,
    }

    /// <summary>
    /// Theme layout document for Ez results pages.
    /// </summary>
    public sealed class EzResultsLayoutDocument
    {
        [JsonProperty(Order = -2)]
        public string PageType { get; set; } = "EzV2";

        [JsonProperty(Order = -1)]
        public string PageDirection { get; set; } = "Vertical";

        [JsonProperty("Layout", Order = 0, NullValueHandling = NullValueHandling.Ignore)]
        public SkinLayoutInfo? LegacyLayout { get; set; }

        [JsonProperty(Order = 1)]
        public Dictionary<string, SkinLayoutInfo>? Layouts { get; set; } = new Dictionary<string, SkinLayoutInfo>();

        public SkinLayoutInfo? GetLayout(EzResultsPageType pageType) =>
            Layouts?.TryGetValue(GetPageTypeName(pageType), out var layout) == true ? layout : null;

        public void SetLayout(EzResultsPageType pageType, SkinLayoutInfo layout)
        {
            Layouts ??= new Dictionary<string, SkinLayoutInfo>();
            Layouts[GetPageTypeName(pageType)] = layout;
            LegacyLayout = null;
        }

        public static string GetPageTypeName(EzResultsPageType pageType) => pageType == EzResultsPageType.EzV1 ? "EzV1" : "EzV2";

        public static EzResultsLayoutDocument Create(SkinLayoutInfo layout, EzResultsPageType pageType, EzResultsPageDirection pageDirection)
        {
            var document = new EzResultsLayoutDocument
            {
                PageType = GetPageTypeName(pageType),
                PageDirection = pageDirection == EzResultsPageDirection.Horizontal ? "Horizontal" : "Vertical",
            };
            document.SetLayout(pageType, layout);
            return document;
        }

        public static bool TryParsePageType(string? value, out EzResultsPageType pageType)
        {
            switch (value)
            {
                case "EzV1":
                    pageType = EzResultsPageType.EzV1;
                    return true;

                case "EzV2":
                    pageType = EzResultsPageType.EzV2;
                    return true;

                default:
                    pageType = EzResultsPageType.EzV1;
                    return false;
            }
        }

        public static bool TryParsePageDirection(string? value, out EzResultsPageDirection pageDirection)
        {
            switch (value)
            {
                case "Horizontal":
                    pageDirection = EzResultsPageDirection.Horizontal;
                    return true;

                case "Vertical":
                    pageDirection = EzResultsPageDirection.Vertical;
                    return true;

                default:
                    pageDirection = EzResultsPageDirection.Vertical;
                    return false;
            }
        }
    }
}
