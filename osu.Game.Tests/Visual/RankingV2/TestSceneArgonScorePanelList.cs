// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.IO.Stores;
using osu.Framework.Testing;
using osu.Framework.Text;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Fonts;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneArgonScorePanelList : OsuTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> currentScore = new Bindable<IScoreInfo>();

        [Cached(typeof(IBindableList<IScoreInfo>))]
        private readonly BindableList<IScoreInfo> displayedScores = new BindableList<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Resolved]
        private FontStore fonts { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            // Visual tests skip the full font bootstrap; score digits need the numeric Harmony face.
            EzFontBootstrap.Initialise(game, ezConfig);
            EzFontBootstrap.ApplySettings(game, ezConfig);
        }

        private ArgonScorePanelList panel = null!;
        private ScoreInfo firstScore = null!;
        private ScoreInfo secondScore = null!;
        private ScoreInfo thirdScore = null!;

        [Test]
        public void TestMultipleScoresHighlightAndSwitch()
        {
            AddStep("reset state", resetPlayState);
            AddStep("seed scores", () =>
            {
                firstScore = createScore(ScoreRank.S, 980_000, 0.98, 800, DateTimeOffset.Now);
                secondScore = createScore(ScoreRank.A, 810_000, 0.94, 520, DateTimeOffset.Now.AddHours(-5));
                thirdScore = createScore(ScoreRank.B, 640_000, 0.88, 310, DateTimeOffset.Now.AddDays(-2));

                currentScore.Value = firstScore;
                displayedScores.Add(firstScore);
                displayedScores.Add(secondScore);
                displayedScores.Add(thirdScore);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("three rows shown", () => panel.DisplayedScores.Count == 3 && panel.ChildrenOfType<ArgonScorePanelList.ScoreRow>().Count() == 3);
            AddAssert("current score highlighted", () => panel.GetRowForScore(firstScore)?.Selected == true);
            AddAssert("other rows not highlighted", () => panel.GetRowForScore(secondScore)?.Selected == false && panel.GetRowForScore(thirdScore)?.Selected == false);
            AddStep("click second score", () => panel.GetRowForScore(secondScore)!.ChildrenOfType<OsuClickableContainer>().Single().TriggerClick());
            AddUntilStep("second score selected", () => ReferenceEquals(currentScore.Value, secondScore) && panel.GetRowForScore(secondScore)?.Selected == true);
            AddAssert("first score no longer highlighted", () => panel.GetRowForScore(firstScore)?.Selected == false);
        }

        [Test]
        public void TestSkinEditorPreviewEntries()
        {
            AddStep("reset state", resetPlayState);
            AddStep("enable layout preview", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                currentScore.Value = createScore(ScoreRank.S, 1_000_000, 0.95, 100, DateTimeOffset.Now);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("preview rows shown", () => panel.PreviewEntriesAdded && panel.DisplayedScores.Count > 1);
            AddAssert("empty state hidden", () => !panel.EmptyStateVisible);
        }

        [Test]
        public void TestUnsubmittedScoresAreNotDeduplicated()
        {
            AddStep("reset state", resetPlayState);
            AddStep("seed unsubmitted scores", () =>
            {
                firstScore = createScore(ScoreRank.S, 980_000, 0.98, 800, DateTimeOffset.Now);
                secondScore = createScore(ScoreRank.A, 810_000, 0.94, 520, DateTimeOffset.Now.AddHours(-5));
                firstScore.OnlineID = -1;
                secondScore.OnlineID = 0;

                currentScore.Value = firstScore;
                displayedScores.Add(firstScore);
                displayedScores.Add(secondScore);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("both unsubmitted scores shown", () => panel.DisplayedScores.Count == 2 && panel.ChildrenOfType<ArgonScorePanelList.ScoreRow>().Count() == 2);
            AddAssert("rows stay distinct", () => panel.GetRowForScore(firstScore) != null && panel.GetRowForScore(secondScore) != null);
        }

        [Test]
        public void TestPreviewClickDoesNotOverwriteRealScore()
        {
            ScoreInfo realScore = null!;
            IScoreInfo previewScore = null!;

            AddStep("reset state", resetPlayState);
            AddStep("enable layout preview", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                realScore = createScore(ScoreRank.S, 1_000_000, 0.95, 100, DateTimeOffset.Now);
                currentScore.Value = realScore;
            });
            AddStep("create panel", createPanel);
            AddUntilStep("preview rows shown", () => panel.PreviewEntriesAdded && panel.DisplayedScores.Count > 1);
            AddStep("click preview row", () =>
            {
                previewScore = panel.DisplayedScores.First(score => !ReferenceEquals(score, realScore));
                panel.GetRowForScore(previewScore)!.ChildrenOfType<OsuClickableContainer>().Single().TriggerClick();
            });
            AddAssert("real score kept", () => ReferenceEquals(currentScore.Value, realScore));
        }

        [Test]
        public void TestDisabledBindableDoesNotThrow()
        {
            AddStep("reset state", resetPlayState);
            AddStep("seed scores", () =>
            {
                firstScore = createScore(ScoreRank.S, 980_000, 0.98, 800, DateTimeOffset.Now);
                secondScore = createScore(ScoreRank.A, 810_000, 0.94, 520, DateTimeOffset.Now.AddHours(-5));
                currentScore.Value = firstScore;
                displayedScores.Add(firstScore);
                displayedScores.Add(secondScore);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("two rows shown", () => panel.DisplayedScores.Count == 2);
            AddStep("disable score bindable", () => currentScore.Disabled = true);
            AddStep("click second score", () => panel.GetRowForScore(secondScore)!.ChildrenOfType<OsuClickableContainer>().Single().TriggerClick());
            AddAssert("disabled bindable unchanged", () => ReferenceEquals(currentScore.Value, firstScore));
        }

        [Test]
        public void TestScoreDigitsAndCommasDoNotOverlap()
        {
            AddStep("reset state", resetPlayState);
            AddStep("seed overlapping-risk score", () =>
            {
                firstScore = createScore(ScoreRank.S, 1_444_444, 0.98, 800, DateTimeOffset.Now);
                currentScore.Value = firstScore;
                displayedScores.Add(firstScore);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("score glyphs loaded", () => scoreGlyphs().Length, () => Is.EqualTo("1,444,444".Length));
            AddUntilStep("numeric glyphs present", () =>
            {
                var font = OsuFont.GetFont(Typeface.Numeric, size: ArgonScorePanelList.ScoreDigitsDisplay.FONT_SIZE, weight: FontWeight.SemiBold, fixedWidth: true);
                return "0123456789,".All(c => fonts.Get(font.FontName, c)?.Texture != null);
            });
            AddAssert("score uses numeric font", () =>
            {
                string family = OsuFont.GetFamilyString(Typeface.Numeric);
                return scoreGlyphs().All(s => s.Font.Family == family && s.Font.FixedWidth);
            });
            AddAssert("digits and commas do not overlap", scoreGlyphsDoNotOverlap);
        }

        private void resetPlayState()
        {
            previewState.IsLayoutEditorPreview = false;
            currentScore.Disabled = false;
            displayedScores.Clear();
        }

        private OsuSpriteText[] scoreGlyphs() =>
            panel.ChildrenOfType<ArgonScorePanelList.ScoreDigitsDisplay>()
                 .SelectMany(display => display.ChildrenOfType<OsuSpriteText>())
                 .OrderBy(sprite => sprite.ScreenSpaceDrawQuad.Centre.X)
                 .ToArray();

        private bool scoreGlyphsDoNotOverlap()
        {
            var sprites = scoreGlyphs();
            const float font_size = ArgonScorePanelList.ScoreDigitsDisplay.FONT_SIZE;

            for (int i = 1; i < sprites.Length; i++)
            {
                if (!tryGetInkBounds(sprites[i - 1], font_size, out float _, out float prevRight)
                    || !tryGetInkBounds(sprites[i], font_size, out float nextLeft, out float _))
                    return false;

                if (nextLeft + 0.5f < prevRight)
                    return false;
            }

            return sprites.Length > 0;
        }

        private bool tryGetInkBounds(OsuSpriteText sprite, float fontSize, out float left, out float right)
        {
            left = right = 0;

            string text = sprite.Text.ToString();
            if (text.Length == 0)
                return false;

            var font = OsuFont.GetFont(Typeface.Numeric, size: fontSize, weight: FontWeight.SemiBold, fixedWidth: true);
            if (fonts.Get(font.FontName, text[0]) is not TexturedCharacterGlyph glyph)
                return false;

            float xOffset = glyph.XOffset;

            if (text[0] >= '0' && text[0] <= '9')
            {
                if (fonts.Get(font.FontName, '0') is not TexturedCharacterGlyph reference)
                    return false;

                xOffset = (reference.Width - glyph.Width) / 2;
            }

            left = sprite.X + xOffset * fontSize;
            right = left + glyph.Width * fontSize;
            return true;
        }

        private void createPanel()
        {
            Child = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = panel = new ArgonScorePanelList(),
            };
        }

        private ScoreInfo createScore(ScoreRank rank, long totalScore, double accuracy, int maxCombo, DateTimeOffset date)
        {
            var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
            score.Rank = rank;
            score.TotalScore = totalScore;
            score.Accuracy = accuracy;
            score.MaxCombo = maxCombo;
            score.Date = date;
            return score;
        }
    }
}
