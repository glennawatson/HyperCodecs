// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Video.Av1;

/// <summary>Copies a whole-pixel reference rectangle with edge extension.</summary>
internal static class Av1IntegerPrediction
{
    /// <summary>Writes integer-pel AV1 prediction with bulk copies and edge fills.</summary>
    /// <param name="source">The stored reference luma.</param>
    /// <param name="target">The new luma plane.</param>
    /// <param name="size">The shared reference and destination dimensions.</param>
    /// <param name="motion">The displacement from destination to reference samples.</param>
    /// <param name="cancellationToken">Cancels between rows of a translated picture.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> target, ImageSize size, Av1MotionVector motion, CancellationToken cancellationToken)
    {
        if (motion == default)
        {
            source.CopyTo(target);
            return;
        }

        var left = Math.Clamp(-motion.X, 0, size.Width);
        var start = Math.Clamp(motion.X, 0, size.Width);
        var count = size.Width - Math.Max(left, start);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceRow = Math.Clamp(row + motion.Y, 0, size.Height - 1);
            var input = source.Slice(sourceRow * size.Width, size.Width);
            var output = target.Slice(row * size.Width, size.Width);
            output[..left].Fill(input[0]);
            input.Slice(start, count).CopyTo(output[left..]);
            output[(left + count)..].Fill(input[^1]);
        }
    }
}
