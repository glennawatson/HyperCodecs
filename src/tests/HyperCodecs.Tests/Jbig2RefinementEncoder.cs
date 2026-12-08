// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Encodes generic refinement bitmaps from the template offsets in T.88 section 6.3.5.3, for round-trip checks.</summary>
internal static class Jbig2RefinementEncoder
{
    /// <summary>The staging buffer size of the arithmetic encoder.</summary>
    private const int StagingBytes = 512;

    /// <summary>The number of output pixels at the start of every template.</summary>
    private const int OutputPixels = 4;

    /// <summary>The number of offset bytes that describe one template pixel.</summary>
    private const int PairLength = 2;

    /// <summary>The state index that carries the typical prediction decision of the compact template.</summary>
    private const int CompactTypicalContext = 0x008;

    /// <summary>The state index that carries the typical prediction decision of the full template.</summary>
    private const int FullTypicalContext = 0x010;

    /// <summary>Gets the offsets of the ten-pixel template as output pairs then reference pairs.</summary>
    private static ReadOnlySpan<sbyte> CompactOffsets => [-1, -1, 0, -1, 1, -1, -1, 0, 0, -1, -1, 0, 0, 0, 1, 0, 0, 1, 1, 1];

    /// <summary>Gets the offsets of the thirteen-pixel template with its default adaptive pixels.</summary>
    private static ReadOnlySpan<sbyte> FullOffsets => [-1, -1, 0, -1, 1, -1, -1, 0, -1, -1, 0, -1, 1, -1, -1, 0, 0, 0, 1, 0, -1, 1, 0, 1, 1, 1];

    /// <summary>Converts rows of '#' and '.' to a black-one pixel grid.</summary>
    /// <param name="rows">The rows, where '#' is black.</param>
    /// <returns>One byte per pixel.</returns>
    internal static byte[] Parse(string[] rows) => [.. rows.SelectMany(static row => row.Select(static pixel => (byte)(pixel == '#' ? 1 : 0)))];

    /// <summary>Packs a pixel grid into black-one rows, most significant bit first.</summary>
    /// <param name="pixels">One byte per pixel.</param>
    /// <param name="width">The row width.</param>
    /// <returns>The packed rows.</returns>
    internal static byte[] Pack(byte[] pixels, int width)
    {
        var stride = BilevelBitmap.GetStride(width);
        var packed = new byte[pixels.Length / width * stride];
        for (var index = 0; index < pixels.Length; index++)
        {
            var row = index / width;
            var column = index % width;
            packed[(row * stride) + (column / PackedRegionRows.BytePixels)] |= (byte)(pixels[index] << (PackedRegionRows.BytePixels - 1 - (column % PackedRegionRows.BytePixels)));
        }

        return packed;
    }

    /// <summary>Converts black-one pixels to the white-one packed rows that the decoder reports.</summary>
    /// <param name="pixels">One byte per pixel.</param>
    /// <param name="width">The row width.</param>
    /// <returns>The white-one packed rows with cleared padding.</returns>
    internal static byte[] ToWhiteOne(byte[] pixels, int width)
    {
        var stride = BilevelBitmap.GetStride(width);
        var packed = Pack([.. pixels.Select(static pixel => (byte)(1 - pixel))], width);
        var padding = (stride * PackedRegionRows.BytePixels) - width;
        for (var row = 0; row < pixels.Length / width; row++)
        {
            packed[(row * stride) + stride - 1] &= (byte)(byte.MaxValue << padding);
        }

        return packed;
    }

