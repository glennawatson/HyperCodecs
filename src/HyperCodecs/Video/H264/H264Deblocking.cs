// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.H264;

/// <summary>The deblocking filter that smooths the edges of blocks in a decoded frame (clause 8.7 of ITU-T H.264). Frames of 4:2:0 video with 8 bit samples and 4x4 transforms.</summary>
internal static class H264Deblocking
{
    /// <summary>The 4x4 blocks along a macroblock side, which is also the number of edges across it.</summary>
    private const int Side = 4;

    /// <summary>The 4x4 blocks along an 8x8 group.</summary>
    private const int Half = 2;

    /// <summary>The samples along an edge segment of luma, which is also the width of a 4x4 block.</summary>
    private const int LumaSegment = 4;

    /// <summary>The samples along the part of an edge that one luma segment covers in chroma.</summary>
    private const int ChromaSegment = 2;

    /// <summary>The strengths kept per direction: four edges of four segments.</summary>
    private const int PerDirection = Side * Side;

    /// <summary>The directions edges run in: vertical edges, then horizontal edges.</summary>
    private const int Directions = 2;

    /// <summary>The disable_deblocking_filter_idc value that filters nothing.</summary>
    private const int FilterNothing = 1;

    /// <summary>The disable_deblocking_filter_idc value that filters everything but the edges between slices.</summary>
    private const int FilterInsideSlices = 2;

    /// <summary>The boundary strength of an edge between macroblocks when one side is intra coded.</summary>
    private const int IntraMacroblockEdge = 4;

    /// <summary>The boundary strength of an edge inside a macroblock that is intra coded.</summary>
    private const int IntraEdge = 3;

    /// <summary>The largest index into the threshold tables.</summary>
    private const int MaxIndex = 51;

    /// <summary>
    /// Records that a macroblock has been decoded and filters the rows that can be filtered. A row is filtered once the row below it is decoded: intra
    /// prediction reads the samples of the row above before they are filtered, and the last reader of a row's samples is the row below it. Filtering a row
    /// changes the samples of that row and the three bottom lines of the one above, so it never reaches a row the decoder is still reading.
    /// </summary>
    /// <param name="picture">The frame being decoded.</param>
    /// <param name="address">The macroblock that has been decoded.</param>
    internal static void MacroblockDecoded(H264Picture picture, int address)
    {
        if (picture.MacroblockDecoded(address))
        {
            FilterReady(picture);
        }
    }

    /// <summary>Filters the rows not yet filtered, whether or not every macroblock of them was decoded, and marks the picture finished.</summary>
    /// <param name="picture">The frame, all of whose slices have been decoded.</param>
    internal static void Finish(H264Picture picture)
    {
        Span<int> strength = stackalloc int[Directions * PerDirection];
        while (picture.FilteredRows < picture.MacroblockHeight)
        {
            FilterRow(picture, picture.FilteredRows, strength);
            picture.RowFiltered();
        }

        picture.FinishDecoding();
    }

    /// <summary>Filters one edge of a plane, all segments together with vectors when the edge allows it and the hardware has them, otherwise segment by segment.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="first">The index of q0 in the first sample along the edge.</param>
    /// <param name="line">How the samples are laid out around the edge, with the length of a segment.</param>
    /// <param name="strengths">The strengths of the four segments.</param>
    /// <param name="limits">The thresholds.</param>
    /// <param name="how">Whether the plane is chroma, whether the edge is vertical, and whether the hardware accelerates vectors.</param>
    internal static void FilterEdge(byte[] plane, int first, H264EdgeLine line, ReadOnlySpan<int> strengths, H264EdgeLimits limits, H264EdgeMode how)
    {
        if (H264DeblockHorizontal.CanHandle(strengths, how.Vectors))
        {
            FilterWholeEdge(plane, first, how.Vertical ? line.Along : line.Across, strengths, limits, how.Chroma, how.Vertical);
            return;
        }

        H264DeblockScalar.FilterSegments(plane, first, line, strengths, limits, how.Chroma);
    }

    /// <summary>Filters the rows that have been decoded far enough.</summary>
    /// <param name="picture">The frame being decoded.</param>
    private static void FilterReady(H264Picture picture)
    {
        Span<int> strength = stackalloc int[Directions * PerDirection];
        while (picture.FilteredRows < picture.MacroblockHeight && picture.CanFilter(picture.FilteredRows))
        {
            FilterRow(picture, picture.FilteredRows, strength);
            picture.RowFiltered();
        }
    }

    /// <summary>Filters the macroblocks of one row of a frame from left to right.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="row">The row.</param>
    /// <param name="strength">Work space for the boundary strengths.</param>
    private static void FilterRow(H264Picture picture, int row, Span<int> strength)
    {
        var width = picture.MacroblockWidth;
        for (var column = 0; column < width; column++)
        {
            FilterMacroblock(picture, (row * width) + column, strength);
        }
    }

