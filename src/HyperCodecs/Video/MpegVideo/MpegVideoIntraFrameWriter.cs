// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Writes one intra picture using a bounded bit buffer across its slices.</summary>
internal static class MpegVideoIntraFrameWriter
{
    /// <summary>Space beyond the picture budget for one maximum-size macroblock, pending bits and a slice header.</summary>
    internal const int OverflowReserve = 1552;

    /// <summary>The three component predictors reset at each slice.</summary>
    private const int ComponentCount = 3;

    /// <summary>Appends one complete intra picture, without its sequence headers.</summary>
    /// <param name="frame">The native sample planes to encode.</param>
    /// <param name="plan">The sequence layout and picture options.</param>
    /// <param name="maps">The lookup tables for coefficient coding.</param>
    /// <param name="destination">Receives up to the picture budget plus <see cref="OverflowReserve"/> bytes.</param>
    /// <param name="budget">The maximum permitted size of the coded picture.</param>
    /// <param name="cancellationToken">Cancels between rows and macroblocks.</param>
    /// <returns>The complete picture size, or zero as soon as it exceeds the budget.</returns>
    internal static int Write(
        VideoFrame frame,
        in MpegVideoIntraFramePlan plan,
        scoped MpegVideoIntraWriteMaps maps,
        scoped Span<byte> destination,
        int budget,
        CancellationToken cancellationToken)
    {
        const int QuantizerBits = 5;
        const int AddressAndModeBits = 2;
        const uint AdjacentIntraMacroblock = 0b11;
        Span<float> factors = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        Span<int> predictors = stackalloc int[ComponentCount];
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        MpegVideoIntraEncodeBlock.SetFactors(factors, plan.Quantizer);
        var bits = new MostSignificantBitWriter(destination);
        MpegVideoEncodeHeaders.WritePicture(ref bits, plan.Layout, plan.TemporalReference);
        _ = bits.Complete();
        var sequence = plan.Layout.Sequence;
        var blockCount = MpegVideoMacroblockBlocks.Count(sequence);
        for (var row = 0; row < sequence.Rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MpegVideoEncodeHeaders.WriteStart(ref bits, (byte)(row + 1));
            bits.Write((uint)plan.Quantizer, QuantizerBits);
            bits.Write(0, 1);
            predictors.Fill(MpegVideoIntraCoefficients.Center);
            for (var column = 0; column < sequence.Columns; column++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bits.Write(AdjacentIntraMacroblock, AddressAndModeBits);
                for (var index = 0; index < blockCount; index++)
                {
                    var component = MpegVideoIntraEncodeBlock.Transform(frame, column, row, index, factors, coefficients);
                    MpegVideoIntraCoefficients.Write(ref bits, coefficients, ref predictors[component], component == 0, sequence.Mpeg2, maps);
                }

                // Up to a word of bits is still pending, so the check keeps room for it and the padded end of the row cannot pass the budget.
                if (bits.WrittenCount + sizeof(uint) > budget)
                {
                    return 0;
                }
            }

            _ = bits.Complete();
        }

        return bits.WrittenCount;
    }
}
