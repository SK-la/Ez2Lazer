// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using osu.Framework.Audio.Sample;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    internal static class TestReflectionHelpers
    {
        public static BmsKeySoundManager CreateUninitialisedBmsKeySoundManager()
        {
#pragma warning disable SYSLIB0050
            var manager = (BmsKeySoundManager)FormatterServices.GetUninitializedObject(typeof(BmsKeySoundManager));
#pragma warning restore SYSLIB0050

            SetField(manager, "keySoundCache", new Dictionary<string, ISample>());
            SetField(manager, "activeChannels", new List<SampleChannel>());
            SetField(manager, "syncRoot", new Lock());
            SetField(manager, "backgroundEvents", new List<BmsBackgroundSoundEvent>());
            SetField(manager, "sampleVolume", 1d);
            SetField(manager, "currentOffset", 0d);
            SetField(manager, "gameplayTime", 0d);
            SetField(manager, "nextBackgroundIndex", 0);
            SetField(manager, "lastBackgroundUpdateTime", double.MinValue);
            SetField(manager, "missingSampleLogCount", 0);

            return manager;
        }

        public static void SetField<T>(object target, string fieldName, T value)
        {
            FieldInfo? field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);

            if (field == null)
                throw new MissingFieldException(target.GetType().FullName, fieldName);

            field.SetValue(target, value);
        }

        public static T GetField<T>(object target, string fieldName)
        {
            FieldInfo? field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);

            if (field == null)
                throw new MissingFieldException(target.GetType().FullName, fieldName);

            return (T)field.GetValue(target)!;
        }
    }
}
