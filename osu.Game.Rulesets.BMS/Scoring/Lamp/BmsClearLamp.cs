// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// BMS clear-lamp tier. Models the canonical beatoraja <c>ClearType</c> spectrum,
    /// from "never played" up through "perfect / max", so existing BMS players see a
    /// familiar progression and so we can layer extra tiers in the future without
    /// breaking the ordering.
    /// </summary>
    /// <remarks>
    /// The integer values mirror beatoraja's <c>ClearType</c> ids (see
    /// <c>src/bms/player/beatoraja/ClearType.java</c>) on purpose. Keeping the IDs
    /// aligned lets us import/export lamps from beatoraja-format score data verbatim
    /// later on. Higher ordinal == better lamp; UI code can rely on that for sorting
    /// and "best lamp so far" comparisons.
    /// </remarks>
    public enum BmsClearLamp
    {
        /// <summary>The chart has never been played by the local user.</summary>
        [Description("No Play")]
        NoPlay = 0,

        /// <summary>The player failed the chart (health hit zero on a non-assist gauge).</summary>
        [Description("Failed")]
        Failed = 1,

        /// <summary>Cleared on a heavy-assist gauge (e.g. AEASY) - not a "real" clear.</summary>
        [Description("Assist Clear")]
        AssistEasy = 2,

        /// <summary>Cleared on a lighter assist gauge.</summary>
        [Description("Light Assist")]
        LightAssistEasy = 3,

        /// <summary>Cleared on the Easy gauge.</summary>
        [Description("Easy Clear")]
        Easy = 4,

        /// <summary>Cleared on the Groove / Normal gauge.</summary>
        [Description("Normal Clear")]
        Normal = 5,

        /// <summary>Cleared on the Hard gauge (no instant-death miss allowed past a threshold).</summary>
        [Description("Hard Clear")]
        Hard = 6,

        /// <summary>Cleared on the EX-Hard gauge (more punishing version of Hard).</summary>
        [Description("Ex-Hard Clear")]
        ExHard = 7,

        /// <summary>Full Combo - no miss across the whole chart.</summary>
        [Description("Full Combo")]
        FullCombo = 8,

        /// <summary>Perfect - every judgement was at the highest tier (typically PG).</summary>
        [Description("Perfect")]
        Perfect = 9,

        /// <summary>Max - perfect score with the strictest possible judgement window.</summary>
        [Description("Max")]
        Max = 10,
    }

    /// <summary>Common display and state helpers for BMS clear-lamp tiers.</summary>
    public static class BmsClearLampExtensions
    {
        /// <summary>Whether the lamp represents any clear tier.</summary>
        public static bool IsClear(this BmsClearLamp lamp) => lamp is not BmsClearLamp.NoPlay and not BmsClearLamp.Failed;

        /// <summary>Display name of the lamp tier.</summary>
        public static string GetDisplayName(this BmsClearLamp lamp)
        {
            string name = lamp.ToString();
            var builder = new System.Text.StringBuilder(name.Length + 2);

            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                    builder.Append(' ');

                builder.Append(char.ToUpperInvariant(name[i]));
            }

            return builder.ToString();
        }
    }
}
