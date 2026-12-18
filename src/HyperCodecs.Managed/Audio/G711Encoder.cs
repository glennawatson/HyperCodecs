// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Audio;

/// <summary>Compands signed linear PCM into the eight-bit code words of ITU-T G.711 Tables 1 and 2.</summary>
public static class G711Encoder
{
    /// <summary>The maximum samples between cancellation checks.</summary>
    internal const int BlockSamples = 65_536;

    /// <summary>The arithmetic shift that copies the PCM sign to all bits.</summary>
    private const int SignShift = 15;

    /// <summary>The highest bit in a code word.</summary>
    private const int Polarity = 0x80;

    /// <summary>The bit position of the three-bit segment field.</summary>
    private const int SegmentShift = 4;

    /// <summary>The lower four bits of a code word.</summary>
    private const int MantissaMask = 0x0F;

    /// <summary>The leading bit position in a normalized magnitude.</summary>
    private const int SegmentBase = 7;

    /// <summary>The shift from a normalized magnitude to the four-bit mantissa.</summary>
    private const int MantissaShift = 3;

    /// <summary>The magnitude at which A-law transitions from constant to logarithmic step sizes.</summary>
    private const int ALawMinimumSegment = 0xFF;

    /// <summary>The polarity bit and the even-numbered bits inverted in Table 1.</summary>
    private const int ALawInversion = 0xD5;

    /// <summary>The mu-law bias of 33 uniform units, scaled to PCM16.</summary>
    private const ushort MuLawBias = 0x84;

    /// <summary>The right shift used for the high half of the segment search.</summary>
    private const int SegmentHalf = 4;

    /// <summary>The right shift used for the middle step of the segment search.</summary>
    private const int SegmentQuarter = 2;

