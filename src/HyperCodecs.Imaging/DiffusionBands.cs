// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Runs the rows of a Floyd-Steinberg band together, each a fixed lag behind the row above.</summary>
internal static class DiffusionBands
{
    /// <summary>The rows in a band: enough independent chains to keep the core busy, while the band's error rows stay in cache.</summary>
    internal const int Rows = 4;

    /// <summary>The error rows kept: one incoming row for each row of a band, plus the row after the band.</summary>
    internal const int Slots = Rows + 1;

    /// <summary>The columns each row runs behind the row above: a pixel needs the row above to have passed its next column.</summary>
    private const int Lag = 2;

    /// <summary>Maps one band.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="band">The band.</param>
    /// <param name="errors">All error rows, <see cref="Slots"/> of them, each the width plus two entries.</param>
    /// <param name="search">The palette search.</param>
    /// <param name="hasClear">Whether faint pixels become clear.</param>
    internal static void Map(Span<byte> pixels, ImageBufferLayout layout, in DiffusionBand band, Span<Vector128<int>> errors, in PaletteSearch search, bool hasClear)
    {
        var width = layout.Size.Width;
        var length = errors.Length / Slots;
        var step = band.Forward ? 1 : -1;
        var steps = width + (Lag * (band.Count - 1));
        for (var at = 0; at < steps; at++)
        {
            for (var row = 0; row < band.Count; row++)
            {
                var along = at - (Lag * row);
                if ((uint)along >= (uint)width)
                {
                    continue;
                }

                var x = band.Forward ? along : width - 1 - along;
                var slot = (band.First + row) % Slots;
                var current = errors.Slice(slot * length, length);
                var next = errors.Slice(((slot + 1) % Slots) * length, length);
                RemapRows.Diffuse(FrameLayout.Row(pixels, layout, band.Top + row), x, step, new(current, next), search, hasClear);
            }
        }

        // The margins catch error passed off the row's ends; clear them so every slot is clear when it is reused.
        for (var row = 0; row < band.Count; row++)
        {
            var slot = (band.First + row) % Slots;
            errors[slot * length] = Vector128<int>.Zero;
            errors[(slot * length) + length - 1] = Vector128<int>.Zero;
            var next = (slot + 1) % Slots;
            errors[next * length] = Vector128<int>.Zero;
            errors[(next * length) + length - 1] = Vector128<int>.Zero;
        }
    }
}
