// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Net;
using System.Reflection;
using NUnit.Framework;
using osu.Game.Utils;
using Realms.Exceptions;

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

        [TestCase(0x8007000E, true)] // E_OUTOFMEMORY
        [TestCase(0x887A0005, false)] // DXGI_ERROR_DEVICE_REMOVED
        [TestCase(0x887A0006, false)] // DXGI_ERROR_DEVICE_HUNG
        public void TestSharpGenExceptionOnlyEnvironmentalWhenOutOfMemory(long hresult, bool expected)
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(createSharpGenException(hresult)), Is.EqualTo(expected));
        }

        [Test]
        public void TestOutOfMemoryHResultOnOtherExceptionIsNotEnvironmental()
        {
            var exception = new InvalidOperationException();
            typeof(Exception).GetProperty(nameof(Exception.HResult))!.SetValue(exception, unchecked((int)0x8007000E));

            Assert.That(exception.HResult, Is.EqualTo(unchecked((int)0x8007000E)));
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(exception), Is.False);
        }

        private static Exception createSharpGenException(long hresult)
        {
            var runtimeAssembly = Assembly.Load("SharpGen.Runtime");
            var resultType = runtimeAssembly.GetType("SharpGen.Runtime.Result")!;
            var exceptionType = runtimeAssembly.GetType("SharpGen.Runtime.SharpGenException")!;

            object result = Activator.CreateInstance(resultType, (int)hresult)!;
            var ctor = exceptionType.GetConstructor(new[] { resultType, typeof(string), typeof(Exception) })!;
            return (Exception)ctor.Invoke(new[] { result, null, null });
        }

        [Test]
        public void TestMigrationBlockTimeoutIsEnvironmental()
        {
            var timeout = new TimeoutException("Attempting to block for migration took too long.");

            Assert.That(SentryLogger.IsExpectedEnvironmentalException(timeout), Is.True);
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new AggregateException(timeout)), Is.True);
        }

        [Test]
        public void TestOtherTimeoutIsNotEnvironmental()
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new TimeoutException("Something else took too long.")), Is.False);
        }

        [TestCase("SetFileInformationByHandle() failed: unknown error (1224)", true)]
        [TestCase("SetFileInformationByHandle() failed: unknown error (5)", false)]
        [TestCase("Unrecoverable error (1224)", false)]
        public void TestRealmExceptionOnlyEnvironmentalWhenFileMappedByAnotherProcess(string message, bool expected)
        {
            var ctor = typeof(RealmException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(string) })!;
            var exception = (Exception)ctor.Invoke(new object[] { message });

            Assert.That(SentryLogger.IsExpectedEnvironmentalException(exception), Is.EqualTo(expected));
        }

        [Test]
        public void TestUnrelatedExceptionIsNotEnvironmental()
        {
            Assert.That(SentryLogger.IsExpectedEnvironmentalException(new InvalidOperationException("BadGateway")), Is.False);
        }
    }
}
