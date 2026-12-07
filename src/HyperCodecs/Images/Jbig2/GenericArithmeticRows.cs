// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Encodes packed PDF pixels with the nominal template 0 and typical-line prediction from T.88 section 6.2.</summary>
internal static class GenericArithmeticRows
{
    /// <summary>The generic region flag enabling typical-line prediction.</summary>
    internal const byte TypicalPrediction = 0x08;

    /// <summary>The number of packed samples per source byte.</summary>
    private const int BytePixels = 8;

    /// <summary>The mask for periodic cancellation checks across wide rows.</summary>
    private const int CancellationMask = 0x1FF;

    /// <summary>Gets the adaptive template coordinates from T.88 Table 5.</summary>
    internal static ReadOnlySpan<byte> AdaptivePixels => [0x03, 0xFF, 0xFD, 0xFF, 0x02, 0xFE, 0xFE, 0xFE];

    /// <summary>Writes all row decisions without staging an inverted bitmap.</summary>
    /// <param name="pixels">The packed white-one PDF pixels.</param>
    /// <param name="size">The validated dimensions.</param>
    /// <param name="encoder">The arithmetic coder.</param>
    /// <param name="states">The initially zeroed template 0 contexts.</param>
    /// <param name="limit">The greatest byte count the caller can use.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>Whether the rows were encoded without exceeding the limit.</returns>
    internal static bool TryWrite(ReadOnlySpan<byte> pixels, ImageSize size, scoped ref ArithmeticEncoder encoder, scoped Span<byte> states, long limit, CancellationToken token)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        var tailPixels = size.Width - ((stride - 1) * BytePixels);
        var tailMask = (byte)(byte.MaxValue << (BytePixels - tailPixels));
        var typicalContext = GenericTemplate.GetTypicalContext(0);
        ReadOnlySpan<byte> older = [];
        ReadOnlySpan<byte> previous = [];
        var wasTypical = false;
        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            if (encoder.WrittenLength > limit)
            {
                return false;
            }

            var current = pixels.Slice(row * stride, stride);
            var typical = Matches(current, previous, tailMask);
            encoder.WriteBit(ref states[typicalContext], typical == wasTypical ? 0 : 1);
            if (!typical && !TryWriteRow(new(current, previous, older, tailMask, tailPixels), ref encoder, states, limit, token))
            {
                return false;
            }

            wasTypical = typical;
            older = previous;
            previous = current;
        }

        return true;
    }

    /// <summary>Compares only the visible samples, with an implicit white row above the first row.</summary>
    /// <param name="current">The current row.</param>
    /// <param name="previous">The preceding row, or empty above the image.</param>
    /// <param name="tailMask">The mask of valid samples in the last byte.</param>
    /// <returns>Whether typical-line prediction can replace the current row.</returns>
    private static bool Matches(ReadOnlySpan<byte> current, ReadOnlySpan<byte> previous, byte tailMask) =>
        previous.IsEmpty
            ? (current[^1] & tailMask) == tailMask && current[..^1].IndexOfAnyExcept(byte.MaxValue) < 0
            : ((current[^1] ^ previous[^1]) & tailMask) == 0 && current[..^1].SequenceEqual(previous[..^1]);

    /// <summary>Writes a non-predicted row using three rolling packed windows.</summary>
    /// <param name="rows">The current row and two preceding rows.</param>
    /// <param name="encoder">The arithmetic coder.</param>
    /// <param name="states">The template 0 context states.</param>
    /// <param name="limit">The greatest byte count the caller can use.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>Whether the row was written before exceeding the byte budget.</returns>
    private static bool TryWriteRow(scoped GenericArithmeticRowWindow rows, scoped ref ArithmeticEncoder encoder, scoped Span<byte> states, long limit, CancellationToken token)
    {
        const int WindowMask = 0xFFFF;
        var older = ReadInk(rows.Older, 0, rows.TailMask);
        var previous = ReadInk(rows.Previous, 0, rows.TailMask);
        var current = 0;
        for (var column = 0; column < rows.Current.Length; column++)
        {
            if ((column & CancellationMask) == 0)
            {
                token.ThrowIfCancellationRequested();
                if (encoder.WrittenLength > limit)
                {
                    return false;
                }
            }

            older = ((older & WindowMask) << BytePixels) | ReadInk(rows.Older, column + 1, rows.TailMask);
            previous = ((previous & WindowMask) << BytePixels) | ReadInk(rows.Previous, column + 1, rows.TailMask);
            current = ((current & byte.MaxValue) << BytePixels) | ReadInk(rows.Current, column, rows.TailMask);
            var count = column == rows.Current.Length - 1 ? rows.TailPixels : BytePixels;
            WriteByte(older, previous, current, count, ref encoder, states);
        }

        return true;
    }

    /// <summary>Writes the valid pixels of one packed byte.</summary>
    /// <param name="older">The aligned three-byte ink window for the row at y-2.</param>
    /// <param name="previous">The aligned three-byte ink window for the row at y-1.</param>
    /// <param name="current">The two-byte ink window ending with the current byte.</param>
    /// <param name="count">The number of valid pixels in the byte.</param>
    /// <param name="encoder">The arithmetic coder.</param>
    /// <param name="states">The template 0 context states.</param>
    private static void WriteByte(int older, int previous, int current, int count, scoped ref ArithmeticEncoder encoder, scoped Span<byte> states)
    {
        const int UpperContextShift = 11;
        const int MiddleContextShift = 4;
        const int TopWindowShift = 6;
        const int MiddleWindowShift = 5;
        for (var bit = 0; bit < count; bit++)
        {
            // Template 0 reads five pixels at x-2..x+2, seven at x-3..x+3, and four at x-4..x-1.
            var sourceShift = BytePixels - 1 - bit;
            var top = (older >> (sourceShift + TopWindowShift)) & 0x1F;
            var middle = (previous >> (sourceShift + MiddleWindowShift)) & 0x7F;
            var context = (top << UpperContextShift) | (middle << MiddleContextShift) | ((current >> (sourceShift + 1)) & 0x0F);
            encoder.WriteBit(ref states[context], (current >> sourceShift) & 1);
        }
    }

    /// <summary>Reads black-one samples in a byte, with white padding outside the visible image.</summary>
    /// <param name="row">The packed PDF row, or empty above the image.</param>
    /// <param name="column">The byte index.</param>
    /// <param name="tailMask">The valid samples in its last byte.</param>
    /// <returns>The black-one sample bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadInk(ReadOnlySpan<byte> row, int column, byte tailMask) =>
        column >= row.Length ? 0 : (~row[column] & (column == row.Length - 1 ? tailMask : byte.MaxValue));
}
