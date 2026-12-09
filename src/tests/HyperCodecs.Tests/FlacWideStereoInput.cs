// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Checksums;
using HyperCodecs.Flac;

namespace HyperCodecs.Tests;

/// <summary>Builds small RFC 9639 stereo frames with known signed 33-bit channel differences.</summary>
internal static class FlacWideStereoInput
{
    /// <summary>The bit depth of the left, right and mid samples.</summary>
    internal const int Depth = 32;

    /// <summary>The bit depth before wasted bits are removed from the side channel.</summary>
    private const int SideDepth = Depth + 1;

    /// <summary>The conventional stereo sample rate.</summary>
    private const int Rate = 48_000;

    /// <summary>The number of channels in each frame.</summary>
    private const int Channels = 2;

    /// <summary>The field width of a subframe header including its flags.</summary>
    private const int ByteBits = 8;

    /// <summary>The left-side stereo assignment.</summary>
    private const int LeftSide = 8;

    /// <summary>The side-right stereo assignment.</summary>
    private const int SideRight = 9;

    /// <summary>The mid-side stereo assignment.</summary>
    private const int MidSide = 10;

    /// <summary>The width of the residual method and partition order fields.</summary>
    private const int ResidualHeaderBits = 6;

    /// <summary>The width of the escape parameter and its raw precision.</summary>
    private const int EscapedHeaderBits = 9;

    /// <summary>The subframe header for a verbatim plane.</summary>
    private const uint VerbatimHeader = 0x02;

    /// <summary>The side subframe representation.</summary>
    internal enum Coding
    {
        /// <summary>One repeated signed 33-bit value.</summary>
        Constant = 0,
        /// <summary>Uncompressed signed 33-bit samples.</summary>
        Verbatim = 1,
        /// <summary>Fixed prediction and Rice-coded residuals.</summary>
        Fixed = 2,
        /// <summary>Linear prediction and an escaped residual.</summary>
        Linear = 3,
        /// <summary>One repeated sample with 31 known-zero low bits.</summary>
        Wasted = 4,
    }

    /// <summary>Creates a stream and its exact interleaved PCM.</summary>
    /// <param name="assignment">The FLAC frame's stereo assignment.</param>
    /// <param name="coding">The side subframe's coding.</param>
    /// <param name="size">The number of PCM frames.</param>
    /// <param name="seed">Controls the sign and offset of predictable values.</param>
    /// <returns>The encoded bytes and the expected samples.</returns>
    internal static FlacWideStereoInputFixture Create(int assignment, Coding coding, int size, int seed)
    {
        var side = new long[size];
        var samples = new int[size * Channels];
        var other = new int[size];
        Generate(assignment, coding, seed, side, samples, other);
        var format = new FlacEncodingFormat(Rate, Channels, Depth, size);
        var output = new ArrayBufferWriter<byte>();
        FlacWriteHeaders.WriteStreamInformation(output, format, size);
        var frame = output.GetSpan(FlacFrameHeader.MaximumLength + (size * (Channels * sizeof(long))) + sizeof(ushort));
        var header = FlacWriteHeaders.WriteFrameHeader(frame, format, size, assignment, 0);
        var writer = new MostSignificantBitWriter(frame[header..]);
        if (assignment != SideRight)
        {
            WriteOther(ref writer, other, assignment);
        }

        WriteSide(ref writer, side, coding);
        if (assignment == SideRight)
        {
            WriteOther(ref writer, other, assignment);
        }

        var checksum = header + writer.Complete();
        BinaryPrimitives.WriteUInt16BigEndian(frame[checksum..], CyclicRedundancyCheck16.Compute(frame[..checksum]));
        output.Advance(checksum + sizeof(ushort));
        return new(output.WrittenSpan.ToArray(), samples);
    }

    /// <summary>Generates a side plane and the corresponding original and transmitted samples.</summary>
    /// <param name="assignment">The stereo assignment in the frame header.</param>
    /// <param name="coding">The selected side coding.</param>
    /// <param name="seed">Controls the predictable samples.</param>
    /// <param name="sides">Receives the signed 33-bit samples.</param>
    /// <param name="samples">Receives the interleaved original PCM.</param>
    /// <param name="other">Receives the other plane in the frame.</param>
    private static void Generate(int assignment, Coding coding, int seed, Span<long> sides, Span<int> samples, Span<int> other)
    {
        const long HalfRange = 1L << (Depth - 1);
        const long MaximumDifference = uint.MaxValue;
        const int Stride = 10_001;
        const int OffsetMask = 0xFFFF;
        var direction = (seed & 1) == 0 ? 1 : -1;
        var origin = direction * (HalfRange + (seed & OffsetMask) + 1);
        for (var index = 0; index < sides.Length; index++)
        {
            var side = coding switch
            {
                Coding.Constant => direction * MaximumDifference,
                Coding.Verbatim => (index & 1) == 0 ? MaximumDifference - index : index - MaximumDifference,
                Coding.Fixed => origin + ((index + 1) >> 1),
                Coding.Linear => origin + (index * (long)Stride),
                _ => direction * HalfRange,
            };
            sides[index] = side;
            var right = -1 - (side >> 1);
            var left = right + side;
            samples[index * Channels] = (int)left;
            samples[(index * Channels) + 1] = (int)right;
            other[index] = assignment == LeftSide ? (int)left : (int)right;
        }
    }

