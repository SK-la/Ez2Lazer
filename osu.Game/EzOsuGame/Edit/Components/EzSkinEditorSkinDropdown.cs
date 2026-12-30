// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Database;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Skinning;
using Realms;

namespace osu.Game.EzOsuGame.Edit.Components
{
    /// <summary>
    /// Searchable skin selector for the Ez exclusive editor menu bar. Filtering happens in the trigger body.
    /// </summary>
    public partial class EzSkinEditorSkinDropdown : CompositeDrawable, IHasPopover
    {
        public const float DEFAULT_WIDTH = 200;

        private readonly List<Live<SkinInfo>> dropdownItems = new List<Live<SkinInfo>>();
        public override bool HandlePositionalInput => true;

        private readonly EzDropdown<Live<SkinInfo>> dropdown;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private IDisposable? realmSubscription;

        public EzSkinEditorSkinDropdown()
        {
            Anchor = Anchor.CentreLeft;
            Origin = Anchor.CentreLeft;
            Width = DEFAULT_WIDTH;
            Height = EzUIStyleV1.SceneBarControlHeight();

            InternalChild = dropdown = new EzDropdown<Live<SkinInfo>>
            {
                Width = DEFAULT_WIDTH,
                Height = EzUIStyleV1.SceneBarControlHeight(),
                Searchable = true,
                AlignMenuRight = true,
                MenuWidth = 280,
                MenuMaxHeight = 200,
                Prefix = EzEditorStrings.DROPDOWN_SKIN_PREFIX,
                PlaceholderText = EzEditorStrings.DROPDOWN_SEARCH_SKINS,
                GetLabel = skin => skin == null ? string.Empty : skin.PerformRead(EzLegacySkinFolders.GetDisplayName),
                ItemEquals = (a, b) => a != null && b != null && a.ID == b.ID,
                BeforeOpen = refreshSkinsList,
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            dropdown.ItemSelected = selectSkin;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            realmSubscription = realm.RegisterForNotifications(_ => realm.Realm.All<SkinInfo>()
                                                                         .Where(s => !s.DeletePending)
                                                                         .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase), skinsChanged);

            skins.CurrentSkinInfo.BindValueChanged(e => dropdown.Current.Value = e.NewValue, true);

            skins.ScriptedSkinsCatalogUpdated += refreshSkinsList;
            skins.LegacySkinsCatalogUpdated += refreshSkinsList;
            refreshSkinsList();
        }

        private void selectSkin(Live<SkinInfo> skin)
        {
            if (skin.ID == SkinInfo.RANDOM_SKIN)
                skins.SelectRandomSkin();
            else
                skins.CurrentSkinInfo.Value = skin;
        }

        private void skinsChanged(IRealmCollection<SkinInfo> sender, ChangeSet? changes)
        {
            if (!sender.Any())
                return;

            refreshSkinsList();
        }

        private void refreshSkinsList()
        {
            dropdownItems.Clear();
            dropdownItems.AddRange(skins.GetAllUsableSkins());
            dropdown.Items = dropdownItems.ToList();
        }

        public Popover GetPopover() => dropdown.GetPopover();

        protected override bool OnClick(ClickEvent e)
        {
            dropdown.OpenMenu();
            return true;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            // 加载被中途取消时 [Resolved] 还没注入，也就从未订阅过。
            if (!IsLoaded)
                return;

            skins.ScriptedSkinsCatalogUpdated -= refreshSkinsList;
            skins.LegacySkinsCatalogUpdated -= refreshSkinsList;
            realmSubscription?.Dispose();
        }
    }
}
