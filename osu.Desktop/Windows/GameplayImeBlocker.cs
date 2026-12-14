// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Platform;
using osu.Game.Screens.Play;

namespace osu.Desktop.Windows
{
    public partial class GameplayImeBlocker : Component
    {
        private IBindable<LocalUserPlayingState> localUserPlaying = null!;
        private IBindable<bool> isActive = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(ILocalUserPlayInfo localUserInfo)
        {
            localUserPlaying = localUserInfo.PlayingState.GetBoundCopy();
            isActive = host.IsActive.GetBoundCopy();

            localUserPlaying.BindValueChanged(_ => updateImePolicy());
            isActive.BindValueChanged(_ => updateImePolicy());
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateImePolicy();
        }

        private void updateImePolicy()
        {
            bool shouldBlockIme = isActive.Value && localUserPlaying.Value == LocalUserPlayingState.Playing;
            host.Window.SetImeAllowedOverride(shouldBlockIme ? false : null);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
                host.Window.SetImeAllowedOverride(null);

            base.Dispose(isDisposing);
        }
    }
}
