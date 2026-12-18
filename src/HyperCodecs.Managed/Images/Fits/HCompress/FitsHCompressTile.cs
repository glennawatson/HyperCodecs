// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Converts between FITS HCOMPRESS_1 tile payloads and integer samples.</summary>
internal static class FitsHCompressTile
{
    /// <summary>Decodes one bounded tile using the coefficient geometry from the FITS table.</summary>
    /// <param name="payload">The complete compressed tile.</param>
    /// <param name="output">The exact output tile bytes.</param>
    /// <param name="size">The clipped spatial size.</param>
    /// <param name="sampleBytes">The FITS integer width.</param>
    /// <param name="native">Whether to keep native sample byte order.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The transformed values do not fit the declared representation.</exception>
    internal static void Decode(ReadOnlySpan<byte> payload, Span<byte> output, ImageSize size, int sampleBytes, bool native, CancellationToken token)
    {
        var header = FitsHCompressHeader.Read(payload, size);
        var count = output.Length / sampleBytes;
        var values = ArrayPool<long>.Shared.Rent(FitsTileHeader.BoundedLength(count, sizeof(ushort)));
        byte[]? masks = null;
        try
        {
            Span<FitsHCompressQuadrant> quadrants = stackalloc FitsHCompressQuadrant[FitsHCompressQuadrant.Count];
            FitsHCompressGeometry.Quadrants(size, quadrants);
            var tree = LeafGrid(quadrants[0]);
            masks = ArrayPool<byte>.Shared.Rent(tree.Width * tree.Height);
            var coefficients = values.AsSpan(0, count);
            coefficients.Clear();
            FitsHCompressBitplanes.Read(payload[FitsHCompressHeader.Size..], coefficients, quadrants, header, masks, token);
            var quantized = header.Scale > 1;
            if (quantized)
            {
                Dequantize(coefficients, header.Scale, token);
            }

            FitsHTransform.Inverse(coefficients, values.AsSpan(count, count), size, quantized, token);
            Store(coefficients, output, sampleBytes, quantized);
            if (!native)
            {
                FitsSampleStorage.Copy(output, output, sampleBytes);
            }
        }
        catch (OverflowException exception)
        {
            throw new InvalidDataException("A FITS HCOMPRESS sample or coefficient is outside the declared range.", exception);
        }
        finally
        {
            ArrayPool<long>.Shared.Return(values);
            if (masks is not null)
            {
                ArrayPool<byte>.Shared.Return(masks);
            }
        }
    }

    /// <summary>Writes an HCOMPRESS tile directly into the pooled FITS heap.</summary>
    /// <param name="source">The native samples.</param>
    /// <param name="size">The clipped tile geometry.</param>
    /// <param name="sampleBytes">The integer sample width.</param>
    /// <param name="scale">The absolute coefficient quantization step, or zero for lossless.</param>
    /// <param name="heap">The heap buffer owned by the table writer.</param>
    /// <param name="offset">The first free heap byte.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The number of bytes appended.</returns>
    internal static int Encode(ReadOnlySpan<byte> source, ImageSize size, int sampleBytes, int scale, ref byte[]? heap, int offset, CancellationToken token)
    {
        var count = source.Length / sampleBytes;
        var values = ArrayPool<long>.Shared.Rent(FitsTileHeader.BoundedLength(count, sizeof(ushort)));
        byte[]? masks = null;
        try
        {
            var coefficients = values.AsSpan(0, count);
            var magnitudes = values.AsSpan(count, count);
            Load(source, sampleBytes, coefficients);
            FitsHTransform.Forward(coefficients, magnitudes, size, token);
            if (scale > 1)
            {
                Quantize(coefficients, scale, token);
            }

            CopyMagnitudes(coefficients, magnitudes, token);
            magnitudes[0] = 0;

            Span<FitsHCompressQuadrant> quadrants = stackalloc FitsHCompressQuadrant[FitsHCompressQuadrant.Count];
            FitsHCompressGeometry.Quadrants(size, quadrants);
            var header = FitsHCompressBitplanes.GetHeader(magnitudes, quadrants, coefficients[0], scale);
            var limit = FitsHCompressBitplanes.Bound(size, quadrants, header);
            var tree = LeafGrid(quadrants[0]);
            masks = ArrayPool<byte>.Shared.Rent(FitsHCompressTree.Workspace(tree));
            heap = FitsTileHeap.EnsureCapacity(heap, offset, limit);
            var tile = heap.AsSpan(offset, limit);
            header.Write(tile, size);
            return FitsHCompressHeader.Size + FitsHCompressBitplanes.Write(magnitudes, coefficients, quadrants, header, masks, tile[FitsHCompressHeader.Size..], token);
        }
        finally
        {
            ArrayPool<long>.Shared.Return(values);
            if (masks is not null)
            {
                ArrayPool<byte>.Shared.Return(masks);
            }
        }
    }

