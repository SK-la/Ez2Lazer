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
            public Bindable<StarDifficulty> StarDifficulty { get; } = new Bindable<StarDifficulty>();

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
                    if (Beatmap.Value != null)
                        songSelect?.ScopeToBeatmapSet(Beatmap.Value.BeatmapSet!);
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
                            Spacing = new Vector2(2),
                            Children = new Drawable[]
                            {
                                preceding = new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(1),
                                    Alpha = 0.5f,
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
                                    Alpha = 0.5f,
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
                StarDifficulty.BindValueChanged(_ => updateBeatmap());
                showConvertedBeatmaps.BindValueChanged(_ => updateBeatmap());
                Enabled.BindValueChanged(_ => updateAppearance(), true);
                FinishTransforms(true);
            }

            private void updateBeatmap()
            {
                if (Beatmap.Value == null)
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
                var beatmapSetId = beatmap.BeatmapSet!.ID;
                var beatmapId = beatmap.ID;
                var selectedRuleset = ruleset.Value;
                bool allowConversion = showConvertedBeatmaps.Value;
                double currentStars = StarDifficulty.Value.Stars;

                realm.RunAsync(r =>
                {
                    token.ThrowIfCancellationRequested();

                    if (r.Find<BeatmapSetInfo>(beatmapSetId) is not { DeletePending: false } beatmapSet)
                        return new List<double>();

                    return beatmapSet.Beatmaps
                                     .Where(b => !b.Hidden && b.ID != beatmapId)
                                     .AsEnumerable()
                                     .Detach()
                                     .Where(b => b.AllowGameplayWithRuleset(selectedRuleset, allowConversion))
                                     .Select(b => b.StarRating)
                                     .OrderBy(s => s)
                                     .ToList();
                }, token).ContinueWith(task =>
                {
                    Schedule(() =>
                    {
                        if (token.IsCancellationRequested || Beatmap.Value?.ID != beatmapId)
                            return;

                        applySpreadFromStars(task.GetResultSafely(), currentStars);
                    });
                }, token);
            }

            private void applySpreadFromStars(List<double> otherStarDifficulties, double currentStars)
            {
                preceding.Clear();
                succeeding.Clear();

                this.FadeTo(otherStarDifficulties.Count > 0 ? 1 : 0, transition_duration, Easing.OutQuint);

                if (otherStarDifficulties.Count == 0)
                    return;

                const int max_difficulties_total = 11;

                int startIndex;
                int endIndex;

                if (otherStarDifficulties.Count <= max_difficulties_total)
                {
                    startIndex = 0;
                    endIndex = otherStarDifficulties.Count - 1;
                }
                else
                {
                    startIndex = otherStarDifficulties.BinarySearch(currentStars);
                    if (startIndex < 0)
                        startIndex = ~startIndex - 1;

                    startIndex = Math.Clamp(startIndex - max_difficulties_total / 2, 0, otherStarDifficulties.Count - 1);
                    endIndex = Math.Clamp(startIndex + max_difficulties_total, 0, otherStarDifficulties.Count - 1);
                }

                for (int i = startIndex; i <= endIndex; i++)
                {
                    double otherStarDifficulty = otherStarDifficulties[i];
                    var target = otherStarDifficulty < currentStars ? preceding : succeeding;

                    var circle = new Circle
                    {
                        Size = new Vector2(5, 10),
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Colour = colours.ForStarDifficulty(otherStarDifficulty)
                    };
                    target.Add(circle);
                    target.SetLayoutPosition(circle, (float)otherStarDifficulty);
                }

                int countNotShown = otherStarDifficulties.Count - (preceding.Count + succeeding.Count);
                countText.Alpha = countNotShown > 0 ? 1 : 0;
                countText.Text = $@"+{countNotShown}";

                if (startIndex > 0)
                {
                    for (int i = 0; i < preceding.Count; ++i)
                    {
                        var dot = preceding[i];
                        dot.Alpha = (1 + 4 * (float)(i + 1) / preceding.Count) / 5;
                    }
                }

                if (endIndex < otherStarDifficulties.Count - 1)
                {
                    for (int i = 0; i < succeeding.Count; ++i)
                    {
                        var dot = succeeding[i];
                        dot.Alpha = (1 + 4 * (float)(succeeding.Count - i) / succeeding.Count) / 5;
                    }
                }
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
                preceding.FadeTo(isInteractable ? 1 : 0.5f, transition_duration, Easing.OutQuint);
                succeeding.FadeTo(isInteractable ? 1 : 0.5f, transition_duration, Easing.OutQuint);
                icon.FadeTo(isInteractable ? 1 : 0, transition_duration, Easing.OutQuint);
            }

            protected override void Dispose(bool isDisposing)
            {
                if (isDisposing)
                {
                    spreadUpdateCancellationSource?.Cancel();
                    spreadUpdateCancellationSource?.Dispose();
                    spreadUpdateCancellationSource = null;
                }

                base.Dispose(isDisposing);
            }
        }
    }
}
