// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Transfers between visible planes and the full macroblock surfaces used for prediction.</summary>
internal static class H263PicturePlanes
{
    /// <summary>Extends a source picture to complete macroblocks by repeating its right and bottom samples.</summary>
    /// <param name="source">The caller's visible picture.</param>
    /// <param name="target">The larger coded surface.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Pad(VideoFrame source, VideoFrame target, CancellationToken cancellationToken)
    {
        PadPlane(source.Y, target.Y, source.Width, target.Width, cancellationToken);
        PadPlane(source.U, target.U, source.ChromaWidth, target.ChromaWidth, cancellationToken);
        PadPlane(source.V, target.V, source.ChromaWidth, target.ChromaWidth, cancellationToken);
    }

    /// <summary>Copies the visible samples, cropping any right and bottom padding.</summary>
    /// <param name="source">The reconstructed picture including any padding.</param>
    /// <param name="target">The visible output picture.</param>
    /// <param name="cancellationToken">Cancels between cropped rows.</param>
    internal static void CopyVisible(VideoFrame source, VideoFrame target, CancellationToken cancellationToken)
    {
        CopyPlane(source.Y, target.Y, source.Width, target.Width, cancellationToken);
        CopyPlane(source.U, target.U, source.ChromaWidth, target.ChromaWidth, cancellationToken);
        CopyPlane(source.V, target.V, source.ChromaWidth, target.ChromaWidth, cancellationToken);
    }

    /// <summary>Checks whether a prediction with zero motion already reproduces the entire visible picture.</summary>
    /// <param name="source">The visible picture to encode.</param>
    /// <param name="reference">The previous reconstructed picture including padding.</param>
    /// <param name="cancellationToken">Cancels between cropped rows.</param>
    /// <returns>Whether the visible samples match.</returns>
    internal static bool MatchesVisible(VideoFrame source, VideoFrame reference, CancellationToken cancellationToken) =>
        PlaneMatches(source.Y, reference.Y, source.Width, reference.Width, cancellationToken)
        && PlaneMatches(source.U, reference.U, source.ChromaWidth, reference.ChromaWidth, cancellationToken)
        && PlaneMatches(source.V, reference.V, source.ChromaWidth, reference.ChromaWidth, cancellationToken);

    /// <summary>Compares a packed visible plane against a potentially padded one.</summary>
    /// <param name="source">The visible samples.</param>
    /// <param name="reference">The reference samples including any padding.</param>
    /// <param name="width">The visible row length.</param>
    /// <param name="stride">The coded row length.</param>
    /// <param name="cancellationToken">Cancels between cropped rows.</param>
    /// <returns>Whether every visible sample matches.</returns>
    private static bool PlaneMatches(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, int width, int stride, CancellationToken cancellationToken)
    {
        if (width == stride)
        {
            return source.SequenceEqual(reference[..source.Length]);
        }

        var referenceOffset = 0;
        for (var offset = 0; offset < source.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!source.Slice(offset, width).SequenceEqual(reference.Slice(referenceOffset, width)))
            {
                return false;
            }

            referenceOffset += stride;
        }

        return true;
    }

    /// <summary>Extends one component plane to a complete macroblock grid.</summary>
    /// <param name="source">The visible samples.</param>
    /// <param name="target">The entire coded plane.</param>
    /// <param name="width">The visible row length.</param>
    /// <param name="stride">The coded row length.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void PadPlane(ReadOnlySpan<byte> source, Span<byte> target, int width, int stride, CancellationToken cancellationToken)
    {
        var targetOffset = 0;
        for (var offset = 0; offset < source.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = source.Slice(offset, width);
            var codedRow = target.Slice(targetOffset, stride);
            row.CopyTo(codedRow);
            codedRow[width..].Fill(row[^1]);
            targetOffset += stride;
        }

        var lastRow = target.Slice(targetOffset - stride, stride);
        for (; targetOffset < target.Length; targetOffset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lastRow.CopyTo(target[targetOffset..]);
        }
    }

    /// <summary>Copies packed rows without returning the padding to the caller.</summary>
    /// <param name="source">The coded plane.</param>
    /// <param name="target">The visible plane.</param>
    /// <param name="stride">The coded row length.</param>
    /// <param name="width">The visible row length.</param>
    /// <param name="cancellationToken">Cancels between cropped rows.</param>
    private static void CopyPlane(ReadOnlySpan<byte> source, Span<byte> target, int stride, int width, CancellationToken cancellationToken)
    {
        if (width == stride)
        {
            source[..target.Length].CopyTo(target);
            return;
        }

        var sourceOffset = 0;
        for (var offset = 0; offset < target.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source.Slice(sourceOffset, width).CopyTo(target[offset..]);
            sourceOffset += stride;
        }
    }
}
