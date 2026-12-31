// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Screens;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Courses.UI
{
    /// <summary>
    /// Lobby screen for browsing Course/Dan definitions, inspecting Dan rank/badge progress and history,
    /// launching a stage run, opening the builder, or deleting a definition with confirmation.
    /// </summary>
    public partial class CourseSelectScreen : OsuScreen
    {
        private readonly string playerKey;

        [Resolved]
        private EzCourseDanStore courseStore { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private BeatmapManager? beatmapManager { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private FillFlowContainer courseListFlow = null!;
        private FillFlowContainer detailsFlow = null!;
        private OsuSpriteText emptyHint = null!;

        private IReadOnlyList<CourseDefinition> definitions = Array.Empty<CourseDefinition>();
        private CourseDefinition? selectedDefinition;

        public IReadOnlyList<CourseDefinition> CourseDefinitions => definitions;

        public CourseDefinition? SelectedDefinition => selectedDefinition;

        public CourseSelectScreen(string playerKey = "local")
        {
            this.playerKey = string.IsNullOrWhiteSpace(playerKey) ? "local" : playerKey.Trim();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(18, 20, 28, 245),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(24),
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            buildHeader(),
                        },
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Top = 16 },
                                ColumnDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.Relative, 0.44f),
                                    new Dimension(GridSizeMode.Absolute, 16),
                                    new Dimension(),
                                },
                                Content = new[]
                                {
                                    new Drawable[]
                                    {
                                        buildLeftPanel(),
                                        Empty(),
                                        buildRightPanel(),
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            RefreshDefinitions();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            RefreshDefinitions();
        }

        public void RefreshDefinitions()
        {
            Guid? previousId = selectedDefinition?.Id;
            definitions = courseStore.ListDefinitions();

            courseListFlow.Clear();
            emptyHint.Alpha = definitions.Count == 0 ? 1 : 0;

            if (definitions.Count == 0)
            {
                selectedDefinition = null;
                rebuildDetailsPanel();
                return;
            }

            selectedDefinition = previousId.HasValue
                ? definitions.FirstOrDefault(d => d.Id == previousId.Value) ?? definitions[0]
                : definitions[0];

            foreach (var def in definitions)
                courseListFlow.Add(buildCourseListCard(def));

            rebuildDetailsPanel();
        }

        public void SelectDefinition(Guid definitionId)
        {
            var match = definitions.FirstOrDefault(d => d.Id == definitionId);
            if (match == null)
                return;

            selectedDefinition = match;
            rebuildListSelection();
            rebuildDetailsPanel();
        }

        public int CountMissingBeatmaps(CourseDefinition definition)
        {
            if (beatmapManager == null)
                return 0;

            int missing = 0;

            foreach (var track in definition.Tracks)
            {
                if (!isBeatmapAvailable(track))
                    missing++;
            }

            return missing;
        }

        private bool isBeatmapAvailable(CourseTrackEntry track)
        {
            if (beatmapManager == null)
                return true;

            if (string.IsNullOrWhiteSpace(track.BeatmapMd5))
                return false;

            string md5 = track.BeatmapMd5;
            return beatmapManager.QueryBeatmap("MD5Hash == $0 AND BeatmapSet.DeletePending == false", md5) != null;
        }

        private Drawable buildHeader() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Children = new Drawable[]
            {
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 4),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = EzCourseStrings.SELECT_HEADER,
                            Font = OsuFont.UiDefault.With(size: 28, weight: FontWeight.Bold),
                        },
                        new OsuSpriteText
                        {
                            Text = EzCourseStrings.SELECT_SUBTITLE,
                            Font = OsuFont.UiDefault.With(size: 14),
                            Colour = colours.GrayB,
                        },
                    },
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(10, 0),
                    Children = new Drawable[]
                    {
                        new RoundedButton
                        {
                            Width = 140,
                            Height = 38,
                            Text = EzCourseStrings.CREATE_COURSE_BUTTON,
                            TooltipText = EzCourseStrings.CREATE_COURSE_TOOLTIP,
                            BackgroundColour = colours.BlueDark,
                            Action = () => this.Push(new CourseBuilderScreen()),
                        },
                        new RoundedButton
                        {
                            Width = 100,
                            Height = 38,
                            Text = EzCourseStrings.BACK_BUTTON,
                            TooltipText = EzCourseStrings.BACK_BUTTON_TOOLTIP,
                            BackgroundColour = colours.Gray4,
                            Action = this.Exit,
                        },
                    },
                },
            },
        };

        private Drawable buildLeftPanel() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(28, 31, 44, 235),
                },
                new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(12),
                    Child = courseListFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 8),
                    },
                },
                emptyHint = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = EzCourseStrings.EMPTY_COURSES_HINT,
                    Font = OsuFont.UiDefault.With(size: 15),
                    Colour = colours.Gray9,
                    Alpha = 0,
                },
            },
        };

        private Drawable buildRightPanel() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(28, 31, 44, 235),
                },
                new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(16),
                    Child = detailsFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 12),
                    },
                },
            },
        };

        private Drawable buildCourseListCard(CourseDefinition def)
        {
            bool isSelected = selectedDefinition?.Id == def.Id;
            int missing = CountMissingBeatmaps(def);
            PlayerDanProgressRecord? progress = def.Kind == CourseDefinitionKind.Dan
                ? courseStore.GetPlayerProgress(playerKey, def.Id)
                : null;

            var badges = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Children = new Drawable[]
                {
                    createPill(def.Kind.GetLocalisableDescription(),
                        def.Kind == CourseDefinitionKind.Dan ? colours.PurpleDark : colours.BlueDarker),
                    createPill(EzCourseStrings.TrackCount(def.Tracks.Count), colours.Gray4),
                },
            };

            if (missing > 0)
            {
                badges.Add(createPill(EzCourseStrings.MISSING_BEATMAPS_BADGE, colours.RedDark,
                    EzCourseStrings.MISSING_BEATMAPS_TOOLTIP));
            }

            if (progress != null && progress.Unlocked && !string.IsNullOrWhiteSpace(progress.HighestGrade))
            {
                badges.Add(createPill(progress.HighestGrade, colours.GreenDark));
            }

            return new CourseListCardContainer(def.Id, () => SelectDefinition(def.Id))
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Masking = true,
                CornerRadius = 8,
                BorderThickness = isSelected ? 2 : 0,
                BorderColour = colours.BlueLight,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = isSelected ? new Color4(46, 56, 82, 255) : new Color4(36, 40, 56, 235),
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding(12),
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 6),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = def.Name,
                                Font = OsuFont.UiDefault.With(size: 18, weight: FontWeight.SemiBold),
                            },
                            badges,
                            new OsuSpriteText
                            {
                                Text = def.IntermissionPolicy.GetLocalisableDescription(),
                                Font = OsuFont.UiDefault.With(size: 12),
                                Colour = colours.GrayA,
                            },
                        },
                    },
                },
            };
        }

        private void rebuildListSelection()
        {
            courseListFlow.Clear();

            foreach (var def in definitions)
                courseListFlow.Add(buildCourseListCard(def));
        }

        private void rebuildDetailsPanel()
        {
            detailsFlow.Clear();

            if (selectedDefinition == null)
            {
                detailsFlow.Add(new OsuSpriteText
                {
                    Text = EzCourseStrings.EMPTY_COURSES_HINT,
                    Font = OsuFont.UiDefault.With(size: 15),
                    Colour = colours.Gray9,
                });
                return;
            }

            var def = selectedDefinition;
            int missing = CountMissingBeatmaps(def);

            detailsFlow.Add(new OsuSpriteText
            {
                Text = def.Name,
                Font = OsuFont.UiDefault.With(size: 24, weight: FontWeight.Bold),
            });

            if (!string.IsNullOrWhiteSpace(def.Description))
            {
                detailsFlow.Add(new OsuSpriteText
                {
                    Text = def.Description,
                    Font = OsuFont.UiDefault.With(size: 14),
                    Colour = colours.GrayB,
                });
            }

            var env = def.Environment ?? new CourseEnvironmentSnapshot();
            detailsFlow.Add(new OsuSpriteText
            {
                Text = LocalisableString.Interpolate($"{EzCourseStrings.ENVIRONMENT_HEADER}: {env.HitMode} / {env.HealthMode} / {env.Rate:0.00}x / HP {env.InitialHealth:P0}"),
                Font = OsuFont.UiDefault.With(size: 13),
                Colour = colours.GrayC,
            });

            if (def.Kind == CourseDefinitionKind.Dan)
                detailsFlow.Add(buildDanProgressSection(def));

            // Action buttons
            detailsFlow.Add(new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(10, 8),
                Children = new Drawable[]
                {
                    new RoundedButton
                    {
                        Width = 150,
                        Height = 40,
                        Text = EzCourseStrings.START_RUN_BUTTON,
                        TooltipText = missing > 0 ? EzCourseStrings.MISSING_BEATMAPS_TOOLTIP : EzCourseStrings.START_RUN_TOOLTIP,
                        BackgroundColour = colours.GreenDark,
                        Action = () => this.Push(new CourseStageScreen(def, playerKey)),
                    },
                    new RoundedButton
                    {
                        Width = 110,
                        Height = 40,
                        Text = EzCourseStrings.EDIT_COURSE_BUTTON,
                        TooltipText = EzCourseStrings.EDIT_COURSE_TOOLTIP,
                        BackgroundColour = colours.BlueDark,
                        Action = () => this.Push(new CourseBuilderScreen(def)),
                    },
                    new RoundedButton
                    {
                        Width = 110,
                        Height = 40,
                        Text = EzCourseStrings.DELETE_COURSE_BUTTON,
                        TooltipText = EzCourseStrings.DELETE_COURSE_TOOLTIP,
                        BackgroundColour = colours.RedDark,
                        Action = () => requestDelete(def),
                    },
                },
            });

            // Track list
            detailsFlow.Add(new OsuSpriteText
            {
                Text = EzCourseStrings.SELECTED_TRACKS_HEADER,
                Font = OsuFont.UiDefault.With(size: 16, weight: FontWeight.SemiBold),
                Padding = new MarginPadding { Top = 4 },
            });

            for (int i = 0; i < def.Tracks.Count; i++)
            {
                var track = def.Tracks[i];
                bool available = isBeatmapAvailable(track);
                string title = string.IsNullOrWhiteSpace(track.TitleSnapshot) ? track.BeatmapMd5 : track.TitleSnapshot;
                string diff = string.IsNullOrWhiteSpace(track.DifficultyNameSnapshot) ? string.Empty : $" [{track.DifficultyNameSnapshot}]";

                detailsFlow.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 6,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(38, 42, 58, 220),
                        },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Padding = new MarginPadding(8),
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(8, 0),
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Text = $"#{i + 1}",
                                    Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.Bold),
                                    Colour = colours.BlueLight,
                                },
                                new OsuSpriteText
                                {
                                    Text = $"{title}{diff}",
                                    Font = OsuFont.UiDefault.With(size: 14),
                                },
                                available
                                    ? Empty()
                                    : createPill(EzCourseStrings.BEATMAP_MISSING_FALLBACK, colours.RedDark, EzCourseStrings.MISSING_BEATMAPS_TOOLTIP),
                            },
                        },
                    },
                });
            }

            // Recent runs
            detailsFlow.Add(new OsuSpriteText
            {
                Text = EzCourseStrings.RECENT_HISTORY_HEADER,
                Font = OsuFont.UiDefault.With(size: 16, weight: FontWeight.SemiBold),
                Padding = new MarginPadding { Top = 6 },
            });

            var runs = courseStore.ListRuns(definitionId: def.Id, limit: 8);

            if (runs.Count == 0)
            {
                detailsFlow.Add(new OsuSpriteText
                {
                    Text = EzCourseStrings.NO_HISTORY_HINT,
                    Font = OsuFont.UiDefault.With(size: 13),
                    Colour = colours.Gray9,
                });
            }
            else
            {
                foreach (var run in runs)
                {
                    string accText = run.OverallAccuracy.HasValue ? $"{run.OverallAccuracy.Value:P2}" : "-";
                    string gradeText = string.IsNullOrWhiteSpace(run.AchievedGrade) ? string.Empty : $" | {run.AchievedGrade}";
                    detailsFlow.Add(new OsuSpriteText
                    {
                        Text = LocalisableString.Interpolate($"• {run.Status.GetLocalisableDescription()} | {accText} | HP {run.FinalHealth:P0}{gradeText}"),
                        Font = OsuFont.UiDefault.With(size: 13),
                        Colour = run.Status == CourseRunStatus.Cleared ? colours.GreenLight : colours.GrayC,
                    });
                }
            }
        }

        private Drawable buildDanProgressSection(CourseDefinition def)
        {
            var progress = courseStore.GetPlayerProgress(playerKey, def.Id);
            var badges = courseStore.ListBadges(playerKey, definitionId: def.Id);

            string gradeText = progress != null && progress.Unlocked && !string.IsNullOrWhiteSpace(progress.HighestGrade)
                ? progress.HighestGrade
                : "-";

            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Padding = new MarginPadding(10),
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Text = LocalisableString.Interpolate($"{EzCourseStrings.DAN_PROGRESS_LABEL}: {gradeText}"),
                        Font = OsuFont.UiDefault.With(size: 15, weight: FontWeight.SemiBold),
                        Colour = colours.YellowLight,
                    },
                },
            };

            if (badges.Count > 0)
            {
                var badgeRow = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(6, 4),
                };

                foreach (var badge in badges)
                {
                    string label = string.IsNullOrWhiteSpace(badge.DisplayName) ? badge.Grade : badge.DisplayName;
                    badgeRow.Add(createPill(
                        LocalisableString.Interpolate($"{label} ({badge.DisplayState.GetLocalisableDescription()})"),
                        badge.DisplayState == DanBadgeDisplayState.Locked ? colours.Gray4 : colours.PurpleDark));
                }

                flow.Add(badgeRow);
            }
            else
            {
                flow.Add(new OsuSpriteText
                {
                    Text = LocalisableString.Interpolate($"{EzCourseStrings.DAN_BADGE_LABEL}: {DanBadgeDisplayState.Locked.GetLocalisableDescription()}"),
                    Font = OsuFont.UiDefault.With(size: 13),
                    Colour = colours.GrayA,
                });
            }

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Masking = true,
                CornerRadius = 8,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(46, 38, 66, 220),
                    },
                    flow,
                },
            };
        }

        private void requestDelete(CourseDefinition def)
        {
            void performDelete()
            {
                courseStore.DeleteDefinition(def.Id);
                RefreshDefinitions();
            }

            if (dialogOverlay != null)
                dialogOverlay.Push(new CourseDeleteConfirmDialog(def.Name, performDelete));
            else
                performDelete();
        }

        private static Drawable createPill(LocalisableString text, Color4 backgroundColour, LocalisableString tooltip = default) => new TooltipPill(tooltip)
        {
            AutoSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 4,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = backgroundColour,
                },
                new OsuSpriteText
                {
                    Text = text,
                    Font = OsuFont.UiDefault.With(size: 12, weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Horizontal = 6, Vertical = 2 },
                },
            },
        };

        private partial class TooltipPill : Container, osu.Framework.Graphics.Cursor.IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            public TooltipPill(LocalisableString tooltipText)
            {
                TooltipText = tooltipText;
            }
        }

        private partial class CourseListCardContainer : ClickableContainer
        {
            public Guid DefinitionId { get; }

            public CourseListCardContainer(Guid definitionId, Action onClick)
            {
                DefinitionId = definitionId;
                Action = onClick;
            }
        }
    }
}
