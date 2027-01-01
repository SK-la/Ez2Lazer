// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace osu.Game.Skinning
{
    public sealed class SerialisedDrawableInfoJsonConverter : JsonConverter<SerialisedDrawableInfo>
    {
        public override SerialisedDrawableInfo? ReadJson(JsonReader reader, Type objectType, SerialisedDrawableInfo? existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null)
                return null;

            JObject json = JObject.Load(reader);
            JToken? typeToken = json.GetValue(nameof(SerialisedDrawableInfo.Type), StringComparison.OrdinalIgnoreCase);
            Type? type = typeToken?.Type == JTokenType.String ? TypeNameJsonConverter.Resolve((string)typeToken!) : null;

            if (type == null)
                return null;

            json.Remove(nameof(SerialisedDrawableInfo.Type));
            var component = new SerialisedDrawableInfo { Type = type };
            serializer.Populate(json.CreateReader(), component);
            var children = component.Children.OfType<SerialisedDrawableInfo>().ToArray();
            component.Children.Clear();
            component.Children.AddRange(children);
            return component;
        }

        public override void WriteJson(JsonWriter writer, SerialisedDrawableInfo? value, JsonSerializer serializer)
        {
            if (value == null)
            {
                writer.WriteNull();
                return;
            }

            JObject json = new JObject
            {
                [nameof(SerialisedDrawableInfo.Type)] = TypeNameJsonConverter.GetSerialisedName(value.Type),
                [nameof(SerialisedDrawableInfo.Position)] = JToken.FromObject(value.Position, serializer),
                [nameof(SerialisedDrawableInfo.Rotation)] = value.Rotation,
                [nameof(SerialisedDrawableInfo.Scale)] = JToken.FromObject(value.Scale, serializer),
                [nameof(SerialisedDrawableInfo.Width)] = value.Width == null ? JValue.CreateNull() : new JValue(value.Width),
                [nameof(SerialisedDrawableInfo.Height)] = value.Height == null ? JValue.CreateNull() : new JValue(value.Height),
                [nameof(SerialisedDrawableInfo.Anchor)] = value.Anchor.ToString(),
                [nameof(SerialisedDrawableInfo.Origin)] = value.Origin.ToString(),
                [nameof(SerialisedDrawableInfo.UsesFixedAnchor)] = value.UsesFixedAnchor,
                [nameof(SerialisedDrawableInfo.Settings)] = JToken.FromObject(value.Settings, serializer),
                [nameof(SerialisedDrawableInfo.Children)] = JToken.FromObject(value.Children.OfType<SerialisedDrawableInfo>().ToArray(), serializer),
            };

            json.WriteTo(writer);
        }
    }
}
