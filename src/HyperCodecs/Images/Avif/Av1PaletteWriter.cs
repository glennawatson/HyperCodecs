// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Writes an AV1 monochrome palette block with no nonzero transform coefficients.</summary>
internal static class Av1PaletteWriter
{
    /// <summary>The largest number of palette index symbols in one tile.</summary>
    internal const int MaximumIndices = Av1Palette.MaximumBlock * Av1Palette.MaximumBlock;

    /// <summary>A worst-case capacity for the complete arithmetic-coded tile.</summary>
    internal const int MaximumTileBytes = (((MaximumIndices + ControlSymbols) * MaximumSymbolBits) + ByteBits - 1) / ByteBits;

    /// <summary>The maximum possible renormalization shift for a nonempty interval.</summary>
    private const int MaximumSymbolBits = 15;

    /// <summary>Space for the bounded block syntax, palette literals, and termination.</summary>
    private const int ControlSymbols = 32;

    /// <summary>The number of bits per byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Writes one unsplit block with adaptive probability updates disabled by the frame header.</summary>
    /// <param name="destination">Scratch space for the coded tile.</param>
    /// <param name="map">The padded palette indices.</param>
    /// <param name="paddedSize">The size of the padded map.</param>
    /// <param name="blockSize">The supported prediction block dimension.</param>
    /// <param name="colors">The palette luma values in ascending order.</param>
    /// <param name="cancellationToken">Cancels tile encoding.</param>
    /// <returns>The encoded tile length in bytes.</returns>
    internal static int Write(
        Span<byte> destination,
        ReadOnlySpan<byte> map,
        ImageSize paddedSize,
        int blockSize,
        ReadOnlySpan<byte> colors,
        CancellationToken cancellationToken)
    {
        var symbols = new Av1SymbolWriter(destination);
        var context = Av1Palette.GetBlockContext(blockSize);
        symbols.WriteFirst(Av1StillBlock.UnsplitProbabilities[context], Av1StillBlock.PartitionAlphabets[context]);
        symbols.WriteBit(Av1StillBlock.ResidualProbability, 1); // skip
        symbols.WriteFirst(Av1StillBlock.AverageProbability, Av1StillBlock.IntraModes);
        symbols.WriteBit(Av1Palette.PaletteAbsentProbabilities[context], 1);
        Av1Palette.WriteColors(ref symbols, context, colors);
        if (colors.Length == Av1Palette.MinimumColors)
        {
            WriteBinaryMap(ref symbols, map, paddedSize, cancellationToken);
        }
        else
        {
            Av1PaletteMap.Write(ref symbols, map, paddedSize, colors.Length, cancellationToken);
        }

        return symbols.Finish();
    }

    /// <summary>Emits palette indices in AV1 diagonal order using the prior neighbours' context.</summary>
    /// <param name="symbols">The AV1 arithmetic writer.</param>
    /// <param name="map">The padded palette indices, including the first literal index.</param>
    /// <param name="size">The padded map dimensions.</param>
    /// <param name="cancellationToken">Cancels tile encoding.</param>
    private static void WriteBinaryMap(ref Av1SymbolWriter symbols, scoped ReadOnlySpan<byte> map, ImageSize size, CancellationToken cancellationToken)
    {
        symbols.WriteLiteral(map[0], 1);
        for (var diagonal = 1; diagonal < size.Width + size.Height - 1; diagonal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Math.Max(0, diagonal - size.Height + 1);
            for (var column = Math.Min(diagonal, size.Width - 1); column >= end; column--)
            {
                var row = diagonal - column;
                var (preferred, context) = Av1Palette.GetIndexContext(map, size.Width, row, column);
                symbols.WriteBit(Av1PaletteCumulativeDistributions.BinaryIndex(context), map[(row * size.Width) + column] ^ preferred);
            }
        }
    }
}
