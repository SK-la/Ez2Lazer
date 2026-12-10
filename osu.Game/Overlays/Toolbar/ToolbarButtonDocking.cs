// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Bindables;

namespace osu.Game.Overlays.Toolbar
{
    public static class ToolbarButtonDocking
    {
        public static bool Contains(string dockedButtons, string id) =>
            dockedButtons.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                         .Any(button => string.Equals(button, id, StringComparison.OrdinalIgnoreCase));

        public static void Toggle(Bindable<string> dockedButtons, string id)
        {
            var buttons = dockedButtons.Value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            int index = buttons.FindIndex(button => string.Equals(button, id, StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
                buttons.RemoveAt(index);
            else
                buttons.Add(id);

            dockedButtons.Value = string.Join(",", buttons);
        }
    }
}
