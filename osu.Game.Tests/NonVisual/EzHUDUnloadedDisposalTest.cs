// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.HUD.Results;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzHUDUnloadedDisposalTest
    {
        private static readonly Type[] component_types =
        {
            typeof(EzResultsOffsetGraph),
            typeof(EzResultsV2OffsetGraph),
            typeof(EzResultsHealthGraph),
            typeof(EzHUDCamera),
            typeof(EzHUDCamera.CameraDeviceSelectorControl),
        };

        [TestCaseSource(nameof(component_types))]
        public void TestDisposeBeforeLoading(Type type)
        {
            var component = (Drawable)Activator.CreateInstance(type)!;

            Assert.That(component.IsLoaded, Is.False);
            Assert.DoesNotThrow(component.Dispose);
            Assert.That(typeof(Drawable).GetProperty("IsDisposed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(component), Is.True);
            Assert.DoesNotThrow(component.Dispose);
        }
    }
}
