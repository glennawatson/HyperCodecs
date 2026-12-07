// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>The row-aligned geometry of uncompressed DNG strips.</summary>
/// <param name="RowSamples">The number of stored samples in one row.</param>
/// <param name="RowBytes">The encoded row length, including any final partial byte.</param>
/// <param name="RowsPerStrip">The number of rows in a complete strip.</param>
/// <param name="Rows">The total number of stored rows.</param>
internal readonly record struct DngWriteStrips(int RowSamples, int RowBytes, int RowsPerStrip, int Rows)
{
    /// <summary>Gets the strip count including any short final strip.</summary>
    internal int Count => ((Rows - 1) / RowsPerStrip) + 1;

    /// <summary>Gets the byte length of a complete strip.</summary>
    internal int FullBytes => RowBytes * RowsPerStrip;

    /// <summary>Gets the total encoded length of the raw samples.</summary>
    internal long TotalBytes => (long)Rows * RowBytes;

    /// <summary>Gets the number of bytes in one out-of-line strip table.</summary>
    internal long TableBytes => Count == 1 ? 0 : (long)Count * sizeof(uint);

    /// <summary>Returns the encoded length of a strip without padding the final strip.</summary>
    /// <param name="index">The zero-based strip index.</param>
    /// <returns>The number of bytes in the strip.</returns>
    internal uint GetLength(int index) => (uint)Math.Min(FullBytes, TotalBytes - ((long)index * FullBytes));
}
