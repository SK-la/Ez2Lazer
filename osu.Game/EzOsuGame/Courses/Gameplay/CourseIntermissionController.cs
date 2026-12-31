// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    public enum CourseIntermissionResolution
    {
        Pending = 0,
        Advanced = 1,
        Aborted = 2,
    }

    /// <summary>
    /// Coordinates the intermission between two tracks in a Course/Dan run.
    /// Enforces a strict single-advance lock so manual confirm, countdown expiry, back navigation,
    /// or repeated inputs can never launch the next track more than once.
    /// </summary>
    public sealed class CourseIntermissionController
    {
        private const int state_pending = 0;
        private const int state_advanced = 1;
        private const int state_aborted = 2;

        private int state = state_pending;
        private double remainingSeconds;

        public CourseIntermissionPolicy Policy { get; }

        public int CountdownSeconds { get; }

        public bool AllowEarlyManualAdvance { get; }

        public double RemainingSeconds => Math.Max(0, remainingSeconds);

        public CourseIntermissionResolution Resolution => (CourseIntermissionResolution)Volatile.Read(ref state);

        public bool HasResolved => Resolution != CourseIntermissionResolution.Pending;

        public event Action? Advanced;

        public event Action? Aborted;

        public CourseIntermissionController(
            CourseIntermissionPolicy policy,
            int countdownSeconds = 0,
            bool allowEarlyManualAdvance = false)
        {
            Policy = policy;
            CountdownSeconds = Math.Max(0, countdownSeconds);
            AllowEarlyManualAdvance = allowEarlyManualAdvance;
            remainingSeconds = Policy == CourseIntermissionPolicy.AutoContinueCountdown ? CountdownSeconds : 0;
        }

        /// <summary>
        /// Attempts to advance manually. Succeeds at most once when allowed by <see cref="Policy"/>.
        /// </summary>
        public bool TryAdvanceManually()
        {
            if (Policy == CourseIntermissionPolicy.AutoContinueCountdown && !AllowEarlyManualAdvance)
                return false;

            return tryResolve(state_advanced);
        }

        /// <summary>
        /// Advances the countdown timer by <paramref name="elapsedSeconds"/>.
        /// In <see cref="CourseIntermissionPolicy.AutoContinueCountdown"/> mode, triggers advancement exactly once when remaining time reaches zero.
        /// </summary>
        public bool Tick(double elapsedSeconds)
        {
            if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(elapsedSeconds), elapsedSeconds, "Elapsed time must be a non-negative finite number.");

            if (Policy != CourseIntermissionPolicy.AutoContinueCountdown || HasResolved)
                return false;

            remainingSeconds = Math.Max(0, remainingSeconds - elapsedSeconds);
            return remainingSeconds <= 0 && tryResolve(state_advanced);
        }

        /// <summary>
        /// Attempts to abort out of the intermission. Mutually exclusive with advancement.
        /// </summary>
        public bool TryAbort() => tryResolve(state_aborted);

        private bool tryResolve(int targetState)
        {
            if (Interlocked.CompareExchange(ref state, targetState, state_pending) != state_pending)
                return false;

            if (targetState == state_advanced)
                Advanced?.Invoke();
            else if (targetState == state_aborted)
                Aborted?.Invoke();

            return true;
        }
    }
}
