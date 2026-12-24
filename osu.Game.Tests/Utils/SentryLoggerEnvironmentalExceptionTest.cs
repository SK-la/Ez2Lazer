// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Net;
using NUnit.Framework;
using osu.Game.Utils;

namespace osu.Game.Tests.Utils
{
    [TestFixture]
    public class SentryLoggerEnvironmentalExceptionTest
    {
        [TestCase("BadGateway")]
        [TestCase("InternalServerError")]
        public void TestServerSideWebExceptionIsEnvironmental(string message)
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new WebException(message)), Is.True);
        }

        [TestCase("Forbidden")]
        [TestCase("NotFound")]
        [TestCase("The operation has timed out.")]
        public void TestOtherWebExceptionIsNotEnvironmental(string message)
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new WebException(message)), Is.False);
        }

        [Test]
        public void TestAggregateOfServerSideWebExceptionIsEnvironmental()
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new AggregateException(new WebException("BadGateway"))), Is.True);
        }

        [Test]
        public void TestAggregateWithUnrelatedInnerExceptionIsNotEnvironmental()
        {
            var aggregate = new AggregateException(new WebException("BadGateway"), new InvalidOperationException());

            Assert.That(SentryLogger.IsExpectedEnvironmentalException(aggregate), Is.False);
        }

        [Test]
        public void TestUnrelatedExceptionIsNotEnvironmental()
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new InvalidOperationException("BadGateway")), Is.False);
        }
    }
}
