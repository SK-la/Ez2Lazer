// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Rulesets;
using osu.Game.Screens.Edit.Components;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Overlays.SkinEditor
{
    /// <summary>
    /// Optional filter applied when listing components in <see cref="SkinComponentToolbox"/>.
    /// Official skin editor does not cache this, so it has no effect there.
    /// </summary>
    public interface ISkinComponentToolboxFilter
    {
        bool IsExcluded(Type type);
    }

    public partial class SkinComponentToolbox : EditorSidebarSection
    {
        public Action<Type>? RequestPlacement;

        private readonly SkinnableContainer target;

        private readonly RulesetInfo? ruleset;

        private readonly IReadOnlyList<Type>? additionalTypes;

        private FillFlowContainer fill = null!;

        [Resolved(canBeNull: true)]
        private ISkinComponentToolboxFilter? typeFilter { get; set; }

        /// <summary>
        /// Create a new component toolbox for the specified taget.
        /// </summary>
        /// <param name="target">The target. This is mainly used as a dependency source to find candidate components.</param>
        /// <param name="ruleset">A ruleset to filter components by. If null, only components which are not ruleset-specific will be included.</param>
        public SkinComponentToolbox(SkinnableContainer target, RulesetInfo? ruleset, IReadOnlyList<Type>? additionalTypes = null)
            : base(ruleset == null ? SkinEditorStrings.Components : LocalisableString.Interpolate($"{SkinEditorStrings.Components} ({ruleset.Name})"))
        {
            this.target = target;
            this.ruleset = ruleset;
            this.additionalTypes = additionalTypes;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Child = fill = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(EditorSidebar.PADDING)
            };

            ReloadComponents();
        }

        public void ReloadComponents()
        {
            fill.Clear();

            var skinnableTypes = SerialisedDrawableInfo.GetAllAvailableDrawables(ruleset).ToList();

            if (additionalTypes != null)
            {
                foreach (var type in additionalTypes)
                {
                    if (!skinnableTypes.Contains(type))
                        skinnableTypes.Add(type);
                }

                skinnableTypes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            }

            foreach (var type in skinnableTypes)
                attemptAddComponent(type);
        }

        private void attemptAddComponent(Type type)
        {
            if (typeFilter?.IsExcluded(type) == true)
                return;

            try
            {
                Drawable instance = (Drawable)Activator.CreateInstance(type)!;

                if (instance is IEzSceneHudComponent sceneHud
                    && (target.Lookup is not GlobalSkinnableContainerLookup global || global.Lookup != sceneHud.LayoutTarget))
                    return;

                if (!((ISerialisableDrawable)instance).CanBePlaced(target.Components)) return;

                ToolboxComponentButton? button = null;
                button = new ToolboxComponentButton(instance, target, () => removeFailedButton(button!))
                {
                    RequestPlacement = t => RequestPlacement?.Invoke(t),
                    Expanding = contractOtherButtons,
                };
                fill.Add(button);
            }
            catch (DependencyNotRegisteredException)
            {
                // This loading code relies on try-catching any dependency injection errors to know which components are valid for the current target screen.
                // If a screen can't provide the required dependencies, a skinnable component should not be displayed in the list.
            }
            catch (Exception e)
            {
                Logger.Error(e, $"Skin component {type} could not be loaded in the editor component list due to an error");
            }
        }

        private void removeFailedButton(ToolboxComponentButton button)
        {
            Schedule(() =>
            {
                if (ReferenceEquals(button.Parent, fill))
                    fill.Remove(button, true);
            });
        }

        private void contractOtherButtons(ToolboxComponentButton obj)
        {
            foreach (var b in fill.OfType<ToolboxComponentButton>())
            {
                if (b == obj)
                    continue;

                b.Contract();
            }
        }

        public partial class ToolboxComponentButton : OsuButton
        {
            public Action<Type>? RequestPlacement;
            public Action<ToolboxComponentButton>? Expanding;

            private readonly Drawable component;
            private readonly CompositeDrawable? dependencySource;
            private readonly Action? onPreviewFailed;

            private Container innerContainer = null!;

            private ScheduledDelegate? expandContractAction;

            private const float contracted_size = 60;
            private const float expanded_size = 120;

            public ToolboxComponentButton(Drawable component, CompositeDrawable? dependencySource, Action? onPreviewFailed = null)
            {
                this.component = component;
                this.dependencySource = dependencySource;
                this.onPreviewFailed = onPreviewFailed;

                Enabled.Value = true;

                RelativeSizeAxes = Axes.X;
                Height = contracted_size;
            }

            private const double animation_duration = 500;

            protected override bool OnHover(HoverEvent e)
            {
                expandContractAction?.Cancel();
                expandContractAction = Scheduler.AddDelayed(() =>
                {
                    this.ResizeHeightTo(expanded_size, animation_duration, Easing.OutQuint);
                    Expanding?.Invoke(this);
                }, 100);

                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);

                expandContractAction?.Cancel();
                // If no other component is selected for too long, force a contract.
                // Otherwise we will generally contract when Contract() is called from outside.
                expandContractAction = Scheduler.AddDelayed(Contract, 1000);
            }

            public void Contract()
            {
                // Cheap debouncing to avoid stacking animations.
                // The only place this is nulled is at the end of this method.
                if (expandContractAction == null)
                    return;

                this.ResizeHeightTo(contracted_size, animation_duration, Easing.OutQuint);

                expandContractAction?.Cancel();
                expandContractAction = null;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                BackgroundColour = colourProvider.Background3;

                AddRange(new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding(10) { Bottom = 20 },
                        Masking = true,
                        Child = innerContainer = new DependencyBorrowingContainer(component, dependencySource, onPreviewFailed)
                        {
                            RelativeSizeAxes = Axes.Both,
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                        },
                    },
                    new OsuSpriteText
                    {
                        Text = component.GetType().Name,
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Margin = new MarginPadding(5),
                    },
                });

                // adjust provided component to fit / display in a known state.
                component.Anchor = Anchor.Centre;
                component.Origin = Anchor.Centre;
                component.Position = Vector2.Zero;
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (component.DrawWidth > 0 && component.DrawHeight > 0)
                {
                    float bestScale = Math.Min(
                        innerContainer.DrawWidth / component.DrawWidth,
                        innerContainer.DrawHeight / component.DrawHeight);

                    innerContainer.Scale = new Vector2(bestScale);
                }
            }

            protected override bool OnClick(ClickEvent e)
            {
                RequestPlacement?.Invoke(component.GetType());
                return true;
            }
        }

        private partial class DependencyBorrowingContainer : Container
        {
            protected override bool ShouldBeConsideredForInput(Drawable child) => false;

            public override bool PropagateNonPositionalInputSubTree => false;

            private readonly Drawable preview;

            private readonly CompositeDrawable? donor;
            private readonly Action? onPreviewFailed;

            public DependencyBorrowingContainer(Drawable preview, CompositeDrawable? donor, Action? onPreviewFailed = null)
            {
                this.preview = preview;
                this.donor = donor;
                this.onPreviewFailed = onPreviewFailed;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                if (donor == null)
                    return;

                // 预览在加载时才注入依赖。缺依赖是「这个目标放不了」，不能把编辑器打崩。
                try
                {
                    LoadComponent(preview);
                }
                catch (Exception e) when (SkinEditorPreviewDependencies.IsUnplaceable(e))
                {
                    preview.Dispose();
                    onPreviewFailed?.Invoke();
                    return;
                }

                Child = preview;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var baseDependencies = base.CreateChildDependencies(parent);
                if (donor?.Dependencies == null)
                    return baseDependencies;

                var dependencies = new DependencyContainer(donor.Dependencies);
                // inject `SkinEditor` again *on top* of the borrowed dependencies.
                // this is designed to let components know when they are being displayed in the context of the skin editor
                // via attempting to resolve `SkinEditor`.
                dependencies.CacheAs(baseDependencies.Get<SkinEditor>());
                SkinEditorPreviewDependencies.ApplyFallbacks(dependencies, donor.Dependencies);

                return dependencies;
            }
        }
    }
}
