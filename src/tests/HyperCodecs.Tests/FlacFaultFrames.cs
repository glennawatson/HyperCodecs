// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds the 16 sample, 16 bit mono frames that carry each fault of <see cref="FlacFault"/>.</summary>
public static class FlacFaultFrames
{
    /// <summary>The samples in each frame.</summary>
    private const int BlockSize = 0x10;

    /// <summary>The block size code that says an 8 bit size follows.</summary>
    private const int BlockSizeFollows = 0x06;

    /// <summary>The sample rate code of 44.1 kHz.</summary>
    private const int Rate44100 = 0x09;

    /// <summary>The sample size code of 16 bits.</summary>
    private const int Size16 = 0x04;

    /// <summary>The bits of a sample.</summary>
    private const int Sixteen = 0x10;

    /// <summary>The type of a fixed predictor of order zero.</summary>
    private const int FixedZero = 0x08;

    /// <summary>The type of a linear predictor of order one.</summary>
    private const int LinearOne = 0x20;

    /// <summary>The bits of a Rice parameter.</summary>
    private const int ParameterBits = 0x04;

    /// <summary>The bits of a residual method.</summary>
    private const int MethodBits = 0x02;

    /// <summary>The bits of a shift.</summary>
    private const int ShiftBits = 0x05;

    /// <summary>The bytes of a frame header for a frame of this size, which ends the fixed part of the header and its check.</summary>
    private const int HeaderCheckAt = 0x04;

    /// <summary>The bytes of a Rice coded residual kept when it is cut short.</summary>
    private const int KeptResidualBytes = 0x08;

    /// <summary>The longest run of zero bits in a Rice code.</summary>
    private const int LongUnary = 0x40;

    /// <summary>The order of the fixed predictor that has a partition smaller than itself.</summary>
    private const int LargeOrder = 0x04;

    /// <summary>The block size of the frame whose partitions do not divide it.</summary>
    private const int OddBlock = 0x14;

    /// <summary>Builds the frame that carries a fault.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The frame.</returns>
    public static byte[] Build(FlacFault fault) => fault switch
    {
        <= FlacFault.NegativeShift => BuildSubframeFault(fault),
        <= FlacFault.ResidualCutShort => BuildFrameFault(fault),
        >= FlacFault.FixedOrderLargerThanBlock => BuildLateFault(fault),
        _ => BuildEnvelopeFault(fault),
    };

    /// <summary>Builds a frame with a fault in the start of a subframe or its predictor.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The frame.</returns>
    private static byte[] BuildSubframeFault(FlacFault fault)
    {
        switch (fault)
        {
            case FlacFault.SubframePadding:
            {
                return Mono(static writer =>
                {
                    writer.WriteBit(true);
                    writer.Write(0, Sixteen);
                });
            }

            case FlacFault.ReservedSubframeType:
            {
                return Mono(static writer => FlacFrameBuilder.SubframeStart(writer, 0x02, 0));
            }

            case FlacFault.AllBitsWasted:
            {
                return Mono(static writer => FlacFrameBuilder.Constant(writer, 1, 0, Sixteen));
            }

            case FlacFault.OrderLargerThanBlock:
            {
                var small = new FlacHeaderFields(0x01, Rate44100, 0, Size16, 0);
                return FlacFrameBuilder.Frame(small, static writer => FlacFrameBuilder.SubframeStart(writer, LinearOne + 0x1F, 0));
            }

            case FlacFault.ForbiddenPrecision:
            {
                return Mono(static writer => LinearStart(writer, 0x0F, 0));
            }

            default:
            {
                return Mono(static writer => LinearStart(writer, 0x03, -1));
            }
        }
    }

    /// <summary>Builds a frame with a fault in a residual or in the frame around the subframes.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The frame.</returns>
    private static byte[] BuildFrameFault(FlacFault fault)
    {
        switch (fault)
        {
            case FlacFault.ReservedResidualMethod:
            {
                return Mono(static writer => FixedWith(writer, new(0x02, 0, [0x02], 0, BlockSize, new int[BlockSize - 1]), 1));
            }

            case FlacFault.PartitionSmallerThanOrder:
            {
                return Mono(static writer => FixedWith(writer, new(0, LargeOrder, new int[BlockSize], 0, BlockSize, new int[BlockSize]), LargeOrder));
            }

            case FlacFault.PartitionsDoNotDivideTheBlock:
            {
                var odd = new FlacHeaderFields(BlockSizeFollows, Rate44100, 0, Size16, 0) { BlockExtra = [OddBlock - 1] };
                return FlacFrameBuilder.Frame(odd, static writer => FixedWith(writer, new(0, 0x03, new int[0x08], 0, OddBlock, new int[OddBlock]), 0));
            }

            case FlacFault.ResidualCutShort:
            {
                var frame = Mono(static writer => FixedWith(writer, new(0, 0, [0x08], 0, BlockSize, [.. Enumerable.Range(0, BlockSize - 1).Select(static index => index * 0x40)]), 1));
                var header = FlacFrameBuilder.Header(Fields()).Length;
                return [.. frame[..(header + KeptResidualBytes)], 0, 0];
            }

            default:
            {
                return BuildEnvelopeFault(fault);
            }
        }
    }

