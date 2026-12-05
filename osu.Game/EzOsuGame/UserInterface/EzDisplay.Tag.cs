// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Input;

namespace osu.Game.EzOsuGame.UserInterface
{
    /// <summary>
    /// 难度卡底部标签行。技能芯片由调用方写入；视频 / 故事版 / 用户标签来自谱面元数据。
    /// </summary>
    public partial class EzDisplayTag : CompositeDrawable
    {
        private const int max_visible_tags = 10;
        private const float tag_corner_radius = EzUIStyleV1.CORNER_RADIUS_CHIP;

        private readonly FillFlowContainer tagFlow;

        private string? displayedBeatmapHash;
        private EzSkillTag[] displayedSkillTags = [];
        private bool altHighlightActive;
        private BeatmapInfo? beatmap;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        public void SetBeatmapMetadata(BeatmapInfo? value)
        {
            if (beatmap != null && beatmap.Equals(value))
                return;

            beatmap = value;
            displayedBeatmapHash = value?.Hash;
            displayedSkillTags = [];
            rebuildTagFlow([]);
        }

        public void SetSkillTags(EzSkillTag[] tags) => replaceDisplayedTags(beatmap?.Hash, tags);

        public EzDisplayTag()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            tagFlow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3, 0),
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            };

            InternalChild = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Children = new Drawable[]
                {
                    new EzVerticalPixelSnapContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Child = tagFlow,
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            EzDisplayTagAltHighlight.ActiveChanged += onAltHighlightChanged;
            onAltHighlightChanged(EzDisplayTagAltHighlight.Active);
        }

        private void onAltHighlightChanged(bool active)
        {
            if (altHighlightActive == active)
                return;

            altHighlightActive = active;

            foreach (var tag in tagFlow.Children)
            {
                if (tag is SimpleTag simpleTag)
                    simpleTag.SetAltHighlight(altHighlightActive);
                else if (tag is IconTag iconTag)
                    iconTag.SetAltHighlight(altHighlightActive);
                else if (tag is SkillChipTag skillTag)
                    skillTag.SetAltHighlight(altHighlightActive);
            }
        }

        private void replaceDisplayedTags(string? hash, EzSkillTag[] tags)
        {
            bool beatmapChanged = !string.Equals(displayedBeatmapHash, hash, StringComparison.Ordinal);
            bool tagsChanged = !displayedSkillTags.SequenceEqual(tags);

            if (!beatmapChanged && !tagsChanged)
                return;

            displayedBeatmapHash = hash;

            if (tagsChanged)
                displayedSkillTags = tags;

            rebuildTagFlow(displayedSkillTags);
        }

        private void rebuildTagFlow(IReadOnlyList<EzSkillTag> skillTags)
        {
            tagFlow.Clear();

            if (beatmap == null)
                return;

            int remaining = max_visible_tags;

            var prominentTags = EzSkillTagUtil.SelectProminent(skillTags, EzSkillTagUtil.MAX_PROMINENT_TAGS);

            for (int index = 0; index < prominentTags.Count; index++)
            {
                if (remaining <= 0)
                    break;

                var tag = prominentTags[index];
                var skillTag = new SkillChipTag(tag.Chip, index == 0)
                {
                    Action = () => songSelect?.AddToSearch($@"skill:{tag.Id}"),
                };
                tagFlow.Add(skillTag);
                skillTag.SetAltHighlight(altHighlightActive);
                remaining--;
            }

            if (beatmap.HasVideo == true && remaining > 0)
            {
                var icon = new IconTag(FontAwesome.Solid.Film, BeatmapsetsStrings.ShowInfoVideo)
                {
                    Action = () => songSelect?.AddToSearch(@"video:true"),
                };
                tagFlow.Add(icon);
                icon.SetAltHighlight(altHighlightActive);
                remaining--;
            }

            if (beatmap.HasStoryboard == true && remaining > 0)
            {
                var icon = new IconTag(FontAwesome.Solid.Image, BeatmapsetsStrings.ShowInfoStoryboard)
                {
                    Action = () => songSelect?.AddToSearch(@"storyboard:true"),
                };
                tagFlow.Add(icon);
                icon.SetAltHighlight(altHighlightActive);
                remaining--;
            }

            foreach (string tag in beatmap.Metadata.UserTags.Take(remaining))
            {
                var simpleTag = new SimpleTag(tag)
                {
                    Action = () => songSelect?.AddToSearch($@"tag=""{tag}""!"),
                };
                tagFlow.Add(simpleTag);
                simpleTag.SetAltHighlight(altHighlightActive);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (isDisposing)
            {
                EzDisplayTagAltHighlight.ActiveChanged -= onAltHighlightChanged;
                beatmap = null;
            }
        }

        private partial class SkillChipTag : OsuClickableContainer
        {
            private readonly EzSkillChip chip;
            private readonly bool dominant;

            private Box background = null!;
            private OsuSpriteText label = null!;
            private bool altHighlightActive;
            private Colour4 accent;
            private Colour4 idleBackground;

            public SkillChipTag(EzSkillChip chip, bool dominant)
            {
                this.chip = chip;
                this.dominant = dominant;
                AutoSizeAxes = Axes.Both;
            }

            public void SetAltHighlight(bool active)
            {
                if (altHighlightActive == active)
                    return;

                altHighlightActive = active;
                refreshColours();
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!e.CurrentState.Keyboard.Keys.IsPressed(Key.LAlt))
                    return false;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e) => altHighlightActive && base.OnHover(e);

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!altHighlightActive)
                    refreshColours();

                base.OnHoverLost(e);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                refreshColours();
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                accent = Colour4.FromHex(chip.AccentHex);
                idleBackground = accent.Opacity(dominant ? 0.38f : 0.25f);

                CornerRadius = tag_corner_radius;
                Masking = true;

                Child = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = idleBackground,
                        },
                        label = new OsuSpriteText
                        {
                            Text = chip.Name,
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                            Colour = colourProvider.Content2,
                            Margin = new MarginPadding { Horizontal = 4, Vertical = 1 },
                        }
                    }
                };
            }

            private void refreshColours()
            {
                if (!IsLoaded)
                    return;

                background.FadeColour(altHighlightActive ? accent.Opacity(0.55f) : idleBackground, 200, Easing.OutQuint);
            }
        }

        private partial class IconTag : CompositeDrawable, IHasTooltip
        {
            public Action? Action { get; set; }

            private readonly IconUsage icon;
            public LocalisableString TooltipText { get; }

            private OverlayColourProvider colourProvider = null!;
            private Box background = null!;
            private SpriteIcon spriteIcon = null!;
            private bool altHighlightActive;

            public IconTag(IconUsage icon, LocalisableString tooltipText)
            {
                this.icon = icon;
                TooltipText = tooltipText;

                AutoSizeAxes = Axes.Both;
                CornerRadius = tag_corner_radius;
                Masking = true;
            }

            public void SetAltHighlight(bool active)
            {
                if (altHighlightActive == active)
                    return;

                altHighlightActive = active;
                refreshColours();
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!e.CurrentState.Keyboard.Keys.IsPressed(Key.LAlt))
                    return false;

                Action?.Invoke();
                return true;
            }

            protected override bool OnHover(HoverEvent e) => altHighlightActive && base.OnHover(e);

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!altHighlightActive)
                    refreshColours();

                base.OnHoverLost(e);
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                this.colourProvider = colourProvider;

                InternalChild = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background3,
                        },
                        spriteIcon = new SpriteIcon
                        {
                            Icon = icon,
                            Size = new Vector2(10),
                            Colour = colourProvider.Content2,
                            Margin = new MarginPadding { Horizontal = 2, Vertical = 1 },
                        }
                    }
                };
            }

            private void refreshColours()
            {
                if (!IsLoaded)
                    return;

                background.FadeColour(altHighlightActive ? colourProvider.Highlight1 : colourProvider.Background3, 200, Easing.OutQuint);
                spriteIcon.FadeColour(altHighlightActive ? colourProvider.Content1 : colourProvider.Content2, 200, Easing.OutQuint);
            }
        }

        private partial class SimpleTag : OsuClickableContainer
        {
            private readonly string tagText;

            private OverlayColourProvider colourProvider = null!;
            private Box background = null!;
            private OsuSpriteText label = null!;
            private bool altHighlightActive;

            public SimpleTag(string text)
            {
                tagText = text;
                AutoSizeAxes = Axes.Both;
            }

            public void SetAltHighlight(bool active)
            {
                if (altHighlightActive == active)
                    return;

                altHighlightActive = active;
                refreshColours();
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!e.CurrentState.Keyboard.Keys.IsPressed(Key.LAlt))
                    return false;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e) => altHighlightActive && base.OnHover(e);

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!altHighlightActive)
                    refreshColours();

                base.OnHoverLost(e);
            }

            private void refreshColours()
            {
                if (!IsLoaded)
                    return;

                background.FadeColour(altHighlightActive ? colourProvider.Highlight1 : colourProvider.Background3, 200, Easing.OutQuint);
                label.FadeColour(altHighlightActive ? colourProvider.Content1 : colourProvider.Content2, 200, Easing.OutQuint);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                refreshColours();
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                this.colourProvider = colourProvider;

                CornerRadius = tag_corner_radius;
                Masking = true;

                Child = new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background3,
                        },
                        label = new OsuSpriteText
                        {
                            Text = tagText,
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                            Colour = colourProvider.Content2,
                            Margin = new MarginPadding { Horizontal = 4, Vertical = 1 },
                        }
                    }
                };
            }
        }
    }
}
