// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Screens.Backgrounds;

namespace osu.Game.Rulesets.BMS.UI.SongSelect
{
    /// <summary>
    /// Song-select beatmap background that loads BMS <c>#STAGEFILE</c> art from the chart folder.
    /// Official <see cref="BackgroundScreenBeatmap"/> skips reloads when Realm file hashes are both missing.
    /// </summary>
    public partial class BmsBackgroundScreenBeatmap : BackgroundScreenBeatmap
    {
        private Guid appliedBeatmapId;
        private BMSWorkingBeatmap? chartWorking;
        private Texture? chartTexture;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        [Resolved]
        private IRenderer renderer { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        public BmsBackgroundScreenBeatmap(WorkingBeatmap beatmap)
            : base(beatmap)
        {
        }

        protected override void Update()
        {
            base.Update();

            Guid beatmapId = Beatmap?.BeatmapInfo.ID ?? Guid.Empty;

            if (beatmapId != appliedBeatmapId)
            {
                appliedBeatmapId = beatmapId;
                reloadChartBackground();
            }

            if (chartTexture != null && Background is BeatmapBackground background && background.Sprite.Texture != chartTexture)
                background.Sprite.Texture = chartTexture;
        }

        private void reloadChartBackground()
        {
            chartWorking = null;
            chartTexture = null;

            var info = Beatmap?.BeatmapInfo;

            if (info == null || !string.Equals(info.Ruleset.ShortName, "bms", StringComparison.OrdinalIgnoreCase))
                return;

            var manager = BMSBeatmapManager.GetShared(storage);

            if (!BmsSongSelectPlayHelper.TryResolveSource(manager, info, out string chartPath, out BMSChartCache? chartCache, out IBmsChartResourceProvider? provider))
                return;

            try
            {
                chartWorking = new BMSWorkingBeatmap(chartPath, audioManager, renderer, chartCache, info.Detach(), provider, null);
                chartTexture = chartWorking.GetBackground();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] song select background failed");
                chartWorking = null;
                chartTexture = null;
            }
        }
    }
}
