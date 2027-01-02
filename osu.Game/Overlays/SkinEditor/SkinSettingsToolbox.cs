// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Effects;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Overlays.SkinEditor
{
    internal partial class SkinSettingsToolbox : EditorSidebarSection
    {
        [Resolved]
        private IEditorChangeHandler? changeHandler { get; set; }

        protected override Container<Drawable> Content { get; }

        private readonly Drawable component;
        private readonly List<IDisposable> scopeSubscriptions = new List<IDisposable>();
        private SkinHudCommonSettings? commonSettings;

        public SkinSettingsToolbox(Drawable component)
            : base(SkinEditorStrings.Settings((component as ISerialisableDrawable)?.EditorDisplayName ?? component.GetType().Name))
        {
            this.component = component;

            base.Content.Add(Content = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(10),
            });
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            rebuild();

            if (component is IScopedSkinSettings scoped)
                scopeSubscriptions.Add(scoped.WatchSettingsScope(() => Scheduler.AddOnce(rebuild)));

            foreach (var property in component.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetCustomAttribute<EzBuiltinEffectSourceAttribute>(true) == null)
                    continue;

                if (property.GetValue(component) is IScopedSkinSettings host)
                    scopeSubscriptions.Add(host.WatchSettingsScope(() => Scheduler.AddOnce(rebuild)));
            }
        }

        private void rebuild()
        {
            Content.Clear(disposeChildren: true);

            var controls = component.CreateSettingsControls().ToArray();
            Drawable[] positionControls = [];

            commonSettings = SkinHudCommonSettings.TryCreate(component);

            if (commonSettings != null)
            {
                positionControls = commonSettings.CreateControls();
                Content.AddRange(positionControls);
            }

            Content.AddRange(controls);

            // track any changes to update undo states.
            foreach (var c in controls.Concat(positionControls).OfType<ISettingsItem>())
            {
                // TODO: SettingChanged is called too often for cases like SettingsTextBox and SettingsSlider.
                // We will want to expose a SettingCommitted or similar to make this work better.
                c.SettingChanged += () => changeHandler?.SaveState();
            }
        }

        protected override void Update()
        {
            base.Update();
            commonSettings?.SyncFromComponent();
        }

        protected override void Dispose(bool isDisposing)
        {
            foreach (var subscription in scopeSubscriptions)
                subscription.Dispose();

            scopeSubscriptions.Clear();
            base.Dispose(isDisposing);
        }
    }
}
