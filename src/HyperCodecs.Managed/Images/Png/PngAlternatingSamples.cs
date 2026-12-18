// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Scatters whole bytes into the alternating sample positions used by Adam7.</summary>
internal static class PngAlternatingSamples
{
    /// <summary>The distance between successive samples of a two-column pass.</summary>
    internal const int Step = 2;

    /// <summary>The odd bit positions in a word.</summary>
    private const ushort OddBits = 0x5555;

    /// <summary>The odd two-bit groups in a word.</summary>
    private const ushort OddPairs = 0x3333;

    /// <summary>The odd nibbles in a word.</summary>
    private const ushort OddNibbles = 0x0F0F;

    /// <summary>The bit depth of a packed nibble.</summary>
    private const int NibbleBits = PngHeader.ByteBits / Step;

    /// <summary>Reverses the byte order in each consecutive word.</summary>
    private static readonly Vector128<byte> SwapWords = Vector128.Create((byte)0x01, 0x00, 0x03, 0x02, 0x05, 0x04, 0x07, 0x06, 0x09, 0x08, 0x0B, 0x0A, 0x0D, 0x0C, 0x0F, 0x0E);

    /// <summary>Writes complete vectors of subsampled pixels while retaining other pixels in the same destination bytes.</summary>
    /// <param name="source">The adjacent samples of the Adam7 scanline.</param>
    /// <param name="destination">The exact full destination row.</param>
    /// <param name="scanline">The pass positions.</param>
    /// <param name="depth">The number of bits in one sample.</param>
    /// <returns>The number of samples already written.</returns>
    internal static int Write(ReadOnlySpan<byte> source, Span<byte> destination, PngPassScanline scanline, int depth)
    {
        if (!Vector128.IsHardwareAccelerated || scanline.Step != Step)
        {
            return 0;
        }

        var samplesPerByte = PngHeader.ByteBits / depth;
        var length = Math.Min(scanline.Width / samplesPerByte, destination.Length / Step);
        var shift = scanline.X == 0 ? depth : 0;
        var mask = InFileOrder(Vector128.Create((ushort)(Mask(depth) << shift)));
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(destination);
        var index = 0;
        for (; index <= length - sizeof(ulong); index += sizeof(ulong))
        {
            var packed = Vector64.LoadUnsafe(ref input, (nuint)index).ToVector128Unsafe();
            var expanded = Dilate(Vector128.WidenLower(packed), depth) << shift;
            var offset = (nuint)(index * Step);
            var previous = Vector128.LoadUnsafe(ref output, offset);
            Vector128.ConditionalSelect(mask, InFileOrder(expanded), previous).StoreUnsafe(ref output, offset);
        }

        return index * samplesPerByte;
    }

    /// <summary>Gives the bit positions for the second sample of each pair.</summary>
    /// <param name="depth">The number of bits in each sample.</param>
    /// <returns>The big-endian output word mask before applying the pass phase.</returns>
    private static ushort Mask(int depth) => depth switch
    {
        1 => OddBits,
        Step => OddPairs,
        NibbleBits => OddNibbles,
        _ => byte.MaxValue,
    };

    /// <summary>Spaces samples apart within each word by inserting an equal-width gap.</summary>
    /// <param name="samples">The packed source bytes widened to separate lanes.</param>
    /// <param name="depth">The number of bits in each sample.</param>
    /// <returns>One word with gaps for each original byte.</returns>
    private static Vector128<ushort> Dilate(Vector128<ushort> samples, int depth)
    {
        if (depth == PngHeader.ByteBits)
        {
            return samples;
        }

        samples = (samples | (samples << NibbleBits)) & Vector128.Create(OddNibbles);
        if (depth <= Step)
        {
            samples = (samples | (samples << Step)) & Vector128.Create(OddPairs);
        }

        return depth == 1 ? (samples | (samples << 1)) & Vector128.Create(OddBits) : samples;
    }

    /// <summary>Converts interleaved words to PNG's high-bit-first byte order.</summary>
    /// <param name="samples">The widened words.</param>
    /// <returns>The raw PNG bytes.</returns>
    private static Vector128<byte> InFileOrder(Vector128<ushort> samples) => BitConverter.IsLittleEndian
        ? Vector128.Shuffle(samples.AsByte(), SwapWords)
        : samples.AsByte();
}
