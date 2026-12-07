// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Xpm;

/// <summary>Assigns C-string-safe symbols to the distinct colours of an XPM image.</summary>
internal static class XpmEncoderPalette
{
    /// <summary>The largest number of pixels processed between cancellation checks.</summary>
    internal const int ChunkPixels = 4096;

    /// <summary>The width of an index into the 64-character symbol alphabet.</summary>
    private const int SymbolBits = 6;

    /// <summary>Isolates one digit of a radix-64 symbol.</summary>
    private const int SymbolMask = (1 << SymbolBits) - 1;

    /// <summary>The bits occupied by the alpha channel in a little-endian RGBA pixel.</summary>
    private const uint AlphaMask = 0xFF000000;

    /// <summary>Gets the printable symbol bytes that need no C-string escape.</summary>
    internal static ReadOnlySpan<byte> Symbols => "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._"u8;

    /// <summary>Builds a palette only if every input pixel uses binary alpha.</summary>
    /// <param name="pixels">The nonempty raster as native words of straight RGBA bytes.</param>
    /// <param name="palette">Receives the colour indices in first-occurrence order.</param>
    /// <param name="cancellationToken">Cancels palette collection.</param>
    /// <returns>Whether every pixel has zero or full alpha.</returns>
    internal static bool TryBuild(scoped ReadOnlySpan<uint> pixels, scoped ref XpmColorMap palette, CancellationToken cancellationToken)
    {
        if (!TryColorKey(pixels[0], out var first))
        {
            return false;
        }

        palette.Add(first, cancellationToken);
        if (IsUniform(pixels, cancellationToken))
        {
            return true;
        }

        var previous = pixels[0];
        pixels = pixels[1..];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(pixels.Length, ChunkPixels);
            if (!TryAddColors(pixels[..count], ref palette, ref previous, cancellationToken))
            {
                return false;
            }

            pixels = pixels[count..];
        }

        return true;
    }

    /// <summary>Gets the smallest fixed symbol width for the palette.</summary>
    /// <param name="count">The positive number of colours.</param>
    /// <returns>The bytes per pixel symbol.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SymbolWidth(int count) => (BitOperations.Log2((uint)(count - 1)) / SymbolBits) + 1;

    /// <summary>Normalizes a validated native pixel word, ignoring RGB under zero alpha.</summary>
    /// <param name="pixel">The pixel word read from packed RGBA bytes.</param>
    /// <returns>The little-endian palette key, with zero for transparency.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint ColorKey(uint pixel)
    {
        var rgba = LittleEndian(pixel);
        return (rgba & AlphaMask) == 0 ? 0 : rgba;
    }

    /// <summary>Writes an index as a fixed-width base-64 symbol.</summary>
    /// <param name="index">The nonnegative palette index.</param>
    /// <param name="symbol">The destination at the exact width of a palette symbol.</param>
    internal static void WriteSymbol(int index, Span<byte> symbol)
    {
        for (var position = symbol.Length - 1; position >= 0; position--)
        {
            symbol[position] = Symbols[index & SymbolMask];
            index >>= SymbolBits;
        }
    }

    /// <summary>Detects identical pixel words without allocating a colour map.</summary>
    /// <param name="pixels">The nonempty raster.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>Whether all pixels have the first pixel's exact bytes.</returns>
    private static bool IsUniform(ReadOnlySpan<uint> pixels, CancellationToken cancellationToken)
    {
        var first = pixels[0];
        pixels = pixels[1..];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(pixels.Length, ChunkPixels);

            // The BCL vectorizes this search on supported hardware and supplies a scalar fallback.
            if (pixels[..count].ContainsAnyExcept(first))
            {
                return false;
            }

            pixels = pixels[count..];
        }

        return true;
    }

    /// <summary>Adds binary-alpha colours, skipping adjacent copies of the same pixel.</summary>
    /// <param name="pixels">The next raster chunk.</param>
    /// <param name="palette">The per-image colour map.</param>
    /// <param name="previous">The last validated native pixel word.</param>
    /// <param name="cancellationToken">Cancels if the map must grow.</param>
    /// <returns>Whether the chunk contains only binary-alpha colours.</returns>
    private static bool TryAddColors(scoped ReadOnlySpan<uint> pixels, scoped ref XpmColorMap palette, ref uint previous, CancellationToken cancellationToken)
    {
        foreach (var pixel in pixels)
        {
            if (pixel == previous)
            {
                continue;
            }

            if (!TryColorKey(pixel, out var color))
            {
                return false;
            }

            previous = pixel;
            palette.Add(color, cancellationToken);
        }

        return true;
    }

    /// <summary>Reads a binary-alpha colour without keeping hidden RGB samples.</summary>
    /// <param name="pixel">The pixel word read from packed RGBA bytes.</param>
    /// <param name="color">Receives the palette key, with zero for transparency.</param>
    /// <returns>Whether the alpha channel is zero or fully opaque.</returns>
    private static bool TryColorKey(uint pixel, out uint color)
    {
        var rgba = LittleEndian(pixel);
        var alpha = rgba & AlphaMask;
        color = alpha == 0 ? 0 : rgba;
        return alpha is 0 or AlphaMask;
    }

    /// <summary>Converts a native pixel word to R, G, B, A from low to high bits.</summary>
    /// <param name="pixel">The native word read from RGBA bytes.</param>
    /// <returns>The little-endian word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint LittleEndian(uint pixel) => BitConverter.IsLittleEndian ? pixel : BinaryPrimitives.ReverseEndianness(pixel);
}
