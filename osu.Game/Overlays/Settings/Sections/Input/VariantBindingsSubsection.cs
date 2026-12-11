// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets;
using Realms;

namespace osu.Game.Overlays.Settings.Sections.Input
{
    public partial class VariantBindingsSubsection : KeyBindingsSubsection
    {
        [Resolved]
        private EzConfigStore ezConfigStore { get; set; } = null!;

        protected override bool AutoAdvanceTarget => true;

        protected override LocalisableString Header { get; }

        public RulesetInfo Ruleset { get; }
        private readonly int variant;

        public VariantBindingsSubsection(RulesetInfo ruleset, int variant)
        {
            Ruleset = ruleset;
            this.variant = variant;

            var rulesetInstance = ruleset.CreateInstance();

            Header = rulesetInstance.GetVariantName(variant);
            Defaults = rulesetInstance.GetDefaultKeyBindings(variant);
        }

        protected override IEnumerable<RealmKeyBinding> GetKeyBindings(Realm realm)
        {
            string rulesetName = Ruleset.ShortName;

            return realm.All<RealmKeyBinding>()
                        .Where(b => b.RulesetName == rulesetName && b.Variant == variant);
        }

        protected override KeyBindingRow CreateKeyBindingRow(object action, IEnumerable<KeyBinding> defaults)
        {
            var row = new KeyBindingRow(action)
            {
                AllowMainMouseButtons = true,
                Defaults = defaults.Select(d => d.KeyCombination),
            };

            if (Ruleset.ShortName == "mania"
                && action is Enum keyAction
                && Enum.GetName(keyAction.GetType(), keyAction)?.StartsWith("Key", StringComparison.Ordinal) == true)
            {
                row.AdditionalBindingContent = new ManiaAnalogInputBindingControl(action, variant, Convert.ToInt32(keyAction) + 1);
            }

            return row;
        }

        protected override void RestoreAdditionalBindings()
        {
            if (Ruleset.ShortName == "mania")
            {
                try
                {
                    ezConfigStore.ManiaTurntableBindings.ClearVariant(variant);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Failed to clear Mania turntable bindings");
                }
            }
        }
    }
}