    /// <summary>Writes one G.711 byte for each signed 16-bit linear PCM sample.</summary>
    /// <param name="samples">The input samples, in channel order and without resampling.</param>
    /// <param name="destination">The output bytes; must not overlap the input and must fit one byte per sample.</param>
    /// <param name="law">The A-law or mu-law mapping.</param>
    /// <param name="cancellationToken">Cancels between sample blocks.</param>
    public static void Encode(ReadOnlySpan<short> samples, Span<byte> destination, G711Law law, CancellationToken cancellationToken)
    {
        ValidateLaw(law);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, samples.Length, nameof(destination));
        var data = destination[..samples.Length];
        ArgumentOutOfRangeException.ThrowIfEqual(LinearPcmBuffer.Overlaps(samples, data), true, nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();
        for (var offset = 0; offset < samples.Length;)
        {
            var count = Math.Min(BlockSamples, samples.Length - offset);
            EncodeBlock(samples.Slice(offset, count), data.Slice(offset, count), law);
            offset += count;
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Rejects unknown code mappings before any output is written.</summary>
    /// <param name="law">The requested law.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ValidateLaw(G711Law law) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)law, (uint)G711Law.MuLaw, nameof(law));

    /// <summary>Compands one bounded block of validated samples directly into its output span.</summary>
    /// <param name="samples">The signed linear PCM.</param>
    /// <param name="output">The one-byte-per-sample destination.</param>
    /// <param name="law">The validated companding curve.</param>
    internal static void EncodeBlock(ReadOnlySpan<short> samples, Span<byte> output, G711Law law)
    {
        var useALaw = law == G711Law.ALaw;
        var offset = 0;
        if (Vector.IsHardwareAccelerated)
        {
            offset = EncodeVectors(samples, output, useALaw);
        }

        for (; offset < samples.Length; offset++)
        {
            output[offset] = useALaw ? EncodeALaw(samples[offset]) : EncodeMuLaw(samples[offset]);
        }
    }

    /// <summary>Encodes the G.711 A-law decision intervals from Table 1, with ties toward the larger signed input.</summary>
    /// <param name="sample">The signed linear PCM sample.</param>
    /// <returns>The A-law code word.</returns>
    private static byte EncodeALaw(short sample)
    {
        var sign = sample >> SignShift;
        var magnitude = sample ^ sign;
        var segment = BitOperations.Log2((uint)(magnitude | ALawMinimumSegment)) - SegmentBase;
        var mantissa = magnitude >> (Math.Max(segment, 1) + MantissaShift);
        var code = (segment << SegmentShift) | (mantissa & MantissaMask);
        return (byte)(code ^ ALawInversion ^ (sign & Polarity));
    }

    /// <summary>Encodes the G.711 mu-law decision intervals from Table 2, including unrestricted zero code words.</summary>
    /// <param name="sample">The signed linear PCM sample.</param>
    /// <returns>The mu-law code word.</returns>
    private static byte EncodeMuLaw(short sample)
    {
        var sign = sample >> SignShift;
        var biased = Math.Min((sample ^ sign) + MuLawBias, short.MaxValue);
        var segment = BitOperations.Log2((uint)biased) - SegmentBase;
        var code = (segment << SegmentShift) | ((biased >> (segment + MantissaShift)) & MantissaMask);
        return (byte)(code ^ byte.MaxValue ^ (sign & Polarity));
    }

    /// <summary>Compands and narrows complete batches of PCM16 lanes.</summary>
    /// <param name="samples">The signed linear PCM.</param>
    /// <param name="output">The destination bytes.</param>
    /// <param name="useALaw">Whether to encode A-law instead of mu-law.</param>
    /// <returns>The samples consumed before the scalar tail.</returns>
    private static int EncodeVectors(ReadOnlySpan<short> samples, Span<byte> output, bool useALaw)
    {
        var offset = 0;
        for (; offset <= samples.Length - Vector<byte>.Count; offset += Vector<byte>.Count)
        {
            var first = Vector.LoadUnsafe(in samples[offset]);
            var second = Vector.LoadUnsafe(in samples[offset + Vector<short>.Count]);
            if (useALaw)
            {
                Vector.Narrow(EncodeALawVector(first), EncodeALawVector(second)).StoreUnsafe(ref output[offset]);
            }
            else
            {
                Vector.Narrow(EncodeMuLawVector(first), EncodeMuLawVector(second)).StoreUnsafe(ref output[offset]);
            }
        }

        return offset;
    }

    /// <summary>Applies the A-law mapping to one vector of linear samples.</summary>
    /// <param name="samples">The linear signed samples.</param>
    /// <returns>The encoded words in the low bytes of each lane.</returns>
    private static Vector<ushort> EncodeALawVector(Vector<short> samples)
    {
        var sign = samples >> SignShift;
        var magnitude = Vector.AsVectorUInt16(samples ^ sign);
        var segment = Normalize(ref magnitude);
        var mantissa = Vector.ConditionalSelect(Vector.Equals(segment, Vector<ushort>.Zero), magnitude >> SegmentShift, magnitude >> MantissaShift);
        var code = (segment << SegmentShift) | (mantissa & new Vector<ushort>(MantissaMask));
        return code ^ new Vector<ushort>(ALawInversion) ^ (Vector.AsVectorUInt16(sign) & new Vector<ushort>(Polarity));
    }

    /// <summary>Applies the mu-law mapping to one vector of linear samples.</summary>
    /// <param name="samples">The linear signed samples.</param>
    /// <returns>The encoded words in the low bytes of each lane.</returns>
    private static Vector<ushort> EncodeMuLawVector(Vector<short> samples)
    {
        var sign = samples >> SignShift;
        var magnitude = Vector.Min(Vector.AsVectorUInt16(samples ^ sign) + new Vector<ushort>(MuLawBias), new((ushort)short.MaxValue));
        var segment = Normalize(ref magnitude);
        var code = (segment << SegmentShift) | ((magnitude >> MantissaShift) & new Vector<ushort>(MantissaMask));
        return code ^ new Vector<ushort>(byte.MaxValue) ^ (Vector.AsVectorUInt16(sign) & new Vector<ushort>(Polarity));
    }

    /// <summary>Moves each lane's leading bit to bit seven without variable vector shifts.</summary>
    /// <param name="magnitude">The magnitudes, replaced by the shifted values. Values below 256 are not shifted.</param>
    /// <returns>The shift count for each lane.</returns>
    private static Vector<ushort> Normalize(ref Vector<ushort> magnitude)
    {
        var high = Vector.GreaterThan(magnitude, new(0x07FF));
        magnitude = Vector.ConditionalSelect(high, magnitude >> SegmentHalf, magnitude);
        var middle = Vector.GreaterThan(magnitude, new(0x01FF));
        magnitude = Vector.ConditionalSelect(middle, magnitude >> SegmentQuarter, magnitude);
        var low = Vector.GreaterThan(magnitude, new(0x00FF));
        magnitude = Vector.ConditionalSelect(low, magnitude >> 1, magnitude);
        return (high & new Vector<ushort>(SegmentHalf)) | (middle & new Vector<ushort>(SegmentQuarter)) | (low & Vector<ushort>.One);
    }
}
