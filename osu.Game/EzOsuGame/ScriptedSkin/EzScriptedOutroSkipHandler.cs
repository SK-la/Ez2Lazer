// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Input.Bindings;
using osuTK;
using osuTK.Input;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    /// <summary>
    /// Full-screen non-visual input catcher active only during a scripted skin outro pause.
    /// Allows skipping to results via <see cref="GlobalAction.SkipCutscene"/>, <see cref="GlobalAction.Back"/>,
    /// primary mouse click, or touch tap after a tail-mash protection cooldown, while ignoring gameplay keys and key repeats.
    /// </summary>
    public partial class EzScriptedOutroSkipHandler : Drawable, IKeyBindingHandler<GlobalAction>
    {
        public const double DEFAULT_COOLDOWN_MS = 600;

        /// <summary>
        /// Cooldown duration (in wall-clock ms) immediately after pass completion during which manual skip inputs are ignored.
        /// </summary>
        public double CooldownMs { get; init; } = DEFAULT_COOLDOWN_MS;

        /// <summary>
        /// Invoked once when an eligible manual skip input arrives after <see cref="CooldownMs"/>.
        /// </summary>
        public Action? RequestSkip { get; set; }

        /// <summary>
        /// Whether this handler is currently intercepting outro skip inputs.
        /// </summary>
        public bool IsActive { get; private set; }

        /// <summary>
        /// Whether this handler is active and the post-completion cooldown has elapsed.
        /// </summary>
        public bool IsCooldownElapsed => IsActive && currentTime - activatedTime >= CooldownMs;

        public override bool IsPresent => IsActive;

        private double activatedTime;
        private bool skipTriggered;

        private double currentTime => Clock?.CurrentTime ?? 0;

        public EzScriptedOutroSkipHandler()
        {
            RelativeSizeAxes = Axes.Both;
        }

        /// <summary>
        /// Enables manual outro skip interception starting from <paramref name="activationTime"/> (or current clock time).
        /// </summary>
        public void Activate(double? activationTime = null)
        {
            activatedTime = activationTime ?? currentTime;
            skipTriggered = false;
            IsActive = true;
        }

        /// <summary>
        /// Disables manual outro skip interception and resets trigger state.
        /// </summary>
        public void Deactivate()
        {
            IsActive = false;
            skipTriggered = false;
        }

        /// <summary>
        /// Attempts to trigger the skip callback if active and past the cooldown window.
        /// </summary>
        /// <returns><see langword="true"/> if <see cref="RequestSkip"/> was triggered; otherwise <see langword="false"/>.</returns>
        public bool TryTriggerSkip()
        {
            if (!IsActive || skipTriggered)
                return false;

            if (currentTime - activatedTime < CooldownMs)
                return false;

            skipTriggered = true;
            IsActive = false;
            RequestSkip?.Invoke();
            return true;
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => IsActive;

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (!IsActive || e.Repeat)
                return false;

            switch (e.Action)
            {
                case GlobalAction.SkipCutscene:
                case GlobalAction.Back:
                    // Swallow during cooldown as well so HoldForMenuButton / skipOutroOverlay cannot bypass tail-mash protection.
                    TryTriggerSkip();
                    return true;

                default:
                    return false;
            }
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (!IsActive || e.Button != MouseButton.Left)
                return false;

            TryTriggerSkip();
            return true;
        }

        protected override bool OnTouchDown(TouchDownEvent e)
        {
            if (!IsActive)
                return false;

            TryTriggerSkip();
            return true;
        }
    }
}
