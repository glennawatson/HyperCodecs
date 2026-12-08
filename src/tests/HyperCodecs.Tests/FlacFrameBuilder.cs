// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Checksums;

namespace HyperCodecs.Tests;

/// <summary>Builds FLAC stream information blocks, frame headers and subframes from explicit fields, so tests can write frames that no encoder would.</summary>
public static class FlacFrameBuilder
{
    /// <summary>The Rice parameter value that marks a partition as stored without coding.</summary>
    public static readonly int Escaped = -1;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of the type of a subframe.</summary>
    private const int TypeBits = 6;

    /// <summary>The type of a constant subframe.</summary>
    private const int ConstantType = 0;

    /// <summary>The type of a verbatim subframe.</summary>
    private const int VerbatimType = 1;

    /// <summary>The first type of a fixed subframe.</summary>
    private const int FixedFirst = 8;

    /// <summary>The first type of a linear subframe.</summary>
    private const int LinearFirst = 32;

    /// <summary>The bits of the method of residual coding.</summary>
    private const int MethodBits = 2;

    /// <summary>The bits of the partition order.</summary>
    private const int PartitionOrderBits = 4;

    /// <summary>The bits of a Rice parameter of the first method.</summary>
    private const int ShortParameterBits = 4;

    /// <summary>The bits of a Rice parameter of the second method.</summary>
    private const int LongParameterBits = 5;

    /// <summary>The bits of the width of an escaped partition.</summary>
    private const int EscapeWidthBits = 5;

    /// <summary>The bits of the precision of linear coefficients.</summary>
    private const int PrecisionBits = 4;

    /// <summary>The bits of the shift of linear coefficients.</summary>
    private const int ShiftBits = 5;

    /// <summary>The first sync byte.</summary>
    private const byte SyncFirst = 0xFF;

    /// <summary>The second sync byte of a frame with a fixed block size.</summary>
    private const byte SyncSecond = 0xF8;

    /// <summary>The number of payload bits in each continuation byte.</summary>
    private const int ContinuationBits = 6;

    /// <summary>The largest number that fits one byte.</summary>
    private const int SingleByteLimit = 0x80;

    /// <summary>The bits of the block sizes of the stream information.</summary>
    private const int BlockSizeBits = 16;

    /// <summary>The bits of the frame sizes of the stream information.</summary>
    private const int FrameSizeBits = 24;

    /// <summary>The bits of the sample rate of the stream information.</summary>
    private const int RateBits = 20;

    /// <summary>The bits of the channel count of the stream information.</summary>
    private const int ChannelBits = 3;

    /// <summary>The bits of the sample size of the stream information.</summary>
    private const int SampleSizeBits = 5;

    /// <summary>The bits of the sample total of the stream information.</summary>
    private const int TotalBits = 36;

    /// <summary>The bytes of the checksum of a stream information block, which this builder leaves zero.</summary>
    private const int ChecksumBytes = 16;

    /// <summary>Builds the 34 bytes of a stream information block.</summary>
    /// <param name="rate">The sample rate.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="bits">The bits of each sample.</param>
    /// <param name="total">The samples of each channel in the stream, or zero when unknown.</param>
    /// <param name="minimumBlock">The smallest block size.</param>
    /// <param name="maximumBlock">The largest block size.</param>
    /// <returns>The block's bytes.</returns>
    public static byte[] StreamInformation(int rate, int channels, int bits, long total, int minimumBlock, int maximumBlock)
    {
        var writer = new FlacBitWriter();
        writer.Write((ulong)minimumBlock, BlockSizeBits);
        writer.Write((ulong)maximumBlock, BlockSizeBits);
        writer.Write(0, FrameSizeBits);
        writer.Write(0, FrameSizeBits);
        writer.Write((ulong)rate, RateBits);
        writer.Write((ulong)(channels - 1), ChannelBits);
        writer.Write((ulong)(bits - 1), SampleSizeBits);
        writer.Write((ulong)total, TotalBits);
        for (var index = 0; index < ChecksumBytes; index++)
        {
            writer.Write(0, ByteBits);
        }

        return writer.ToArray();
    }

    /// <summary>Builds a frame header with its check.</summary>
    /// <param name="fields">The fields of the header.</param>
    /// <returns>The header's bytes.</returns>
    public static byte[] Header(FlacHeaderFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var writer = new FlacBitWriter();
        writer.Write(SyncFirst, ByteBits);
        writer.Write((ulong)(SyncSecond | (fields.Variable ? 1 : 0)), ByteBits);
        writer.Write((ulong)((fields.BlockCode << ShortParameterBits) | fields.RateCode), ByteBits);
        writer.Write((ulong)((fields.Assignment << ShortParameterBits) | (fields.SizeCode << 1) | fields.ReservedBit), ByteBits);
        writer.WriteBytes(EncodeNumber(fields.Number));
        writer.WriteBytes(fields.BlockExtra);
        writer.WriteBytes(fields.RateExtra);
        var body = writer.ToArray();
        return [.. body, CyclicRedundancyCheck8.Compute(body)];
    }

    /// <summary>Builds a whole frame: the header, the subframes a callback writes, padding and the check of the frame.</summary>
    /// <param name="fields">The fields of the header.</param>
    /// <param name="subframes">Writes the subframes.</param>
    /// <returns>The frame's bytes.</returns>
    public static byte[] Frame(FlacHeaderFields fields, Action<FlacBitWriter> subframes)
    {
        ArgumentNullException.ThrowIfNull(subframes);
        var writer = new FlacBitWriter();
        writer.WriteBytes(Header(fields));
        subframes(writer);
        writer.Align();
        var body = writer.ToArray();
        var check = CyclicRedundancyCheck16.Compute(body);
        return [.. body, (byte)(check >> ByteBits), (byte)check];
    }

