// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>Resamples a packed image without filtering its samples.</summary>
internal static class NearestImageResize
{
    /// <summary>Selects a source pixel for each output pixel.</summary>
    /// <param name="pixels">The checked source pixels.</param>
    /// <param name="source">The source size.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="output">The checked, separate output.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    internal static void Resize(ReadOnlySpan<byte> pixels, ImageSize source, ImageSize size, Span<byte> output, CancellationToken cancellationToken)
    {
        var input = MemoryMarshal.Cast<byte, uint>(pixels);
        var destination = MemoryMarshal.Cast<byte, uint>(output);
        var previous = -1;
        var horizontal = new NearestAxis(source.Width, size.Width);
        var vertical = new NearestAxis(source.Height, size.Height);
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceRow = vertical.SourceIndex(y);
            var index = y * size.Width;
            var row = destination.Slice(index, size.Width);
            if (sourceRow == previous)
            {
                destination.Slice(index - size.Width, size.Width).CopyTo(row);
                continue;
            }

            CopyRow(input.Slice(sourceRow * source.Width, source.Width), row, horizontal);
            previous = sourceRow;
        }
    }

    /// <summary>Samples a single row using its pixel-centre mapping.</summary>
    /// <param name="source">The source row.</param>
    /// <param name="destination">The destination row.</param>
    /// <param name="scale">The mapping from output to source columns.</param>
    private static void CopyRow(ReadOnlySpan<uint> source, Span<uint> destination, NearestAxis scale)
    {
        if (source.Length == destination.Length)
        {
            source.CopyTo(destination);
            return;
        }

        const int Twice = 2;
        var denominator = Twice * scale.OutputLength;
        var index = Math.DivRem(scale.SourceLength, denominator, out var fraction);
        var step = Math.DivRem(Twice * scale.SourceLength, denominator, out var stepFraction);
        for (var x = 0; x < destination.Length; x++)
        {
            destination[x] = source[index];
            index += step;
            fraction += stepFraction;

            // Carry the fractional part of the next source pixel centre without a division per pixel.
            if (fraction < denominator)
            {
                continue;
            }

            fraction -= denominator;
            index++;
        }
    }

    /// <summary>The dimensions of one nearest-neighbour sampling axis.</summary>
    /// <param name="SourceLength">The source dimension.</param>
    /// <param name="OutputLength">The output dimension.</param>
    private readonly record struct NearestAxis(int SourceLength, int OutputLength)
    {
        /// <summary>Converts a pixel centre to its nearest source index, breaking exact ties toward the higher index.</summary>
        /// <param name="offset">The output pixel index.</param>
        /// <returns>The source pixel index.</returns>
        internal int SourceIndex(int offset)
        {
            const int Twice = 2;
            return (int)((((Twice * (long)offset) + 1) * SourceLength) / (Twice * (long)OutputLength));
        }
    }
}
