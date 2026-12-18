// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Expands VP8L backward-reference lengths and distances.</summary>
internal static class WebpDistance
{
    /// <summary>The prefixes storing a value without additional bits.</summary>
    private const int DirectPrefixes = 4;

    /// <summary>The adjustment applied before calculating the number of extra bits.</summary>
    private const int ExtraBitsOffset = 2;

    /// <summary>The number of bits used to encode the horizontal component of the distance table.</summary>
    private const int HorizontalBits = 4;

    /// <summary>The distance table's encoded horizontal origin.</summary>
    private const int HorizontalOrigin = 8;

    /// <summary>The mask for the horizontal component.</summary>
    private const int HorizontalMask = (1 << HorizontalBits) - 1;

    /// <summary>Gets the RFC 9649 spatial offsets, packed as row and biased column nibbles.</summary>
    private static ReadOnlySpan<byte> Neighbors =>
    [
        0x18, 0x07, 0x17, 0x19, 0x28, 0x06, 0x27, 0x29, 0x16, 0x1A, 0x26, 0x2A,
        0x38, 0x05, 0x37, 0x39, 0x15, 0x1B, 0x36, 0x3A, 0x25, 0x2B, 0x48, 0x04,
        0x47, 0x49, 0x14, 0x1C, 0x35, 0x3B, 0x46, 0x4A, 0x24, 0x2C, 0x58, 0x45,
        0x4B, 0x34, 0x3C, 0x03, 0x57, 0x59, 0x13, 0x1D, 0x56, 0x5A, 0x23, 0x2D,
        0x44, 0x4C, 0x55, 0x5B, 0x33, 0x3D, 0x68, 0x02, 0x67, 0x69, 0x12, 0x1E,
        0x66, 0x6A, 0x22, 0x2E, 0x54, 0x5C, 0x43, 0x4D, 0x65, 0x6B, 0x32, 0x3E,
        0x78, 0x01, 0x77, 0x79, 0x53, 0x5D, 0x11, 0x1F, 0x64, 0x6C, 0x42, 0x4E,
        0x76, 0x7A, 0x21, 0x2F, 0x75, 0x7B, 0x31, 0x3F, 0x63, 0x6D, 0x52, 0x5E,
        0x00, 0x74, 0x7C, 0x41, 0x4F, 0x10, 0x20, 0x62, 0x6E, 0x30, 0x73, 0x7D,
        0x51, 0x5F, 0x40, 0x72, 0x7E, 0x61, 0x6F, 0x50, 0x71, 0x7F, 0x60, 0x70,
    ];

    /// <summary>Converts a prefix and extra bits into its positive integer value.</summary>
    /// <param name="bits">The bitstream holding the extra bits.</param>
    /// <param name="prefix">The prefix symbol.</param>
    /// <returns>The expanded length or distance code.</returns>
    internal static int ReadValue(scoped ref WebpBits bits, int prefix)
    {
        if (prefix < DirectPrefixes)
        {
            return prefix + 1;
        }

        var extra = (prefix - ExtraBitsOffset) >> 1;
        return ((ExtraBitsOffset + (prefix & 1)) << extra) + bits.Read(extra) + 1;
    }

    /// <summary>Maps a distance code to a scan-line distance.</summary>
    /// <param name="code">The expanded distance code.</param>
    /// <param name="width">The current entropy image width.</param>
    /// <returns>The distance at which to start the copy.</returns>
    internal static int ToOffset(int code, int width)
    {
        var neighbors = Neighbors;
        if (code > neighbors.Length)
        {
            return code - neighbors.Length;
        }

        var offset = neighbors[code - 1];
        var x = HorizontalOrigin - (offset & HorizontalMask);
        return Math.Max(1, x + ((offset >> HorizontalBits) * width));
    }
}
