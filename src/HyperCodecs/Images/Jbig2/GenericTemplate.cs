// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Builds the neighbourhoods for generic region arithmetic coding.</summary>
internal static class GenericTemplate
{
    /// <summary>The largest neighbourhood, in pixels.</summary>
    internal const int MaximumPixels = 16;

    /// <summary>The stride of an encoded horizontal and vertical template offset.</summary>
    private const int CoordinatePair = 2;

    /// <summary>The bit width of one packed byte.</summary>
    private const int ByteBits = PackedRegionRows.BytePixels;

    /// <summary>The shift from a packed bit address to its containing byte.</summary>
    private const int ByteShift = 3;

    /// <summary>The identifier of the three-row, ten-pixel template.</summary>
    private const int ShortThreeRowTemplate = 2;

    /// <summary>Gets the fixed typical-line context for each template in reading order.</summary>
    private static ReadOnlySpan<ushort> TypicalContexts => [0b1001_1011_0010_0101, 0b0_0111_1001_0101, 0b00_1110_0101, 0b01_1001_0101];

    /// <summary>Gets the context used for a typical line toggle.</summary>
    /// <param name="template">The T.88 template identifier.</param>
    /// <returns>The context index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetTypicalContext(int template) => TypicalContexts[template];

    /// <summary>Gets the number of arithmetic contexts for the generic template.</summary>
    /// <param name="template">The T.88 template identifier.</param>
    /// <returns>The number of distinct neighbourhoods.</returns>
    internal static int GetContextCount(int template) => 1 << (GetFixedOffsets(template).Length / CoordinatePair);

    /// <summary>Copies the fixed template, replacing the adaptive offsets with the supplied positions.</summary>
    /// <param name="template">The T.88 template identifier.</param>
    /// <param name="adaptive">The encoded signed adaptive offsets.</param>
    /// <param name="offsets">The destination for coordinate pairs in reading order.</param>
    /// <returns>The count of coordinate pairs.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Prepare(int template, ReadOnlySpan<byte> adaptive, Span<short> offsets) =>
        Prepare(GetFixedOffsets(template), GetAdaptiveIndices(template), adaptive, offsets);

    /// <summary>Builds the 16-pixel neighbourhood with twelve adaptive positions from T.88 Figure 3(b).</summary>
    /// <param name="adaptive">The signed coordinate pairs from A1 to A12.</param>
    /// <param name="offsets">The destination for coordinate pairs in nominal reading order.</param>
    /// <returns>The count of coordinate pairs.</returns>
    internal static int PrepareExtended(ReadOnlySpan<byte> adaptive, Span<short> offsets)
    {
        ReadOnlySpan<byte> slots = [0x0E, 0x02, 0x06, 0x01, 0x03, 0x0A, 0x0D, 0x0C, 0x04, 0x0B, 0x00, 0x05];
        return Prepare(GetFixedOffsets(0), slots, adaptive, offsets);
    }

    /// <summary>Builds the implicit adaptive template from T.88 Table 27 or Annex C Table C.4.</summary>
    /// <param name="template">The generic template number.</param>
    /// <param name="firstX">The first horizontal adaptive offset.</param>
    /// <param name="firstY">The first vertical adaptive offset.</param>
    /// <param name="offsets">Storage for the template coordinates.</param>
    /// <returns>The populated coordinate pairs.</returns>
    internal static ReadOnlySpan<short> PrepareImplicit(int template, short firstX, short firstY, Span<short> offsets)
    {
        ReadOnlySpan<byte> adaptive = [0xFF, 0xFF, 0xFD, 0xFF, 0x02, 0xFE, 0xFE, 0xFE];
        var count = Prepare(template, adaptive, offsets);
        var first = GetAdaptiveIndices(template)[0] * CoordinatePair;
        offsets[first] = firstX;
        offsets[first + 1] = firstY;
        return offsets[..(count * CoordinatePair)];
    }

    /// <summary>Resolves row-dependent addresses and the columns where every active neighbour is in bounds.</summary>
    /// <param name="offsets">The template coordinates in context order.</param>
    /// <param name="width">The visible width.</param>
    /// <param name="stride">The packed row stride.</param>
    /// <param name="row">The current row.</param>
    /// <param name="pixels">Scratch for the addressed neighbours.</param>
    /// <returns>The interior interval and active neighbour count.</returns>
    internal static GenericTemplateContextRun PrepareRow(ReadOnlySpan<short> offsets, int width, int stride, int row, Span<GenericTemplateContextPixel> pixels)
    {
        var first = 0;
        var end = width;
        var count = 0;
        var shift = (offsets.Length / CoordinatePair) - 1;
        for (var index = 0; index < offsets.Length; index += CoordinatePair)
        {
            var y = row + offsets[index + 1];
            if (y >= 0)
            {
                var x = (int)offsets[index];
                first = Math.Max(first, -x);
                end = Math.Min(end, width - Math.Max(0, x));
                pixels[count] = new(((long)y * stride * ByteBits) + x, shift);
                count++;
            }

            shift--;
        }

        return new(first, Math.Max(0, end - first), count);
    }

