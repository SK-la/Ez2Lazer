// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Screens;

namespace osu.Game.EzOsuGame.Edit
{
    internal sealed class EzResultsEditorPreviewBinding
    {
        private EzSoloResultsScreenV2? screen;
        private bool previous;

        public void Bind(OsuScreen? results)
        {
            if (results is EzSoloResultsScreenV2 next && ReferenceEquals(screen, next))
                return;

            Release();

            if (results is not EzSoloResultsScreenV2 bound)
                return;

            screen = bound;
            previous = bound.IsLayoutEditorPreview;
            bound.IsLayoutEditorPreview = true;
        }

        public void Release()
        {
            if (screen == null)
                return;

            screen.IsLayoutEditorPreview = previous;
            screen = null;
        }
    }
}
