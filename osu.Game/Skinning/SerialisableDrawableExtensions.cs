// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Extensions;

namespace osu.Game.Skinning
{
    public static class SerialisableDrawableExtensions
    {
        public static SerialisedDrawableInfo CreateSerialisedInfo(this Drawable component) => new SerialisedDrawableInfo(component);

        public static void ApplySerialisedInfo(this Drawable component, SerialisedDrawableInfo drawableInfo)
        {
            // todo: can probably make this better via deserialisation directly using a common interface.
            ISerialisableDrawable? serialisableDrawable = component as ISerialisableDrawable;

            if (serialisableDrawable?.CanBeMoved != false)
                component.Position = drawableInfo.Position;

            if (serialisableDrawable?.CanBeRotated != false)
                component.Rotation = drawableInfo.Rotation;

            if (drawableInfo.Width is float width && width != 0 && (component as CompositeDrawable)?.AutoSizeAxes.HasFlag(Axes.X) != true && serialisableDrawable?.CanBeScaled(Axes.X) != false)
                component.Width = width;

            if (drawableInfo.Height is float height && height != 0 && (component as CompositeDrawable)?.AutoSizeAxes.HasFlag(Axes.Y) != true && serialisableDrawable?.CanBeScaled(Axes.Y) != false)
                component.Height = height;

            if (serialisableDrawable?.CanBeScaled(Axes.Both) != false)
                component.Scale = drawableInfo.Scale;

            component.Anchor = drawableInfo.Anchor;
            component.Origin = drawableInfo.Origin;

            if (serialisableDrawable != null)
            {
                serialisableDrawable.UsesFixedAnchor = drawableInfo.UsesFixedAnchor;

                foreach (var entry in component.GetSkinSettingEntries())
                {
                    var bindable = ((IBindable)entry.Property.GetValue(entry.Target)!);

                    if (!drawableInfo.Settings.TryGetValue(entry.StorageName.ToSnakeCase(), out object? settingValue))
                    {
                        // TODO: We probably want to restore default if not included in serialisation information.
                        // This is not simple to do as SetDefault() is only found in the typed Bindable<T> interface right now.
                        continue;
                    }

                    serialisableDrawable.CopyAdjustedSetting(bindable, settingValue);
                }

                if (component is IDynamicSerialisableSettings dynamicSettings)
                    dynamicSettings.ReadDynamicSettings(drawableInfo.Settings);
            }

            if (component is ISerialisableDrawableContainer drawableContainer)
            {
                foreach (var child in drawableContainer.Components.ToArray())
                    drawableContainer.Remove(child, true);

                foreach (var child in drawableInfo.Children)
                {
                    if (child.CreateInstance() is ISerialisableDrawable serialisable)
                        drawableContainer.Add(serialisable);
                }
            }
            else if (component is Container container)
            {
                foreach (var child in container.Children.OfType<ISerialisableDrawable>().OfType<Drawable>().ToArray())
                    container.Remove(child, true);

                foreach (var child in drawableInfo.Children)
                    container.Add(child.CreateInstance());
            }
        }
    }
}
