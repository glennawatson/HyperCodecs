// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig;

/// <summary>Reads opaque black and white RGBA8 pixels with a white border.</summary>
internal static class JbigBilevelInput
{
    /// <summary>The number of samples inspected between cancellation checks.</summary>
    internal const int BlockSamples = 4096;

    /// <summary>The native word for four white bytes.</summary>
    private const uint White = uint.MaxValue;

    /// <summary>The native little-endian word for opaque black.</summary>
    private const uint BlackLittleEndian = 0xff00_0000;

    /// <summary>The native big-endian word for opaque black.</summary>
    private const uint BlackBigEndian = 0x0000_00ff;

    /// <summary>Gets the native word for an opaque black pixel.</summary>
    private static uint Black => BitConverter.IsLittleEndian ? BlackLittleEndian : BlackBigEndian;

    /// <summary>Checks the exact bilevel colors before any output is committed.</summary>
    /// <param name="pixels">Packed RGBA8 pixels as native words.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="ArgumentException">A pixel is not opaque black or opaque white.</exception>
    internal static void Validate(ReadOnlySpan<uint> pixels, CancellationToken cancellationToken)
    {
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, BlockSamples);
            if (pixels[..length].ContainsAnyExcept(White, Black))
            {
                throw new ArgumentException("JBIG1 requires opaque black or white pixels.", nameof(pixels));
            }

            pixels = pixels[length..];
        }
    }

    /// <summary>Reads a black bit, using white for columns outside the supplied scan line.</summary>
    /// <param name="row">The reference row, empty for a row above the image.</param>
    /// <param name="column">The reference column.</param>
    /// <returns>One for foreground black, zero for background white.</returns>
    internal static int Sample(ReadOnlySpan<uint> row, int column) => (uint)column < (uint)row.Length && row[column] != White ? 1 : 0;

    /// <summary>Checks whether a row exactly matches the row above or the virtual white top border.</summary>
    /// <param name="row">The current row.</param>
    /// <param name="reference">The preceding row or an empty top border.</param>
    /// <param name="cancellationToken">Cancels comparison.</param>
    /// <returns>Whether T.82 typical prediction can reproduce the whole row.</returns>
    internal static bool IsTypical(ReadOnlySpan<uint> row, ReadOnlySpan<uint> reference, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < row.Length; offset += BlockSamples)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(row.Length - offset, BlockSamples);
            var segment = row.Slice(offset, length);
            if (reference.IsEmpty ? segment.ContainsAnyExcept(White) : !segment.SequenceEqual(reference.Slice(offset, length)))
            {
                return false;
            }
        }

        return true;
    }
}
