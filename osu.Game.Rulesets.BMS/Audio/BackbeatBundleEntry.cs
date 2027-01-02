// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Audio
{
    /// <summary>
    /// A BMS bundle listed by a Backbeat store. <see cref="ChartSha256"/> carries the store's content hash
    /// (<c>bundle.chart_sha256</c>) so callers can detect an unchanged library without opening charts. It is empty
    /// when the source cannot provide it (for example test sources) or the stored value is malformed.
    /// </summary>
    public sealed record BackbeatBundleEntry(string BundleId, string Description, string Extension, string ChartSha256 = "");
}
