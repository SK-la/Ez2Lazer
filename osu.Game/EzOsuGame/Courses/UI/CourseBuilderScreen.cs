// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Screens;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Courses.UI
{
    /// <summary>
    /// Screen for creating or editing a Course/Dan definition with arbitrary track count,
    /// deterministic track ordering, intermission policy, and frozen environment presets.
    /// </summary>
    public partial class CourseBuilderScreen : OsuScreen
    {
        private readonly CourseDefinition? existingDefinition;
        private readonly List<CourseTrackEntry> tracks = new List<CourseTrackEntry>();
        private List<BeatmapInfo> availableBeatmaps = new List<BeatmapInfo>();

        [Resolved]
        private EzCourseDanStore courseStore { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private BeatmapManager? beatmapManager { get; set; }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private OsuTextBox nameBox = null!;
        private OsuTextBox descriptionBox = null!;
        private OsuEnumDropdown<CourseDefinitionKind> kindDropdown = null!;
        private OsuEnumDropdown<CourseIntermissionPolicy> intermissionDropdown = null!;
        private OsuTextBox countdownBox = null!;
        private OsuEnumDropdown<EzEnumJudgeMode> hitModeDropdown = null!;
        private OsuEnumDropdown<EzEnumHealthMode> healthModeDropdown = null!;
        private OsuTextBox rateBox = null!;
        private OsuTextBox searchBox = null!;

        private FillFlowContainer libraryFlow = null!;
        private FillFlowContainer trackListFlow = null!;
        private OsuSpriteText emptyTracksHint = null!;
        private OsuSpriteText validationText = null!;

        public event Action<CourseDefinition>? CourseSaved;

        public IReadOnlyList<CourseTrackEntry> Tracks => tracks;

        public LocalisableString LastValidationError { get; private set; }

        public CourseBuilderScreen(CourseDefinition? existingDefinition = null)
        {
            this.existingDefinition = existingDefinition;

            if (existingDefinition != null)
            {
                foreach (var t in existingDefinition.Tracks.OrderBy(x => x.Order))
                    tracks.Add(t);
            }
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var env = existingDefinition?.Environment ?? new CourseEnvironmentSnapshot
            {
                HitMode = nameof(EzEnumJudgeMode.Lazer),
                HealthMode = nameof(EzEnumHealthMode.Lazer),
                InitialHealth = 1.0,
                Rate = 1.0,
                RuleVersion = 1,
            };

            Enum.TryParse<EzEnumJudgeMode>(env.HitMode, ignoreCase: true, out var initialHitMode);
            Enum.TryParse<EzEnumHealthMode>(env.HealthMode, ignoreCase: true, out var initialHealthMode);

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
                        new Drawable[] { buildHeader() },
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
                                        buildLibraryPanel(),
                                        Empty(),
                                        buildEditorPanel(env, initialHitMode, initialHealthMode),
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
            loadLocalBeatmaps();
            rebuildLibraryList();
            rebuildTrackList();
        }

        public void SetName(string name)
        {
            nameBox.Text = name ?? string.Empty;
        }

        public void SetDescription(string description)
        {
            descriptionBox.Text = description ?? string.Empty;
        }

        public void SetKind(CourseDefinitionKind kind)
        {
            kindDropdown.Current.Value = kind;
        }

        public void SetIntermissionPolicy(CourseIntermissionPolicy policy, int countdownSeconds = 5)
        {
            intermissionDropdown.Current.Value = policy;
            countdownBox.Text = countdownSeconds.ToString(CultureInfo.InvariantCulture);
        }

        public void AddTrack(CourseTrackEntry track)
        {
            ArgumentNullException.ThrowIfNull(track);
            tracks.Add(withOrder(track, tracks.Count));
            rebuildTrackList();
        }

        public bool MoveTrackUp(int index)
        {
            if (index <= 0 || index >= tracks.Count)
                return false;

            (tracks[index - 1], tracks[index]) = (tracks[index], tracks[index - 1]);
            normalizeTrackOrder();
            rebuildTrackList();
            return true;
        }

        public bool MoveTrackDown(int index)
        {
            if (index < 0 || index >= tracks.Count - 1)
                return false;

            (tracks[index], tracks[index + 1]) = (tracks[index + 1], tracks[index]);
            normalizeTrackOrder();
            rebuildTrackList();
            return true;
        }

        public bool RemoveTrackAt(int index)
        {
            if (index < 0 || index >= tracks.Count)
                return false;

            tracks.RemoveAt(index);
            normalizeTrackOrder();
            rebuildTrackList();
            return true;
        }

        public CourseDefinition? TrySave(bool exitOnSuccess = true)
        {
            string name = nameBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                setValidationError(EzCourseStrings.VALIDATION_NAME_REQUIRED);
                return null;
            }

            if (tracks.Count == 0)
            {
                setValidationError(EzCourseStrings.VALIDATION_TRACKS_REQUIRED);
                return null;
            }

            var policy = intermissionDropdown.Current.Value;
            int countdownSeconds = 0;

            if (policy == CourseIntermissionPolicy.AutoContinueCountdown)
            {
                if (!int.TryParse(countdownBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out countdownSeconds) || countdownSeconds <= 0)
                {
                    setValidationError(EzCourseStrings.VALIDATION_COUNTDOWN_INVALID);
                    return null;
                }
            }

            if (!double.TryParse(rateBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rate) || rate <= 0)
                rate = 1.0;

            setValidationError(default);
            normalizeTrackOrder();

            Guid defId = existingDefinition?.Id ?? Guid.NewGuid();
            var kind = kindDropdown.Current.Value;
            int ruleVersion = existingDefinition?.RuleVersion ?? 1;

            var snapshot = new CourseEnvironmentSnapshot
            {
                HitMode = hitModeDropdown.Current.Value.ToString(),
                HealthMode = healthModeDropdown.Current.Value.ToString(),
                InitialHealth = existingDefinition?.Environment?.InitialHealth ?? 1.0,
                TimingOffsetMs = existingDefinition?.Environment?.TimingOffsetMs ?? 0.0,
                Rate = Math.Round(rate, 2),
                AllowedModAcronyms = existingDefinition?.Environment?.AllowedModAcronyms ?? Array.Empty<string>(),
                RuleVersion = ruleVersion,
                ExtraJson = existingDefinition?.Environment?.ExtraJson ?? string.Empty,
            };

            string contentVersion = CourseContentHash.Compute(tracks);
            string requirementsJson = existingDefinition?.RequirementsJson ?? string.Empty;

            if (kind == CourseDefinitionKind.Dan)
            {
                var parsedRule = DanRuleDefinition.TryFromJson(requirementsJson);
                var syncedRule = parsedRule == null
                    ? createDefaultDanRule(defId, ruleVersion, contentVersion)
                    : new DanRuleDefinition
                    {
                        DanId = parsedRule.DanId != Guid.Empty ? parsedRule.DanId : defId,
                        RuleVersion = parsedRule.RuleVersion > 0 ? parsedRule.RuleVersion : ruleVersion,
                        ExpectedContentVersion = contentVersion,
                        RequireFrozenEnvironmentMatch = parsedRule.RequireFrozenEnvironmentMatch,
                        RestrictToAllowedMods = parsedRule.RestrictToAllowedMods,
                        AllowedModAcronyms = parsedRule.AllowedModAcronyms,
                        TrackRequirements = parsedRule.TrackRequirements,
                        OverallRequirement = parsedRule.OverallRequirement,
                        GradeTiers = parsedRule.GradeTiers,
                    };
                requirementsJson = syncedRule.ToJson();
            }

            var definition = new CourseDefinition
            {
                Id = defId,
                Kind = kind,
                Name = name,
                Description = descriptionBox.Text.Trim(),
                Tracks = tracks.ToArray(),
                Environment = snapshot,
                IntermissionPolicy = policy,
                IntermissionCountdownSeconds = countdownSeconds,
                RuleVersion = ruleVersion,
                ContentVersion = contentVersion,
                CoverBeatmapMd5 = tracks[0].BeatmapMd5,
                RequirementsJson = requirementsJson,
            };

            var saved = courseStore.SaveDefinition(definition);
            CourseSaved?.Invoke(saved);

            if (exitOnSuccess && this.IsCurrentScreen())
                this.Exit();

            return saved;
        }

        private static DanRuleDefinition createDefaultDanRule(Guid danId, int ruleVersion, string contentVersion) => new DanRuleDefinition
        {
            DanId = danId,
            RuleVersion = ruleVersion,
            ExpectedContentVersion = contentVersion,
            RequireFrozenEnvironmentMatch = true,
            RestrictToAllowedMods = false,
            OverallRequirement = new DanOverallRequirement
            {
                MinOverallAccuracy = 0.90,
                RequireAllTracksPassed = true,
                RequirePositiveHealthThroughout = true,
            },
            GradeTiers = new[]
            {
                new DanGradeTier
                {
                    GradeCode = "Clear",
                    GradeRank = 1,
                    MinOverallAccuracy = 0.90,
                    MinFinalHealth = 0.01,
                    BadgeIdSuffix = "clear",
                    BadgeDisplayName = "Dan Clear",
                },
                new DanGradeTier
                {
                    GradeCode = "Clear+",
                    GradeRank = 2,
                    MinOverallAccuracy = 0.95,
                    MinFinalHealth = 0.25,
                    BadgeIdSuffix = "clear_plus",
                    BadgeDisplayName = "Dan Clear+",
                },
                new DanGradeTier
                {
                    GradeCode = "EX",
                    GradeRank = 3,
                    MinOverallAccuracy = 0.98,
                    MinFinalHealth = 0.50,
                    BadgeIdSuffix = "ex",
                    BadgeDisplayName = "Dan EX",
                },
            },
        };

        private Drawable buildHeader() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Text = existingDefinition == null ? EzCourseStrings.BUILDER_HEADER_NEW : EzCourseStrings.BUILDER_HEADER_EDIT,
                    Font = OsuFont.UiDefault.With(size: 28, weight: FontWeight.Bold),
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
                            Width = 130,
                            Height = 38,
                            Text = EzCourseStrings.SAVE_COURSE_BUTTON,
                            TooltipText = EzCourseStrings.SAVE_COURSE_TOOLTIP,
                            BackgroundColour = colours.GreenDark,
                            Action = () => TrySave(exitOnSuccess: true),
                        },
                        new RoundedButton
                        {
                            Width = 100,
                            Height = 38,
                            Text = EzCourseStrings.CANCEL_BUTTON,
                            TooltipText = EzCourseStrings.CANCEL_TOOLTIP,
                            BackgroundColour = colours.Gray4,
                            Action = this.Exit,
                        },
                    },
                },
            },
        };

        private Drawable buildLibraryPanel()
        {
            searchBox = new OsuTextBox
            {
                RelativeSizeAxes = Axes.X,
                Height = 36,
                PlaceholderText = EzCourseStrings.BEATMAP_SEARCH_PLACEHOLDER,
            };
            searchBox.Current.BindValueChanged(_ => rebuildLibraryList());

            return new Container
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
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding(12),
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new Drawable[] { searchBox },
                            new Drawable[]
                            {
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Top = 10 },
                                    Child = libraryFlow = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 6),
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private Drawable buildEditorPanel(CourseEnvironmentSnapshot env, EzEnumJudgeMode initialHitMode, EzEnumHealthMode initialHealthMode)
        {
            nameBox = new OsuTextBox
            {
                RelativeSizeAxes = Axes.X,
                Height = 36,
                PlaceholderText = EzCourseStrings.COURSE_NAME_PLACEHOLDER,
                Text = existingDefinition?.Name ?? string.Empty,
            };

            descriptionBox = new OsuTextBox
            {
                RelativeSizeAxes = Axes.X,
                Height = 36,
                PlaceholderText = EzCourseStrings.COURSE_DESC_PLACEHOLDER,
                Text = existingDefinition?.Description ?? string.Empty,
            };

            kindDropdown = new OsuEnumDropdown<CourseDefinitionKind>
            {
                RelativeSizeAxes = Axes.X,
                Current = { Value = existingDefinition?.Kind ?? CourseDefinitionKind.Course },
            };

            intermissionDropdown = new OsuEnumDropdown<CourseIntermissionPolicy>
            {
                RelativeSizeAxes = Axes.X,
                Current = { Value = existingDefinition?.IntermissionPolicy ?? CourseIntermissionPolicy.ManualContinue },
            };

            countdownBox = new OsuTextBox
            {
                RelativeSizeAxes = Axes.X,
                Height = 34,
                Text = (existingDefinition?.IntermissionCountdownSeconds > 0 ? existingDefinition.IntermissionCountdownSeconds : 5).ToString(CultureInfo.InvariantCulture),
            };

            hitModeDropdown = new OsuEnumDropdown<EzEnumJudgeMode>
            {
                RelativeSizeAxes = Axes.X,
                Current = { Value = initialHitMode },
            };

            healthModeDropdown = new OsuEnumDropdown<EzEnumHealthMode>
            {
                RelativeSizeAxes = Axes.X,
                Current = { Value = initialHealthMode },
            };

            rateBox = new OsuTextBox
            {
                RelativeSizeAxes = Axes.X,
                Height = 34,
                Text = (env.Rate > 0 ? env.Rate : 1.0).ToString("0.00", CultureInfo.InvariantCulture),
            };

            validationText = new OsuSpriteText
            {
                Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.SemiBold),
                Colour = colours.RedLight,
                Alpha = 0,
            };

            return new Container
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
                        Child = new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 10),
                            Children = new Drawable[]
                            {
                                validationText,
                                buildLabeledField(EzCourseStrings.COURSE_NAME_LABEL, nameBox),
                                buildLabeledField(EzCourseStrings.COURSE_DESC_LABEL, descriptionBox),
                                buildLabeledField(EzCourseStrings.COURSE_KIND_LABEL, kindDropdown),
                                buildLabeledField(EzCourseStrings.INTERMISSION_POLICY_LABEL, intermissionDropdown),
                                buildLabeledField(EzCourseStrings.INTERMISSION_COUNTDOWN_LABEL, countdownBox),
                                new OsuSpriteText
                                {
                                    Text = EzCourseStrings.ENVIRONMENT_HEADER,
                                    Font = OsuFont.UiDefault.With(size: 16, weight: FontWeight.SemiBold),
                                    Padding = new MarginPadding { Top = 6 },
                                },
                                buildLabeledField(EzCourseStrings.ENV_HIT_MODE_LABEL, hitModeDropdown),
                                buildLabeledField(EzCourseStrings.ENV_HEALTH_MODE_LABEL, healthModeDropdown),
                                buildLabeledField(EzCourseStrings.ENV_RATE_LABEL, rateBox),
                                new OsuSpriteText
                                {
                                    Text = EzCourseStrings.SELECTED_TRACKS_HEADER,
                                    Font = OsuFont.UiDefault.With(size: 16, weight: FontWeight.SemiBold),
                                    Padding = new MarginPadding { Top = 6 },
                                },
                                emptyTracksHint = new OsuSpriteText
                                {
                                    Text = EzCourseStrings.EMPTY_TRACKS_HINT,
                                    Font = OsuFont.UiDefault.With(size: 13),
                                    Colour = colours.Gray9,
                                },
                                trackListFlow = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 6),
                                },
                            },
                        },
                    },
                },
            };
        }

        private static Drawable buildLabeledField(LocalisableString label, Drawable field) => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 4),
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Text = label,
                    Font = OsuFont.UiDefault.With(size: 13, weight: FontWeight.SemiBold),
                },
                field,
            },
        };

        private void loadLocalBeatmaps()
        {
            availableBeatmaps.Clear();

            if (beatmapManager == null)
                return;

            var sets = beatmapManager.GetAllUsableBeatmapSets();

            availableBeatmaps = sets
                .SelectMany(s => s.Beatmaps)
                .Where(b => !string.IsNullOrWhiteSpace(b.MD5Hash))
                .OrderByDescending(b => string.Equals(b.Ruleset.ShortName, "mania", StringComparison.OrdinalIgnoreCase))
                .ThenBy(b => b.Metadata.Title, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.DifficultyName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void rebuildLibraryList()
        {
            libraryFlow.Clear();

            string query = searchBox?.Text.Trim() ?? string.Empty;

            var filtered = availableBeatmaps.Where(b =>
                string.IsNullOrWhiteSpace(query)
                || b.Metadata.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || b.Metadata.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)
                || b.DifficultyName.Contains(query, StringComparison.OrdinalIgnoreCase));

            foreach (var b in filtered.Take(60))
            {
                var beatmap = b;
                libraryFlow.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 46,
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
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            AutoSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Left = 10 },
                            Direction = FillDirection.Vertical,
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Text = $"{beatmap.Metadata.Title} [{beatmap.DifficultyName}]",
                                    Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.SemiBold),
                                },
                                new OsuSpriteText
                                {
                                    Text = $"{beatmap.Metadata.Artist} | {beatmap.Ruleset.ShortName}",
                                    Font = OsuFont.UiDefault.With(size: 11),
                                    Colour = colours.GrayA,
                                },
                            },
                        },
                        new RoundedButton
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            Margin = new MarginPadding { Right = 8 },
                            Width = 68,
                            Height = 30,
                            Text = EzCourseStrings.ADD_TRACK_BUTTON,
                            TooltipText = EzCourseStrings.ADD_TRACK_TOOLTIP,
                            BackgroundColour = colours.BlueDark,
                            Action = () => AddTrack(createTrackEntryFromBeatmap(beatmap, tracks.Count)),
                        },
                    },
                });
            }
        }

        private void rebuildTrackList()
        {
            trackListFlow.Clear();
            emptyTracksHint.Alpha = tracks.Count == 0 ? 1 : 0;

            for (int i = 0; i < tracks.Count; i++)
            {
                int index = i;
                var track = tracks[i];
                string title = string.IsNullOrWhiteSpace(track.TitleSnapshot) ? track.BeatmapMd5 : track.TitleSnapshot;
                string diff = string.IsNullOrWhiteSpace(track.DifficultyNameSnapshot) ? string.Empty : $" [{track.DifficultyNameSnapshot}]";

                trackListFlow.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 44,
                    Masking = true,
                    CornerRadius = 6,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(38, 42, 58, 220),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Margin = new MarginPadding { Left = 10 },
                            Text = $"#{index + 1}  {title}{diff}",
                            Font = OsuFont.UiDefault.With(size: 14),
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            Margin = new MarginPadding { Right = 8 },
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(6, 0),
                            Children = new Drawable[]
                            {
                                new RoundedButton
                                {
                                    Width = 54,
                                    Height = 28,
                                    Text = EzCourseStrings.MOVE_UP_BUTTON,
                                    TooltipText = EzCourseStrings.MOVE_UP_TOOLTIP,
                                    BackgroundColour = colours.Gray4,
                                    Enabled = { Value = index > 0 },
                                    Action = () => MoveTrackUp(index),
                                },
                                new RoundedButton
                                {
                                    Width = 54,
                                    Height = 28,
                                    Text = EzCourseStrings.MOVE_DOWN_BUTTON,
                                    TooltipText = EzCourseStrings.MOVE_DOWN_TOOLTIP,
                                    BackgroundColour = colours.Gray4,
                                    Enabled = { Value = index < tracks.Count - 1 },
                                    Action = () => MoveTrackDown(index),
                                },
                                new RoundedButton
                                {
                                    Width = 64,
                                    Height = 28,
                                    Text = EzCourseStrings.REMOVE_TRACK_BUTTON,
                                    TooltipText = EzCourseStrings.REMOVE_TRACK_TOOLTIP,
                                    BackgroundColour = colours.RedDark,
                                    Action = () => RemoveTrackAt(index),
                                },
                            },
                        },
                    },
                });
            }
        }

        private void normalizeTrackOrder()
        {
            for (int i = 0; i < tracks.Count; i++)
                tracks[i] = withOrder(tracks[i], i);
        }

        private static CourseTrackEntry withOrder(CourseTrackEntry track, int order) => new CourseTrackEntry
        {
            Order = order,
            BeatmapMd5 = track.BeatmapMd5,
            BeatmapId = track.BeatmapId,
            RulesetShortName = track.RulesetShortName,
            TitleSnapshot = track.TitleSnapshot,
            ArtistSnapshot = track.ArtistSnapshot,
            DifficultyNameSnapshot = track.DifficultyNameSnapshot,
            MapperSnapshot = track.MapperSnapshot,
            KeyCount = track.KeyCount,
            MinAccuracy = track.MinAccuracy,
            ExtraRequirementsJson = track.ExtraRequirementsJson,
        };

        private static CourseTrackEntry createTrackEntryFromBeatmap(BeatmapInfo beatmap, int order) => new CourseTrackEntry
        {
            Order = order,
            BeatmapMd5 = beatmap.MD5Hash,
            BeatmapId = beatmap.ID,
            RulesetShortName = beatmap.Ruleset.ShortName,
            TitleSnapshot = beatmap.Metadata.Title,
            ArtistSnapshot = beatmap.Metadata.Artist,
            DifficultyNameSnapshot = beatmap.DifficultyName,
            MapperSnapshot = beatmap.Metadata.Author.Username,
            KeyCount = (int)Math.Round(beatmap.Difficulty.CircleSize),
        };

        private void setValidationError(LocalisableString error)
        {
            LastValidationError = error;
            validationText.Text = error;
            validationText.Alpha = error == default ? 0 : 1;
        }
    }
}
