// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using osu.Framework.Graphics.Imaging;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning
{
    /// <summary>
    /// A slider body texture represented by a horizontal strip of pixels.
    /// </summary>
    public sealed class SliderBodyTexture
    {
        private readonly Color4[]? body;
        private readonly Color4[]? overlay;

        /// <summary>
        /// An optional two-dimensional texture for future path rendering.
        /// </summary>
        public Texture? Texture { get; init; }

        private SliderBodyTexture(Color4[]? body, Color4[]? overlay)
        {
            this.body = body;
            this.overlay = overlay;
        }

        /// <summary>
        /// Decodes the middle row of each supplied image as a centre-to-edge colour strip.
        /// </summary>
        /// <param name="bodyStream">The stream containing the colourable body image.</param>
        /// <param name="overlayStream">The stream containing the uncoloured overlay image.</param>
        /// <returns>A decoded texture, or <c>null</c> when neither image can be decoded.</returns>
        public static SliderBodyTexture? FromStreams(Stream? bodyStream, Stream? overlayStream)
        {
            Color4[]? body = decode(bodyStream);
            Color4[]? overlay = decode(overlayStream);

            if (body == null && overlay == null)
                return null;

            return new SliderBodyTexture(body, overlay);
        }

        /// <summary>
        /// Samples the colourable body strip, where zero is the slider centre and one is its outer edge.
        /// </summary>
        public Color4 SampleBody(float position) => sample(body, position);

        /// <summary>
        /// Samples and composites the body and overlay strips, applying <paramref name="tint"/> to the body RGB only.
        /// </summary>
        public Color4 ColourAt(float position, Color4 tint)
        {
            Color4 bodyColour = SampleBody(position);
            bodyColour = new Color4(bodyColour.R * tint.R, bodyColour.G * tint.G, bodyColour.B * tint.B, bodyColour.A);

            return compositeOver(sample(overlay, position), bodyColour);
        }

        private static Color4[]? decode(Stream? stream)
        {
            if (stream == null)
                return null;

            try
            {
                using var upload = new TextureUpload(stream);

                if (upload.Width <= 0 || upload.Height <= 0)
                    return null;

                ReadOnlySpan<Rgba32> pixels = upload.Data;
                int middleRowStart = upload.Width * (upload.Height / 2);
                var strip = new Color4[upload.Width];

                for (int x = 0; x < strip.Length; x++)
                {
                    Rgba32 pixel = pixels[middleRowStart + x];
                    strip[x] = new Color4(pixel.R / 255f, pixel.G / 255f, pixel.B / 255f, pixel.A / 255f);
                }

                return strip;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException and not AccessViolationException)
            {
                Logger.Error(exception, "Failed to decode a slider body texture.");
                return null;
            }
        }

        private static Color4 sample(Color4[]? strip, float position)
        {
            if (strip == null || strip.Length == 0)
                return new Color4(0, 0, 0, 0);

            if (float.IsNaN(position))
                position = 0;

            float index = Math.Clamp(position, 0, 1) * (strip.Length - 1);
            int leftIndex = (int)index;
            int rightIndex = Math.Min(leftIndex + 1, strip.Length - 1);
            float amount = index - leftIndex;

            Color4 left = strip[leftIndex];
            Color4 right = strip[rightIndex];

            return new Color4(
                left.R + (right.R - left.R) * amount,
                left.G + (right.G - left.G) * amount,
                left.B + (right.B - left.B) * amount,
                left.A + (right.A - left.A) * amount);
        }

        private static Color4 compositeOver(Color4 foreground, Color4 background)
        {
            float foregroundAlpha = foreground.A;
            float backgroundContribution = background.A * (1 - foregroundAlpha);
            float outputAlpha = foregroundAlpha + backgroundContribution;

            if (outputAlpha <= 0)
                return new Color4(0, 0, 0, 0);

            return new Color4(
                (foreground.R * foregroundAlpha + background.R * backgroundContribution) / outputAlpha,
                (foreground.G * foregroundAlpha + background.G * backgroundContribution) / outputAlpha,
                (foreground.B * foregroundAlpha + background.B * backgroundContribution) / outputAlpha,
                outputAlpha);
        }
    }
}
