// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Bmp;

/// <summary>Handles the padding of uncompressed Windows bitmap rows.</summary>
internal static class BmpOutputRows
{
    /// <summary>The largest contiguous request when copying a stored payload.</summary>
    private const int CopyBlockBytes = 16_384;

    /// <summary>Rounds a row up to a multiple of four bytes.</summary>
    /// <param name="rowBytes">The unpadded row size.</param>
    /// <returns>The stored row size.</returns>
    internal static int Align(int rowBytes) => (rowBytes + (sizeof(uint) - 1)) & -sizeof(uint);

    /// <summary>Writes zero bytes to finish a stored row.</summary>
    /// <param name="destination">The writer positioned after the row's pixels.</param>
    /// <param name="count">The number of bytes to write.</param>
    internal static void WritePadding(IBufferWriter<byte> destination, int count)
    {
        if (count == 0)
        {
            return;
        }

        destination.GetSpan(count)[..count].Clear();
        destination.Advance(count);
    }

    /// <summary>Copies pixel data that is already in its stored format.</summary>
    /// <param name="source">The payload.</param>
    /// <param name="destination">The writer at the first byte of the pixel array.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    internal static void WriteStored(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, CopyBlockBytes);
            source[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            source = source[length..];
        }
    }
}