    /// <summary>Filters the edges of one macroblock.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="address">The macroblock.</param>
    /// <param name="strength">Work space for the boundary strengths.</param>
    private static void FilterMacroblock(H264Picture picture, int address, Span<int> strength)
    {
        var width = picture.MacroblockWidth;
        var slice = picture.SliceOfMacroblock[address];
        if (slice < 1)
        {
            return;
        }

        var filter = picture.SliceFilters[slice - 1];
        if (filter.Mode == FilterNothing)
        {
            return;
        }

        var left = address % width > 0 && (filter.Mode != FilterInsideSlices || picture.SliceOfMacroblock[address - 1] == slice);
        var top = address >= width && (filter.Mode != FilterInsideSlices || picture.SliceOfMacroblock[address - width] == slice);
        ComputeStrengths(picture, address, new(left, top), strength);
        if (strength.IndexOfAnyExcept(0) < 0)
        {
            return;
        }

        FilterPlane(picture, picture.Luma, new(picture.LumaStride, H264Picture.LumaSize, LumaSegment, 1, false, 0), address, filter, strength);
        FilterPlane(picture, picture.Blue, new(picture.ChromaStride, H264Picture.ChromaSize, ChromaSegment, Half, true, picture.ChromaQuantiserOffsetBlue), address, filter, strength);
        FilterPlane(picture, picture.Red, new(picture.ChromaStride, H264Picture.ChromaSize, ChromaSegment, Half, true, picture.ChromaQuantiserOffsetRed), address, filter, strength);
    }

    /// <summary>Works out the boundary strength of every edge segment of a macroblock.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="address">The macroblock.</param>
    /// <param name="filtered">Whether its left and top macroblock edges are filtered.</param>
    /// <param name="strength">Receives 16 strengths for the vertical edges then 16 for the horizontal edges, each by edge then segment.</param>
    private static void ComputeStrengths(H264Picture picture, int address, H264EdgeFlags filtered, Span<int> strength)
    {
        if (picture.Kinds[address] != H264MacroblockKind.Inter)
        {
            FillIntraStrengths(picture.Transform8x8[address], filtered, strength);
            return;
        }

        H264InterStrength.Fill(picture, address, filtered, strength);
    }

    /// <summary>Gives every edge segment of an intra macroblock its strength: the same for a whole edge, so no neighbour needs to be looked at.</summary>
    /// <param name="transform8x8">Whether the macroblock uses the 8x8 transform, which leaves out the inner edges between 4x4 blocks.</param>
    /// <param name="filtered">Whether its left and top macroblock edges are filtered.</param>
    /// <param name="strength">Receives the strengths.</param>
    private static void FillIntraStrengths(bool transform8x8, H264EdgeFlags filtered, Span<int> strength)
    {
        for (var edge = 0; edge < Side; edge++)
        {
            var skipInner = (edge & 1) == 1 && transform8x8;
            var level = edge == 0 ? IntraMacroblockEdge : IntraEdge;
            var vertical = skipInner || (edge == 0 && !filtered.Left) ? 0 : level;
            var horizontal = skipInner || (edge == 0 && !filtered.Top) ? 0 : level;
            strength.Slice(edge * Side, Side).Fill(vertical);
            strength.Slice(PerDirection + (edge * Side), Side).Fill(horizontal);
        }
    }

    /// <summary>Filters the edges of one plane of a macroblock: the vertical edges from left to right, then the horizontal edges from top to bottom.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="plane">The plane.</param>
    /// <param name="layout">The plane's geometry.</param>
    /// <param name="address">The macroblock.</param>
    /// <param name="filter">The slice's filter settings.</param>
    /// <param name="strength">The strengths.</param>
    private static void FilterPlane(H264Picture picture, byte[] plane, H264PlaneLayout layout, int address, H264SliceFilter filter, ReadOnlySpan<int> strength)
    {
        var origin = ((address / picture.MacroblockWidth) * layout.MacroblockSamples * layout.Stride) + ((address % picture.MacroblockWidth) * layout.MacroblockSamples);
        FilterDirection(picture, plane, layout, new(address, origin, 0), filter, strength);
        FilterDirection(picture, plane, layout, new(address, origin, 1), filter, strength);
    }

