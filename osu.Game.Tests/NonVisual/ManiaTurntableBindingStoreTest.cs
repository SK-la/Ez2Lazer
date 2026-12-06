// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class ManiaTurntableBindingStoreTest
    {
        [Test]
        public void TestPerVariantAndColumnRoundTrip()
        {
            using var storage = new TemporaryNativeStorage("mania-turntable-bindings-round-trip");
            var store = new EzConfigStore(storage).ManiaTurntableBindings;
            var axis = new ScratchAxisBinding("device-guid", 2);

            Assert.That(store.SetBinding(14, 13, axis), Is.True);

            var loaded = new EzConfigStore(storage).ManiaTurntableBindings;

            Assert.That(loaded.GetBinding(14, 13), Is.EqualTo(axis));
            Assert.That(loaded.GetBinding(16, 13), Is.EqualTo(ScratchAxisBinding.Empty));
            Assert.That(loaded.GetBinding(14, 12), Is.EqualTo(ScratchAxisBinding.Empty));
            Assert.That(storage.GetStorageForDirectory(EzModifyPath.CONFIG_ROOT_PATH).Exists(ManiaTurntableBindingStore.FILENAME), Is.True);
        }

        [Test]
        public void TestMissingFileDoesNotCreateBindingFile()
        {
            using var storage = new TemporaryNativeStorage("mania-turntable-bindings-missing");

            var loaded = new EzConfigStore(storage).ManiaTurntableBindings;

            Assert.That(loaded.GetBindingsForVariant(12), Is.Empty);
            Assert.That(storage.GetStorageForDirectory(EzModifyPath.CONFIG_ROOT_PATH).Exists(ManiaTurntableBindingStore.FILENAME), Is.False);
        }

        [Test]
        public void TestInvalidJsonIsNotOverwrittenOnLoad()
        {
            using var storage = new TemporaryNativeStorage("mania-turntable-bindings-invalid");
            var configStorage = storage.GetStorageForDirectory(EzModifyPath.CONFIG_ROOT_PATH);
            const string invalidJson = "{ invalid json";

            using (var stream = configStorage.CreateFileSafely(ManiaTurntableBindingStore.FILENAME))
            using (var writer = new StreamWriter(stream))
                writer.Write(invalidJson);

            Assert.That(new EzConfigStore(storage).ManiaTurntableBindings.GetBindingsForVariant(12), Is.Empty);
            using var reader = new StreamReader(configStorage.GetStream(ManiaTurntableBindingStore.FILENAME)!);
            Assert.That(reader.ReadToEnd(), Is.EqualTo(invalidJson));
        }

        [Test]
        public void TestClearRemovesStoredBinding()
        {
            using var storage = new TemporaryNativeStorage("mania-turntable-bindings-clear");
            var store = new EzConfigStore(storage).ManiaTurntableBindings;
            store.SetBinding(16, 8, new ScratchAxisBinding("device-guid", 1));

            Assert.That(store.ClearBinding(16, 8), Is.True);
            Assert.That(new EzConfigStore(storage).ManiaTurntableBindings.GetBinding(16, 8), Is.EqualTo(ScratchAxisBinding.Empty));
        }

        [Test]
        public void TestClearVariantPreservesOtherKeyCounts()
        {
            using var storage = new TemporaryNativeStorage("mania-turntable-bindings-clear-variant");
            var store = new EzConfigStore(storage).ManiaTurntableBindings;
            store.SetBinding(12, 1, new ScratchAxisBinding("device-guid", 0));
            store.SetBinding(12, 12, new ScratchAxisBinding("device-guid", 1));
            store.SetBinding(16, 1, new ScratchAxisBinding("device-guid", 2));

            Assert.That(store.ClearVariant(12), Is.True);
            var loaded = new EzConfigStore(storage).ManiaTurntableBindings;

            Assert.That(loaded.GetBindingsForVariant(12), Is.Empty);
            Assert.That(loaded.GetBinding(16, 1), Is.EqualTo(new ScratchAxisBinding("device-guid", 2)));
        }
    }
}
