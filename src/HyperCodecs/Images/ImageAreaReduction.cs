// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Reduces complete and partial source blocks to one destination pixel each.</summary>
internal static class ImageAreaReduction
{
    /// <summary>Validates caller-owned buffers before starting a reduction.</summary>
    /// <param name="pixels">The tightly packed input.</param>
    /// <param name="destination">Receives the reduced samples.</param>
    /// <param name="plan">The source and reduced dimensions.</param>
    /// <param name="cancellationToken">Cancels block processing.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, Span<byte> destination, ImageAreaPlan plan, CancellationToken cancellationToken)
    {
        var length = plan.DestinationBytes;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, plan.SourceBytes, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        Run(pixels, destination[..length], plan, cancellationToken);
    }

    /// <summary>Runs reduction with the validated dimensions and packed layout.</summary>
    /// <param name="source">The tightly packed input.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="plan">The source and reduced dimensions.</param>
    /// <param name="cancellationToken">Cancels block processing.</param>
    internal static void Run(ReadOnlySpan<byte> source, Span<byte> destination, ImageAreaPlan plan, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.Destination == plan.Source)
        {
            source.CopyTo(destination);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(source.Overlaps(destination), true, nameof(destination));
        if (plan.Step == ImageAreaHalfReduction.Step && plan.Filter is ImageAreaFilter.ByteGray or ImageAreaFilter.BytePacked or ImageAreaFilter.ByteRedGreenBlueAlpha)
        {
            ImageAreaHalfReduction.Run(source, destination, plan, cancellationToken);
            return;
        }

        var sourceStride = plan.SourceStride;
        var destinationStride = plan.DestinationStride;
        for (var y = 0; y < plan.Destination.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var top = y * plan.Step;
            var height = Math.Min(plan.Step, plan.Source.Height - top);
            ReduceRow(source.Slice(top * sourceStride, height * sourceStride), destination.Slice(y * destinationStride, destinationStride), height, plan, cancellationToken);
        }
    }

    /// <summary>Processes one row of destination blocks without intermediate pixel storage.</summary>
    /// <param name="rows">The contributing packed source rows.</param>
    /// <param name="destination">The destination row.</param>
    /// <param name="height">The source row count in each block.</param>
    /// <param name="plan">The dimensions, block spacing and channel layout.</param>
    /// <param name="cancellationToken">Cancels long reductions.</param>
    private static void ReduceRow(ReadOnlySpan<byte> rows, Span<byte> destination, int height, ImageAreaPlan plan, CancellationToken cancellationToken)
    {
        for (var x = 0; x < plan.Destination.Width; x++)
        {
            var left = x * plan.Step;
            var width = Math.Min(plan.Step, plan.Source.Width - left);
            var block = new ImageAreaBlock(width, height, plan.SourceStride);
            var samples = rows[(left * plan.ChannelCount)..];
            var output = destination.Slice(x * plan.ChannelCount, plan.ChannelCount);
            ReduceBlock(samples, output, block, plan.Filter, cancellationToken);
        }
    }

    /// <summary>Applies the selected sample arithmetic to one block.</summary>
    /// <param name="source">The source at the block's first pixel.</param>
    /// <param name="output">The reduced pixel.</param>
    /// <param name="block">The block dimensions and source stride.</param>
    /// <param name="filter">The reduction filter.</param>
    /// <param name="cancellationToken">Cancels reading large blocks.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ReduceBlock(ReadOnlySpan<byte> source, Span<byte> output, ImageAreaBlock block, ImageAreaFilter filter, CancellationToken cancellationToken)
    {
        switch (filter)
        {
            case ImageAreaFilter.ByteGray or ImageAreaFilter.LinearGray:
            {
                output[0] = ImageAreaGray.Reduce(source, block, filter == ImageAreaFilter.ByteGray, cancellationToken);
                break;
            }

            case ImageAreaFilter.BytePacked or ImageAreaFilter.ByteRedGreenBlueAlpha:
            {
                ImageAreaEncodedColor.Reduce(source, output, block, filter == ImageAreaFilter.ByteRedGreenBlueAlpha, cancellationToken);
                break;
            }

            default:
            {
                ImageAreaColor.Reduce(source, output, block, filter == ImageAreaFilter.LinearPremultiplied, cancellationToken);
                break;
            }
        }
    }
}
