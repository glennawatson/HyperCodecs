// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>Checks buffer contracts and cancellation for PDF stream filters.</summary>
internal static class PdfFilterChecks
{
    /// <summary>Checks capacity before checking for overlap.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="destination">The output buffer.</param>
    /// <param name="required">The minimum output capacity in bytes.</param>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    internal static void CheckDestination(ReadOnlySpan<byte> source, Span<byte> destination, int required)
    {
        if (destination.Length < required)
        {
            throw new ArgumentException($"The destination needs at least {required} bytes.", nameof(destination));
        }

        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The destination must not overlap the source.", nameof(destination));
        }
    }

    /// <summary>Checks cancellation at position zero and at each block boundary.</summary>
    /// <param name="position">The byte or run index.</param>
    /// <param name="mask">The power-of-two block length minus one.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    internal static void CheckCancellation(int position, int mask, CancellationToken cancellationToken)
    {
        if ((position & mask) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
