// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using Newtonsoft.Json;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Layout
{
    /// <summary>
    /// Versioned theme layout document for the Ez V2 results page.
    /// </summary>
    public sealed class EzResultsV2LayoutDocument
    {
        public const string PAGE_VERSION = "EzV2";

        [JsonProperty(Order = -1)]
        public string? PageVersion { get; set; }

        [JsonProperty(Order = 0)]
        public SkinLayoutInfo? Layout { get; set; }

        public static EzResultsV2LayoutDocument Create(SkinLayoutInfo layout) => new EzResultsV2LayoutDocument
        {
            PageVersion = PAGE_VERSION,
            Layout = layout,
        };
    }
}
