// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Expands sample grids and converts them to eight-bit component planes.</summary>
internal static class JpegLosslessPixels
{
    /// <summary>Writes the restored raw samples of one component to an interleaved row.</summary>
    /// <param name="source">The reconstructed component row.</param>
    /// <param name="target">The output, starting at this component's first pixel.</param>
    /// <param name="step">The number of components in an output pixel.</param>
    /// <param name="transform">The number of low bits omitted by the encoder.</param>
    /// <param name="maximum">The maximum value at the original precision.</param>
    /// <exception cref="InvalidDataException">A reconstructed sample exceeds the frame precision.</exception>
    internal static void CopyRaw(ReadOnlySpan<ushort> source, Span<ushort> target, int step, int transform, int maximum)
    {
        var reducedMaximum = maximum >> transform;
        for (var index = 0; index < source.Length; index++)
        {
            var sample = source[index];
            if (sample > reducedMaximum)
            {
                throw new InvalidDataException("JPEG lossless sample exceeds the frame precision.");
            }

            target[index * step] = (ushort)(sample << transform);
        }
    }

    /// <summary>Restores the point transform and writes each output row at full sampling.</summary>
    /// <param name="source">The component's reconstructed samples.</param>
    /// <param name="target">The component's full-resolution output plane.</param>
    /// <param name="stride">The number of reconstructed samples per stored row.</param>
    /// <param name="size">The full output dimensions.</param>
    /// <param name="scale">The precision and spatial sampling conversion.</param>
    /// <param name="cancellationToken">Cancels row expansion.</param>
    internal static void Expand(
        ReadOnlySpan<ushort> source,
        Span<byte> target,
        int stride,
        ImageSize size,
        JpegLosslessScale scale,
        CancellationToken cancellationToken)
    {
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = source[(((y * scale.ComponentSampling.Height) / scale.FrameSampling.Height) * stride)..];
            ExpandRow(row, target.Slice(y * size.Width, size.Width), scale);
        }
    }

    /// <summary>Expands horizontally and scales each component sample to the output range.</summary>
    /// <param name="source">The reconstructed component row.</param>
    /// <param name="target">The expanded component row.</param>
    /// <param name="scale">The precision and spatial sampling conversion.</param>
    /// <exception cref="InvalidDataException">A reconstructed sample exceeds the frame precision.</exception>
    private static void ExpandRow(ReadOnlySpan<ushort> source, Span<byte> target, JpegLosslessScale scale)
    {
        var (component, frame, transform, maximum) = scale;
        var limit = maximum >> transform;
        for (var x = 0; x < target.Length; x++)
        {
            var transformed = source[(x * component.Width) / frame.Width];
            if (transformed > limit)
            {
                throw new InvalidDataException("JPEG lossless sample exceeds the frame precision.");
            }

            target[x] = (byte)((((transformed << transform) * byte.MaxValue) + (maximum >> 1)) / maximum);
        }
    }
}
