// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.H263;

/// <summary>Applies the in-loop edge filter defined in H.263 Annex J.3.</summary>
internal static class H263DeblockingFilter
{
    /// <summary>The luma transform side and chroma macroblock side in samples.</summary>
    private const int BlockSide = H263AdvancedPrediction.BlockSide;

    /// <summary>The weight of each sample that touches the edge.</summary>
    private const int InnerWeight = 4;

    /// <summary>The divisor of the weighted edge difference.</summary>
    private const int DifferenceDivisor = 8;

    /// <summary>The divisor of the outer sample difference.</summary>
    private const int OuterDivisor = 4;

    /// <summary>Gets the Table J.2 strength at each quantizer, with zero for a skipped macroblock.</summary>
    private static ReadOnlySpan<byte> Strengths =>
    [
        0x00, 0x01, 0x01, 0x02, 0x02, 0x03, 0x03, 0x04,
        0x04, 0x04, 0x05, 0x05, 0x06, 0x06, 0x07, 0x07,
        0x07, 0x08, 0x08, 0x08, 0x09, 0x09, 0x09, 0x0A,
        0x0A, 0x0A, 0x0B, 0x0B, 0x0B, 0x0C, 0x0C, 0x0C,
    ];

    /// <summary>Filters the completed reconstruction before it becomes a reference or is displayed.</summary>
    /// <param name="frame">The full coded planes receiving the filtered samples.</param>
    /// <param name="map">The macroblock luma quantizers and skip flags.</param>
    /// <param name="modifiedQuantization">Whether to map luma to chroma quantizers under Annex T.</param>
    /// <param name="cancellationToken">Cancels between rows of macroblocks.</param>
    internal static void Apply(VideoFrame frame, scoped H263DeblockingMap map, bool modifiedQuantization, CancellationToken cancellationToken)
    {
        if (map.Quantizers.IsEmpty)
        {
            return;
        }

        var strengths = Strengths;
        FilterPlane(frame.Y, frame.Width, map, H263Format.MacroblockSide, strengths, cancellationToken);
        Span<byte> chromaStrengths = stackalloc byte[H263GroupHeader.MaximumQuantizer + 1];
        if (modifiedQuantization)
        {
            chromaStrengths[0] = 0;
            for (var quantizer = 1; quantizer < chromaStrengths.Length; quantizer++)
            {
                chromaStrengths[quantizer] = strengths[H263ModifiedQuantization.GetChromaQuantizer(quantizer)];
            }
        }
        else
        {
            strengths.CopyTo(chromaStrengths);
        }

        FilterPlane(frame.U, frame.ChromaWidth, map, BlockSide, chromaStrengths, cancellationToken);
        FilterPlane(frame.V, frame.ChromaWidth, map, BlockSide, chromaStrengths, cancellationToken);
    }

    /// <summary>Filters the samples next to an edge shared by one or two coded macroblocks.</summary>
    /// <param name="plane">The plane holding the four samples for every filter line.</param>
    /// <param name="offset">The sample on the second block's side of the edge.</param>
    /// <param name="count">The samples along the edge.</param>
    /// <param name="across">The stride between adjacent samples across the edge.</param>
    /// <param name="along">The stride along the edge.</param>
    /// <param name="strength">The strength from Table J.2 or zero when both sides are skipped.</param>
    /// <param name="vectorize">Whether horizontal edges may use the vector filter.</param>
    internal static void FilterEdge(scoped Span<byte> plane, int offset, int count, int across, int along, int strength, bool vectorize)
    {
        if (strength == 0)
        {
            return;
        }

        if (vectorize && along == 1)
        {
            H263HorizontalDeblocking.Filter(plane, offset, count, across, strength);
            return;
        }

        var outerStride = across + across;
        for (var sample = 0; sample < count; sample++)
        {
            FilterLine(ref plane[offset - outerStride], ref plane[offset - across], ref plane[offset], ref plane[offset + across], strength);
            offset += along;
        }
    }

    /// <summary>Filters horizontal boundaries before vertical boundaries within one plane.</summary>
    /// <param name="plane">The plane being filtered.</param>
    /// <param name="stride">The bytes per row.</param>
    /// <param name="map">The macroblock quantizers and skip flags.</param>
    /// <param name="side">The number of samples along one macroblock edge in this plane.</param>
    /// <param name="strengths">The filter strength indexed by the luma quantizer.</param>
    /// <param name="cancellationToken">Cancels between rows of macroblocks.</param>
    private static void FilterPlane(
        scoped Span<byte> plane,
        int stride,
        scoped H263DeblockingMap map,
        int side,
        scoped ReadOnlySpan<byte> strengths,
        CancellationToken cancellationToken)
    {
        FilterDirection(plane, stride, map, side, strengths, horizontal: true, cancellationToken);
        FilterDirection(plane, stride, map, side, strengths, horizontal: false, cancellationToken);
    }

