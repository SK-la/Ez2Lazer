// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Input;
using osu.Game.EzOsuGame.Input;
using osu.Game.Rulesets.Mania.EzMania.Input;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class ScratchAxisProcessorTest
    {
        [Test]
        public void RestAtNonZeroPositionIsIdle()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.04
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            // 停靠在 60%，不是按下
            processor.Update(0.6f, 0);
            Assert.That(processor.IsPressed.Value, Is.False);

            for (int t = 1; t <= 200; t++)
            {
                processor.Update(0.6f, t);
                Assert.That(processor.IsPressed.Value, Is.False, $"t={t}");
            }
        }

        [Test]
        public void TwoSameDirectionDeltasRequiredToPress()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            processor.Update(0f, 0);
            Assert.That(processor.IsPressed.Value, Is.False);

            processor.Update(0.1f, 16);
            Assert.That(processor.IsPressed.Value, Is.False);

            processor.Update(0.2f, 32);
            Assert.That(processor.IsPressed.Value, Is.True);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.Clockwise));
        }

        [Test]
        public void SingleSpikeDoesNotPress()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            processor.Update(0f, 0);
            processor.Update(0.1f, 16);
            Assert.That(processor.IsPressed.Value, Is.False);

            processor.Update(0.1f, 80);
            Assert.That(processor.IsPressed.Value, Is.False);
        }

        [Test]
        public void ContinuousSameDirectionStaysPressed()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.04
                },
                StopThresholdMs =
                {
                    Value = 100
                }
            };

            processor.Update(0f, 0);
            processor.Update(0.1f, 10);
            processor.Update(0.2f, 20);
            Assert.That(processor.IsPressed.Value, Is.True);

            processor.Update(0.3f, 40);
            Assert.That(processor.IsPressed.Value, Is.True);

            // 亚死区慢移续按住
            processor.Update(0.31f, 60);
            Assert.That(processor.IsPressed.Value, Is.True);

            // 采样空隙未超阈值
            processor.Update(0.31f, 120);
            Assert.That(processor.IsPressed.Value, Is.True);

            processor.Update(0.31f, 180);
            Assert.That(processor.IsPressed.Value, Is.False);
        }

        [Test]
        public void SmallReverseNoiseDoesNotReleaseHold()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone = { Value = 0.05 },
                StopThresholdMs = { Value = 200 }
            };

            processor.Update(0f, 0);
            processor.Update(0.1f, 10);
            processor.Update(0.2f, 20);
            Assert.That(processor.IsPressed.Value, Is.True);

            // 单次反向 = deadzone：累计未达 2*deadzone，保持按住
            processor.Update(0.15f, 30);
            Assert.That(processor.IsPressed.Value, Is.True);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.Clockwise));

            processor.Update(0.25f, 40);
            Assert.That(processor.IsPressed.Value, Is.True);
        }

        [Test]
        public void AccumulatedReverseClearsAndRequiresReactivation()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone = { Value = 0.05 },
                StopThresholdMs = { Value = 200 }
            };

            processor.Update(0f, 0);
            processor.Update(0.1f, 10);
            processor.Update(0.2f, 20);
            Assert.That(processor.IsPressed.Value, Is.True);

            // 一次大幅反向（>= 2*deadzone）即确认转向
            processor.Update(0.0f, 30);
            Assert.That(processor.IsPressed.Value, Is.False);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.None));

            processor.Update(-0.1f, 40);
            Assert.That(processor.IsPressed.Value, Is.True);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.CounterClockwise));
        }

        [Test]
        public void JitterBelowDeadzoneDoesNotPress()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.05
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            processor.Update(0.5f, 0);
            processor.Update(0.51f, 16);
            processor.Update(0.49f, 32);
            processor.Update(0.52f, 48);

            Assert.That(processor.IsPressed.Value, Is.False);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.None));
        }

        [Test]
        public void StopAfterIdleMsReleases()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            processor.Update(0f, 0);
            processor.Update(0.1f, 10);
            processor.Update(0.2f, 20);
            Assert.That(processor.IsPressed.Value, Is.True);

            processor.Update(0.2f, 40);
            Assert.That(processor.IsPressed.Value, Is.True);

            processor.Update(0.2f, 80);
            Assert.That(processor.IsPressed.Value, Is.False);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.None));
        }

        [Test]
        public void FrozenClockDoesNotReleaseWhilePressed()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            processor.Update(0f, 100);
            processor.Update(0.1f, 100);
            processor.Update(0.2f, 100);
            Assert.That(processor.IsPressed.Value, Is.True);

            for (int i = 0; i < 20; i++)
                processor.Update(0.2f, 100);

            Assert.That(processor.IsPressed.Value, Is.True);
        }

        [Test]
        public void MissingSampleDoesNotTreatAsZero()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                },
                StopThresholdMs =
                {
                    Value = 50
                }
            };

            processor.Update(0.7f, 0);
            processor.UpdateMissing(100);
            Assert.That(processor.IsPressed.Value, Is.False);

            // 再次出现同一停靠点，不应因「相对 0」而按下
            processor.Update(0.7f, 116);
            Assert.That(processor.IsPressed.Value, Is.False);
        }

        [Test]
        public void WrapAroundUsesShortestArc()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                }
            };

            processor.Update(0.95f, 0);
            processor.Update(-0.95f, 16);
            Assert.That(processor.IsPressed.Value, Is.False);

            processor.Update(-0.85f, 32);
            Assert.That(processor.IsPressed.Value, Is.True);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.Clockwise));
        }

        [Test]
        public void CounterClockwiseDirection()
        {
            var processor = new ScratchAxisProcessor
            {
                Deadzone =
                {
                    Value = 0.02
                }
            };

            processor.Update(0f, 0);
            processor.Update(-0.1f, 16);
            processor.Update(-0.2f, 32);

            Assert.That(processor.IsPressed.Value, Is.True);
            Assert.That(processor.Direction.Value, Is.EqualTo(ScratchAxisDirection.CounterClockwise));
        }

        [Test]
        public void BindingRoundTripsGuidAndAxis()
        {
            var binding = new ScratchAxisBinding("abcd-ef", 2, "TT-L");
            Assert.That(binding.ToString(), Is.EqualTo("abcd-ef|2"));

            var parsed = ScratchAxisBinding.Parse(binding.ToString());
            Assert.That(parsed.DeviceGuid, Is.EqualTo("abcd-ef"));
            Assert.That(parsed.AxisIndex, Is.EqualTo(2));
        }

        [Test]
        public void BindingParsesLegacyAxisIndex()
        {
            var parsed = ScratchAxisBinding.Parse("3");
            Assert.That(parsed.DeviceGuid, Is.Empty);
            Assert.That(parsed.AxisIndex, Is.EqualTo(3));
        }

        [TestCase(12, false, 0, 11)]
        [TestCase(14, false, 0, 13)]
        [TestCase(14, true, 0, 12)]
        [TestCase(16, false, 0, 15)]
        public void ManiaTemplateResolvesColumns(int variant, bool skipEmpty, int left, int right)
        {
            Assert.That(ManiaScratchColumnTemplate.TryResolve(variant, skipEmpty, out int l, out int r), Is.True);
            Assert.That(l, Is.EqualTo(left));
            Assert.That(r, Is.EqualTo(right));
        }

        [Test]
        public void ManiaTemplateRejectsUnsupportedVariants()
        {
            Assert.That(ManiaScratchColumnTemplate.TryResolve(8, false, out _, out _), Is.False);
            Assert.That(ManiaScratchColumnTemplate.TryResolve(10, true, out _, out _), Is.False);
        }

        [Test]
        public void DualIdenticalGuidDevicesStayIsolatedInTracker()
        {
            const string sharedGuid = "0300ac32735f00001100000000000000";
            string dev1Key = JoystickDeviceIdentity.BuildDeviceKey(sharedGuid, null, @"\\?\HID#VID_5F73&PID_0011#7&2FE9A13&0&0000", 1);
            string dev2Key = JoystickDeviceIdentity.BuildDeviceKey(sharedGuid, null, @"\\?\HID#VID_5F73&PID_0011#7&24D1800F&0&0000", 2);

            var tracker = new ScratchAxisDeviceTracker();
            tracker.RegisterSampleForTesting(new JoystickDeviceAxis(1, sharedGuid, dev1Key, "Yuancon Tassa Board Gamepad", 0, 0.25f));
            tracker.RegisterSampleForTesting(new JoystickDeviceAxis(2, sharedGuid, dev2Key, "Yuancon Tassa Board Gamepad", 0, -0.75f));

            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(dev1Key, 0), out float v1), Is.True);
            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(dev2Key, 0), out float v2), Is.True);
            Assert.That(v1, Is.EqualTo(0.25f));
            Assert.That(v2, Is.EqualTo(-0.75f));

            // 同型号接入两台时，旧版纯 GUID 绑定不得串台命中任一台
            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(sharedGuid, 0), out _), Is.False);
            Assert.That(tracker.MatchesDevice(dev1Key, dev1Key, sharedGuid), Is.True);
            Assert.That(tracker.MatchesDevice(dev1Key, dev2Key, sharedGuid), Is.False);
            Assert.That(tracker.MatchesDevice(sharedGuid, dev1Key, sharedGuid), Is.False);
        }

        [Test]
        public void SingleLegacyGuidFallsBackCleanlyToDeviceKey()
        {
            const string sharedGuid = "0300ac32735f00001100000000000000";
            string soleKey = JoystickDeviceIdentity.BuildDeviceKey(sharedGuid, null, @"\\?\HID#VID_5F73&PID_0011#7&2FE9A13&0&0000", 1);

            var tracker = new ScratchAxisDeviceTracker();
            tracker.RegisterSampleForTesting(new JoystickDeviceAxis(1, sharedGuid, soleKey, "Yuancon Tassa Board Gamepad", 0, 0.42f));

            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(sharedGuid, 0), out float value), Is.True);
            Assert.That(value, Is.EqualTo(0.42f));
            Assert.That(tracker.MatchesDevice(sharedGuid, soleKey, sharedGuid), Is.True);
        }

        [Test]
        public void DisconnectingDevicePrunesStateAndRestoresLegacyGuidFallback()
        {
            const string sharedGuid = "0300ac32735f00001100000000000000";
            string dev1Key = JoystickDeviceIdentity.BuildDeviceKey(sharedGuid, null, @"\\?\HID#VID_5F73&PID_0011#7&2FE9A13&0&0000", 1);
            string dev2Key = JoystickDeviceIdentity.BuildDeviceKey(sharedGuid, null, @"\\?\HID#VID_5F73&PID_0011#7&24D1800F&0&0000", 2);

            var tracker = new ScratchAxisDeviceTracker();
            tracker.RegisterSampleForTesting(new JoystickDeviceAxis(1, sharedGuid, dev1Key, "Yuancon", 0, 0.25f));
            tracker.RegisterSampleForTesting(new JoystickDeviceAxis(2, sharedGuid, dev2Key, "Yuancon", 0, -0.75f));

            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(sharedGuid, 0), out _), Is.False);

            // 拔出第二台后，应清理残留轴值并恢复单台旧版纯 GUID 兼容回退
            tracker.DisconnectDeviceForTesting(dev2Key);

            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(dev2Key, 0), out _), Is.False);
            Assert.That(tracker.GetDeviceName(dev2Key), Is.Null);
            Assert.That(tracker.TryGetValue(new ScratchAxisBinding(sharedGuid, 0), out float remaining), Is.True);
            Assert.That(remaining, Is.EqualTo(0.25f));
            Assert.That(tracker.MatchesDevice(sharedGuid, dev1Key, sharedGuid), Is.True);
        }
    }
}