    /// <summary>Builds the payload of an arithmetic generic region that holds a bitmap.</summary>
    /// <param name="pixels">The black-one pixels.</param>
    /// <param name="width">The region width.</param>
    /// <param name="position">The region position, as horizontal and vertical offsets.</param>
    /// <param name="combination">The combination operator.</param>
    /// <returns>The region payload.</returns>
    internal static byte[] GenericRegion(byte[] pixels, int width, (uint X, uint Y) position, byte combination)
    {
        var height = pixels.Length / width;
        var whiteOne = ToWhiteOne(pixels, width);
        var payload = new FaxPayloadStorage(whiteOne.Length);
        try
        {
            _ = Jbig2Encoder.TryEncodeArithmeticPayload(whiteOne, new(width, height), ref payload, long.MaxValue, CancellationToken.None);
            return [.. Jbig2TestStream.Region((uint)width, (uint)height, position.X, position.Y, combination), GenericArithmeticRows.TypicalPrediction, .. payload.WrittenSpan];
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Encodes an original bitmap against a reference of the same size and position.</summary>
    /// <param name="original">The black-one pixels to code.</param>
    /// <param name="reference">The black-one reference pixels.</param>
    /// <param name="width">The shared row width.</param>
    /// <param name="compact">Whether to use the ten-pixel template.</param>
    /// <param name="typical">Whether to signal typical rows.</param>
    /// <returns>The arithmetic payload.</returns>
    internal static byte[] Encode(byte[] original, byte[] reference, int width, bool compact, bool typical)
    {
        var height = original.Length / width;
        var offsets = compact ? CompactOffsets : FullOffsets;
        var payload = new FaxPayloadStorage(StagingBytes);
        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            Span<byte> contexts = stackalloc byte[RefinementBitmaps.ContextCount];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            var typicalContext = compact ? CompactTypicalContext : FullTypicalContext;
            var previous = 0;
            for (var row = 0; row < height; row++)
            {
                var current = 0;
                if (typical)
                {
                    current = IsTypicalRow(original, reference, width, row) ? 1 : 0;
                    encoder.WriteBit(ref contexts[typicalContext], current ^ previous);
                    previous = current;
                }

                for (var column = 0; column < width; column++)
                {
                    if (current == 1 && Predict(reference, width, column, row) >= 0)
                    {
                        continue;
                    }

                    var context = BuildContext(original, reference, width, offsets, column, row);
                    encoder.WriteBit(ref contexts[context], original[(row * width) + column]);
                }
            }

            encoder.Finish();
            return payload.WrittenSpan.ToArray();
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Reads a pixel, or white outside the bitmap.</summary>
    /// <param name="pixels">One byte per pixel.</param>
    /// <param name="width">The row width.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The black-one value.</returns>
    private static int Sample(byte[] pixels, int width, int x, int y) =>
        x < 0 || x >= width || y < 0 || y >= pixels.Length / width ? 0 : pixels[(y * width) + x];

    /// <summary>Predicts a pixel from a uniform three by three reference neighbourhood.</summary>
    /// <param name="reference">The reference pixels.</param>
    /// <param name="width">The row width.</param>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The uniform value, or negative one when the neighbourhood differs.</returns>
    private static int Predict(byte[] reference, int width, int column, int row)
    {
        var value = Sample(reference, width, column, row);
        for (var y = row - 1; y <= row + 1; y++)
        {
            for (var x = column - 1; x <= column + 1; x++)
            {
                if (Sample(reference, width, x, y) != value)
                {
                    return -1;
                }
            }
        }

        return value;
    }

    /// <summary>Checks that every predictable pixel of a row already matches its prediction.</summary>
    /// <param name="original">The pixels to code.</param>
    /// <param name="reference">The reference pixels.</param>
    /// <param name="width">The row width.</param>
    /// <param name="row">The row.</param>
    /// <returns>Whether the row may be coded as typical.</returns>
    private static bool IsTypicalRow(byte[] original, byte[] reference, int width, int row)
    {
        for (var column = 0; column < width; column++)
        {
            var predicted = Predict(reference, width, column, row);
            if (predicted >= 0 && predicted != original[(row * width) + column])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds a context from the output pixels, then the reference pixels.</summary>
    /// <param name="original">The pixels being coded.</param>
    /// <param name="reference">The reference pixels.</param>
    /// <param name="width">The row width.</param>
    /// <param name="offsets">The template offset pairs.</param>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The state index.</returns>
    private static int BuildContext(byte[] original, byte[] reference, int width, ReadOnlySpan<sbyte> offsets, int column, int row)
    {
        var context = 0;
        for (var index = 0; index < offsets.Length; index += PairLength)
        {
            var source = index < OutputPixels * PairLength ? original : reference;
            context = (context << 1) | Sample(source, width, column + offsets[index], row + offsets[index + 1]);
        }

        return context;
    }
}
