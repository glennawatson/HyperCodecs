// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Djvu;

/// <summary>Selects RGBA foreground pixels using an MSB-first mask.</summary>
internal static class DjvuMaskPixels
{
    /// <summary>The first bit consumed from a packed mask byte.</summary>
    private const int FirstBit = 0x80;

    /// <summary>Gets the native-order word for an opaque black RGBA pixel.</summary>
    internal static uint Black => MemoryMarshal.Read<uint>(OpaqueBlackBytes);

    /// <summary>Gets the opaque black pixel as memory-order red, green, blue and alpha bytes.</summary>
    private static ReadOnlySpan<byte> OpaqueBlackBytes => [0, 0, 0, byte.MaxValue];

    /// <summary>Gets the mask-byte bit for each lane in an eight-pixel block.</summary>
    private static Vector256<uint> MaskBits256 => Vector256.Create(0x80U, 0x40U, 0x20U, 0x10U, 0x08U, 0x04U, 0x02U, 0x01U);

    /// <summary>Gets the mask-nibble bit for each lane in a four-pixel block.</summary>
    private static Vector128<uint> MaskBits128 => Vector128.Create(0x08U, 0x04U, 0x02U, 0x01U);

    /// <summary>Overlays selected pixels, processing each complete mask byte as a block.</summary>
    /// <param name="destination">The packed RGBA background words.</param>
    /// <param name="foreground">The matching foreground words, or empty for black.</param>
    /// <param name="mask">The packed bits, with padding only after the last pixel.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CompositeRow(Span<uint> destination, ReadOnlySpan<uint> foreground, ReadOnlySpan<byte> mask) =>
        CompositeRow(destination, foreground, mask, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);

    /// <summary>Overlays selected pixels using the stated vector widths.</summary>
    /// <param name="destination">The packed RGBA background words.</param>
    /// <param name="foreground">The matching foreground words, or empty for black.</param>
    /// <param name="mask">The packed bits, with padding only after the last pixel.</param>
    /// <param name="wide">Whether eight-lane vectors may be used.</param>
    /// <param name="narrow">Whether four-lane vectors may be used.</param>
    internal static void CompositeRow(Span<uint> destination, ReadOnlySpan<uint> foreground, ReadOnlySpan<byte> mask, bool wide, bool narrow)
    {
        if (!narrow && !wide)
        {
            CompositeScalar(destination, foreground, mask);
            return;
        }

        var blocks = destination.Length / DjvuCcittGroupFour.PixelsPerByte;
        for (var block = 0; block < blocks; block++)
        {
            var bits = mask[block];
            if (bits == 0)
            {
                continue;
            }

            var start = block * DjvuCcittGroupFour.PixelsPerByte;
            var background = destination.Slice(start, DjvuCcittGroupFour.PixelsPerByte);
            var colors = foreground.IsEmpty ? foreground : foreground.Slice(start, DjvuCcittGroupFour.PixelsPerByte);
            CompositeBlock(background, colors, bits, wide);
        }

        var tail = blocks * DjvuCcittGroupFour.PixelsPerByte;
        CompositeScalar(destination[tail..], foreground.IsEmpty ? foreground : foreground[tail..], mask[blocks..]);
    }

    /// <summary>Overlays selected pixels without hardware acceleration.</summary>
    /// <param name="destination">The packed RGBA background words.</param>
    /// <param name="foreground">The matching foreground words, or empty for black.</param>
    /// <param name="mask">The packed bits, starting at a byte boundary.</param>
    internal static void CompositeScalar(Span<uint> destination, ReadOnlySpan<uint> foreground, ReadOnlySpan<byte> mask)
    {
        for (var column = 0; column < destination.Length; column++)
        {
            var index = column / DjvuCcittGroupFour.PixelsPerByte;
            var bit = FirstBit >> (column % DjvuCcittGroupFour.PixelsPerByte);
            if ((mask[index] & bit) != 0)
            {
                destination[column] = foreground.IsEmpty ? Black : foreground[column];
            }
        }
    }

    /// <summary>Overlays a full eight-pixel block using the largest available vector.</summary>
    /// <param name="destination">The eight destination words.</param>
    /// <param name="foreground">The eight foreground words, or empty for black.</param>
    /// <param name="bits">The nonzero mask byte.</param>
    /// <param name="wide">Whether an eight-lane vector may be used.</param>
    private static void CompositeBlock(Span<uint> destination, ReadOnlySpan<uint> foreground, byte bits, bool wide)
    {
        if (bits == byte.MaxValue)
        {
            CopyOpaque(destination, foreground);
            return;
        }

        if (wide)
        {
            CompositeEight(destination, foreground, bits);
            return;
        }

        var half = Vector128<uint>.Count;
        CompositeFour(destination, foreground, (uint)(bits >> half));
        CompositeFour(destination[half..], foreground.IsEmpty ? foreground : foreground[half..], bits);
    }

    /// <summary>Overlays a block in which all pixels are selected.</summary>
    /// <param name="destination">The selected destination words.</param>
    /// <param name="foreground">The replacement words, or empty for black.</param>
    private static void CopyOpaque(Span<uint> destination, ReadOnlySpan<uint> foreground)
    {
        if (foreground.IsEmpty)
        {
            destination.Fill(Black);
            return;
        }

        foreground.CopyTo(destination);
    }

    /// <summary>Blends one mask byte and eight RGBA pixels at once.</summary>
    /// <param name="destination">The eight destination words.</param>
    /// <param name="foreground">The matching foreground words, or empty for black.</param>
    /// <param name="bits">The mask byte in left-to-right bit order.</param>
    private static void CompositeEight(Span<uint> destination, ReadOnlySpan<uint> foreground, byte bits)
    {
        ref var target = ref MemoryMarshal.GetReference(destination);
        var background = Vector256.LoadUnsafe(ref target);
        var colors = foreground.IsEmpty ? Vector256.Create(Black) : Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(foreground));
        var selection = Vector256.Equals(Vector256.Create((uint)bits) & MaskBits256, MaskBits256);
        Vector256.ConditionalSelect(selection, colors, background).StoreUnsafe(ref target);
    }

    /// <summary>Blends the lower four mask bits and four RGBA pixels at once.</summary>
    /// <param name="destination">At least four destination words.</param>
    /// <param name="foreground">The matching foreground words, or empty for black.</param>
    /// <param name="bits">The mask nibble in the lower four bits.</param>
    private static void CompositeFour(Span<uint> destination, ReadOnlySpan<uint> foreground, uint bits)
    {
        ref var target = ref MemoryMarshal.GetReference(destination);
        var background = Vector128.LoadUnsafe(ref target);
        var colors = foreground.IsEmpty ? Vector128.Create(Black) : Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(foreground));
        var selection = Vector128.Equals(Vector128.Create(bits) & MaskBits128, MaskBits128);
        Vector128.ConditionalSelect(selection, colors, background).StoreUnsafe(ref target);
    }
}
