// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Bmp;

/// <summary>Converts BMP palette entries to packed RGBA pixels.</summary>
internal static class BmpPalette
{
    /// <summary>The maximum number of entries in an indexed bitmap.</summary>
    internal const int MaximumEntries = 1 << BmpHeader.IndexDepth;

    /// <summary>The byte offset of the red sample in RGBTRIPLE and RGBQUAD.</summary>
    internal const int RedByte = 2;

    /// <summary>Converts the BGR colour table, ignoring the reserved field of RGBQUAD.</summary>
    /// <param name="source">The checked colour table bytes.</param>
    /// <param name="destination">The unpacked colours.</param>
    /// <param name="stride">The length in bytes of each stored entry.</param>
    /// <param name="cancellationToken">Cancels table decoding.</param>
    internal static void Read(ReadOnlySpan<byte> source, Span<uint> destination, int stride, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = ReadBlueGreenRed(source[(index * stride)..]);
        }
    }

    /// <summary>Reads three BGR sample bytes as one opaque RGBA pixel.</summary>
    /// <param name="source">The bytes starting at the blue component.</param>
    /// <returns>The little-endian RGBA pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint ReadBlueGreenRed(ReadOnlySpan<byte> source) => Pack(source[RedByte], source[1], source[0], byte.MaxValue);

    /// <summary>Combines straight-alpha samples in little-endian RGBA order.</summary>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <param name="alpha">The opacity sample.</param>
    /// <returns>The packed RGBA pixel.</returns>
    internal static uint Pack(uint red, uint green, uint blue, uint alpha) =>
        red | (green << BmpHeader.IndexDepth) | (blue << BmpHeader.WordDepth) | (alpha << BmpHeader.BlueGreenRedDepth);

    /// <summary>Returns a colour after validating its index against the colour table.</summary>
    /// <param name="palette">The unpacked RGBA palette.</param>
    /// <param name="index">The index encoded in the pixel data.</param>
    /// <returns>The packed RGBA pixel.</returns>
    /// <exception cref="InvalidDataException">The indexed pixel has no matching palette entry.</exception>
    internal static uint Lookup(ReadOnlySpan<uint> palette, int index) =>
        index < palette.Length ? palette[index] : throw MissingEntry();

    /// <summary>Reports an index outside the supplied palette.</summary>
    /// <returns>The format error.</returns>
    internal static InvalidDataException MissingEntry() => new("A BMP pixel refers to a missing palette entry.");
}