    /// <summary>Writes a constant subframe.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bits">The bits of the value after wasted bits are removed.</param>
    /// <param name="value">The value.</param>
    /// <param name="wasted">The wasted bits, which are zero bits at the bottom of every sample.</param>
    public static void Constant(FlacBitWriter writer, int bits, long value, int wasted)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SubframeStart(writer, ConstantType, wasted);
        writer.WriteSigned(value, bits);
    }

    /// <summary>Writes a verbatim subframe.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bits">The bits of each sample after wasted bits are removed.</param>
    /// <param name="values">The samples.</param>
    /// <param name="wasted">The wasted bits of every sample.</param>
    public static void Verbatim(FlacBitWriter writer, int bits, long[] values, int wasted)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SubframeStart(writer, VerbatimType, wasted);
        foreach (var value in values)
        {
            writer.WriteSigned(value, bits);
        }
    }

    /// <summary>Writes a fixed predictor subframe.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bits">The bits of each warm-up sample.</param>
    /// <param name="order">The order, 0 to 4.</param>
    /// <param name="warmUp">The warm-up samples.</param>
    /// <param name="residual">How the residual is coded and its values.</param>
    public static void Fixed(FlacBitWriter writer, int bits, int order, long[] warmUp, CodedResidual residual)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SubframeStart(writer, FixedFirst + order, 0);
        foreach (var value in warmUp)
        {
            writer.WriteSigned(value, bits);
        }

        Residual(writer, residual, order);
    }

    /// <summary>Writes a linear predictor subframe.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bits">The bits of each warm-up sample.</param>
    /// <param name="plan">The warm-up samples, coefficients and shift.</param>
    /// <param name="residual">How the residual is coded and its values.</param>
    public static void Linear(FlacBitWriter writer, int bits, LinearPlan plan, CodedResidual residual)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(plan);
        SubframeStart(writer, LinearFirst + plan.Coefficients.Length - 1, 0);
        foreach (var value in plan.WarmUp)
        {
            writer.WriteSigned(value, bits);
        }

        writer.Write((ulong)(plan.Precision - 1), PrecisionBits);
        writer.WriteSigned(plan.Shift, ShiftBits);
        foreach (var coefficient in plan.Coefficients)
        {
            writer.WriteSigned(coefficient, plan.Precision);
        }

        Residual(writer, residual, plan.Coefficients.Length);
    }

    /// <summary>Writes the start of a subframe: the padding bit, the type and the wasted bits.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type code.</param>
    /// <param name="wasted">The wasted bits.</param>
    public static void SubframeStart(FlacBitWriter writer, int type, int wasted)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBit(false);
        writer.Write((ulong)type, TypeBits);
        if (wasted == 0)
        {
            writer.WriteBit(false);
            return;
        }

        writer.WriteBit(true);
        writer.WriteUnary(wasted - 1);
    }

    /// <summary>Writes a coded residual.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="residual">How the residual is coded and its values.</param>
    /// <param name="order">The warm-up samples, which have no residual.</param>
    public static void Residual(FlacBitWriter writer, CodedResidual residual, int order)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(residual);
        writer.Write((ulong)residual.Method, MethodBits);
        writer.Write((ulong)residual.PartitionOrder, PartitionOrderBits);
        var partitions = 1 << residual.PartitionOrder;
        var partitionSize = residual.BlockSize >> residual.PartitionOrder;
        var parameterBits = residual.Method == 0 ? ShortParameterBits : LongParameterBits;
        var escapeValue = (1 << parameterBits) - 1;
        var used = 0;
        for (var partition = 0; partition < partitions; partition++)
        {
            var count = Math.Max(0, partition == 0 ? partitionSize - order : partitionSize);
            var parameter = residual.Parameters[partition];
            if (parameter == Escaped)
            {
                writer.Write((ulong)escapeValue, parameterBits);
                writer.Write((ulong)residual.EscapeWidth, EscapeWidthBits);
                for (var index = 0; index < count && residual.EscapeWidth > 0; index++)
                {
                    writer.WriteSigned(residual.Values[used + index], residual.EscapeWidth);
                }
            }
            else
            {
                writer.Write((ulong)parameter, parameterBits);
                for (var index = 0; index < count; index++)
                {
                    writer.WriteRice(residual.Values[used + index], parameter);
                }
            }

            used += count;
        }
    }

    /// <summary>Encodes a frame or sample number the way FLAC does, like a UTF-8 character that can be up to 36 bits.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number needs more than 36 bits.</exception>
    public static byte[] EncodeNumber(long number)
    {
        if (number < SingleByteLimit)
        {
            return [(byte)number];
        }

        for (var length = 2; length < ByteBits; length++)
        {
            var capacity = ByteBits - 1 - length + (ContinuationBits * (length - 1));
            if (number >= 1L << capacity)
            {
                continue;
            }

            var bytes = new byte[length];
            var rest = number;
            for (var index = length - 1; index > 0; index--)
            {
                bytes[index] = (byte)(SingleByteLimit | (int)(rest & 0x3F));
                rest >>= ContinuationBits;
            }

            bytes[0] = (byte)(((0xFF << (ByteBits - length)) & 0xFF) | (int)rest);
            return bytes;
        }

        throw new ArgumentOutOfRangeException(nameof(number));
    }
}
