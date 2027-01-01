// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge
    {
        /// <summary>
        /// Wedge-local difficulty spread: windowed around the current beatmap (max 11 siblings + "+N").
        /// Unlike <see cref="PanelBeatmapSet.SpreadDisplay"/>, does not rely on carousel <c>VisibleBeatmaps</c>.
        /// </summary>
        public partial class SpreadDisplay : OsuAnimatedButton
        {
            public Bindable<BeatmapInfo?> Beatmap { get; } = new Bindable<BeatmapInfo?>();

            protected override Colour4 DimColour => Colour4.White;

            private readonly Bindable<bool> showConvertedBeatmaps = new Bindable<bool>();

            private const double transition_duration = 200;

            [Resolved]
            private ISongSelect? songSelect { get; set; }

            [Resolved]
            private Bindable<RulesetInfo> ruleset { get; set; } = null!;

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            [Resolved]
            private RealmAccess realm { get; set; } = null!;

            [Resolved]
            private RulesetStore rulesets { get; set; } = null!;

            private FillFlowContainer preceding = null!;
            public Circle Current { get; private set; } = null!;
            private FillFlowContainer succeeding = null!;

            private OsuSpriteText countText = null!;
            private SpriteIcon icon = null!;

            private CancellationTokenSource? spreadUpdateCancellationSource;

            public SpreadDisplay()
            {
                AutoSizeAxes = Axes.X;
                RelativeSizeAxes = Axes.Y;
                Content.CornerRadius = CORNER_RADIUS / 2;

                Action = () =>
                {
                    if (Beatmap.Value?.BeatmapSet is { } beatmapSet)
                        songSelect?.ScopeToBeatmapSet(beatmapSet);
                };
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager configManager)
            {
                Add(new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(5),
                    Padding = new MarginPadding { Horizontal = 5 },
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(1),
                            Children = new Drawable[]
                            {
                                preceding = new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(1),
                                },
                                Current = new Circle
                                {
                                    Size = new Vector2(7, 12),
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                },
                                succeeding = new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(1),
                                }
                            }
                        },
                        countText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.Style.Caption2,
                        },
                        icon = new SpriteIcon
                        {
                            Size = new Vector2(12),
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = FontAwesome.Solid.Eye,
                            Alpha = 0,
                        }
                    }
                });

                configManager.BindWith(OsuSetting.ShowConvertedBeatmaps, showConvertedBeatmaps);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                Beatmap.BindValueChanged(_ => updateBeatmap());
                showConvertedBeatmaps.BindValueChanged(_ => updateBeatmap());
                Enabled.BindValueChanged(_ => updateAppearance(), true);
                FinishTransforms(true);
            }

            private void updateBeatmap()
            {
                if (Beatmap.Value?.BeatmapSet is not { } beatmapSetInfo)
                {
                    spreadUpdateCancellationSource?.Cancel();
                    this.FadeOut(transition_duration, Easing.OutQuint);
                    return;
                }

                spreadUpdateCancellationSource?.Cancel();
                spreadUpdateCancellationSource?.Dispose();
                spreadUpdateCancellationSource = new CancellationTokenSource();

                var token = spreadUpdateCancellationSource.Token;
                var beatmap = Beatmap.Value;
                var beatmapSetId = beatmapSetInfo.ID;
                var beatmapId = beatmap.ID;

                realm.RunAsync(r =>
                {
                    token.ThrowIfCancellationRequested();

                    if (r.Find<BeatmapSetInfo>(beatmapSetId) is not { DeletePending: false } beatmapSet)
                        return new List<(Guid BeatmapId, int RulesetId, double Stars)>();

                    return beatmapSet.Beatmaps
                                     .Where(b => b.AllowGameplayWithRuleset(ruleset.Value, showConvertedBeatmaps.Value))
                                     .GroupBy(b => b.Ruleset.OnlineID)
                                     .OrderBy(group => group.Key)
                                     .SelectMany(group => group.OrderBy(b => b.StarRating))
                                     .Select(b => (BeatmapId: b.ID, RulesetId: b.Ruleset.OnlineID, Stars: b.StarRating))
                                     .ToList();
                }, token).ContinueWith(task =>
                {
                    Schedule(() =>
                    {
                        if (token.IsCancellationRequested || Beatmap.Value?.ID != beatmapId)
                            return;

                        applySpreadFromBeatmaps(task.GetResultSafely(), beatmapId);
                    });
                }, token);
            }

            private void applySpreadFromBeatmaps(List<(Guid BeatmapId, int RulesetId, double Stars)> beatmaps, Guid selectedBeatmapId)
            {
                preceding.Clear();
                succeeding.Clear();

                int selectedIndex = beatmaps.FindIndex(beatmap => beatmap.BeatmapId == selectedBeatmapId);

                if (selectedIndex < 0)
                {
                    this.FadeOut(transition_duration, Easing.OutQuint);
                    countText.Alpha = 0;
                    return;
                }

                this.FadeTo(1, transition_duration, Easing.OutQuint);
                Current.Colour = colours.ForStarDifficulty(beatmaps[selectedIndex].Stars);

                const int max_difficulties_total = 12;

                int startIndex = 0;
                int endIndex = beatmaps.Count - 1;

                if (beatmaps.Count > max_difficulties_total)
                {
                    startIndex = Math.Clamp(selectedIndex - max_difficulties_total / 2, 0, beatmaps.Count - max_difficulties_total);
                    endIndex = startIndex + max_difficulties_total - 1;
                }

                int? lastRulesetId = null;

                for (int i = startIndex; i <= endIndex; i++)
                {
                    var beatmap = beatmaps[i];

                    if (lastRulesetId != beatmap.RulesetId)
                    {
                        if (i > selectedIndex)
                        {
                            var rulesetIcon = rulesets.GetRuleset(beatmap.RulesetId)?.CreateInstance().CreateIcon() ?? new SpriteIcon { Icon = FontAwesome.Regular.QuestionCircle };

                            succeeding.Add(rulesetIcon.With(icon =>
                            {
                                icon.Size = new Vector2(14);
                                icon.Anchor = icon.Origin = Anchor.CentreLeft;
                                icon.Margin = new MarginPadding { Left = i > startIndex ? 9 : 0 };
                            }));
                        }

                        lastRulesetId = beatmap.RulesetId;
                    }
                    if (i == selectedIndex)
                        continue;

                    var dotTarget = i < selectedIndex ? preceding : succeeding;

                    var circle = new Circle
                    {
                        Size = new Vector2(5, 10),
                        Alpha = 0.5f,
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Colour = colours.ForStarDifficulty(beatmap.Stars),
                        Margin = new MarginPadding { Left = i == selectedIndex + 1 && beatmap.RulesetId == beatmaps[selectedIndex].RulesetId ? 1 : 0 }
                    };
                    dotTarget.Add(circle);
                }

                Current.Margin = new MarginPadding
                {
                    Left = selectedIndex > startIndex && beatmaps[selectedIndex - 1].RulesetId == beatmaps[selectedIndex].RulesetId ? 1 : 0
                };

                int countNotShown = beatmaps.Count - (endIndex - startIndex + 1);
                countText.Alpha = countNotShown > 0 ? 1 : 0;
                countText.Text = $@"+{countNotShown}";
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (!Enabled.Value)
                    return false;

                base.OnMouseDown(e);
                return true;
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!Enabled.Value)
                    return false;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateAppearance();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateAppearance();
                base.OnHoverLost(e);
            }

            private void updateAppearance()
            {
                bool isInteractable = Enabled.Value && IsHovered;

                HoverColour = isInteractable ? Colour4.White.Opacity(0.1f) : Colour4.Transparent;
                icon.FadeTo(isInteractable ? 1 : 0, transition_duration, Easing.OutQuint);
            }
        }
    }
}