    /// <summary>Builds a frame with a fault in a Rice code or in the frame around the subframes.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The frame.</returns>
    private static byte[] BuildEnvelopeFault(FlacFault fault)
    {
        switch (fault)
        {
            case FlacFault.RiceCodeTooLong:
            {
                return Mono(static writer =>
                {
                    FlacFrameBuilder.SubframeStart(writer, FixedZero, 0);
                    writer.Write(0, MethodBits + ParameterBits + ParameterBits);
                    writer.WriteUnary(LongUnary);
                    writer.Write(0, LongUnary);
                });
            }

            case FlacFault.BadHeader:
            {
                var frame = Mono(static writer => FlacFrameBuilder.Constant(writer, Sixteen, 0, 0));
                frame[HeaderCheckAt] ^= 0xFF;
                return frame;
            }

            case FlacFault.FrameTooShort:
            {
                return FlacFrameBuilder.Header(Fields());
            }

            case FlacFault.WrongChannelCount:
            {
                var stereo = new FlacHeaderFields(BlockSizeFollows, Rate44100, 1, Size16, 0) { BlockExtra = [BlockSize - 1] };
                return FlacFrameBuilder.Frame(stereo, static writer =>
                {
                    FlacFrameBuilder.Constant(writer, Sixteen, 0, 0);
                    FlacFrameBuilder.Constant(writer, Sixteen, 0, 0);
                });
            }

            default:
            {
                return Mono(static writer =>
                {
                    FlacFrameBuilder.SubframeStart(writer, 0x01, 0);
                    writer.WriteSigned(0, Sixteen);
                });
            }
        }
    }

    /// <summary>Builds a frame with a predictor longer than a short block, or a Rice value that is too large.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The frame.</returns>
    private static byte[] BuildLateFault(FlacFault fault)
    {
        switch (fault)
        {
            case FlacFault.FixedOrderLargerThanBlock:
            {
                var tiny = new FlacHeaderFields(BlockSizeFollows, Rate44100, 0, Size16, 0) { BlockExtra = [0x01] };
                return FlacFrameBuilder.Frame(tiny, static writer => FlacFrameBuilder.SubframeStart(writer, FixedZero + LargeOrder, 0));
            }

            case FlacFault.LinearOrderLargerThanBlock:
            {
                return Mono(static writer => FlacFrameBuilder.SubframeStart(writer, LinearOne + 0x1F, 0));
            }

            default:
            {
                return Mono(static writer =>
                {
                    FlacFrameBuilder.SubframeStart(writer, FixedZero, 0);
                    writer.Write(1, MethodBits);
                    writer.Write(0, ParameterBits);
                    writer.Write(0x1E, ShiftBits);
                    writer.WriteUnary(LargeOrder);
                    writer.Write(0, 0x1E);
                });
            }
        }
    }

    /// <summary>Writes a linear subframe up to its precision and shift, which the faults that use it set.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="precisionField">The value of the precision field.</param>
    /// <param name="shift">The shift.</param>
    private static void LinearStart(FlacBitWriter writer, int precisionField, int shift)
    {
        FlacFrameBuilder.SubframeStart(writer, LinearOne, 0);
        writer.WriteSigned(0, Sixteen);
        writer.Write((ulong)precisionField, ParameterBits);
        writer.WriteSigned(shift, ShiftBits);
    }

    /// <summary>Writes a fixed subframe whose residual is coded as given.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="residual">The residual.</param>
    /// <param name="order">The order of the predictor.</param>
    private static void FixedWith(FlacBitWriter writer, CodedResidual residual, int order) => FlacFrameBuilder.Fixed(writer, Sixteen, order, new long[order], residual);

    /// <summary>Makes the header fields of a mono frame of the block size of these tests.</summary>
    /// <returns>The fields.</returns>
    private static FlacHeaderFields Fields() => new(BlockSizeFollows, Rate44100, 0, Size16, 0) { BlockExtra = [BlockSize - 1] };

    /// <summary>Builds a mono frame.</summary>
    /// <param name="subframe">Writes the subframe.</param>
    /// <returns>The frame.</returns>
    private static byte[] Mono(Action<FlacBitWriter> subframe) => FlacFrameBuilder.Frame(Fields(), subframe);
}
