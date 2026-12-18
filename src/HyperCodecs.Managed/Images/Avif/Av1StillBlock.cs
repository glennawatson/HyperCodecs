// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Decodes a monochrome AV1 tile containing one square average or palette block with no residual.</summary>
internal static class Av1StillBlock
{
    /// <summary>The number of distinct luma intra modes.</summary>
    internal const int IntraModes = 13;

    /// <summary>The probability of average mode when neither neighbour is present.</summary>
    internal const int AverageProbability = 15_588;

    /// <summary>The probability of a coded residual when neither neighbour is present.</summary>
    internal const int ResidualProbability = 31_671;

    /// <summary>Defines the padded frame grid for AV1 mode information.</summary>
    private const int GridAlignment = 8;

    /// <summary>The default 8-bit average prediction without above or left neighbours.</summary>
    private const int LumaMidpoint = 128;

    /// <summary>The lowest nominal luma sample in limited range.</summary>
    private const int LimitedBlack = 16;

    /// <summary>The difference between limited-range white and black.</summary>
    private const int LimitedRange = 219;

    /// <summary>Shifts a byte to the green component of a packed RGBA word.</summary>
    private const int GreenShift = 8;

    /// <summary>Shifts a byte to the blue component of a packed RGBA word.</summary>
    private const int BlueShift = 16;

    /// <summary>Sets the alpha component of a packed little-endian RGBA word to opaque.</summary>
    private const uint OpaqueAlpha = 0xFF000000;

    /// <summary>Gets partition-none probabilities from the AV1 defaults, with no above or left block.</summary>
    internal static ReadOnlySpan<ushort> UnsplitProbabilities => [0x4ABC, 0x3CED, 0x481E, 0x4EA9, 0x6CFB];

    /// <summary>Gets the symbol count of the partition alphabet by square block size.</summary>
    internal static ReadOnlySpan<byte> PartitionAlphabets => [0x04, 0x0A, 0x0A, 0x0A, 0x08];

    /// <summary>Rounds the visible size to the boundaries used by palette and residual syntax.</summary>
    /// <param name="size">The visible dimensions.</param>
    /// <returns>The padded width and height.</returns>
    internal static ImageSize Pad(ImageSize size) => new(Align(size.Width), Align(size.Height));

    /// <summary>Returns a square block size when both dimensions select the same first coded partition.</summary>
    /// <param name="paddedSize">The frame dimensions rounded to the mode grid.</param>
    /// <returns>The square block size, or zero if an asymmetric partition is required.</returns>
    internal static int GetSquareBlockSize(ImageSize paddedSize)
    {
        var width = BitOperations.RoundUpToPowerOf2((uint)paddedSize.Width);
        return width == BitOperations.RoundUpToPowerOf2((uint)paddedSize.Height) ? (int)width : 0;
    }

    /// <summary>Validates and renders a single prediction block, leaving output untouched on malformed tile syntax.</summary>
    /// <param name="tile">The arithmetic-coded tile bytes.</param>
    /// <param name="layout">The coded layout and clipped output tile.</param>
    /// <param name="destination">The packed RGBA output or native luma buffer.</param>
    /// <param name="cancellationToken">Cancels tile decode or output conversion.</param>
    /// <exception cref="NotSupportedException">The tile uses more than one block or a non-average luma mode.</exception>
    internal static void Decode(ReadOnlySpan<byte> tile, in Av1TileDecode layout, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var frame = layout.Frame;
        var symbols = new Av1SymbolReader(tile, frame.UpdateCumulativeDistribution);
        var block = new Av1PredictionBlock(ReadPartition(ref symbols, layout.Padded), symbols.ReadBit(ResidualProbability) != 0);
        if (!symbols.TryReadFirst(AverageProbability, IntraModes))
        {
            throw new NotSupportedException("AVIF decoding supports only DC or palette AV1 intra prediction.");
        }

        Span<byte> palette = stackalloc byte[Av1Palette.MaximumColors];
        var colors = frame.ScreenTools && block.Size <= Av1Palette.MaximumBlock ? Av1Palette.ReadColors(ref symbols, block.Size, palette) : 0;
        if (colors != 0)
        {
            DecodePalette(ref symbols, in layout, block, palette[..colors], destination, cancellationToken);
            return;
        }

        CheckFilterIntra(ref symbols, block.Size, layout.FilterIntra);
        Av1ZeroResidual.Check(ref symbols, frame, layout.Padded, block.Size, block.Skip);
        symbols.Finish(cancellationToken);
        if (layout.NativeLuma)
        {
            FillUniform(destination, layout.Target, (byte)LumaMidpoint, cancellationToken);
        }
        else
        {
            FillUniform(MemoryMarshal.Cast<byte, uint>(destination), layout.Target, Pack(LumaMidpoint, layout.FullRange), cancellationToken);
        }
    }

    /// <summary>Fills the visible tile without touching neighbouring pixels.</summary>
    /// <typeparam name="T">The native luma or packed RGBA sample type.</typeparam>
    /// <param name="output">The packed output samples.</param>
    /// <param name="target">The visible dimensions and canvas stride.</param>
    /// <param name="pixel">The packed uniform value.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void FillUniform<T>(Span<T> output, Av1RasterTarget target, T pixel, CancellationToken cancellationToken)
        where T : unmanaged
    {
        if (target.Stride == target.Visible.Width)
        {
            output.Fill(pixel);
            return;
        }

        for (var row = 0; row < target.Visible.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Slice(row * target.Stride, target.Visible.Width).Fill(pixel);
        }
    }

