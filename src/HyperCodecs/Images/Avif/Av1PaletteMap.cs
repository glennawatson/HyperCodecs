// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Reads and writes diagonal palette tokens with alphabet sizes greater than two.</summary>
internal static class Av1PaletteMap
{
    /// <summary>Reads the luma index map following AV1 §5.11.49.</summary>
    /// <param name="symbols">The tile's arithmetic decoder.</param>
    /// <param name="map">Space for the tightly packed mode-grid map.</param>
    /// <param name="size">The mode-grid dimensions.</param>
    /// <param name="colors">The number of palette entries.</param>
    /// <param name="cancellationToken">Cancels between diagonals.</param>
    internal static void Read(ref Av1SymbolReader symbols, scoped Span<byte> map, ImageSize size, int colors, CancellationToken cancellationToken)
    {
        var defaults = Av1PaletteCumulativeDistributions.Indices(colors);
        Span<ushort> probabilities = stackalloc ushort[Av1Palette.MaximumColors * Av1PaletteCumulativeDistributions.Contexts];
        Span<byte> counts = stackalloc byte[Av1PaletteCumulativeDistributions.Contexts];
        defaults.CopyTo(probabilities);
        counts.Clear();
        map[0] = (byte)symbols.ReadNonSymmetric(colors);
        for (var diagonal = 1; diagonal < size.Width + size.Height - 1; diagonal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var last = Math.Max(0, diagonal - size.Height + 1);
            for (var column = Math.Min(diagonal, size.Width - 1); column >= last; column--)
            {
                var row = diagonal - column;
                var order = Av1PaletteNeighbors.GetOrder(map, size.Width, row, column);
                var cumulativeDistribution = probabilities.Slice(order.Context * colors, colors);
                var symbol = symbols.ReadAdaptive(cumulativeDistribution, ref counts[order.Context]);
                map[(row * size.Width) + column] = order.Decode(symbol);
            }
        }
    }

    /// <summary>Writes the luma index map without cumulative distribution updates.</summary>
    /// <param name="symbols">The tile's arithmetic writer.</param>
    /// <param name="map">The visible and edge-extended indices.</param>
    /// <param name="size">The mode-grid dimensions.</param>
    /// <param name="colors">The number of palette entries.</param>
    /// <param name="cancellationToken">Cancels between diagonals.</param>
    internal static void Write(ref Av1SymbolWriter symbols, scoped ReadOnlySpan<byte> map, ImageSize size, int colors, CancellationToken cancellationToken)
    {
        var probabilities = Av1PaletteCumulativeDistributions.Indices(colors);
        symbols.WriteNonSymmetric(map[0], colors);
        for (var diagonal = 1; diagonal < size.Width + size.Height - 1; diagonal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var last = Math.Max(0, diagonal - size.Height + 1);
            for (var column = Math.Min(diagonal, size.Width - 1); column >= last; column--)
            {
                var row = diagonal - column;
                var order = Av1PaletteNeighbors.GetOrder(map, size.Width, row, column);
                var cumulativeDistribution = probabilities.Slice(order.Context * colors, colors);
                symbols.Write(cumulativeDistribution, order.Encode(map[(row * size.Width) + column]));
            }
        }
    }
}