    /// <summary>Gathers active neighbours for a column inside the prepared interval.</summary>
    /// <param name="pixels">The addressed neighbours for the row.</param>
    /// <param name="bitmap">The packed output decoded so far.</param>
    /// <param name="column">A column inside the interval returned by row preparation.</param>
    /// <returns>The arithmetic context index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadInterior(ReadOnlySpan<GenericTemplateContextPixel> pixels, ReadOnlySpan<byte> bitmap, int column)
    {
        var context = 0;
        foreach (var (origin, shift) in pixels)
        {
            var bit = origin + column;
            var sample = bitmap[(int)(bit >> ByteShift)] >> (ByteBits - 1 - ((int)bit & (ByteBits - 1)));
            context |= (sample & 1) << shift;
        }

        return context;
    }

    /// <summary>Gathers pixel values into a context in template order.</summary>
    /// <param name="offsets">Pairs of horizontal and vertical offsets.</param>
    /// <param name="bitmap">The decoded bitmap so far.</param>
    /// <param name="width">The visible width of the bitmap.</param>
    /// <param name="stride">The number of bytes in one bitmap row.</param>
    /// <param name="column">The pixel's horizontal position.</param>
    /// <param name="row">The pixel's vertical position.</param>
    /// <returns>The neighbourhood context index.</returns>
    internal static int ReadContext(ReadOnlySpan<short> offsets, ReadOnlySpan<byte> bitmap, int width, int stride, int column, int row)
    {
        var context = 0;
        for (var index = 0; index < offsets.Length; index += CoordinatePair)
        {
            var x = column + offsets[index];
            var y = row + offsets[index + 1];
            context <<= 1;
            if ((uint)x < (uint)width && y >= 0)
            {
                context |= BilevelBitmap.Get(bitmap, stride, x, y);
            }
        }

        return context;
    }

    /// <summary>Adds the adaptive coordinate pairs to their nominal neighbourhood positions.</summary>
    /// <param name="fixedOffsets">The nominal coordinate pairs in reading order.</param>
    /// <param name="adaptiveIndices">The positions overwritten by the supplied adaptive pixels.</param>
    /// <param name="adaptive">The encoded signed adaptive offsets.</param>
    /// <param name="offsets">The destination for the prepared neighbourhood.</param>
    /// <returns>The count of coordinate pairs.</returns>
    private static int Prepare(ReadOnlySpan<short> fixedOffsets, ReadOnlySpan<byte> adaptiveIndices, ReadOnlySpan<byte> adaptive, Span<short> offsets)
    {
        fixedOffsets.CopyTo(offsets);
        for (var index = 0; index < adaptiveIndices.Length; index++)
        {
            var x = (sbyte)adaptive[index * CoordinatePair];
            var y = (sbyte)adaptive[(index * CoordinatePair) + 1];
            ValidateAdaptivePixel(x, y);
            var target = adaptiveIndices[index] * CoordinatePair;
            offsets[target] = x;
            offsets[target + 1] = y;
        }

        return fixedOffsets.Length / CoordinatePair;
    }

    /// <summary>Gets the fixed and nominal adaptive coordinates from T.88 figures 3 to 6.</summary>
    /// <param name="template">The T.88 template identifier.</param>
    /// <returns>Coordinate pairs in nominal reading order.</returns>
    private static ReadOnlySpan<short> GetFixedOffsets(int template) => template switch
    {
        0 =>
        [
            -0x02, -0x02, -1, -0x02, 0, -0x02, 1, -0x02, 0x02, -0x02,
            -0x03, -1, -0x02, -1, -1, -1, 0, -1, 1, -1, 0x02, -1, 0x03, -1,
            -0x04, 0, -0x03, 0, -0x02, 0, -1, 0,
        ],
        1 =>
        [
            -1, -0x02, 0, -0x02, 1, -0x02, 0x02, -0x02,
            -0x02, -1, -1, -1, 0, -1, 1, -1, 0x02, -1, 0x03, -1,
            -0x03, 0, -0x02, 0, -1, 0,
        ],
        ShortThreeRowTemplate =>
        [
            -1, -0x02, 0, -0x02, 1, -0x02,
            -0x02, -1, -1, -1, 0, -1, 1, -1, 0x02, -1,
            -0x02, 0, -1, 0,
        ],
        _ =>
        [
            -0x03, -1, -0x02, -1, -1, -1, 0, -1, 1, -1, 0x02, -1,
            -0x04, 0, -0x03, 0, -0x02, 0, -1, 0,
        ],
    };

    /// <summary>Gets the nominal index of each adaptive pixel in adaptive marker order.</summary>
    /// <param name="template">The T.88 template identifier.</param>
    /// <returns>The index of each adaptive pixel.</returns>
    private static ReadOnlySpan<byte> GetAdaptiveIndices(int template) => template switch
    {
        0 => [0x0B, 0x05, 0x04, 0x00],
        1 => [0x09],
        ShortThreeRowTemplate => [0x07],
        _ => [0x05],
    };

    /// <summary>Rejects adaptive coordinates which refer to pixels not yet decoded.</summary>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <exception cref="InvalidDataException">The adaptive position refers to an undecoded pixel.</exception>
    private static void ValidateAdaptivePixel(int x, int y)
    {
        if (y > 0 || (y == 0 && x >= 0))
        {
            throw new InvalidDataException("A JBIG2 adaptive template refers to a pixel not yet decoded.");
        }
    }
}
