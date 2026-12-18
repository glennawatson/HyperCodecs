// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Restores the floating-point grid described in FITS Tiled Image Compression section 4.</summary>
internal static class FitsQuantizedSamples
{
    /// <summary>The exact zero marker used only with SUBTRACTIVE_DITHER_2.</summary>
    internal const int ExactZero = int.MinValue + 1;

    /// <summary>The CFITSIO zero marker when the standard exact-zero code is reserved for blanks.</summary>
    internal const int CompatibleZero = ExactZero + 1;

    /// <summary>The longest conversion run between cancellation checks.</summary>
    private const int Batch = 4096;

    /// <summary>Reconstructs a tile in place with the packed 32-bit integers at its end.</summary>
    /// <param name="encoded">The big-endian integer words at the end of the tile.</param>
    /// <param name="tile">The entire floating-point destination.</param>
    /// <param name="row">The fixed-width FITS table row holding the tile's parameters.</param>
    /// <param name="index">The zero-based row number in the complete table.</param>
    /// <param name="layout">The columns and quantization convention.</param>
    /// <param name="native">Whether the caller wants native byte order.</param>
    /// <param name="token">Cancels reconstructing sample batches.</param>
    internal static void Restore(Span<byte> encoded, Span<byte> tile, ReadOnlySpan<byte> row, int index, in FitsTileLayout layout, bool native, CancellationToken token)
    {
        var parameters = ReadGrid(row, layout);
        var width = tile.Length / (encoded.Length / sizeof(int));
        FitsSampleStorage.Copy(encoded, encoded, sizeof(int));
        var samples = MemoryMarshal.Cast<byte, int>(encoded);
        if (width == sizeof(float))
        {
            Restore(samples, MemoryMarshal.Cast<byte, float>(tile), index, parameters, layout.Quantization, token);
        }
        else
        {
            // Store forward: until the last iteration each output leaves the next packed int untouched.
            Restore(samples, MemoryMarshal.Cast<byte, double>(tile), index, parameters, layout.Quantization, token);
        }

        if (!native)
        {
            FitsSampleStorage.Copy(tile, tile, width);
        }
    }

    /// <summary>Bounds the undefined-pixel marker to the quantized integer representation.</summary>
    /// <param name="value">The scalar value from a header card or column.</param>
    /// <returns>The 32-bit marker.</returns>
    /// <exception cref="InvalidDataException">The value does not fit the integer grid.</exception>
    internal static int Blank(long value) => value is >= int.MinValue and <= int.MaxValue
        ? (int)value
        : throw new InvalidDataException("A FITS ZBLANK value does not fit a quantized tile.");