    /// <summary>Writes the ordinary stereo plane as verbatim samples or a constant midpoint.</summary>
    /// <param name="writer">The frame writer.</param>
    /// <param name="other">The values of the left or right plane.</param>
    /// <param name="assignment">The stereo assignment.</param>
    private static void WriteOther(ref MostSignificantBitWriter writer, ReadOnlySpan<int> other, int assignment)
    {
        if (assignment == MidSide)
        {
            writer.Write(0, ByteBits);
            writer.Write(uint.MaxValue, Depth);
            return;
        }

        writer.Write(VerbatimHeader, ByteBits);
        foreach (var value in other)
        {
            writer.Write((uint)value, Depth);
        }
    }

    /// <summary>Writes the requested side coding.</summary>
    /// <param name="writer">The frame writer, with no padding between subframes.</param>
    /// <param name="side">The signed channel differences.</param>
    /// <param name="coding">The subframe coding.</param>
    private static void WriteSide(ref MostSignificantBitWriter writer, ReadOnlySpan<long> side, Coding coding)
    {
        const int WastedBits = Depth - 1;
        const uint WastedMask = 0x03;
        switch (coding)
        {
            case Coding.Constant:
            {
                writer.Write(0, ByteBits);
                WriteSample(ref writer, side[0]);
                break;
            }

            case Coding.Wasted:
            {
                writer.Write(1, ByteBits);
                writer.Write(1, WastedBits);
                writer.Write((uint)(side[0] >> WastedBits) & WastedMask, SideDepth - WastedBits);
                break;
            }

            case Coding.Fixed:
            {
                WriteFixed(ref writer, side);
                break;
            }

            case Coding.Linear:
            {
                WriteLinear(ref writer, side);
                break;
            }

            default:
            {
                writer.Write(VerbatimHeader, ByteBits);
                foreach (var value in side)
                {
                    WriteSample(ref writer, value);
                }

                break;
            }
        }
    }

    /// <summary>Writes a first-order fixed predictor with alternating residuals of one and zero.</summary>
    /// <param name="writer">The frame writer.</param>
    /// <param name="side">The signed channel differences.</param>
    private static void WriteFixed(ref MostSignificantBitWriter writer, ReadOnlySpan<long> side)
    {
        const int Header = 0x12;
        const int RiceHeaderBits = 10;
        const int FoldedOneBits = 3;
        writer.Write(Header, ByteBits);
        WriteSample(ref writer, side[0]);
        writer.Write(0, RiceHeaderBits);
        for (var index = 1; index < side.Length; index++)
        {
            writer.Write(1, (index & 1) == 0 ? 1 : FoldedOneBits);
        }
    }

    /// <summary>Writes an order-two LPC predictor and an escaped zero-width residual.</summary>
    /// <param name="writer">The frame writer.</param>
    /// <param name="side">The signed channel differences.</param>
    private static void WriteLinear(ref MostSignificantBitWriter writer, ReadOnlySpan<long> side)
    {
        const int Header = 0x42;
        const int CoefficientBits = 3;
        const int PrecisionBits = 4;
        const int ShiftBits = 5;
        const int EscapeWord = 0x1E0;
        writer.Write(Header, ByteBits);
        WriteSample(ref writer, side[0]);
        WriteSample(ref writer, side[1]);
        writer.Write(CoefficientBits - 1, PrecisionBits);
        writer.Write(0, ShiftBits);
        writer.Write(Channels, CoefficientBits);
        writer.Write((1U << CoefficientBits) - 1, CoefficientBits);
        writer.Write(0, ResidualHeaderBits);
        writer.Write(EscapeWord, EscapedHeaderBits);
    }

    /// <summary>Writes one signed 33-bit value, high bit first.</summary>
    /// <param name="writer">The destination.</param>
    /// <param name="value">The side sample.</param>
    private static void WriteSample(ref MostSignificantBitWriter writer, long value)
    {
        writer.Write((uint)((value >> Depth) & 1), 1);
        writer.Write((uint)value, Depth);
    }
}
