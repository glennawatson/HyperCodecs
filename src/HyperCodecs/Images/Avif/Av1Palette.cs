// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Avif;

/// <summary>Reads and writes monochrome palette colors and decodes the binary index map.</summary>
internal static class Av1Palette
{
    /// <summary>The smallest legal palette prediction block size.</summary>
    internal const int MinimumBlock = 8;

    /// <summary>The largest legal palette prediction block size.</summary>
    internal const int MaximumBlock = 64;

    /// <summary>The smallest legal palette size.</summary>
    internal const int MinimumColors = 2;

    /// <summary>The largest legal palette size.</summary>
    internal const int MaximumColors = 8;

    /// <summary>The bit width of an uncompressed luma sample.</summary>
    private const int LumaBits = 8;

    /// <summary>The minimum bit width of the delta between palette colours.</summary>
    private const int MinimumDeltaBits = 5;

    /// <summary>The bit width of the delta width increment.</summary>
    private const int DeltaIncrementBits = 2;

    /// <summary>The doubled weight of each adjacent neighbour.</summary>
    private const int AdjacentWeight = 2;

    /// <summary>The total weight of the left, upper-left and upper samples.</summary>
    private const int TotalWeight = 5;

    /// <summary>The minimum weight that places colour one before colour zero.</summary>
    private const int PreferredWeight = 3;

    /// <summary>Gets the no-palette probabilities for square blocks of size 8, 16, 32 and 64.</summary>
    internal static ReadOnlySpan<ushort> PaletteAbsentProbabilities => [0x7BBC, 0x7C4F, 0x7E35, 0x7EC2];

    /// <summary>Returns the default palette-mode table row for a supported square block.</summary>
    /// <param name="blockSize">The square block dimension.</param>
    /// <returns>The row for a block from eight to sixty-four pixels.</returns>
    internal static int GetBlockContext(int blockSize) => BitOperations.Log2((uint)blockSize) - BitOperations.Log2((uint)MinimumBlock);

    /// <summary>Computes the coded symbol order and probability row from earlier palette indices.</summary>
    /// <param name="map">The tightly packed map of palette indices.</param>
    /// <param name="width">The map row stride.</param>
    /// <param name="row">The current row index.</param>
    /// <param name="column">The current column index.</param>
    /// <returns>The predicted index and its probability row.</returns>
    internal static Av1PaletteContext GetIndexContext(ReadOnlySpan<byte> map, int width, int row, int column)
    {
        var index = (row * width) + column;
        if (row == 0 || column == 0)
        {
            return new(row == 0 ? map[index - 1] : map[index - width], 0);
        }

        var ones = ((map[index - 1] + map[index - width]) * AdjacentWeight) + map[index - width - 1];
        return new(ones >= PreferredWeight ? 1 : 0, Math.Max(ones, TotalWeight - ones) - 1);
    }

    /// <summary>Reads the palette flag and luma values for a top-left square block.</summary>
    /// <param name="symbols">The AV1 arithmetic bit reader.</param>
    /// <param name="blockSize">The square block dimension.</param>
    /// <param name="palette">Receives up to eight luma entries.</param>
    /// <returns>The number of entries or zero if the block has no palette.</returns>
    internal static int ReadColors(ref Av1SymbolReader symbols, int blockSize, scoped Span<byte> palette)
    {
        var context = GetBlockContext(blockSize);
        if (symbols.ReadBit(PaletteAbsentProbabilities[context]) == 0)
        {
            return 0;
        }

        // AV1 §5.11.46. The first block has no neighboring palette entries to cache.
        var count = symbols.Read(Av1PaletteCumulativeDistributions.Size(context)) + MinimumColors;
        var value = symbols.ReadLiteral(LumaBits);
        palette[0] = (byte)value;
        var bits = MinimumDeltaBits + symbols.ReadLiteral(DeltaIncrementBits);
        for (var index = 1; index < count; index++)
        {
            value = Math.Min(byte.MaxValue, value + symbols.ReadLiteral(bits) + 1);
            palette[index] = (byte)value;
            bits = LimitDeltaWidth(bits, value);
        }

        return count;
    }

