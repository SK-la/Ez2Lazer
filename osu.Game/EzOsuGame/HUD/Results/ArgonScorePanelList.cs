// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Localisation;
using osu.Framework.Text;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Models;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using Realms;
using SkinEditorOverlay = osu.Game.Overlays.SkinEditor.SkinEditor;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Compact Argon play-history list for the Ez V2 results HUD.
    /// </summary>
    public partial class ArgonScorePanelList : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public const float WIDTH = 360;
        public const float HEIGHT = 312;
        public const float ROW_HEIGHT = 54;

        private const float header_height = 36;
        private const float row_spacing = 5;

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents)
            => otherComponents.All(c => c is not ArgonScorePanelList);

        private readonly List<IScoreInfo> displayedScores = new List<IScoreInfo>();

        private Container content = null!;
        private FillFlowContainer rowFlow = null!;
        private OsuSpriteText emptyState = null!;
        private OverlayColourProvider colourProvider = null!;

        [Resolved(CanBeNull = true)]
        private IBindable<IScoreInfo>? score { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindableList<IScoreInfo>? v1Scores { get; set; }

        [Resolved(CanBeNull = true)]
        private RealmAccess? realm { get; set; }

        [Resolved(CanBeNull = true)]
        private IAPIProvider? api { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsV2PreviewState? previewState { get; set; }

        [Resolved(CanBeNull = true)]
        private SkinEditorOverlay? skinEditor { get; set; }

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? configManager { get; set; }

        private readonly Bindable<ScoringMode> scoringMode = new Bindable<ScoringMode>();

        private readonly HashSet<IScoreInfo> previewScores = new HashSet<IScoreInfo>();

        private bool previewEntriesAdded;

        public IReadOnlyList<IScoreInfo> DisplayedScores => displayedScores;

        public bool EmptyStateVisible => emptyState.Alpha > 0;

        public bool PreviewEntriesAdded => previewEntriesAdded;

        public IScoreInfo? SelectedScore => score?.Value;

        public ArgonScorePanelList()
        {
            Width = WIDTH;
            Height = HEIGHT;
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider overlayColourProvider)
        {
            colourProvider = overlayColourProvider;

            InternalChild = content = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Shear = OsuGame.SHEAR,
                CornerRadius = ShearedButton.CORNER_RADIUS,
                Masking = true,
                EdgeEffect = ArgonBeatmapInfoPanel.CreateShadowEdgeEffect(),
                Children =
                [
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background5.Opacity(0.98f),
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Shear = -OsuGame.SHEAR,
                        Padding = new MarginPadding
                        {
                            Top = 8,
                            Bottom = 8,
                            Left = 10 + HEIGHT * OsuGame.SHEAR.X,
                            Right = 10,
                        },
                        RowDimensions =
                        [
                            new Dimension(GridSizeMode.Absolute, header_height),
                            new Dimension(),
                        ],
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = "PLAY HISTORY",
                                    Font = OsuFont.Default.With(size: 14, weight: FontWeight.Bold),
                                    Colour = colourProvider.Content1,
                                    Spacing = new Vector2(1.2f, 0),
                                },
                            },
                            new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Children =
                                    [
                                        new OsuScrollContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            ScrollbarVisible = false,
                                            Child = rowFlow = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Vertical,
                                                Spacing = new Vector2(0, row_spacing),
                                            },
                                        },
                                        emptyState = new OsuSpriteText
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            Text = LeaderboardStrings.NoRecordsYet,
                                            Font = OsuFont.Style.Body.With(size: 16),
                                            Colour = colourProvider.Content2,
                                            Alpha = 0,
                                        },
                                    ],
                                },
                            },
                        },
                    },
                ],
            };

            configManager?.BindWith(OsuSetting.ScoreDisplayMode, scoringMode);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            score?.BindValueChanged(refreshOnScoreChanged, true);
            scoringMode.BindValueChanged(_ => refreshScores());

            if (v1Scores != null)
                v1Scores.BindCollectionChanged(scoresChanged, true);
            else if (score == null)
                refreshScores();
        }

        protected override void Update()
        {
            base.Update();

            Padding = new MarginPadding { Right = DrawHeight * OsuGame.SHEAR.X };
        }

        public ScoreRow? GetRowForScore(IScoreInfo target)
            => rowFlow.OfType<ScoreRow>().FirstOrDefault(row => scoresMatch(row.Score, target));

        public void SelectScore(IScoreInfo next)
        {
            if (score == null)
                return;

            if (SelectedScore != null && scoresMatch(SelectedScore, next))
                return;

            // Synthetic preview rows must not replace the real results score.
            if (previewScores.Contains(next))
                return;

            if (score is not Bindable<IScoreInfo> writable || writable.Disabled)
                return;

            writable.Value = next;
        }

        private void scoresChanged(object? sender, NotifyCollectionChangedEventArgs e) => refreshScores();

        private void refreshScores()
        {
            var collected = new List<IScoreInfo>();
            previewEntriesAdded = false;
            previewScores.Clear();

            if (v1Scores != null)
            {
                foreach (var listed in v1Scores)
                    addScore(collected, listed);
            }

            addScore(collected, score?.Value);
            addLocalScores(collected);

            if (shouldShowPreviewEntries(collected))
            {
                foreach (var preview in createPreviewScores(score?.Value))
                {
                    int before = collected.Count;
                    addScore(collected, preview);

                    if (collected.Count > before)
                        previewScores.Add(preview);
                }

                previewEntriesAdded = previewScores.Count > 0;
            }

            displayedScores.Clear();
            displayedScores.AddRange(collected.OrderByDescending(s => s.Date).ThenByDescending(s => s.TotalScore));

            rebuildRows();
        }

        private void addLocalScores(List<IScoreInfo> collected)
        {
            var current = score?.Value;
            string? hash = current?.Beatmap?.Hash;
            string? ruleset = current?.Ruleset.ShortName;

            if (realm == null || string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(ruleset))
                return;

            int? userId = api?.LocalUser.Value.OnlineID;

            var localScores = realm.Run(r =>
                r.GetAllLocalScoresForUser(userId)
                 .Filter($@"{nameof(ScoreInfo.BeatmapHash)} == $0 && {nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $1", hash, ruleset)
                 .AsEnumerable()
                 .Select(s => s.DeepClone())
                 .ToArray());

            foreach (var local in localScores)
                addScore(collected, local);
        }

        private bool shouldShowPreviewEntries(List<IScoreInfo> collected)
        {
            bool previewActive = previewState?.IsLayoutEditorPreview == true || skinEditor != null;
            return previewActive && collected.Count <= 1;
        }

        private IEnumerable<ScoreInfo> createPreviewScores(IScoreInfo? current)
        {
            RulesetInfo ruleset = current?.Ruleset as RulesetInfo
                                  ?? new RulesetInfo
                                  {
                                      Name = @"osu!",
                                      ShortName = @"osu",
                                      OnlineID = 0,
                                      InstantiationInfo = @"osu.Game.Rulesets.Osu.OsuRuleset, osu.Game.Rulesets.Osu",
                                      Available = true,
                                  };

            BeatmapInfo beatmap = current?.Beatmap as BeatmapInfo
                                  ?? new BeatmapInfo(ruleset, metadata: new BeatmapMetadata(new RealmUser { Username = @"preview" })
                                  {
                                      Title = @"Preview",
                                      Artist = @"Preview",
                                  })
                                  {
                                      DifficultyName = @"Preview",
                                      StarRating = 2,
                                  };

            RealmUser user = current?.User as RealmUser ?? new RealmUser
            {
                OnlineID = current?.User.OnlineID ?? 1,
                Username = current?.User.Username ?? @"preview",
            };

            DateTimeOffset now = DateTimeOffset.Now;

            yield return createPreviewScore(beatmap, ruleset, user, ScoreRank.S, 984_320, 0.9821, 742, now.AddHours(-3));
            yield return createPreviewScore(beatmap, ruleset, user, ScoreRank.A, 812_450, 0.9412, 518, now.AddDays(-1));
            yield return createPreviewScore(beatmap, ruleset, user, ScoreRank.B, 640_110, 0.8874, 366, now.AddDays(-4));
        }

        private static ScoreInfo createPreviewScore(BeatmapInfo beatmap, RulesetInfo ruleset, RealmUser user, ScoreRank rank, long totalScore, double accuracy, int maxCombo, DateTimeOffset date)
            => new ScoreInfo(beatmap, ruleset, user)
            {
                Rank = rank,
                TotalScore = totalScore,
                Accuracy = accuracy,
                MaxCombo = maxCombo,
                Date = date,
            };

        private static void addScore(List<IScoreInfo> collected, IScoreInfo? candidate)
        {
            if (candidate == null)
                return;

            if (collected.Any(existing => scoresMatch(existing, candidate)))
                return;

            collected.Add(candidate);
        }

        private void rebuildRows()
        {
            rowFlow.Clear();

            bool hasScores = displayedScores.Count > 0;
            emptyState.Alpha = hasScores ? 0 : 1;

            if (!hasScores)
                return;

            foreach (var item in displayedScores)
            {
                rowFlow.Add(new ScoreRow(item, scoringMode.Value, SelectScore)
                {
                    RelativeSizeAxes = Axes.X,
                    Height = ROW_HEIGHT,
                    Selected = SelectedScore != null && scoresMatch(SelectedScore, item),
                });
            }
        }

        internal static bool ScoresMatch(IScoreInfo first, IScoreInfo second)
        {
            if (ReferenceEquals(first, second))
                return true;

            if (first is ScoreInfo firstScore && second is ScoreInfo secondScore && firstScore.Equals(secondScore))
                return true;

            return first.OnlineID > 0 && second.OnlineID > 0 && first.MatchesOnlineID(second);
        }

        private static bool scoresMatch(IScoreInfo first, IScoreInfo second) => ScoresMatch(first, second);

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                if (score != null)
                    score.ValueChanged -= refreshOnScoreChanged;

                if (v1Scores != null)
                    v1Scores.CollectionChanged -= scoresChanged;
            }

            base.Dispose(isDisposing);
        }

        private void refreshOnScoreChanged(ValueChangedEvent<IScoreInfo> _) => refreshScores();

        public partial class ScoreRow : CompositeDrawable
        {
            public IScoreInfo Score { get; }

            private readonly ScoringMode scoringMode;
            private readonly Action<IScoreInfo> selectScore;

            private Container border = null!;
            private Box backgroundBox = null!;
            private Box hoverLayer = null!;
            private OverlayColourProvider colourProvider = null!;
            private bool selected;

            public bool Selected
            {
                get => selected;
                set
                {
                    selected = value;

                    if (IsLoaded)
                        updateState();
                }
            }

            public ScoreRow(IScoreInfo score, ScoringMode scoringMode, Action<IScoreInfo> selectScore)
            {
                Score = score;
                this.scoringMode = scoringMode;
                this.selectScore = selectScore;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider overlayColourProvider)
            {
                colourProvider = overlayColourProvider;

                var clickable = new ClickableRow(() => selectScore(Score))
                {
                    RelativeSizeAxes = Axes.Both,
                };

                clickable.Add(border = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Shear = OsuGame.SHEAR,
                    Masking = true,
                    CornerRadius = ShearedButton.CORNER_RADIUS,
                    EdgeEffect = ArgonBeatmapInfoPanel.CreateShadowEdgeEffect(),
                    Children =
                    [
                        backgroundBox = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        createContent(),
                        hoverLayer = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Colour4.White,
                            Alpha = 0,
                            Blending = BlendingParameters.Additive,
                        },
                    ],
                });

                InternalChild = clickable;
            }

            private Drawable createContent()
            {
                DrawableRank rank = new DrawableRank(Score.Rank)
                {
                    Size = new Vector2(36, 18),
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                };

                var ruleset = Score.Ruleset.CreateInstance();
                Mod[] mods = Score.Mods.ToMods(ruleset);

                return new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Shear = -OsuGame.SHEAR,
                    Padding = new MarginPadding
                    {
                        Horizontal = 8,
                        Vertical = 6,
                    },
                    ColumnDimensions =
                    [
                        new Dimension(GridSizeMode.Absolute, 42),
                        new Dimension(),
                        new Dimension(GridSizeMode.AutoSize),
                    ],
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            rank,
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 1),
                                Children =
                                [
                                    new ScoreDigitsDisplay
                                    {
                                        Text = Score.GetDisplayScore(scoringMode).ToLocalisableString(@"N0"),
                                        Colour = ArgonTotalScorePanel.TEXT_GRADIENT,
                                    },
                                    new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(8, 0),
                                        Children =
                                        [
                                            new OsuSpriteText
                                            {
                                                Text = Score.Accuracy.FormatAccuracy(),
                                                Font = OsuFont.Default.With(size: 12, weight: FontWeight.Bold),
                                                Colour = colourProvider.Content2,
                                            },
                                            new OsuSpriteText
                                            {
                                                Text = LocalisableString.Interpolate($"{Score.MaxCombo}x"),
                                                Font = OsuFont.Default.With(size: 12, weight: FontWeight.Bold),
                                                Colour = colourProvider.Content2,
                                            },
                                            new DrawableDate(Score.Date, 12, false)
                                            {
                                                Colour = colourProvider.Content2,
                                            },
                                        ],
                                    },
                                ],
                            },
                            mods.Length == 0
                                ? Empty()
                                : new ModDisplay
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Scale = new Vector2(0.55f),
                                    ExpansionMode = ExpansionMode.AlwaysContracted,
                                    Current = { Value = mods },
                                },
                        },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateState();
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverLayer.FadeTo(0.12f, 200, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hoverLayer.FadeOut(200, Easing.OutQuint);
                base.OnHoverLost(e);
            }

            private void updateState()
            {
                if (selected)
                {
                    backgroundBox.Colour = Colour4.White.Opacity(0.08f);
                    border.BorderThickness = 2;
                    border.BorderColour = ArgonTotalScorePanel.TEXT_GRADIENT;
                }
                else
                {
                    backgroundBox.Colour = colourProvider.Background4;
                    border.BorderThickness = 0;
                }
            }

            private partial class ClickableRow : OsuClickableContainer
            {
                public ClickableRow(Action action)
                {
                    Action = action;
                }
            }
        }

        /// <summary>
        /// Per-character score digits that keep HarmonyOS Sans SC commas from overlapping neighbouring glyphs.
        /// </summary>
        public partial class ScoreDigitsDisplay : CompositeDrawable, IHasText
        {
            public const float FONT_SIZE = 18;

            private readonly Container<ScoreSpriteText> flow;

            private LocalisableString text;
            private ILocalisedBindableString? bindableText;
            private string currentValue = string.Empty;
            private bool glyphsReady;

            [Resolved]
            private LocalisationManager localisationManager { get; set; } = null!;

            [Resolved]
            private FontStore fonts { get; set; } = null!;

            public LocalisableString Text
            {
                get => text;
                set
                {
                    text = value;
                    Scheduler.AddOnce(updateText);
                }
            }

            public ScoreDigitsDisplay()
            {
                AutoSizeAxes = Axes.Both;

                InternalChild = flow = new Container<ScoreSpriteText>
                {
                    AutoSizeAxes = Axes.X,
                    Height = FONT_SIZE + 4,
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateText();
            }

            protected override void Update()
            {
                base.Update();

                if (glyphsReady || flow.Count == 0)
                    return;

                FontUsage font = scoreFont;

                if (lookupGlyph(font, '0') == null)
                    return;

                layoutCharacters(currentValue, font);
            }

            private void updateText()
            {
                bindableText?.UnbindAll();
                bindableText = localisationManager.GetLocalisedBindableString(text);
                bindableText.BindValueChanged(t =>
                {
                    FontUsage font = scoreFont;
                    currentValue = t.NewValue;
                    glyphsReady = false;

                    if (t.NewValue.Length == flow.Count)
                    {
                        for (int i = 0; i < t.NewValue.Length; i++)
                            flow[i].Text = t.NewValue[i].ToString();
                    }
                    else
                    {
                        flow.Clear();

                        foreach (char s in t.NewValue)
                        {
                            flow.Add(new ScoreSpriteText
                            {
                                Text = s.ToString(),
                                Font = font,
                            });
                        }
                    }

                    layoutCharacters(t.NewValue, font);
                }, true);
            }

            private static FontUsage scoreFont => OsuFont.GetFont(Typeface.Numeric, size: FONT_SIZE, weight: FontWeight.SemiBold, fixedWidth: true);

            private void layoutCharacters(string value, FontUsage font)
            {
                float xPos = 0;

                for (int i = 0; i < value.Length; i++)
                {
                    flow[i].X = xPos;
                    xPos += getAdvance(value[i], font);
                }

                flow.Invalidate(Invalidation.RequiredParentSizeToFit);
            }

            private float getAdvance(char character, FontUsage font)
            {
                const float fallback_digit_advance = 10.2f;
                const float fallback_comma_advance = 4.5f;

                if (character >= '0' && character <= '9')
                    return getDigitAdvance(font, fallback_digit_advance);

                ITexturedCharacterGlyph? glyph = lookupGlyph(font, character);
                return (glyph?.XAdvance ?? fallback_comma_advance / font.Size) * font.Size;
            }

            private float getDigitAdvance(FontUsage font, float fallbackAdvance)
            {
                float maxWidth = 0;

                for (char digit = '0'; digit <= '9'; digit++)
                {
                    ITexturedCharacterGlyph? glyph = lookupGlyph(font, digit);
                    if (glyph != null)
                        maxWidth = Math.Max(maxWidth, glyph.Width);
                }

                if (maxWidth > 0)
                    glyphsReady = true;

                return (maxWidth > 0 ? maxWidth : fallbackAdvance / font.Size) * font.Size;
            }

            private ITexturedCharacterGlyph? lookupGlyph(FontUsage font, char character)
            {
                if (fonts == null)
                    return null;

                return fonts.Get(font.FontName, character) ?? fonts.Get(font.FontNameNoFamily, character);
            }

            private partial class ScoreSpriteText : OsuSpriteText
            {
                public const char FIXED_WIDTH_REFERENCE = '0';

                protected override char FixedWidthReferenceCharacter => FIXED_WIDTH_REFERENCE;
            }
        }
    }
}