    /// <summary>Reconstructs contiguous batches using each pixel's prescribed noise value.</summary>
    /// <typeparam name="T">The original FITS floating-point representation.</typeparam>
    /// <param name="source">The native quantized integers.</param>
    /// <param name="target">The exact destination tile.</param>
    /// <param name="index">The original tile number, before selecting any image planes.</param>
    /// <param name="grid">The row's scale, zero and undefined-pixel marker.</param>
    /// <param name="quantization">The dither mode and initial seed.</param>
    /// <param name="token">Cancels the conversion.</param>
    private static void Restore<T>(ReadOnlySpan<int> source, Span<T> target, int index, TileGrid grid, FitsTileQuantization quantization, CancellationToken token)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!quantization.Dithered)
        {
            for (var offset = 0; offset < source.Length; offset += Math.Min(Batch, source.Length - offset))
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(Batch, source.Length - offset);
                RestoreLinear(source.Slice(offset, count), target.Slice(offset, count), grid);
            }

            return;
        }

        var dither = FitsDither.Start(index, quantization.Seed);
        var zeroMarker = ZeroMarker(quantization, grid.Blank);
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var noise = dither.Remaining;
            var count = Math.Min(Math.Min(source.Length, noise.Length), Batch);
            RestoreDithered(source[..count], target[..count], noise[..count], grid, zeroMarker);
            source = source[count..];
            target = target[count..];
            dither = dither.Advance(count);
        }
    }

    /// <summary>Chooses the standard zero code or the alternate code used by CFITSIO.</summary>
    /// <param name="quantization">The declared mode and layout.</param>
    /// <param name="blank">The effective undefined-pixel marker for this tile.</param>
    /// <returns>The reserved zero code, or null for other dither modes.</returns>
    private static int? ZeroMarker(FitsTileQuantization quantization, int? blank)
    {
        if (quantization.Mode != FitsQuantizationMode.PreserveZero)
        {
            return null;
        }

        // CFITSIO omits ZBLANK for images without undefined pixels, but keeps its alternate zero code.
        return blank == ExactZero || (blank is null && quantization.CompatibilityExtension) ? CompatibleZero : ExactZero;
    }

    /// <summary>Applies the linear scale and zero point without a dithering correction.</summary>
    /// <typeparam name="T">The original FITS floating-point type.</typeparam>
    /// <param name="source">The quantized integers.</param>
    /// <param name="target">The reconstructed values.</param>
    /// <param name="grid">The grid and blank marker.</param>
    private static void RestoreLinear<T>(ReadOnlySpan<int> source, Span<T> target, TileGrid grid)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var start = FitsQuantizedVectors.Restore(source, target, [], new(grid.Scale, grid.Zero, grid.Blank, null));
        for (var index = start; index < source.Length; index++)
        {
            var sample = source[index];
            target[index] = sample == grid.Blank ? T.NaN : T.CreateTruncating((sample * grid.Scale) + grid.Zero);
        }
    }

    /// <summary>Applies the inverse dither correction before the row's scale and zero point.</summary>
    /// <typeparam name="T">The original FITS floating-point type.</typeparam>
    /// <param name="source">The quantized integers.</param>
    /// <param name="target">The reconstructed values.</param>
    /// <param name="noise">The prescribed noise, including positions corresponding to special values.</param>
    /// <param name="grid">The grid and blank marker.</param>
    /// <param name="zeroMarker">The optional zero sentinel that bypasses reconstruction.</param>
    private static void RestoreDithered<T>(ReadOnlySpan<int> source, Span<T> target, ReadOnlySpan<float> noise, TileGrid grid, int? zeroMarker)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var start = FitsQuantizedVectors.Restore(source, target, noise, new(grid.Scale, grid.Zero, grid.Blank, zeroMarker));
        for (var index = start; index < source.Length; index++)
        {
            var sample = source[index];
            var restored = ((((double)sample - noise[index]) + FitsQuantizedVectors.HalfStep) * grid.Scale) + grid.Zero;
            target[index] = sample == grid.Blank ? T.NaN : T.CreateTruncating(sample == zeroMarker ? 0 : restored);
        }
    }

    /// <summary>Reads coordinates and the optional per-row blank marker from the fixed fields.</summary>
    /// <param name="row">The current fixed table row.</param>
    /// <param name="layout">The checked column locations and optional image marker.</param>
    /// <returns>The row's quantization grid.</returns>
    /// <exception cref="InvalidDataException">The row's scale or zero point is invalid.</exception>
    private static TileGrid ReadGrid(ReadOnlySpan<byte> row, in FitsTileLayout layout)
    {
        var columns = layout.Columns;
        var scale = ReadReal(row, columns.Scale);
        var zero = ReadReal(row, columns.Zero);
        if (!double.IsFinite(scale) || scale == 0 || !double.IsFinite(zero))
        {
            throw new InvalidDataException("A FITS quantized tile has an invalid scale or zero point.");
        }

        return new(scale, zero, columns.Blank.Width == 0 ? layout.Quantization.Blank : ReadBlank(row, columns.Blank));
    }

    /// <summary>Reads a fixed binary-table floating-point value.</summary>
    /// <param name="row">The row holding the value.</param>
    /// <param name="column">The matched scalar column.</param>
    /// <returns>The value in its original precision.</returns>
    private static double ReadReal(ReadOnlySpan<byte> row, FitsTileColumn column) => column.Width == sizeof(float)
        ? BinaryPrimitives.ReadSingleBigEndian(row[column.Offset..])
        : BinaryPrimitives.ReadDoubleBigEndian(row[column.Offset..]);

    /// <summary>Reads a fixed binary-table integer as a quantized sentinel.</summary>
    /// <param name="row">The row holding the marker.</param>
    /// <param name="column">The checked scalar column.</param>
    /// <returns>The tile's null marker.</returns>
    private static int ReadBlank(ReadOnlySpan<byte> row, FitsTileColumn column) => column.Width switch
    {
        sizeof(byte) => row[column.Offset],
        sizeof(short) => BinaryPrimitives.ReadInt16BigEndian(row[column.Offset..]),
        sizeof(int) => BinaryPrimitives.ReadInt32BigEndian(row[column.Offset..]),
        _ => Blank(BinaryPrimitives.ReadInt64BigEndian(row[column.Offset..])),
    };

    /// <summary>The two coordinates and optional sentinel of a tile's quantization grid.</summary>
    /// <param name="Scale">The step in original sample units.</param>
    /// <param name="Zero">The offset in original sample units.</param>
    /// <param name="Blank">The 32-bit undefined-pixel sentinel.</param>
    private readonly record struct TileGrid(double Scale, double Zero, int? Blank);
}