    /// <summary>Writes the size and delta-coded luma values of a present palette.</summary>
    /// <param name="symbols">The tile's arithmetic writer.</param>
    /// <param name="context">The square block's size context.</param>
    /// <param name="palette">The ascending luma values.</param>
    internal static void WriteColors(ref Av1SymbolWriter symbols, int context, scoped ReadOnlySpan<byte> palette)
    {
        symbols.Write(Av1PaletteCumulativeDistributions.Size(context), palette.Length - MinimumColors);
        symbols.WriteLiteral(palette[0], LumaBits);

        // Use the full starting width, shrinking subsequent widths as the remaining range narrows.
        var bits = LumaBits;
        symbols.WriteLiteral(bits - MinimumDeltaBits, DeltaIncrementBits);
        for (var index = 1; index < palette.Length; index++)
        {
            var value = palette[index];
            symbols.WriteLiteral(value - palette[index - 1] - 1, bits);
            bits = LimitDeltaWidth(bits, value);
        }
    }

    /// <summary>Decodes the map in AV1 diagonal order, including the padded frame area.</summary>
    /// <param name="symbols">The AV1 arithmetic bit reader.</param>
    /// <param name="map">The tightly packed map of palette indices.</param>
    /// <param name="width">The padded frame width and map stride.</param>
    /// <param name="height">The padded frame height.</param>
    /// <param name="cancellationToken">Cancels the map decode.</param>
    internal static void ReadBinaryMap(ref Av1SymbolReader symbols, scoped Span<byte> map, int width, int height, CancellationToken cancellationToken)
    {
        Span<Av1BinaryCumulativeDistribution> cumulativeDistributions = stackalloc Av1BinaryCumulativeDistribution[Av1PaletteCumulativeDistributions.Contexts];
        for (var index = 0; index < cumulativeDistributions.Length; index++)
        {
            cumulativeDistributions[index] = new(Av1PaletteCumulativeDistributions.BinaryIndex(index));
        }

        map[0] = (byte)symbols.ReadLiteral(1);
        for (var diagonal = 1; diagonal < width + height - 1; diagonal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = Math.Min(diagonal, width - 1);
            var last = Math.Max(0, diagonal - height + 1);
            for (var column = first; column >= last; column--)
            {
                ReadIndex(ref symbols, cumulativeDistributions, map, width, diagonal - column, column);
            }
        }
    }

    /// <summary>Limits the next palette delta to the bits needed for the remaining luma range.</summary>
    /// <param name="bits">The previous delta width.</param>
    /// <param name="value">The most recently coded luma.</param>
    /// <returns>The next delta width.</returns>
    private static int LimitDeltaWidth(int bits, int value)
    {
        var range = byte.MaxValue - value;
        return range <= 1 ? 0 : Math.Min(bits, BitOperations.Log2((uint)(range - 1)) + 1);
    }

    /// <summary>Decodes a colour using the sorted scores of its already decoded neighbours.</summary>
    /// <param name="symbols">The AV1 arithmetic bit reader.</param>
    /// <param name="cumulativeDistributions">The adaptive palette index probabilities.</param>
    /// <param name="map">The tightly packed map of palette indices.</param>
    /// <param name="width">The map row stride.</param>
    /// <param name="row">The current row index.</param>
    /// <param name="column">The current column index.</param>
    private static void ReadIndex(ref Av1SymbolReader symbols, scoped Span<Av1BinaryCumulativeDistribution> cumulativeDistributions, scoped Span<byte> map, int width, int row, int column)
    {
        var (preferred, context) = GetIndexContext(map, width, row, column);
        map[(row * width) + column] = (byte)(preferred ^ symbols.ReadAdaptiveBit(ref cumulativeDistributions[context]));
    }
}
