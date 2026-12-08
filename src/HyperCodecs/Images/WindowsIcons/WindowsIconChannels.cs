// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>Extracts packed bitfield channels from a Windows image bitmap.</summary>
internal static class WindowsIconChannels
{
    /// <summary>Gets the layout of uncompressed 16-bit images without explicit masks.</summary>
    internal static WindowsIconChannelsMasks RedGreenBlue555 => new(0x7C00, 0x03E0, 0x001F, 0);

    /// <summary>Reads and validates RGB masks and an optional alpha mask.</summary>
    /// <param name="source">The validated mask bytes.</param>
    /// <param name="depth">The number of bits storing one pixel.</param>
    /// <param name="hasAlpha">Whether the bitmap declares an alpha mask field.</param>
    /// <returns>The non-overlapping masks.</returns>
    /// <exception cref="InvalidDataException">A channel mask is invalid or overlaps another mask.</exception>
    internal static WindowsIconChannelsMasks Read(ReadOnlySpan<byte> source, int depth, bool hasAlpha)
    {
        const int BlueOffset = sizeof(uint) * 2;
        const int AlphaOffset = BlueOffset + sizeof(uint);
        var masks = new WindowsIconChannelsMasks(
            BinaryPrimitives.ReadUInt32LittleEndian(source),
            BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]),
            BinaryPrimitives.ReadUInt32LittleEndian(source[BlueOffset..]),
            hasAlpha ? BinaryPrimitives.ReadUInt32LittleEndian(source[AlphaOffset..]) : 0);

        if (!IsValid(masks.Red, depth) || !IsValid(masks.Green, depth) || !IsValid(masks.Blue, depth) || (masks.Alpha != 0 && !IsValid(masks.Alpha, depth)))
        {
            throw new InvalidDataException("A Windows image bitmap channel mask is invalid.");
        }

        if (BitOperations.PopCount(masks.Red | masks.Green | masks.Blue | masks.Alpha)
            != BitOperations.PopCount(masks.Red) + BitOperations.PopCount(masks.Green) + BitOperations.PopCount(masks.Blue) + BitOperations.PopCount(masks.Alpha))
        {
            throw new InvalidDataException("Windows image bitmap channel masks overlap.");
        }

        return masks;
    }

    /// <summary>Checks whether a mask consists of adjacent bits within the stored pixel.</summary>
    /// <param name="mask">The mask to check.</param>
    /// <param name="depth">The width of the stored pixel in bits.</param>
    /// <returns>Whether the mask selects a nonempty contiguous bit range.</returns>
    private static bool IsValid(uint mask, int depth)
    {
        var unshifted = mask >> BitOperations.TrailingZeroCount(mask);
        return mask != 0 && ((ulong)mask >> depth) == 0 && (unshifted & (unshifted + 1)) == 0;
    }
}
