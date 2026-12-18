// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Fits;

/// <summary>Handles coefficient magnitudes and the separate sign stream of HCOMPRESS_1.</summary>
internal static class FitsHCompressBitplanes
{
    /// <summary>The number of bits per packed byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The quadrant containing vertical detail.</summary>
    private const int Vertical = 2;

    /// <summary>Reads all magnitudes, then the signs of the nonzero coefficients in raster order.</summary>
    /// <param name="source">The bitstream after the tile header.</param>
    /// <param name="coefficients">The zeroed coefficient plane.</param>
    /// <param name="quadrants">The four coefficient rectangles.</param>
    /// <param name="header">The bitplane counts and signed average coefficient.</param>
    /// <param name="scratch">Temporary storage for the largest group grid.</param>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <exception cref="InvalidDataException">The magnitude or sign streams do not end as expected.</exception>
    internal static void Read(
        ReadOnlySpan<byte> source,
        Span<long> coefficients,
        ReadOnlySpan<FitsHCompressQuadrant> quadrants,
        in FitsHCompressHeader header,
        Span<byte> scratch,
        CancellationToken token)
    {
        var reader = new MostSignificantBitReader(source);
        ReadQuadrant(ref reader, coefficients, quadrants[0], header.LowPlanes, scratch, token);
        ReadQuadrant(ref reader, coefficients, quadrants[1], header.EdgePlanes, scratch, token);
        ReadQuadrant(ref reader, coefficients, quadrants[Vertical], header.EdgePlanes, scratch, token);
        ReadQuadrant(ref reader, coefficients, quadrants[^1], header.DiagonalPlanes, scratch, token);
        if (reader.Read(FitsHCompressMasks.Bits) != 0 || reader.IsOverrun || coefficients[0] != 0)
        {
            throw new InvalidDataException("The FITS HCOMPRESS magnitude terminator or average position is invalid.");
        }

        reader.Align();
        ReadSigns(ref reader, coefficients[1..], token);
        if (reader.IsOverrun || reader.BitsLeft >= ByteBits)
        {
            throw new InvalidDataException("The FITS HCOMPRESS sign stream has an invalid length.");
        }

        coefficients[0] = header.ConstantCoefficient;
    }

    /// <summary>Finds the three independent bitplane counts of the transformed magnitudes.</summary>
    /// <param name="magnitudes">The coefficient magnitudes with the average slot cleared.</param>
    /// <param name="quadrants">The four coefficient rectangles.</param>
    /// <param name="constantCoefficient">The separately stored average value.</param>
    /// <param name="scale">The absolute coefficient quantization step.</param>
    /// <returns>The prefix describing this tile.</returns>
    internal static FitsHCompressHeader GetHeader(ReadOnlySpan<long> magnitudes, ReadOnlySpan<FitsHCompressQuadrant> quadrants, long constantCoefficient, int scale) =>
        new(
            scale,
            constantCoefficient,
            PlaneCount(magnitudes, quadrants[0]),
            Math.Max(PlaneCount(magnitudes, quadrants[1]), PlaneCount(magnitudes, quadrants[Vertical])),
            PlaneCount(magnitudes, quadrants[^1]));

    /// <summary>Bounds the stream by allowing raw coding for every plane and one sign per coefficient.</summary>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="quadrants">The four coefficient rectangles.</param>
    /// <param name="header">The actual magnitudes' plane counts.</param>
    /// <returns>The required temporary output capacity including the tile header.</returns>
    internal static int Bound(ImageSize size, ReadOnlySpan<FitsHCompressQuadrant> quadrants, in FitsHCompressHeader header)
    {
        var bits = FitsHCompressMasks.Bits + RawBits(quadrants[0], header.LowPlanes) + RawBits(quadrants[1], header.EdgePlanes)
            + RawBits(quadrants[Vertical], header.EdgePlanes) + RawBits(quadrants[^1], header.DiagonalPlanes);
        var magnitudeBytes = (bits + ByteBits - 1) / ByteBits;
        var signBytes = (((long)size.Width * size.Height) + ByteBits - 1) / ByteBits;
        return checked(FitsHCompressHeader.Size + (int)(magnitudeBytes + signBytes));
    }

    /// <summary>Writes the four magnitude quadrants followed by the byte-aligned sign stream.</summary>
    /// <param name="magnitudes">The coefficient magnitudes.</param>
    /// <param name="signed">The original signed values.</param>
    /// <param name="quadrants">The four coefficient rectangles.</param>
    /// <param name="header">The description of the magnitude planes.</param>
    /// <param name="scratch">Room to build one quadtree at a time.</param>
    /// <param name="target">The bounded output bitstream without the tile header.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The number of bitstream bytes written.</returns>
    internal static int Write(
        ReadOnlySpan<long> magnitudes,
        ReadOnlySpan<long> signed,
        ReadOnlySpan<FitsHCompressQuadrant> quadrants,
        in FitsHCompressHeader header,
        Span<byte> scratch,
        Span<byte> target,
        CancellationToken token)
    {
        var writer = new MostSignificantBitWriter(target);
        WriteQuadrant(ref writer, magnitudes, quadrants[0], header.LowPlanes, scratch, token);
        WriteQuadrant(ref writer, magnitudes, quadrants[1], header.EdgePlanes, scratch, token);
        WriteQuadrant(ref writer, magnitudes, quadrants[Vertical], header.EdgePlanes, scratch, token);
        WriteQuadrant(ref writer, magnitudes, quadrants[^1], header.DiagonalPlanes, scratch, token);
        writer.Write(0, FitsHCompressMasks.Bits);
        var bytes = writer.Complete();
        return bytes + WriteSigns(signed[1..], target[bytes..], token);
    }

