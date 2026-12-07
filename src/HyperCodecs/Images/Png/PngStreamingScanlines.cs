// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Reconstructs PNG images and composites animation frames using row-sized scratch space.</summary>
internal static class PngStreamingScanlines
{
    /// <summary>Small row pairs fit within this fixed stack reservation.</summary>
    internal const int StackBytes = 1_024;

    /// <summary>The number of rows required by filter method zero.</summary>
    private const int FilterRows = 2;

    /// <summary>Gets the space needed for filter history and any expanded blend row.</summary>
    /// <param name="header">The image or frame layout.</param>
    /// <param name="mode">How the samples affect the destination.</param>
    /// <param name="paletteEntries">The number of valid entries for an indexed image.</param>
    /// <returns>The required scratch bytes.</returns>
    /// <exception cref="InvalidDataException">The scanlines cannot fit into one buffer.</exception>
    internal static int GetScratchLength(PngHeader header, PngRowMode mode, int paletteEntries)
    {
        var rowSize = header.RowBytes(header.Size.Width) + 1;
        var bytes = mode switch
        {
            PngRowMode.Validate when !HasUnusedIndices(header, paletteEntries) => rowSize,
            PngRowMode.Over => (rowSize * FilterRows) + ((long)header.Size.Width * ImageSize.PixelBytes),
            _ => rowSize * FilterRows,
        };
        return bytes <= Array.MaxLength ? (int)bytes : throw new InvalidDataException("The PNG scanlines do not fit in memory.");
    }

    /// <summary>Inflates and expands the scanlines without buffering a second raster.</summary>
    /// <typeparam name="TSample">A byte for RGBA8 or a word for RGBA16.</typeparam>
    /// <param name="source">The full PNG file.</param>
    /// <param name="data">The validated consecutive IDAT chunks.</param>
    /// <param name="destination">The caller-owned pixel buffer.</param>
    /// <param name="output">The source and destination layout.</param>
    /// <param name="palette">The validated RGBA8 palette entries.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">Two scanlines cannot fit into one scratch buffer.</exception>
    internal static void Decode<TSample>(
        ReadOnlyMemory<byte> source,
        in PngData data,
        Span<TSample> destination,
        in PngDecodedRaster output,
        scoped ReadOnlySpan<uint> palette,
        CancellationToken cancellationToken)
        where TSample : unmanaged
    {
        var inflater = new PngRowInflater(source, data.First, data.CompressedLength, cancellationToken);
        DecodeOwned(ref inflater, destination, in output, palette, cancellationToken);
    }

