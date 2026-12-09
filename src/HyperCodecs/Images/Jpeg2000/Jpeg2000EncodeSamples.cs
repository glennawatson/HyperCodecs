// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Extracts level-shifted component planes without an intermediate raster.</summary>
internal static class Jpeg2000EncodeSamples
{
    /// <summary>The unsigned eight-bit center specified by Annex G.1.</summary>
    private const short Midpoint = 0x80;

    /// <summary>Extracts one tile channel and obtains its highest nonzero magnitude bit.</summary>
    /// <param name="source">The packed input starting at the tile's upper-left pixel.</param>
    /// <param name="component">The zero-based RGBA channel.</param>
    /// <param name="tile">The clipped size and full raster stride.</param>
    /// <param name="values">The padded coefficient plane.</param>
    /// <param name="token">Cancels between rows.</param>
    /// <returns>The bitwise OR of coefficient magnitudes.</returns>
    internal static int Read(ReadOnlySpan<byte> source, int component, Jpeg2000EncoderTile tile, Span<short> values, CancellationToken token)
    {
        var stride = tile.Width + Jpeg2000EncodeBlock.Border;
        var rowBytes = tile.Width * ImageSize.PixelBytes;
        var magnitudes = 0;
        for (var row = 0; row < tile.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var target = values.Slice(((row + 1) * stride) + 1, tile.Width);
            ReadRow(source.Slice(row * tile.RowBytes, rowBytes), component, target);
            magnitudes |= (ushort)ToSignedMagnitude(target, target);
        }

        return magnitudes;
    }

    /// <summary>Extracts level-shifted samples into the tightly packed wavelet workspace.</summary>
    /// <param name="source">The source pixels beginning at the tile's top left.</param>
    /// <param name="component">The input channel index.</param>
    /// <param name="tile">The tile size and source stride.</param>
    /// <param name="plane">The tightly packed coefficient plane.</param>
    /// <param name="token">Cancels between rows.</param>
    internal static void ReadPlane(ReadOnlySpan<byte> source, int component, Jpeg2000EncoderTile tile, Span<short> plane, CancellationToken token)
    {
        var rowBytes = tile.Width * ImageSize.PixelBytes;
        for (var row = 0; row < tile.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            ReadRow(source.Slice(row * tile.RowBytes, rowBytes), component, plane.Slice(row * tile.Width, tile.Width));
        }
    }

    /// <summary>Copies a subband into padded block storage and finds its significant magnitude bits.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The plane in packed subband order.</param>
    /// <param name="stride">The distance between plane rows.</param>
    /// <param name="band">The rectangle of the band.</param>
    /// <param name="target">The padded block workspace.</param>
    /// <returns>The bitwise OR of the absolute coefficient values.</returns>
    internal static T ReadBand<T>(ReadOnlySpan<T> source, int stride, in Jpeg2000TileBand band, Span<T> target)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var sourceOffset = (band.Top * stride) + band.Left;
        var targetStride = band.Width + Jpeg2000EncodeBlock.Border;
        var magnitude = T.Zero;
        for (var row = 0; row < band.Height; row++)
        {
            var values = source.Slice(sourceOffset + (row * stride), band.Width);
            magnitude |= ToSignedMagnitude(values, target.Slice(((row + 1) * targetStride) + 1, band.Width));
        }

        return magnitude;
    }

    /// <summary>Stores the sign and magnitude once so every coding pass can test magnitude bits directly.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="values">The row of signed coefficients.</param>
    /// <param name="target">Receives the sign-magnitude words; it may be the same row.</param>
    /// <returns>The bitwise OR of their magnitudes.</returns>
    private static T ToSignedMagnitude<T>(ReadOnlySpan<T> values, Span<T> target)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var done = 0;
        var all = Vector128<T>.Zero;
        if (Vector128.IsHardwareAccelerated)
        {
            var sign = Vector128.Create(T.MinValue);
            for (; done <= values.Length - Vector128<T>.Count; done += Vector128<T>.Count)
            {
                var samples = Vector128.LoadUnsafe(in values[done]);
                var magnitudes = Vector128.Abs(samples);
                (magnitudes | (samples & sign)).StoreUnsafe(ref target[done]);
                all |= magnitudes;
            }
        }

        var combined = HorizontalOr(all);
        for (; done < values.Length; done++)
        {
            var sample = values[done];
            var magnitude = T.Abs(sample);
            combined |= magnitude;
            target[done] = magnitude | (sample & T.MinValue);
        }

        return combined;
    }

    /// <summary>Extracts a channel and level-shifts using a byte-order-safe scalar tail.</summary>
    /// <param name="source">One packed row.</param>
    /// <param name="component">The RGBA channel.</param>
    /// <param name="values">The signed coefficient row.</param>
    private static void ReadRow(ReadOnlySpan<byte> source, int component, Span<short> values)
    {
        var pixels = 0;
        if (Jpeg2000ByteOrder.UsesVectors(BitConverter.IsLittleEndian, Vector128.IsHardwareAccelerated))
        {
            pixels = ReadVectors(MemoryMarshal.Cast<byte, uint>(source), component * Jpeg2000SamplePrecision.ByteBits, values);
        }

        for (; pixels < values.Length; pixels++)
        {
            var value = (short)(source[(pixels * ImageSize.PixelBytes) + component] - Midpoint);
            values[pixels] = value;
        }
    }

    /// <summary>Extracts eight RGBA samples in parallel before narrowing to signed coefficients.</summary>
    /// <param name="source">The RGBA values in little-endian order.</param>
    /// <param name="shift">The selected channel's bit offset.</param>
    /// <param name="values">The level-shifted coefficients.</param>
    /// <returns>The number of input pixels consumed.</returns>
    private static int ReadVectors(ReadOnlySpan<uint> source, int shift, Span<short> values)
    {
        var mask = Vector128.Create((uint)byte.MaxValue);
        var midpoint = Vector128.Create(Midpoint);
        var pixels = 0;
        for (; pixels <= values.Length - Vector128<short>.Count; pixels += Vector128<short>.Count)
        {
            var low = (Vector128.LoadUnsafe(in source[pixels]) >> shift) & mask;
            var high = (Vector128.LoadUnsafe(in source[pixels + Vector128<uint>.Count]) >> shift) & mask;
            var shifted = Vector128.Narrow(low.AsInt32(), high.AsInt32()) - midpoint;
            shifted.StoreUnsafe(ref values[pixels]);
        }

        return pixels;
    }

    /// <summary>Combines the magnitude lanes into one mask.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="values">The vector containing partial magnitude masks.</param>
    /// <returns>The combined magnitude mask.</returns>
    private static T HorizontalOr<T>(Vector128<T> values)
        where T : unmanaged, IBinaryInteger<T>
    {
        const int WordBits = 16;
        const int DoubleWordBits = 32;
        var halves = values.AsUInt64();
        var result = halves.GetElement(0) | halves.GetElement(1);
        if (Unsafe.SizeOf<T>() < sizeof(long))
        {
            result |= result >> DoubleWordBits;
            if (Unsafe.SizeOf<T>() == sizeof(short))
            {
                result |= result >> WordBits;
            }
        }

        return T.CreateTruncating(result);
    }
}
