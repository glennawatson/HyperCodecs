// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Eps;

/// <summary>Vectorizes contiguous runs of hexadecimal eight-bit preview pixels.</summary>
internal static class EpsGray8
{
    /// <summary>The number of complete source pixels decoded by one input vector.</summary>
    internal const int PixelsPerBlock = 8;

    /// <summary>The indices of the high nibble for the first four packed pixels.</summary>
    private static readonly Vector128<byte> FirstHigh = Vector128.Create((byte)0x00, 0x00, 0x00, 0x00, 0x02, 0x02, 0x02, 0x02, 0x04, 0x04, 0x04, 0x04, 0x06, 0x06, 0x06, 0x06);

    /// <summary>The indices of the low nibble for the first four packed pixels.</summary>
    private static readonly Vector128<byte> FirstLow = Vector128.Create((byte)0x01, 0x01, 0x01, 0x01, 0x03, 0x03, 0x03, 0x03, 0x05, 0x05, 0x05, 0x05, 0x07, 0x07, 0x07, 0x07);

    /// <summary>The indices of the high nibble for the next four packed pixels.</summary>
    private static readonly Vector128<byte> LastHigh = Vector128.Create((byte)0x08, 0x08, 0x08, 0x08, 0x0A, 0x0A, 0x0A, 0x0A, 0x0C, 0x0C, 0x0C, 0x0C, 0x0E, 0x0E, 0x0E, 0x0E);

    /// <summary>The indices of the low nibble for the next four packed pixels.</summary>
    private static readonly Vector128<byte> LastLow = Vector128.Create((byte)0x09, 0x09, 0x09, 0x09, 0x0B, 0x0B, 0x0B, 0x0B, 0x0D, 0x0D, 0x0D, 0x0D, 0x0F, 0x0F, 0x0F, 0x0F);

    /// <summary>The opaque alpha channel for each packed pixel.</summary>
    private static readonly Vector128<byte> Alpha = Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Decodes eight pixels if their sixteen characters are consecutive valid digits.</summary>
    /// <param name="source">The unconsumed preview text.</param>
    /// <param name="destination">The next packed RGBA8 output pixels.</param>
    /// <returns>Whether a block was consumed and written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryDecode(ref ReadOnlySpan<byte> source, scoped Span<byte> destination) =>
        TryDecode(ref source, destination, Vector128.IsHardwareAccelerated);

    /// <summary>Decodes eight pixels if their sixteen characters are consecutive valid digits.</summary>
    /// <param name="source">The unconsumed preview text.</param>
    /// <param name="destination">The next packed RGBA8 output pixels.</param>
    /// <param name="vectorized">Whether vector hardware is available.</param>
    /// <returns>Whether a block was consumed and written.</returns>
    internal static bool TryDecode(ref ReadOnlySpan<byte> source, scoped Span<byte> destination, bool vectorized)
    {
        const byte ToLowerBit = 0x20;
        const byte AlphabetOffset = 10;
        if (!vectorized || source.Length < Vector128<byte>.Count)
        {
            return false;
        }

        var characters = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
        var digits = InRange(characters, (byte)'0', (byte)'9');
        var lowercase = characters | Vector128.Create(ToLowerBit);
        var letters = InRange(lowercase, (byte)'a', (byte)'f');
        if (!Vector128.EqualsAll(digits | letters, Vector128<byte>.AllBitsSet))
        {
            return false;
        }

        var nibble = Vector128.ConditionalSelect(digits, characters - Vector128.Create((byte)'0'), lowercase - Vector128.Create((byte)'a') + Vector128.Create(AlphabetOffset));
        WritePixels(nibble, FirstHigh, FirstLow, destination);
        WritePixels(nibble, LastHigh, LastLow, destination[Vector128<byte>.Count..]);
        source = source[Vector128<byte>.Count..];
        return true;
    }

    /// <summary>Makes a byte mask for hexadecimal character classification.</summary>
    /// <param name="characters">The character bytes.</param>
    /// <param name="minimum">The inclusive start of the accepted range.</param>
    /// <param name="maximum">The inclusive end of the accepted range.</param>
    /// <returns>A mask with all bits set for characters inside the range.</returns>
    private static Vector128<byte> InRange(Vector128<byte> characters, byte minimum, byte maximum) =>
        Vector128.GreaterThanOrEqual(characters, Vector128.Create(minimum)) & Vector128.LessThanOrEqual(characters, Vector128.Create(maximum));

    /// <summary>Reassembles a set of four gray-and-alpha pixels from the decoded nibbles.</summary>
    /// <param name="nibble">The sixteen hexadecimal digit values.</param>
    /// <param name="high">The high digit index of each output channel.</param>
    /// <param name="low">The low digit index of each output channel.</param>
    /// <param name="destination">The first four RGBA8 pixels of the supplied span.</param>
    private static void WritePixels(Vector128<byte> nibble, Vector128<byte> high, Vector128<byte> low, Span<byte> destination)
    {
        const int BitsPerNibble = 4;
        var gray = Vector128.ShiftLeft(Vector128.Shuffle(nibble, high), BitsPerNibble) | Vector128.Shuffle(nibble, low);
        ((Vector128<byte>.AllBitsSet - gray) | Alpha).CopyTo(destination);
    }
}