    /// <summary>Decodes the raster with row-sized scratch and disposes the inflater before returning.</summary>
    /// <typeparam name="TSample">A byte for RGBA8 or a word for RGBA16.</typeparam>
    /// <param name="inflater">The inflater positioned at the start of the member.</param>
    /// <param name="destination">The caller-owned pixel buffer.</param>
    /// <param name="output">The source and destination layout.</param>
    /// <param name="palette">The validated palette.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeOwned<TSample>(
        scoped ref PngRowInflater inflater,
        Span<TSample> destination,
        in PngDecodedRaster output,
        scoped ReadOnlySpan<uint> palette,
        CancellationToken cancellationToken)
        where TSample : unmanaged
    {
        byte[]? rented = null;
        try
        {
            var length = GetScratchLength(output.Header, output.Mode, output.PaletteEntries);
            Span<byte> scratch = length <= StackBytes ? stackalloc byte[StackBytes] : rented = ArrayPool<byte>.Shared.Rent(length);
            DecodePasses(ref inflater, destination, in output, palette, scratch[..length], cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }

            inflater.Dispose();
        }
    }

    /// <summary>Drives the inflater through every pass and validates the end of the member.</summary>
    /// <typeparam name="TSample">A byte for RGBA8 or a word for RGBA16.</typeparam>
    /// <param name="inflater">The inflater positioned at the start of the member.</param>
    /// <param name="destination">The caller-owned pixel buffer.</param>
    /// <param name="output">The source and destination layout.</param>
    /// <param name="palette">The validated palette.</param>
    /// <param name="scratch">Row storage sized for this output mode.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodePasses<TSample>(
        scoped ref PngRowInflater inflater,
        Span<TSample> destination,
        in PngDecodedRaster output,
        scoped ReadOnlySpan<uint> palette,
        scoped Span<byte> scratch,
        CancellationToken cancellationToken)
        where TSample : unmanaged
    {
        foreach (var pass in PngPass.ForImage(output.Header.Interlaced))
        {
            DecodePass(ref inflater, destination, in output, palette, pass, scratch, cancellationToken);
        }

        inflater.Finish(cancellationToken);
    }

    /// <summary>Restarts the filter history for each pass (§8.2 and §9.2).</summary>
    /// <typeparam name="TSample">A byte for RGBA8 or a word for RGBA16.</typeparam>
    /// <param name="inflater">The shared IDAT inflater.</param>
    /// <param name="destination">The caller-owned pixel buffer.</param>
    /// <param name="output">The source and destination layout.</param>
    /// <param name="palette">The validated palette.</param>
    /// <param name="pass">The sample positions of this pass.</param>
    /// <param name="scratch">Row storage sized for this output mode.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodePass<TSample>(
        scoped ref PngRowInflater inflater,
        Span<TSample> destination,
        in PngDecodedRaster output,
        scoped ReadOnlySpan<uint> palette,
        PngPass pass,
        scoped Span<byte> scratch,
        CancellationToken cancellationToken)
        where TSample : unmanaged
    {
        var header = output.Header;
        var width = pass.Width(header.Size.Width);
        var height = pass.Height(header.Size.Height);
        if (width == 0 || height == 0)
        {
            return;
        }

        var rowSize = (int)header.RowBytes(width) + 1;
        var current = scratch[..rowSize];
        var checkIndices = NeedsIndexCheck(in output);
        if (output.Mode == PngRowMode.Validate && !checkIndices)
        {
            ValidateFilters(ref inflater, current, height, cancellationToken);
            return;
        }

        var previous = scratch.Slice(rowSize, rowSize);
        var blendRow = output.Mode == PngRowMode.Over ? scratch.Slice(rowSize * FilterRows, width * ImageSize.PixelBytes) : [];
        for (var row = 0; row < height; row++)
        {
            inflater.Read(current, cancellationToken);
            var pixels = current[1..];
            PngFilters.Undo(current[0], pixels, row == 0 ? [] : previous[1..], header.FilterStride);
            if (checkIndices)
            {
                PngPixelFormat.ValidateIndices(pixels, output.PaletteEntries, header.Depth, width);
            }

            var scanline = new PngPassScanline(pass.X, pass.StepX, width, pass.Y + (row * pass.StepY));
            WriteRow(pixels, destination, in output, palette, scanline, blendRow);

            var completed = current;
            current = previous;
            previous = completed;
        }
    }

    /// <summary>Checks whether an indexed image can address values outside its palette.</summary>
    /// <param name="header">The image layout.</param>
    /// <param name="paletteEntries">The number of valid palette entries.</param>
    /// <returns>Whether a decoded row needs palette index validation.</returns>
    private static bool HasUnusedIndices(PngHeader header, int paletteEntries) =>
        header.Color == PngHeader.Indexed && paletteEntries < (1 << header.Depth);

    /// <summary>Checks whether a row needs index validation without palette expansion.</summary>
    /// <param name="output">The sample layout and output mode.</param>
    /// <returns>Whether the decoder must validate each stored index.</returns>
    private static bool NeedsIndexCheck(in PngDecodedRaster output) =>
        output.Mode is PngRowMode.Packed or PngRowMode.Validate && HasUnusedIndices(output.Header, output.PaletteEntries);

    /// <summary>Validates filter tags without reconstructing discarded samples.</summary>
    /// <param name="inflater">The frame's inflater.</param>
    /// <param name="row">One row of storage, including the filter tag.</param>
    /// <param name="height">The number of rows in the pass.</param>
    /// <param name="cancellationToken">Cancels inflation.</param>
    private static void ValidateFilters(scoped ref PngRowInflater inflater, scoped Span<byte> row, int height, CancellationToken cancellationToken)
    {
        for (var y = 0; y < height; y++)
        {
            inflater.Read(row, cancellationToken);
            PngFilters.Validate(row[0]);
        }
    }

    /// <summary>Expands one row to the sample type selected by the caller.</summary>
    /// <typeparam name="TSample">A byte for RGBA8 or a word for RGBA16.</typeparam>
    /// <param name="pixels">The reconstructed packed PNG samples.</param>
    /// <param name="destination">The complete caller-owned output.</param>
    /// <param name="output">The source and destination layout.</param>
    /// <param name="palette">The validated palette.</param>
    /// <param name="scanline">The output row and the horizontal position and spacing of samples.</param>
    /// <param name="blendRow">Space for the expanded source pixels when compositing.</param>
    private static void WriteRow<TSample>(
        ReadOnlySpan<byte> pixels,
        Span<TSample> destination,
        in PngDecodedRaster output,
        ReadOnlySpan<uint> palette,
        PngPassScanline scanline,
        Span<byte> blendRow)
        where TSample : unmanaged
    {
        if (output.Mode == PngRowMode.Validate)
        {
            return;
        }

        destination = destination[(scanline.Y * output.Stride)..];
        if (output.Mode == PngRowMode.Packed)
        {
            PngPackedRows.Write(pixels, MemoryMarshal.AsBytes(destination), output.Header, scanline);
            return;
        }

        if (output.Mode >= PngRowMode.Gray8)
        {
            PngRasterRows.Write(pixels, MemoryMarshal.AsBytes(destination), in output, palette, scanline);
            return;
        }

        destination = destination[(scanline.X * ImageSize.PixelBytes)..];
        var step = scanline.Step * ImageSize.PixelBytes;
        if (typeof(TSample) == typeof(byte))
        {
            var target = MemoryMarshal.Cast<TSample, byte>(destination);
            if (blendRow.IsEmpty)
            {
                PngPixelFormat.Write(pixels, target, output.Header, palette, output.Key, scanline.Width, step);
            }
            else
            {
                PngPixelFormat.Write(pixels, blendRow, output.Header, palette, output.Key, scanline.Width, ImageSize.PixelBytes);
                PngFrameComposite.DrawOver(blendRow, target, step);
            }
        }
        else
        {
            PngWidePixels.Write(pixels, MemoryMarshal.Cast<TSample, ushort>(destination), output.Header, palette, output.Key, scanline.Width, step);
        }
    }
}
