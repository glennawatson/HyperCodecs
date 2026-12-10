// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Imaging;

/// <summary>Works out a gradient's colour table from its stops, blending premultiplied colours.</summary>
internal static class GradientTable
{
    /// <summary>Half a step, for rounding.</summary>
    private const float Half = 0.5F;

    /// <summary>The largest channel value.</summary>
    private const float ChannelMax = byte.MaxValue;

    /// <summary>Builds the table.</summary>
    /// <param name="stops">The stops, in order of offset.</param>
    /// <returns>The table of premultiplied pixel words.</returns>
    /// <exception cref="ArgumentException">There are no stops, an offset is not finite, or the offsets go backward.</exception>
    internal static uint[] Build(ReadOnlySpan<ImageGradientStop> stops)
    {
        Check(stops);
        var table = new uint[ImageGradient.TableEntries];
        var segment = 0;
        for (var index = 0; index < table.Length; index++)
        {
            var t = index / (float)(table.Length - 1);
            while (segment + 1 < stops.Length && stops[segment + 1].Offset < t)
            {
                segment++;
            }

            table[index] = Blend(stops, segment, t);
        }

        return table;
    }

    /// <summary>Blends the stops either side of a position.</summary>
    /// <param name="stops">The stops.</param>
    /// <param name="segment">The stop at or before the position.</param>
    /// <param name="t">The position.</param>
    /// <returns>The premultiplied pixel word.</returns>
    private static uint Blend(ReadOnlySpan<ImageGradientStop> stops, int segment, float t)
    {
        var from = stops[segment];
        if (t <= from.Offset || segment + 1 >= stops.Length)
        {
            return Pack(Premultiplied(from.Color), Premultiplied(from.Color), 0);
        }

        var to = stops[segment + 1];
        var span = to.Offset - from.Offset;
        var share = span <= 0 ? 1 : Math.Clamp((t - from.Offset) / span, 0, 1);
        return Pack(Premultiplied(from.Color), Premultiplied(to.Color), share);
    }

    /// <summary>Gets a straight colour's premultiplied channels, 0 to 255.</summary>
    /// <param name="color">The colour.</param>
    /// <returns>The red, green, blue and alpha values.</returns>
    private static System.Numerics.Vector4 Premultiplied(ImageColor color)
    {
        var alpha = color.Alpha / ChannelMax;
        return new(color.Red * alpha, color.Green * alpha, color.Blue * alpha, color.Alpha);
    }

    /// <summary>Blends two premultiplied colours and packs the result.</summary>
    /// <param name="from">The first colour.</param>
    /// <param name="to">The second colour.</param>
    /// <param name="share">The share of the second.</param>
    /// <returns>The pixel word, red in its lowest byte.</returns>
    private static uint Pack(System.Numerics.Vector4 from, System.Numerics.Vector4 to, float share)
    {
        var value = System.Numerics.Vector4.Lerp(from, to, share) + new System.Numerics.Vector4(Half);
        Span<byte> pixel = [(byte)value.X, (byte)value.Y, (byte)value.Z, (byte)value.W];
        return BinaryPrimitives.ReadUInt32LittleEndian(pixel);
    }

    /// <summary>Throws unless the stops can make a gradient.</summary>
    /// <param name="stops">The stops.</param>
    /// <exception cref="ArgumentException">There are no stops, an offset is not finite, or the offsets go backward.</exception>
    private static void Check(ReadOnlySpan<ImageGradientStop> stops)
    {
        if (stops.IsEmpty)
        {
            throw new ArgumentException("A gradient needs at least one stop.", nameof(stops));
        }

        for (var index = 0; index < stops.Length; index++)
        {
            if (!float.IsFinite(stops[index].Offset) || (index > 0 && stops[index].Offset < stops[index - 1].Offset))
            {
                throw new ArgumentException("Stop offsets must be finite and in order.", nameof(stops));
            }
        }
    }
}
