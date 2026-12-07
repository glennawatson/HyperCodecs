// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Maps each block of an entropy image to the corresponding prefix group.</summary>
/// <param name="Pixels">The decoded map, or null for a shared group.</param>
/// <param name="Width">The row width of the map.</param>
/// <param name="BlockBits">The base-two exponent for the block edge length.</param>
/// <param name="GroupCount">The number of groups stored in the stream.</param>
internal readonly record struct WebpPrefixMap(uint[]? Pixels, int Width, int BlockBits, int GroupCount)
{
    /// <summary>The numerical position shift for the green byte.</summary>
    private const int GreenShift = 8;

    /// <summary>Retrieves the mapped group for a packed ARGB pixel.</summary>
    /// <param name="pixel">The decoded map pixel.</param>
    /// <returns>The index stored in the red and green channels.</returns>
    internal static int GroupOf(uint pixel) => (ushort)(pixel >> GreenShift);

    /// <summary>Finds a prefix group from a scan-line index in the entropy image.</summary>
    /// <param name="position">The scan-line index.</param>
    /// <param name="imageWidth">The width of the entropy image.</param>
    /// <returns>The prefix group index.</returns>
    internal int GroupAt(int position, int imageWidth) =>
        Pixels is { } pixels
            ? GroupOf(pixels[(((position / imageWidth) >> BlockBits) * Width) + ((position % imageWidth) >> BlockBits)])
            : 0;
}