    /// <summary>Reconstructs one quadrant's bitplanes from most significant to least significant.</summary>
    /// <param name="reader">The tile bitstream.</param>
    /// <param name="coefficients">The current transform magnitudes.</param>
    /// <param name="area">The quadrant's extent and raster position.</param>
    /// <param name="planes">The number of encoded bitplanes.</param>
    /// <param name="scratch">The temporary leaf grid.</param>
    /// <param name="token">Cancels reading.</param>
    private static void ReadQuadrant(
        ref MostSignificantBitReader reader,
        Span<long> coefficients,
        FitsHCompressQuadrant area,
        int planes,
        Span<byte> scratch,
        CancellationToken token)
    {
        if (area.Width == 0 || area.Height == 0)
        {
            return;
        }

        var grid = new ImageSize(FitsHCompressGeometry.Half(area.Width), FitsHCompressGeometry.Half(area.Height));
        var leaves = scratch[..(grid.Width * grid.Height)];
        for (var bit = planes - 1; bit >= 0; bit--)
        {
            token.ThrowIfCancellationRequested();
            if (!FitsHCompressTree.Read(ref reader, grid, leaves, token))
            {
                continue;
            }

            FitsHCompressMasks.Apply(leaves, coefficients, area, bit, token);
        }
    }

    /// <summary>Applies one sign bit for each nonzero magnitude.</summary>
    /// <param name="reader">The byte-aligned sign stream.</param>
    /// <param name="coefficients">The magnitudes, excluding the average slot.</param>
    /// <param name="token">Cancels the sign scan.</param>
    private static void ReadSigns(ref MostSignificantBitReader reader, Span<long> coefficients, CancellationToken token)
    {
        const int Chunk = 4096;
        while (!coefficients.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(Chunk, coefficients.Length);
            foreach (ref var value in coefficients[..length])
            {
                if (value != 0 && reader.ReadBit())
                {
                    value = -value;
                }
            }

            coefficients = coefficients[length..];
        }
    }

    /// <summary>Counts the planes needed by the largest coefficient in a quadrant.</summary>
    /// <param name="values">The coefficient magnitudes.</param>
    /// <param name="area">The quadrant to scan.</param>
    /// <returns>The number of planes, possibly zero.</returns>
    private static int PlaneCount(ReadOnlySpan<long> values, FitsHCompressQuadrant area)
    {
        const int LongBits = sizeof(long) * ByteBits;
        var mask = 0L;
        for (var y = 0; y < area.Height; y++)
        {
            var start = area.Offset + (y * area.Stride);
            foreach (var value in values.Slice(start, area.Width))
            {
                mask |= value;
            }
        }

        return LongBits - BitOperations.LeadingZeroCount((ulong)mask);
    }

    /// <summary>Counts the exact raw bitplane size for a quadrant.</summary>
    /// <param name="area">The coefficient quadrant.</param>
    /// <param name="planes">The number of encoded planes.</param>
    /// <returns>The total bits, including each mode nibble.</returns>
    private static long RawBits(FitsHCompressQuadrant area, int planes) => area.Width == 0 || area.Height == 0
        ? 0
        : (((long)FitsHCompressGeometry.Half(area.Width) * FitsHCompressGeometry.Half(area.Height)) + 1) * FitsHCompressMasks.Bits * planes;

    /// <summary>Writes all bitplanes in one nonempty quadrant.</summary>
    /// <param name="writer">The tile bitstream.</param>
    /// <param name="magnitudes">The signed coefficients' magnitudes.</param>
    /// <param name="area">The active coefficient rectangle.</param>
    /// <param name="planes">The number of planes to encode.</param>
    /// <param name="scratch">Room to pack the leaves and their ancestors.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WriteQuadrant(
        scoped ref MostSignificantBitWriter writer,
        scoped ReadOnlySpan<long> magnitudes,
        FitsHCompressQuadrant area,
        int planes,
        scoped Span<byte> scratch,
        CancellationToken token)
    {
        if (area.Width == 0 || area.Height == 0)
        {
            return;
        }

        var grid = new ImageSize(FitsHCompressGeometry.Half(area.Width), FitsHCompressGeometry.Half(area.Height));
        var leaves = scratch[..(grid.Width * grid.Height)];
        for (var bit = planes - 1; bit >= 0; bit--)
        {
            token.ThrowIfCancellationRequested();
            FitsHCompressMasks.Pack(magnitudes, area, bit, leaves, token);
            FitsHCompressTree.Write(ref writer, grid, scratch);
        }
    }

    /// <summary>Writes one bit per nonzero coefficient in raster order.</summary>
    /// <param name="coefficients">The signed transform values, excluding the average slot.</param>
    /// <param name="target">The output starting on a byte boundary.</param>
    /// <param name="token">Cancels writing signs.</param>
    /// <returns>The number of sign bytes.</returns>
    private static int WriteSigns(ReadOnlySpan<long> coefficients, Span<byte> target, CancellationToken token)
    {
        const int Chunk = 4096;
        var writer = new MostSignificantBitWriter(target);
        while (!coefficients.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(Chunk, coefficients.Length);
            foreach (var value in coefficients[..length])
            {
                if (value != 0)
                {
                    writer.Write(value < 0 ? 1U : 0, 1);
                }
            }

            coefficients = coefficients[length..];
        }

        return writer.Complete();
    }
}