    /// <summary>Filters the edges of one direction of one plane of a macroblock.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="plane">The plane.</param>
    /// <param name="layout">The plane's geometry.</param>
    /// <param name="where">The macroblock, the index of its first sample in the plane, and the direction: 0 for vertical edges, 1 for horizontal.</param>
    /// <param name="filter">The slice's filter settings.</param>
    /// <param name="strength">The strengths.</param>
    private static void FilterDirection(H264Picture picture, byte[] plane, H264PlaneLayout layout, H264EdgePass where, H264SliceFilter filter, ReadOnlySpan<int> strength)
    {
        var vertical = where.Direction == 0;
        var across = vertical ? 1 : layout.Stride;
        var along = vertical ? layout.Stride : 1;
        for (var edge = 0; edge < Side; edge += layout.EdgeStep)
        {
            if (!AnyStrength(strength, where.Direction, edge))
            {
                continue;
            }

            var neighbour = where.Address;
            if (edge == 0)
            {
                neighbour = vertical ? where.Address - 1 : where.Address - picture.MacroblockWidth;
            }

            var limits = Limits(filter, AverageQuantiser(picture, where.Address, neighbour, layout));
            var strengths = strength.Slice((where.Direction * PerDirection) + (edge * Side), Side);
            var first = where.Origin + (((edge / layout.EdgeStep) * LumaSegment) * across);
            FilterEdge(plane, first, new(across, along, layout.SegmentLength), strengths, limits, new(layout.Chroma, vertical, Vector128.IsHardwareAccelerated));
        }
    }

    /// <summary>Filters all the segments of an edge together with vectors.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="first">The index of q0 in the first sample along the edge.</param>
    /// <param name="stride">The distance between the samples across a horizontal edge, or between the rows of a vertical edge.</param>
    /// <param name="strengths">The strengths of the segments, which <see cref="H264DeblockHorizontal.CanHandle"/> accepted.</param>
    /// <param name="limits">The thresholds.</param>
    /// <param name="chroma">Whether the plane is chroma.</param>
    /// <param name="vertical">Whether the edge is vertical.</param>
    private static void FilterWholeEdge(byte[] plane, int first, int stride, ReadOnlySpan<int> strengths, H264EdgeLimits limits, bool chroma, bool vertical)
    {
        if (vertical)
        {
            H264DeblockVertical.Filter(plane, first, stride, strengths, limits, chroma);
            return;
        }

        H264DeblockHorizontal.Filter(plane, first, stride, strengths, limits, chroma);
    }

    /// <summary>Tells whether any segment of an edge has a non-zero strength.</summary>
    /// <param name="strength">The strengths.</param>
    /// <param name="direction">0 for vertical edges, 1 for horizontal.</param>
    /// <param name="edge">The edge.</param>
    /// <returns><see langword="true"/> when some segment is filtered.</returns>
    private static bool AnyStrength(ReadOnlySpan<int> strength, int direction, int edge)
    {
        for (var segment = 0; segment < Side; segment++)
        {
            if (strength[(direction * PerDirection) + (edge * Side) + segment] != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Averages the quantisers of the two macroblocks either side of an edge, in chroma terms for a chroma plane.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="address">The macroblock being filtered.</param>
    /// <param name="other">The macroblock on the other side of the edge, or the same macroblock for an inner edge.</param>
    /// <param name="layout">The plane's geometry.</param>
    /// <returns>The average quantiser.</returns>
    private static int AverageQuantiser(H264Picture picture, int address, int other, H264PlaneLayout layout)
    {
        var first = layout.Chroma ? ChromaQuantiser(picture.Quantiser[address], layout.QuantiserOffset) : picture.Quantiser[address];
        var second = layout.Chroma ? ChromaQuantiser(picture.Quantiser[other], layout.QuantiserOffset) : picture.Quantiser[other];
        return (first + second + 1) >> 1;
    }

    /// <summary>Gets the chroma quantiser that goes with a luma quantiser.</summary>
    /// <param name="lumaQuantizer">The luma quantiser.</param>
    /// <param name="offset">The chroma quantiser offset.</param>
    /// <returns>The chroma quantiser.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ChromaQuantiser(int lumaQuantizer, int offset) => H264Tables.ChromaQuantiser(Math.Clamp(lumaQuantizer + offset, 0, MaxIndex));

    /// <summary>Works out the thresholds of an edge from the average quantiser of the two sides (clause 8.7.2.2).</summary>
    /// <param name="filter">The slice's filter settings.</param>
    /// <param name="quantizer">The average quantiser of the two sides.</param>
    /// <returns>The thresholds.</returns>
    private static H264EdgeLimits Limits(H264SliceFilter filter, int quantizer)
    {
        var indexA = Math.Clamp(quantizer + filter.AlphaOffset, 0, MaxIndex);
        var indexB = Math.Clamp(quantizer + filter.BetaOffset, 0, MaxIndex);
        return new(H264DeblockTables.Alpha[indexA], H264DeblockTables.Beta[indexB], indexA);
    }
}
