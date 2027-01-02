// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Edit
{
    /// <summary>
    /// Applies per-skin <see cref="EzSkinJsonDocument"/> to in-memory <see cref="Ez2ConfigManager"/> bindables only.
    /// Never persists to <c>EzSkinSettings.ini</c>.
    /// </summary>
    public static class EzSkinJsonAutoApply
    {
        public static bool TryApplyForSkin(SkinManager skinManager, Live<SkinInfo> skinInfo, Ez2ConfigManager config, int? keyCount = null)
        {
            config.Load();

            if (!EzSkinJsonSupport.IsSupported(skinInfo))
                return false;

            string? json = skinInfo.PerformRead(skin => EzSkinJsonStorage.TryReadJson(skinManager, skin, keyCount));

            if (json == null)
                return false;

            EzSkinJsonBridge.Apply(EzSkinJsonDocument.Parse(json), config);

            return true;
        }
    }
}
