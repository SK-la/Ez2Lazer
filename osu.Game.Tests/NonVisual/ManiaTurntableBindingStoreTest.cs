// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Framework.Input;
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
            const string invalid_json = "{ invalid json";

            using (var stream = configStorage.CreateFileSafely(ManiaTurntableBindingStore.FILENAME))
            using (var writer = new StreamWriter(stream))
                writer.Write(invalid_json);

            Assert.That(new EzConfigStore(storage).ManiaTurntableBindings.GetBindingsForVariant(12), Is.Empty);
            using var reader = new StreamReader(configStorage.GetStream(ManiaTurntableBindingStore.FILENAME)!);
            Assert.That(reader.ReadToEnd(), Is.EqualTo(invalid_json));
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

        [Test]
        public void TestDualIdenticalControllersButtonAndAxisRoundTrip()
        {
            using var storage = new TemporaryNativeStorage("mania-controller-dual-device-round-trip");
            var store = new EzConfigStore(storage).ManiaTurntableBindings;

            const string shared_guid = "0300ac32735f00001100000000000000";
            string leftDevice = JoystickDeviceIdentity.BuildDeviceKey(shared_guid, null, @"\\?\HID#VID_5F73&PID_0011#7&2FE9A13&0&0000", 1);
            string rightDevice = JoystickDeviceIdentity.BuildDeviceKey(shared_guid, null, @"\\?\HID#VID_5F73&PID_0011#7&24D1800F&0&0000", 2);

            Assert.That(leftDevice, Is.Not.EqualTo(rightDevice));

            var leftScratch = new ScratchAxisBinding(leftDevice, 0);
            var rightScratch = new ScratchAxisBinding(rightDevice, 0);
            var leftBtn1 = new ControllerButtonBinding(leftDevice, JoystickButton.Button1);
            var rightBtn1 = new ControllerButtonBinding(rightDevice, JoystickButton.Button1);

            Assert.That(store.SetBinding(16, 1, leftScratch), Is.True);
            Assert.That(store.SetButtonBinding(16, 2, leftBtn1), Is.True);
            Assert.That(store.SetButtonBinding(16, 9, rightBtn1), Is.True);
            Assert.That(store.SetBinding(16, 16, rightScratch), Is.True);

            var loaded = new EzConfigStore(storage).ManiaTurntableBindings;

            Assert.That(loaded.GetBinding(16, 1), Is.EqualTo(leftScratch));
            Assert.That(loaded.GetBinding(16, 16), Is.EqualTo(rightScratch));
            Assert.That(loaded.GetButtonBinding(16, 2), Is.EqualTo(leftBtn1));
            Assert.That(loaded.GetButtonBinding(16, 9), Is.EqualTo(rightBtn1));
            Assert.That(loaded.GetAllAxisBindings(), Has.Count.EqualTo(2));
            Assert.That(loaded.GetButtonBindingsForVariant(16), Has.Count.EqualTo(2));
        }

        [Test]
        public void TestSettingButtonReplacesAxisOnSameColumnAndViceVersa()
        {
            using var storage = new TemporaryNativeStorage("mania-controller-slot-replace");
            var store = new EzConfigStore(storage).ManiaTurntableBindings;

            var axis = new ScratchAxisBinding("guid#p:AAAA1111", 0);
            var button = new ControllerButtonBinding("guid#p:AAAA1111", JoystickButton.Button3);

            Assert.That(store.SetBinding(14, 1, axis), Is.True);
            Assert.That(store.SetButtonBinding(14, 1, button), Is.True);

            var loadedAfterButton = new EzConfigStore(storage).ManiaTurntableBindings;
            Assert.That(loadedAfterButton.GetBinding(14, 1), Is.EqualTo(ScratchAxisBinding.Empty));
            Assert.That(loadedAfterButton.GetButtonBinding(14, 1), Is.EqualTo(button));

            Assert.That(store.SetBinding(14, 1, axis), Is.True);

            var loadedAfterAxis = new EzConfigStore(storage).ManiaTurntableBindings;
            Assert.That(loadedAfterAxis.GetButtonBinding(14, 1), Is.EqualTo(ControllerButtonBinding.Empty));
            Assert.That(loadedAfterAxis.GetBinding(14, 1), Is.EqualTo(axis));
        }

        [Test]
        public void TestButton1AndDefaultBindingHashSafety()
        {
            var button1 = new ControllerButtonBinding("guid#p:AAAA1111", JoystickButton.Button1);
            Assert.That(button1.IsEmpty, Is.False);
            Assert.That(ControllerButtonBinding.Parse(button1.ToString()), Is.EqualTo(button1));

            ControllerButtonBinding defaultBinding = default;
            Assert.That(defaultBinding.IsEmpty, Is.True);
            Assert.DoesNotThrow(() => _ = defaultBinding.GetHashCode());

            ScratchAxisBinding defaultAxis = default;
            Assert.DoesNotThrow(() => _ = defaultAxis.GetHashCode());
        }
    }
}
