// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Holds the three byte-shuffle tables for a small BMP palette.</summary>
/// <param name="Red">The red sample for each of up to sixteen indices.</param>
/// <param name="Green">The green sample for each of up to sixteen indices.</param>
/// <param name="Blue">The blue sample for each of up to sixteen indices.</param>
/// <param name="Entries">The number of valid entries, or zero when the scalar lookup is needed.</param>
internal readonly record struct BmpPaletteVectors(Vector128<byte> Red, Vector128<byte> Green, Vector128<byte> Blue, int Entries)
{
    /// <summary>Prepares byte-shuffle tables once for all runs and scanlines.</summary>
    /// <param name="palette">The packed RGBA palette.</param>
    /// <returns>The channel lookup tables when vector lookup is supported.</returns>
    internal static BmpPaletteVectors Create(ReadOnlySpan<uint> palette)
    {
        const int Lanes = 1 << BmpHeader.NibbleDepth;
        if (!BmpBlueGreenRedRows.IsShuffleAccelerated || palette.Length > Lanes || palette.IsEmpty)
        {
            return default;
        }

        Span<byte> red = stackalloc byte[Lanes];
        Span<byte> green = stackalloc byte[Lanes];
        Span<byte> blue = stackalloc byte[Lanes];
        red[palette.Length..].Clear();
        green[palette.Length..].Clear();
        blue[palette.Length..].Clear();
        for (var index = 0; index < palette.Length; index++)
        {
            var color = palette[index];
            red[index] = (byte)color;
            green[index] = (byte)(color >> BmpHeader.IndexDepth);
            blue[index] = (byte)(color >> BmpHeader.WordDepth);
        }

        return new(
            Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(red)),
            Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(green)),
            Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(blue)),
            palette.Length);
    }
}
