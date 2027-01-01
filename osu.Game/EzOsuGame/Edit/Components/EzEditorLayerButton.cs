// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;

namespace osu.Game.EzOsuGame.Edit.Components
{
    /// <summary>
    /// Scene-bar selector for the active editing layer. Uses a static <see cref="EzDropdown{T}"/> so the
    /// option list is not clipped by the masked scene bar.
    /// </summary>
    public partial class EzEditorLayerButton : CompositeDrawable, IHasPopover
    {
        public const float DEFAULT_WIDTH = 160;

        /// <summary>Layers offered for the current scene, in display order.</summary>
        public Func<IReadOnlyList<EzHUDLayer>>? GetAvailableLayers { get; set; }

        /// <summary>Localised label for a layer, including the current ruleset name where relevant.</summary>
        public Func<EzHUDLayer, LocalisableString>? GetDisplayName { get; set; }

        /// <summary>
        /// The layer this button reflects. Owned by the scene bar; this button only reads it and
        /// pushes changes back through <see cref="setLayer"/>.
        /// </summary>
        public Bindable<EzHUDLayer>? ActiveLayer { get; set; }

        public LocalisableString Text => dropdown.CurrentLabel;

        public override bool HandlePositionalInput => true;

        private readonly EzDropdown<EzHUDLayer> dropdown;

        public EzEditorLayerButton()
        {
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            Width = DEFAULT_WIDTH;
            Height = EzUIStyleV1.SceneBarControlHeight();

            InternalChild = dropdown = new EzDropdown<EzHUDLayer>
            {
                Width = DEFAULT_WIDTH,
                Height = EzUIStyleV1.SceneBarControlHeight(),
                AlignMenuRight = true,
                MenuWidth = 220,
                GetLabel = layer => GetDisplayName?.Invoke(layer) ?? string.Empty,
                BeforeOpen = refreshItems,
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            dropdown.ItemSelected = setLayer;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            ActiveLayer?.BindValueChanged(e => dropdown.Current.Value = e.NewValue, true);
            refreshItems();
        }

        /// <summary>
        /// Recomputes the header text. Call when the display name source changes without the layer
        /// changing (e.g. the active ruleset was switched).
        /// </summary>
        public void RefreshDisplayText()
        {
            dropdown.GetLabel = layer => GetDisplayName?.Invoke(layer) ?? string.Empty;
            refreshItems();
            dropdown.RefreshLabel();
        }

        /// <summary>
        /// Applies a layer chosen in the popover. The popover never holds the shared bindable: a
        /// short-lived popover is disposed (and its fields <c>UnbindAll</c>ed) on close, which would
        /// otherwise clear this button's own subscription to <see cref="ActiveLayer"/>.
        /// </summary>
        private void setLayer(EzHUDLayer layer)
        {
            ActiveLayer?.Value = layer;
        }

        private void refreshItems()
        {
            dropdown.Items = GetAvailableLayers?.Invoke() ?? Array.Empty<EzHUDLayer>();
        }

        public Popover GetPopover() => dropdown.GetPopover();

        protected override bool OnClick(ClickEvent e)
        {
            dropdown.OpenMenu();
            return true;
        }
    }
}
