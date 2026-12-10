// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Blurs premultiplied pixels in place with three box averages across and three down, as Filter Effects 9.14 allows for a Gaussian of
/// a standard deviation of 2 or more. Values stay as floats between the passes, and every pass uses a running sum, so the cost per pixel
/// does not grow with the deviation. Each result row is written once every row it covers has been read.
/// </summary>
internal static class GaussianBoxPasses
{
    /// <summary>Blurs the pixels, or with an amount, sharpens them against the blur.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="finish">The boxes, and for sharpening the amount and a working row.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Run(Span<byte> pixels, ImageBufferLayout layout, in GaussianFinish finish, CancellationToken cancellationToken)
    {
        var (width, height) = layout.Size;
        var rowFloats = width * FramePixel.Bytes;
        var (first, second, third) = finish.Boxes;
        var scratch = ArrayPool<float>.Shared.Rent(Math.Max(1, checked(rowFloats + rowFloats)));
        var top = new BoxStage(first, height, rowFloats);
        var middle = new BoxStage(second, height, rowFloats);
        var bottom = new BoxStage(third, height, rowFloats);
        try
        {
            var one = scratch.AsSpan(0, rowFloats);
            var two = scratch.AsSpan(rowFloats, rowFloats);
            for (var row = 0; row < height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ResampleRows.Widen(FrameLayout.Row(pixels, layout, row), one);
                FloatBoxRows.Across(one, first, two);
                FloatBoxRows.Across(two, second, one);
                FloatBoxRows.Across(one, third, top.Slot(row));
                top.Add(row);
                Drain(new(pixels, layout, finish), ref top, ref middle, ref bottom);
            }
        }
        finally
        {
            bottom.Dispose();
            middle.Dispose();
            top.Dispose();
            ArrayPool<float>.Shared.Return(scratch);
        }
    }

    /// <summary>Passes every row that is ready down through the stages.</summary>
    /// <param name="target">The pixels and what to do with each finished row.</param>
    /// <param name="top">The first stage.</param>
    /// <param name="middle">The second stage.</param>
    /// <param name="bottom">The last stage.</param>
    private static void Drain(in GaussianTarget target, ref BoxStage top, ref BoxStage middle, ref BoxStage bottom)
    {
        while (top.TryNext(out var row, out var scale))
        {
            ResampleRows.Scale(top.Total, scale, middle.Slot(row));
            top.Advance();
            middle.Add(row);
            while (middle.TryNext(out var lower, out var lowerScale))
            {
                ResampleRows.Scale(middle.Total, lowerScale, bottom.Slot(lower));
                middle.Advance();
                bottom.Add(lower);
                Finish(target, ref bottom);
            }
        }
    }

    /// <summary>Rounds every finished row back into the pixels, or sharpens the pixels against it.</summary>
    /// <param name="target">The pixels and what to do with each finished row.</param>
    /// <param name="bottom">The last stage.</param>
    private static void Finish(in GaussianTarget target, ref BoxStage bottom)
    {
        var finish = target.Finish;
        while (bottom.TryNext(out var row, out var scale))
        {
            var pixels = FrameLayout.Row(target.Pixels, target.Layout, row);
            if (finish.Blurred.IsEmpty)
            {
                ResampleRows.Narrow(new(bottom.Total, scale, default), pixels);
            }
            else
            {
                ResampleRows.Narrow(new(bottom.Total, scale, default), finish.Blurred);
                SharpenRows.Apply(pixels, finish.Blurred, finish.Amount);
            }

            bottom.Advance();
        }
    }
}
