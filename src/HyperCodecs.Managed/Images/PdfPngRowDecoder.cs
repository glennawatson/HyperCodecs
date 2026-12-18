// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images;

/// <summary>Reconstructs a tagged PNG predictor row while compacting it over its tag.</summary>
internal static class PdfPngRowDecoder
{
    /// <summary>Restores an entire row or its available prefix.</summary>
    /// <param name="tagged">The tag followed by the available filtered bytes.</param>
    /// <param name="target">The output row, starting before the filtered bytes.</param>
    /// <param name="above">The available prefix of the previous output row, or empty.</param>
    /// <param name="stride">The byte distance to the preceding pixel.</param>
    /// <param name="allowUnknownFilters">Whether unknown tags mark unfiltered bytes.</param>
    /// <param name="cancellationToken">Cancels between portions of a wide row.</param>
    /// <exception cref="InvalidDataException">The row tag is undefined and unknown tags are not allowed.</exception>
    internal static void Decode(ReadOnlySpan<byte> tagged, Span<byte> target, ReadOnlySpan<byte> above, int stride, bool allowUnknownFilters, CancellationToken cancellationToken)
    {
        var filter = tagged[0];
        if (filter > PngWriteFilters.Paeth)
        {
            if (!allowUnknownFilters)
            {
                throw new InvalidDataException("Unknown PNG scanline filter.");
            }

            filter = 0;
        }

        var source = tagged[1..];
        if (filter == PngWriteFilters.Up)
        {
            RestoreUp(source, target, above, cancellationToken);
            return;
        }

        RestoreWithLeft(filter, source, target, above, stride, cancellationToken);
    }

    /// <summary>Adds the previous row while moving each group of bytes directly into its output location.</summary>
    /// <param name="source">The bytes after the row tag.</param>
    /// <param name="target">The earlier output row.</param>
    /// <param name="above">The previous output row, or empty.</param>
    /// <param name="cancellationToken">Cancels between portions of a wide row.</param>
    private static void RestoreUp(ReadOnlySpan<byte> source, Span<byte> target, ReadOnlySpan<byte> above, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(PdfPredictorLayout.RecoveryChunkBytes, source.Length);
            if (above.IsEmpty)
            {
                source[..length].CopyTo(target);
            }
            else
            {
                PngFilters.UpTo(source[..length], above[..length], target[..length], Vector128.IsHardwareAccelerated);
                above = above[length..];
            }

            source = source[length..];
            target = target[length..];
        }
    }

    /// <summary>Compacts a row and restores its dependent filter using already reconstructed left samples.</summary>
    /// <param name="filter">The validated filter tag, other than Up.</param>
    /// <param name="source">The bytes after the row tag.</param>
    /// <param name="target">The earlier output row.</param>
    /// <param name="above">The previous output row, or empty.</param>
    /// <param name="stride">The byte distance to the preceding pixel.</param>
    /// <param name="cancellationToken">Cancels between portions of a wide row.</param>
    private static void RestoreWithLeft(byte filter, ReadOnlySpan<byte> source, Span<byte> target, ReadOnlySpan<byte> above, int stride, CancellationToken cancellationToken)
    {
        var chunkLength = PdfPredictorLayout.RecoveryChunkBytes;
        if (source.Length > chunkLength && stride < chunkLength)
        {
            chunkLength -= chunkLength % stride;
        }

        var end = Math.Min(source.Length, chunkLength);
        source[..end].CopyTo(target);
        PngFilters.Undo(filter, target[..end], above.IsEmpty ? above : above[..end], stride);
        while (end < source.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = end;
            end += Math.Min(chunkLength, source.Length - end);
            source[start..end].CopyTo(target[start..end]);
            if (filter != 0)
            {
                PngFilters.UndoFollowing(filter, target[..end], above.IsEmpty ? above : above[..end], stride, start);
            }
        }
    }
}