    /// <summary>Restores the coefficient scale before applying the non-smoothed inverse transform.</summary>
    /// <param name="coefficients">The signed quantized values.</param>
    /// <param name="scale">The positive multiplier from the tile header.</param>
    /// <param name="token">Cancels between coefficient batches.</param>
    private static void Dequantize(Span<long> coefficients, int scale, CancellationToken token)
    {
        const int Chunk = 4096;
        while (!coefficients.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(Chunk, coefficients.Length);
            foreach (ref var value in coefficients[..count])
            {
                value = checked(value * scale);
            }

            coefficients = coefficients[count..];
        }
    }

    /// <summary>Divides coefficients by the quantization step, rounding ties toward zero.</summary>
    /// <param name="coefficients">The coefficient plane, including the average value.</param>
    /// <param name="scale">The positive quantization step.</param>
    /// <param name="token">Cancels between coefficient batches.</param>
    private static void Quantize(Span<long> coefficients, int scale, CancellationToken token)
    {
        const int Chunk = 4096;
        var rounding = (scale - 1) >> 1;
        while (!coefficients.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(Chunk, coefficients.Length);
            foreach (ref var value in coefficients[..count])
            {
                value = (value >= 0 ? value + rounding : value - rounding) / scale;
            }

            coefficients = coefficients[count..];
        }
    }

    /// <summary>Gets the leaf group dimensions in a coefficient quadrant.</summary>
    /// <param name="quadrant">The coefficient rectangle.</param>
    /// <returns>The packed grid dimensions.</returns>
    private static ImageSize LeafGrid(FitsHCompressQuadrant quadrant) =>
        new(FitsHCompressGeometry.Half(quadrant.Width), FitsHCompressGeometry.Half(quadrant.Height));

    /// <summary>Widens native integer samples into the transform's full arithmetic representation.</summary>
    /// <param name="source">The native samples.</param>
    /// <param name="width">The byte width of each sample.</param>
    /// <param name="target">The transform buffer.</param>
    private static void Load(ReadOnlySpan<byte> source, int width, Span<long> target)
    {
        switch (width)
        {
            case sizeof(byte):
            {
                Widen(source, target);
                break;
            }

            case sizeof(short):
            {
                Widen(MemoryMarshal.Cast<byte, short>(source), target);
                break;
            }

            default:
            {
                Widen(MemoryMarshal.Cast<byte, int>(source), target);
                break;
            }
        }
    }

    /// <summary>Stores reconstructed samples in native byte order while checking their range.</summary>
    /// <param name="source">The reconstructed integer samples.</param>
    /// <param name="target">The native byte output.</param>
    /// <param name="width">The sample width.</param>
    /// <param name="quantized">Whether lossy reconstruction may overshoot the sample range.</param>
    private static void Store(ReadOnlySpan<long> source, Span<byte> target, int width, bool quantized)
    {
        switch (width)
        {
            case sizeof(byte):
            {
                Narrow(source, target, quantized);
                break;
            }

            case sizeof(short):
            {
                Narrow(source, MemoryMarshal.Cast<byte, short>(target), quantized);
                break;
            }

            default:
            {
                Narrow(source, MemoryMarshal.Cast<byte, int>(target), quantized);
                break;
            }
        }
    }

    /// <summary>Widens a native span without losing its signedness.</summary>
    /// <typeparam name="T">The FITS sample type.</typeparam>
    /// <param name="source">The native samples.</param>
    /// <param name="destination">The wide coefficient buffer.</param>
    private static void Widen<T>(ReadOnlySpan<T> source, Span<long> destination)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var index = 0; index < source.Length; index++)
        {
            destination[index] = long.CreateChecked(source[index]);
        }
    }

    /// <summary>Checks and narrows the exact reconstructed sample values.</summary>
    /// <typeparam name="T">The FITS sample type.</typeparam>
    /// <param name="source">The wide reconstructed values.</param>
    /// <param name="destination">The native samples.</param>
    /// <param name="quantized">Whether to clamp slight overshoots of the sample range.</param>
    private static void Narrow<T>(ReadOnlySpan<long> source, Span<T> destination, bool quantized)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (quantized)
        {
            for (var index = 0; index < source.Length; index++)
            {
                destination[index] = T.CreateSaturating(source[index]);
            }

            return;
        }

        for (var index = 0; index < source.Length; index++)
        {
            destination[index] = T.CreateChecked(source[index]);
        }
    }

    /// <summary>Computes absolute values once instead of recomputing them for each bitplane.</summary>
    /// <param name="source">The signed coefficients.</param>
    /// <param name="target">The magnitude workspace.</param>
    /// <param name="token">Cancels between batches.</param>
    private static void CopyMagnitudes(ReadOnlySpan<long> source, Span<long> target, CancellationToken token)
    {
        if (Vector.IsHardwareAccelerated)
        {
            var lanes = Vector<long>.Count;
            var index = 0;
            for (; index <= source.Length - lanes; index += lanes)
            {
                Vector.Abs(new Vector<long>(source[index..])).CopyTo(target[index..]);
            }

            source = source[index..];
            target = target[index..];
        }

        token.ThrowIfCancellationRequested();
        for (var index = 0; index < source.Length; index++)
        {
            target[index] = Math.Abs(source[index]);
        }
    }
}
