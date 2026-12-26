// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Skinning.EzStylePro;
using osu.Game.Skinning;

namespace osu.Game.Tests.NonVisual.Skinning
{
    [TestFixture]
    public class OsuEzStyleProSkinTransformerTest
    {
        [Test]
        public void TestEzProSkinUsesCustomSliderBodyTransformer()
        {
            using var skin = new EzStyleProSkin(new SkinInfo(), null!);
            var transformer = new OsuRuleset().CreateSkinTransformer(skin, null!);

            Assert.That(transformer, Is.TypeOf<OsuEzStyleProSkinTransformer>());
            Assert.That(transformer!.GetDrawableComponent(new OsuSkinComponentLookup(OsuSkinComponents.SliderBody)), Is.TypeOf<EzProSliderBody>());
        }
    }
}
