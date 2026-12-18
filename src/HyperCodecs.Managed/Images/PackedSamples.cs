// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>
/// Unpacks rows of 1, 2, 4, 8 or 16-bit samples, packed most significant bit first as in PDF, TIFF and PNG, into one byte
/// per sample. A 16-bit sample is rounded to 8 bits.
/// </summary>
public static class PackedSamples
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of a wide sample.</summary>
    private const int WideBits = 16;

    /// <summary>The entries in each component's lookup table.</summary>
    private const int TableSize = 256;

    /// <summary>The lower and upper bounds in one colour-key range.</summary>
    private const int KeyBounds = 2;

    /// <summary>Half of the largest 16-bit sample, for rounding.</summary>
    private const int HalfWide = ushort.MaxValue / 2;

    /// <summary>Gets the bytes a packed row of samples occupies.</summary>
    /// <param name="samples">The samples in the row: pixels times components.</param>
    /// <param name="bitsPerSample">1, 2, 4, 8 or 16.</param>
    /// <returns>The row length rounded up to whole bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative or the depth is not supported.</exception>
    public static int GetPackedLength(int samples, int bitsPerSample)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(samples);
        CheckDepth(bitsPerSample);
        return checked((int)((((long)samples * bitsPerSample) + ByteBits - 1) / ByteBits));
    }

    /// <summary>Unpacks raw sample values: 0 to 2^bits - 1 below 8 bits, and 16-bit samples rounded to 0 to 255.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bitsPerSample">1, 2, 4, 8 or 16.</param>
    /// <param name="samples">One byte per sample; its length is the sample count.</param>
    /// <exception cref="ArgumentOutOfRangeException">The depth is not supported.</exception>
    /// <exception cref="ArgumentException">The packed row is too short for the samples.</exception>
    public static void Unpack(ReadOnlySpan<byte> packed, int bitsPerSample, Span<byte> samples)
    {
        CheckRow(packed, bitsPerSample, samples.Length);
        switch (bitsPerSample)
        {
            case ByteBits:
            {
                packed[..samples.Length].CopyTo(samples);
                return;
            }

            case WideBits:
            {
                for (var index = 0; index < samples.Length; index++)
                {
                    samples[index] = Narrow(BinaryPrimitives.ReadUInt16BigEndian(packed[(index * sizeof(ushort))..]));
                }

                return;
            }

            default:
            {
                UnpackBits(packed, bitsPerSample, samples);
                return;
            }
        }
    }

    /// <summary>
    /// Unpacks samples and maps each one through its component's table. Sample i belongs to component i modulo the number of
    /// tables. Each table has 256 entries and is indexed by the raw value, or by the rounded 8-bit value for 16-bit samples.
    /// </summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bitsPerSample">1, 2, 4, 8 or 16.</param>
    /// <param name="tables">One 256-entry table per component, one after another.</param>
    /// <param name="samples">One byte per sample; its length is the sample count and a multiple of the component count.</param>
    /// <exception cref="ArgumentOutOfRangeException">The depth is not supported.</exception>
    /// <exception cref="ArgumentException">The tables are not whole, or the row does not hold whole pixels.</exception>
    public static void Unpack(ReadOnlySpan<byte> packed, int bitsPerSample, ReadOnlySpan<byte> tables, Span<byte> samples)
    {
        var components = CheckTables(tables, samples);
        Unpack(packed, bitsPerSample, samples);
        for (var component = 0; component < components; component++)
        {
            var table = tables.Slice(component * TableSize, TableSize);
            for (var index = component; index < samples.Length; index += components)
            {
                samples[index] = table[samples[index]];
            }
        }
    }

    /// <summary>Maps packed samples and writes zero alpha for pixels whose raw samples all fall within the colour key.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bitsPerSample">1, 2, 4, 8 or 16.</param>
    /// <param name="tables">One 256-entry table per component. Wide samples are rounded only for this lookup.</param>
    /// <param name="colorKey">Inclusive lower and upper raw sample values for each component.</param>
    /// <param name="samples">One byte per sample, with no overlap with the inputs or alpha.</param>
    /// <param name="alpha">One byte per pixel, either 0 or 255, with no overlap with the inputs.</param>
    /// <exception cref="ArgumentOutOfRangeException">The depth is not supported.</exception>
    /// <exception cref="ArgumentException">The row, tables or outputs have inconsistent lengths, or the outputs overlap another span.</exception>
    public static void Unpack(ReadOnlySpan<byte> packed, int bitsPerSample, ReadOnlySpan<byte> tables, ReadOnlySpan<int> colorKey, Span<byte> samples, Span<byte> alpha)
    {
        var components = CheckTables(tables, samples);
        if (colorKey.Length != components * KeyBounds)
        {
            throw new ArgumentException("The colour key must hold two bounds per component.", nameof(colorKey));
        }

        if (alpha.Length != samples.Length / components)
        {
            throw new ArgumentException("The alpha must hold one byte per pixel.", nameof(alpha));
        }

        CheckRow(packed, bitsPerSample, samples.Length);
        CheckSeparateOutputs(packed, tables, MemoryMarshal.AsBytes(colorKey), samples, alpha);

        var index = 0;
        for (var pixel = 0; pixel < alpha.Length; pixel++)
        {
            var transparent = true;
            for (var component = 0; component < components; component++)
            {
                var raw = ReadRaw(packed, bitsPerSample, index);
                var key = component * KeyBounds;
                transparent &= raw >= colorKey[key] && raw <= colorKey[key + 1];
                samples[index] = tables[(component * TableSize) + (bitsPerSample == WideBits ? Narrow(raw) : raw)];
                index++;
            }

            alpha[pixel] = transparent ? (byte)0 : byte.MaxValue;
        }
    }

    /// <summary>Gets the component count and checks that the row holds complete pixels.</summary>
    /// <param name="tables">The lookup tables.</param>
    /// <param name="samples">The output samples.</param>
    /// <returns>The component count.</returns>
    /// <exception cref="ArgumentException">The tables are incomplete or the sample count is not a whole number of pixels.</exception>
    private static int CheckTables(ReadOnlySpan<byte> tables, Span<byte> samples)
    {
        var components = tables.Length / TableSize;
        if (components == 0 || tables.Length % TableSize != 0)
        {
            throw new ArgumentException("The tables must hold 256 entries for each component.", nameof(tables));
        }

        if (samples.Length % components != 0)
        {
            throw new ArgumentException("The row must hold whole pixels.", nameof(samples));
        }

        return components;
    }

    /// <summary>Prevents writing output over another destination or an input that has not been read.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="tables">The lookup tables.</param>
    /// <param name="key">The bytes of the colour-key bounds.</param>
    /// <param name="samples">The unpacked output.</param>
    /// <param name="alpha">The alpha output.</param>
    /// <exception cref="ArgumentException">An output span overlaps another span.</exception>
    private static void CheckSeparateOutputs(ReadOnlySpan<byte> packed, ReadOnlySpan<byte> tables, ReadOnlySpan<byte> key, Span<byte> samples, Span<byte> alpha)
    {
        if (packed.Overlaps(samples) || tables.Overlaps(samples) || key.Overlaps(samples) || samples.Overlaps(alpha))
        {
            throw new ArgumentException("The samples must not overlap another span.", nameof(samples));
        }

        if (packed.Overlaps(alpha) || tables.Overlaps(alpha) || key.Overlaps(alpha))
        {
            throw new ArgumentException("The alpha must not overlap an input.", nameof(alpha));
        }
    }

    /// <summary>Reads a sample before any rounding or component mapping.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bits">The sample depth.</param>
    /// <param name="index">The sample index.</param>
    /// <returns>The raw sample value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadRaw(ReadOnlySpan<byte> packed, int bits, int index) => bits switch
    {
        ByteBits => packed[index],
        WideBits => BinaryPrimitives.ReadUInt16BigEndian(packed[(index * sizeof(ushort))..]),
        _ => ReadBits(packed, bits, index, ByteBits / bits, (1 << bits) - 1),
    };

    /// <summary>Unpacks 1, 2 or 4-bit samples, a whole source byte at a time.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bits">The bits per sample.</param>
    /// <param name="samples">The samples.</param>
    private static void UnpackBits(ReadOnlySpan<byte> packed, int bits, Span<byte> samples)
    {
        var perByte = ByteBits / bits;
        var mask = (1 << bits) - 1;
        var whole = samples.Length / perByte;
        for (var source = 0; source < whole; source++)
        {
            var value = packed[source];
            var target = samples.Slice(source * perByte, perByte);
            for (var slot = 0; slot < perByte; slot++)
            {
                target[slot] = (byte)((value >> (ByteBits - (bits * (slot + 1)))) & mask);
            }
        }

        for (var index = whole * perByte; index < samples.Length; index++)
        {
            samples[index] = ReadBits(packed, bits, index, perByte, mask);
        }
    }

    /// <summary>Reads one byte-aligned group slot without multiplying a row-wide sample index by its bit depth.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bits">The sample depth.</param>
    /// <param name="index">The sample index.</param>
    /// <param name="perByte">The samples in one byte.</param>
    /// <param name="mask">The mask for one sample.</param>
    /// <returns>The raw value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ReadBits(ReadOnlySpan<byte> packed, int bits, int index, int perByte, int mask) =>
        (byte)((packed[index / perByte] >> (ByteBits - (bits * ((index % perByte) + 1)))) & mask);

    /// <summary>Rounds a 16-bit sample to 8 bits.</summary>
    /// <param name="value">The sample.</param>
    /// <returns>The nearest 8-bit sample.</returns>
    private static byte Narrow(int value) => (byte)(((value * byte.MaxValue) + HalfWide) / ushort.MaxValue);

    /// <summary>Checks the depth and that the packed row holds the samples.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bitsPerSample">The bits per sample.</param>
    /// <param name="count">The samples.</param>
    /// <exception cref="ArgumentOutOfRangeException">The depth is not supported.</exception>
    /// <exception cref="ArgumentException">The packed row is too short.</exception>
    private static void CheckRow(ReadOnlySpan<byte> packed, int bitsPerSample, int count)
    {
        if (packed.Length < GetPackedLength(count, bitsPerSample))
        {
            throw new ArgumentException("The packed row is too short for the samples.", nameof(packed));
        }
    }

    /// <summary>Rejects a depth other than 1, 2, 4, 8 or 16.</summary>
    /// <param name="bitsPerSample">The bits per sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">The depth is not supported.</exception>
    private static void CheckDepth(int bitsPerSample)
    {
        // A depth divides a byte evenly exactly when it is a power of two up to 8.
        if (bitsPerSample != WideBits && (bitsPerSample is < 1 or > ByteBits || !int.IsPow2(bitsPerSample)))
        {
            throw new ArgumentOutOfRangeException(nameof(bitsPerSample), bitsPerSample, "Samples must have 1, 2, 4, 8 or 16 bits.");
        }
    }
}
