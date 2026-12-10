// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Averages premultiplied pixels over a box in place with running sums, so the cost per pixel does not grow with the box.
/// Near an edge only the pixels inside are averaged.
/// </summary>
internal static class BoxPasses
{
    /// <summary>Replaces every pixel with the average of its box.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="reach">The box.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Average(Span<byte> pixels, ImageBufferLayout layout, BoxReach reach, CancellationToken cancellationToken)
    {
        var (width, height) = layout.Size;
        var rowBytes = width * FramePixel.Bytes;

        // A row's sums are taken away once it leaves the box, after it has been overwritten, so the last Before + 1 originals are kept.
        var kept = Math.Min(height, reach.Before + 1);
        var originals = ArrayPool<byte>.Shared.Rent(Math.Max(1, checked(kept * rowBytes)));
        var sums = ArrayPool<int>.Shared.Rent(Math.Max(1, checked(rowBytes + rowBytes)));
        var scales = ArrayPool<float>.Shared.Rent(Math.Max(1, width));
        try
        {
            var columnScales = scales.AsSpan(0, width);
            for (var x = 0; x < width; x++)
            {
                columnScales[x] = 1F / reach.Covered(x, width);
            }

            Run(pixels, layout, new(reach, kept, originals.AsSpan(0, kept * rowBytes), sums.AsSpan(0, rowBytes + rowBytes), columnScales), cancellationToken);
        }
        finally
        {
            ArrayPool<float>.Shared.Return(scales);
            ArrayPool<int>.Shared.Return(sums);
            ArrayPool<byte>.Shared.Return(originals);
        }
    }

    /// <summary>Slides the box down the image, adding each row as it enters and taking it away as it leaves.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="work">The box and its working memory.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Run(Span<byte> pixels, ImageBufferLayout layout, in BoxWork work, CancellationToken cancellationToken)
    {
        var height = layout.Size.Height;
        var reach = work.Reach;
        var rowBytes = work.ColumnScales.Length * FramePixel.Bytes;
        var totals = work.Sums[..rowBytes];
        var row = work.Sums[rowBytes..];
        totals.Clear();
        for (var line = 0; line <= Math.Min(height - 1, reach.After); line++)
        {
            BoxRows.SumAcross(FrameLayout.Row(pixels, layout, line), reach, row);
            BoxRows.Add(totals, row);
        }

        for (var line = 0; line < height; line++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = FrameLayout.Row(pixels, layout, line);
            target.CopyTo(work.Originals.Slice(line % work.Kept * rowBytes, rowBytes));
            BoxRows.Average(totals, work.ColumnScales, 1F / reach.Covered(line, height), target);

            var entering = line + 1 + reach.After;
            if (entering < height)
            {
                BoxRows.SumAcross(FrameLayout.Row(pixels, layout, entering), reach, row);
                BoxRows.Add(totals, row);
            }

            var leaving = line - reach.Before;
            if (leaving < 0)
            {
                continue;
            }

            BoxRows.SumAcross(work.Originals.Slice(leaving % work.Kept * rowBytes, rowBytes), reach, row);
            BoxRows.Subtract(totals, row);
        }
    }
}