    /// <summary>Visits the nearer external edge and any inner edge of each macroblock in one direction.</summary>
    /// <param name="plane">The plane being filtered.</param>
    /// <param name="stride">The bytes per row.</param>
    /// <param name="map">The macroblock quantizers and skip flags.</param>
    /// <param name="side">The width or height of one macroblock in samples.</param>
    /// <param name="strengths">The filter strength indexed by the luma quantizer.</param>
    /// <param name="horizontal">Whether the edge runs along a row and filtering works down columns.</param>
    /// <param name="cancellationToken">Cancels between rows of macroblocks.</param>
    private static void FilterDirection(
        scoped Span<byte> plane,
        int stride,
        scoped H263DeblockingMap map,
        int side,
        scoped ReadOnlySpan<byte> strengths,
        bool horizontal,
        CancellationToken cancellationToken)
    {
        var columns = map.Columns;
        var quantizers = map.Quantizers;
        var across = horizontal ? stride : 1;
        var along = horizontal ? 1 : stride;
        var previousBlock = horizontal ? columns : 1;
        var firstColumn = horizontal ? 0 : 1;
        var rows = quantizers.Length / columns;
        for (var row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rowOffset = row * side * stride;
            var firstExternalEdge = horizontal && row == 0 ? columns : firstColumn;
            for (var column = firstExternalEdge; column < columns; column++)
            {
                var index = (row * columns) + column;
                var offset = rowOffset + (column * side);
                var edgeQuantizer = SelectEdgeQuantizer(quantizers, index, previousBlock);
                FilterEdge(plane, offset, side, across, along, strengths[edgeQuantizer], Vector128.IsHardwareAccelerated);
            }

            if (side != BlockSide)
            {
                FilterInnerRow(plane, rowOffset + (BlockSide * across), side, across, along, quantizers.Slice(row * columns, columns), strengths);
            }
        }
    }

    /// <summary>Selects block2's quantizer, using block1 only when block2 was skipped.</summary>
    /// <param name="map">The quantizer or skip flag of each macroblock.</param>
    /// <param name="index">The address on the right or lower side of the edge.</param>
    /// <param name="distance">The difference between addresses on opposite sides.</param>
    /// <returns>The controlling quantizer or zero for two skipped macroblocks.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SelectEdgeQuantizer(ReadOnlySpan<byte> map, int index, int distance)
    {
        var quantizer = map[index];
        return quantizer == 0 ? map[index - distance] : quantizer;
    }

    /// <summary>Filters edges inside the coded luma macroblocks of one row.</summary>
    /// <param name="plane">The luma picture plane.</param>
    /// <param name="offset">The first internal boundary's offset.</param>
    /// <param name="side">The samples along one macroblock edge.</param>
    /// <param name="across">The stride across the edges.</param>
    /// <param name="along">The stride along the edges.</param>
    /// <param name="quantizers">The quantizers of the row's macroblocks.</param>
    /// <param name="strengths">The filter strengths indexed by quantizer.</param>
    private static void FilterInnerRow(Span<byte> plane, int offset, int side, int across, int along, ReadOnlySpan<byte> quantizers, ReadOnlySpan<byte> strengths)
    {
        foreach (var quantizer in quantizers)
        {
            FilterEdge(plane, offset, side, across, along, strengths[quantizer], Vector128.IsHardwareAccelerated);
            offset += side;
        }
    }

    /// <summary>Filters one four-sample line according to the up-down ramp in J.3.</summary>
    /// <param name="outerFirst">The first block's sample two places before the edge.</param>
    /// <param name="innerFirst">The first block's sample adjacent to the edge.</param>
    /// <param name="innerSecond">The second block's sample adjacent to the edge.</param>
    /// <param name="outerSecond">The second block's sample two places past the edge.</param>
    /// <param name="strength">The positive filter strength.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FilterLine(ref byte outerFirst, ref byte innerFirst, ref byte innerSecond, ref byte outerSecond, int strength)
    {
        var difference = (outerFirst - (InnerWeight * innerFirst) + (InnerWeight * innerSecond) - outerSecond) / DifferenceDivisor;
        var magnitude = Math.Abs(difference);
        var ramp = Math.Min(magnitude, (strength + strength) - magnitude);
        if (ramp <= 0)
        {
            return;
        }

        var innerAdjustment = difference < 0 ? -ramp : ramp;
        var limit = ramp >> 1;
        var outerAdjustment = Math.Clamp((outerFirst - outerSecond) / OuterDivisor, -limit, limit);
        innerFirst = (byte)Math.Clamp(innerFirst + innerAdjustment, 0, byte.MaxValue);
        innerSecond = (byte)Math.Clamp(innerSecond - innerAdjustment, 0, byte.MaxValue);
        outerFirst = (byte)(outerFirst - outerAdjustment);
        outerSecond = (byte)(outerSecond + outerAdjustment);
    }
}