    /// <summary>Consumes the optional filter-intra flag of eligible non-palette average blocks.</summary>
    /// <param name="symbols">The arithmetic bit reader.</param>
    /// <param name="size">The square prediction block size.</param>
    /// <param name="enabled">True when the sequence allows filter-intra.</param>
    /// <exception cref="NotSupportedException">The block uses recursive intra prediction.</exception>
    internal static void CheckFilterIntra(ref Av1SymbolReader symbols, int size, bool enabled)
    {
        const int MaximumFilterSize = 32;

        // AV1 §10.4.2: the zero probabilities for 8x8, 16x16 and 32x32.
        ReadOnlySpan<ushort> probabilities = [0x1EBA, 0x3078, 0x5747];
        if (enabled && size <= MaximumFilterSize && symbols.ReadBit(probabilities[Av1Palette.GetBlockContext(size)]) != 0)
        {
            throw new NotSupportedException("Managed AV1 decoding does not implement recursive intra filtering.");
        }
    }

    /// <summary>Reads the partition for the only occupied block of a single superblock.</summary>
    /// <param name="symbols">The arithmetic bit reader.</param>
    /// <param name="paddedSize">The frame dimensions rounded to the mode grid.</param>
    /// <returns>The square block dimension.</returns>
    /// <exception cref="NotSupportedException">A partition is not a single square prediction block.</exception>
    private static int ReadPartition(ref Av1SymbolReader symbols, ImageSize paddedSize)
    {
        // Out-of-frame siblings carry no syntax when both halves of a parent boundary lie outside the image.
        var blockSize = GetSquareBlockSize(paddedSize);
        var context = Av1Palette.GetBlockContext(blockSize);
        if (blockSize == 0 || !symbols.TryReadFirst(UnsplitProbabilities[context], PartitionAlphabets[context]))
        {
            throw new NotSupportedException("AVIF decoding supports only one unsplit square AV1 prediction block.");
        }

        return blockSize;
    }

    /// <summary>Rounds a dimension to the next AV1 mode-grid boundary.</summary>
    /// <param name="length">The visible dimension in pixels.</param>
    /// <returns>The grid-aligned dimension.</returns>
    private static int Align(int length) => (length + GridAlignment - 1) & ~(GridAlignment - 1);

    /// <summary>Reads palette prediction and validates residuals before rendering visible samples.</summary>
    /// <param name="symbols">The arithmetic bit reader after palette colours.</param>
    /// <param name="layout">The coded layout and clipped output tile.</param>
    /// <param name="block">The square prediction block and residual flag.</param>
    /// <param name="palette">The luma values.</param>
    /// <param name="destination">The packed RGBA output buffer.</param>
    /// <param name="cancellationToken">Cancels tile decode or output conversion.</param>
    private static void DecodePalette(
        ref Av1SymbolReader symbols,
        in Av1TileDecode layout,
        Av1PredictionBlock block,
        scoped ReadOnlySpan<byte> palette,
        Span<byte> destination,
        CancellationToken cancellationToken)
    {
        var paddedSize = layout.Padded;
        Span<byte> map = stackalloc byte[Av1Palette.MaximumBlock * Av1Palette.MaximumBlock];
        var binary = palette.Length == Av1Palette.MinimumColors;
        if (binary)
        {
            Av1Palette.ReadBinaryMap(ref symbols, map, paddedSize.Width, paddedSize.Height, cancellationToken);
        }
        else
        {
            Av1PaletteMap.Read(ref symbols, map, paddedSize, palette.Length, cancellationToken);
        }

        Av1ZeroResidual.Check(ref symbols, layout.Frame, paddedSize, block.Size, block.Skip);
        symbols.Finish(cancellationToken);
        if (layout.NativeLuma)
        {
            Av1PalettePixels.WriteLuma(map, paddedSize.Width, layout.Target, palette, destination, cancellationToken);
            return;
        }

        Span<uint> colors = stackalloc uint[Av1Palette.MaximumColors];
        for (var index = 0; index < palette.Length; index++)
        {
            colors[index] = Pack(palette[index], layout.FullRange);
        }

        colors[palette.Length..].Clear();
        WritePalette(map, paddedSize.Width, layout.Target, binary ? colors[..Av1Palette.MinimumColors] : colors, destination, cancellationToken);
    }

    /// <summary>Expands validated palette indices into the visible pixel rows.</summary>
    /// <param name="map">The decoded index map.</param>
    /// <param name="stride">The index-map stride.</param>
    /// <param name="target">The visible dimensions and canvas stride.</param>
    /// <param name="colors">The packed binary or eight-slot palette.</param>
    /// <param name="destination">The packed pixel output.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WritePalette(scoped ReadOnlySpan<byte> map, int stride, Av1RasterTarget target, scoped ReadOnlySpan<uint> colors, Span<byte> destination, CancellationToken cancellationToken)
    {
        var output = MemoryMarshal.Cast<byte, uint>(destination);
        for (var row = 0; row < target.Visible.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indices = map.Slice(row * stride, target.Visible.Width);
            var pixels = output.Slice(row * target.Stride, target.Visible.Width);
            Av1PalettePixels.Write(indices, colors, pixels);
        }
    }

    /// <summary>Converts a luma sample to a machine-endian packed RGBA word.</summary>
    /// <param name="luma">The decoded luma sample.</param>
    /// <param name="fullRange">True if the sample already uses the full byte range.</param>
    /// <returns>Opaque RGBA represented in native byte order.</returns>
    private static uint Pack(int luma, bool fullRange)
    {
        var value = fullRange ? luma : Math.Clamp((((luma - LimitedBlack) * byte.MaxValue) + (LimitedRange / sizeof(ushort))) / LimitedRange, 0, byte.MaxValue);
        var redGreenBlueAlpha = OpaqueAlpha | ((uint)value << BlueShift) | ((uint)value << GreenShift) | (uint)value;
        return NativeWords.Reorder(redGreenBlueAlpha);
    }
}
