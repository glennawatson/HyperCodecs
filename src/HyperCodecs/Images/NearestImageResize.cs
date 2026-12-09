// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>Resamples a packed image without filtering its samples.</summary>
internal static class NearestImageResize
{
    /// <summary>Selects a source pixel for each output pixel.</summary>
    /// <param name="source">The original raster.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <returns>The new raster.</returns>
    internal static RedGreenBlueAlphaImage Resize(RedGreenBlueAlphaImage source, ImageSize size, CancellationToken cancellationToken)
    {
        var output = GC.AllocateUninitializedArray<byte>(size.RedGreenBlueAlphaByteCount);
        var input = MemoryMarshal.Cast<byte, uint>(source.Pixels.Span);
        var destination = MemoryMarshal.Cast<byte, uint>(output.AsSpan());
        var previous = -1;
        var horizontal = new NearestAxis(source.Size.Width, size.Width);
        var vertical = new NearestAxis(source.Size.Height, size.Height);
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

            CopyRow(input.Slice(sourceRow * source.Size.Width, source.Size.Width), row, horizontal);
            previous = sourceRow;
        }

        return new(size, output);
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
