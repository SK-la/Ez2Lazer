// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.IO.Stores;
using osu.Framework.Testing;
using osu.Framework.Text;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Fonts;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2.Argon;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneArgonTotalScorePanel : OsuTestScene
    {
        protected override bool UseFreshStoragePerRun => true;

        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved]
        private FontStore fonts { get; set; } = null!;

        private ArgonTotalScorePanel panel = null!;
        private SkinnableTestScene.OutlineBox? outline;

        private readonly Bindable<ScoringMode> scoringMode = new Bindable<ScoringMode>();
        private long standardisedTotalScore;
        private int maxCombo = 500;
        private bool perfect;
        private bool isPersonalBest;

        private BeatmapInfo beatmap = null!;
        private const int local_personal_best_score_id = 6000;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager configManager, OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            configManager.BindWith(OsuSetting.ScoreDisplayMode, scoringMode);
            Dependencies.Cache(Realm);

            // Visual tests skip the full font bootstrap; Argon total score needs the numeric Harmony face.
            EzFontBootstrap.Initialise(game, ezConfig);
            EzFontBootstrap.ApplySettings(game, ezConfig);
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set up local best", () =>
            {
                Realm.Write(r =>
                {
                    var ruleset = r.Find<RulesetInfo>(OsuRuleset.SHORT_NAME)!;
                    var b = CreateBeatmap(ruleset).BeatmapInfo;
                    r.Add(new ScoreInfo
                    {
                        User = API.LocalUser.Value,
                        BeatmapInfo = b,
                        BeatmapHash = b.Hash,
                        OnlineID = local_personal_best_score_id,
                        Ruleset = ruleset,
                    });
                    beatmap = b.Detach();
                });
            });
            AddStep("set score", () =>
            {
                standardisedTotalScore = RNG.Next(0, 1_200_001);
                refreshScore();
            });

            AddStep("create component", () => Child = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Children =
                [
                    panel = new ArgonTotalScorePanel(),
                    outline = new SkinnableTestScene.OutlineBox(),
                ],
            });
        }

        [Test]
        public void TestAppearance()
        {
            AddToggleStep("toggle outline", t => outline?.Alpha = t ? 1 : 0);
            AddStep("begin animation", () => panel.StartAnimating(Time.Current));
            AddStep("cancel animation", () => panel.FinishAnimating());

            AddSliderStep("change total score", 0L, 1_200_000L, 750_000L, s =>
            {
                standardisedTotalScore = s;
                if (panel.IsNotNull())
                    refreshScore();
            });
            AddSliderStep("change max combo", 0, 10_000, 500, m =>
            {
                maxCombo = m;
                if (panel.IsNotNull())
                    refreshScore();
            });
            AddToggleStep("toggle classic scoring mode", b =>
            {
                scoringMode.Value = b ? ScoringMode.Classic : ScoringMode.Standardised;
                refreshScore();
            });
            AddToggleStep("toggle perfect", b =>
            {
                perfect = b;
                refreshScore();
            });
            AddToggleStep("toggle personal best", b =>
            {
                isPersonalBest = b;
                refreshScore();
            });
        }

        [Test]
        public void TestNumericFontGlyphsAndSpacing()
        {
            AddStep("show comma score", () =>
            {
                standardisedTotalScore = 750_000L;
                refreshScore();
            });
            AddUntilStep("score digits loaded", () => numericScoreSprites().Length, () => Is.GreaterThan(0));
            AddUntilStep("score finished rolling", () => string.Concat(numericScoreSprites().Select(s => s.Text)), () => Is.EqualTo("750,000"));
            AddAssert("numeric glyphs present", () =>
            {
                var font = numericFont();
                var fallback = fonts.Get(@"Missing-Font-For-Fallback-Check", '0');

                foreach (char c in "0123456789,")
                {
                    var glyph = fonts.Get(font.FontName, c);
                    if (glyph?.Texture == null)
                        return false;

                    if (fallback?.Texture != null && glyph.Texture == fallback.Texture)
                        return false;
                }

                return true;
            });
            AddAssert("score uses numeric font", () =>
            {
                string family = OsuFont.GetFamilyString(Typeface.Numeric);
                return numericScoreSprites().All(s => s.Font.Family == family
                                                      && s.Font.Weight == FontWeight.Light.ToString()
                                                      && s.Font.FixedWidth);
            });
            AddAssert("digits and commas do not overlap", () => scoreGlyphsDoNotOverlap());
        }

        [Test]
        public void TestSameLengthSeparatorMoveUpdatesPositions()
        {
            AddStep("show comma score", () =>
            {
                standardisedTotalScore = 750_000L;
                refreshScore();
            });
            AddUntilStep("score digits loaded", () => jumpingText() != null && numericScoreSprites().Length > 0);
            AddUntilStep("score finished rolling", () => string.Concat(numericScoreSprites().Select(s => s.Text)), () => Is.EqualTo("750,000"));

            float[] firstPositions = [];

            AddStep("set 1,234", () => jumpingText()!.Text = "1,234");
            AddUntilStep("1,234 laid out", () => scoreTextIsLaidOut("1,234"));
            AddAssert("1,234 digits and commas do not overlap", () => scoreGlyphsDoNotOverlap());
            AddStep("record 1,234 positions", () => firstPositions = numericScoreSprites().Select(s => s.X).ToArray());

            AddStep("set 12,34", () => jumpingText()!.Text = "12,34");
            AddUntilStep("12,34 laid out", () => scoreTextIsLaidOut("12,34"));
            AddAssert("separator move updates X positions", () =>
            {
                var sprites = numericScoreSprites();
                if (sprites.Length != firstPositions.Length || sprites.Length != 5)
                    return false;

                // Index 2 changes from a digit cell to a comma, so its X must follow the new advances.
                return sprites[2].X > firstPositions[2] + 0.5f
                       && sprites[1].Text.ToString() == "2"
                       && sprites[2].Text.ToString() == ",";
            });
            AddAssert("12,34 digits and commas do not overlap", () => scoreGlyphsDoNotOverlap());
        }

        private ArgonTotalScorePanel.TotalScoreCounter.JumpingSpriteText? jumpingText() =>
            panel.ChildrenOfType<ArgonTotalScorePanel.TotalScoreCounter.JumpingSpriteText>().SingleOrDefault();

        private bool scoreTextIsLaidOut(string expected)
        {
            var sprites = numericScoreSprites();
            if (string.Concat(sprites.Select(s => s.Text)) != expected)
                return false;

            for (int i = 1; i < sprites.Length; i++)
            {
                if (sprites[i].X <= sprites[i - 1].X)
                    return false;
            }

            return sprites.Length == expected.Length;
        }

        private bool scoreGlyphsDoNotOverlap()
        {
            var sprites = numericScoreSprites();
            const float font_size = 120;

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

        private static FontUsage numericFont() => OsuFont.GetFont(Typeface.Numeric, size: 120, weight: FontWeight.Light, fixedWidth: true);

        private OsuSpriteText[] numericScoreSprites() =>
            panel.ChildrenOfType<OsuSpriteText>()
                 .Where(s => s.Font.Family == OsuFont.GetFamilyString(Typeface.Numeric))
                 .OrderBy(s => s.ScreenSpaceDrawQuad.Centre.X)
                 .ToArray();

        private bool tryGetInkBounds(OsuSpriteText sprite, float fontSize, out float left, out float right)
        {
            left = right = 0;

            string text = sprite.Text.ToString();
            if (text.Length == 0)
                return false;

            var font = numericFont();
            if (fonts.Get(font.FontName, text[0]) is not TexturedCharacterGlyph glyph)
                return false;

            float xOffset = glyph.XOffset;

            // Digits are drawn centred in the fixed-width cell; commas keep their natural offset.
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

        private void refreshScore()
        {
            int greats = (int)(maxCombo * (perfect ? 1 : 0.93f));

            score.Value = new ScoreInfo
            {
                User = API.LocalUser.Value,
                TotalScore = standardisedTotalScore,
                Ruleset = new OsuRuleset().RulesetInfo,
                MaxCombo = (int)(maxCombo * (perfect ? 1 : 0.7)),
                Statistics =
                {
                    [HitResult.Great] = greats,
                    [HitResult.Miss] = maxCombo - greats,
                },
                MaximumStatistics =
                {
                    [HitResult.Great] = maxCombo,
                },
                BeatmapInfo = beatmap,
                BeatmapHash = beatmap.Hash,
                OnlineID = isPersonalBest ? local_personal_best_score_id : -1,
            };
        }
    }
}
