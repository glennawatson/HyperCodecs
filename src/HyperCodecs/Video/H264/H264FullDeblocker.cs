// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Applies the deblocking filter to a decoded picture (clause 8.7 of ITU-T H.264).</summary>
internal sealed class H264FullDeblocker
{
    /// <summary>The samples a macroblock has along each side of luma.</summary>
    private const int Size = H264FullTables.MacroblockSize;

    /// <summary>The distance between block edges.</summary>
    private const int EdgeSpacing = H264FullTables.BlockSize;

    /// <summary>The distance between block edges of 8x8 blocks.</summary>
    private const int BigEdgeSpacing = 8;

    /// <summary>The number of block edges across a macroblock.</summary>
    private const int EdgeCount = H264FullTables.BlocksAcross;

    /// <summary>The number of fields in a frame, which is also the number of lines between lines of one field.</summary>
    private const int FieldCount = 2;

    /// <summary>The setting of the slice that stops filtering across the edges of the slice.</summary>
    private const int NoFilterAcrossSlices = 2;

    /// <summary>The chroma array type of video whose chroma has half the width of luma and half its height.</summary>
    private const int SubsampledFormat = 1;

    /// <summary>The chroma array type of video whose chroma has half the width of luma and the same height.</summary>
    private const int HalfHeightFormat = 2;

    /// <summary>The highest quantiser index.</summary>
    private const int MaxQuantiser = 51;

    /// <summary>The strengths of the lines of the edge being filtered, one for each luma line.</summary>
    private readonly int[] _strength = new int[Size];

    /// <summary>The macroblocks before the edge being filtered, one for each luma line.</summary>
    private readonly int[] _before = new int[Size];

    /// <summary>The macroblocks before the top edge being filtered: one, or two when it is filtered once for each field.</summary>
    private readonly int[] _topBefore = new int[2];

    /// <summary>The frame being filtered.</summary>
    private H264FullFrame? _frame;

    /// <summary>The picture being filtered.</summary>
    private H264FullPicture? _picture;

    /// <summary>The sequence parameter set of the picture.</summary>
    private H264SequenceParameterSet? _sequenceParameterSet;

    /// <summary>The colour plane of a picture that codes its colour planes separately, or -1.</summary>
    private int _colourPlane;

    /// <summary>The address of the macroblock being filtered.</summary>
    private int _address;

    /// <summary>The slice of the macroblock being filtered.</summary>
    private H264FullSliceInfo _info;

    /// <summary>Whether the macroblock is filtered in field mode.</summary>
    private bool _fieldMode;

    /// <summary>Whether the macroblock being filtered is a field macroblock of a frame of macroblock pairs.</summary>
    private bool _field;

    /// <summary>The address of the macroblock, or of the macroblock pair's top macroblock, to the left, or -1 when the left edge is not filtered.</summary>
    private int _left;

    /// <summary>How many times the top edge is filtered: 0, 1 or 2.</summary>
    private int _topPasses;

    /// <summary>Whether the top edge is between macroblock pairs of different kinds.</summary>
    private bool _topMixed;

    /// <summary>Whether the left edge is between macroblock pairs of different kinds.</summary>
    private bool _leftMixed;

    /// <summary>Gets the sequence parameter set of the picture.</summary>
    private H264SequenceParameterSet SequenceParameterSet => RequiredState.Value(_sequenceParameterSet);

    /// <summary>Gets the picture being filtered.</summary>
    private H264FullPicture Picture => RequiredState.Value(_picture);

    /// <summary>Gets the frame being filtered.</summary>
    private H264FullFrame Frame => RequiredState.Value(_frame);

    /// <summary>Filters every macroblock of a picture.</summary>
    /// <param name="frame">The frame, with the samples to filter.</param>
    /// <param name="picture">The picture the samples belong to.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="colourPlane">The colour plane the picture holds when the planes are coded separately, otherwise -1.</param>
    internal void Run(H264FullFrame frame, H264FullPicture picture, H264SequenceParameterSet sequenceParameterSet, int colourPlane)
    {
        _frame = frame;
        _picture = picture;
        _sequenceParameterSet = sequenceParameterSet;
        _colourPlane = colourPlane;
        for (var address = 0; address < picture.Count; address++)
        {
            if (picture.SliceNumber[address] >= 0 && picture.Slices[picture.SliceNumber[address]].DisableDeblockingFilterIndicator != 1)
            {
                FilterMacroblock(address);
            }
        }
    }

    /// <summary>Checks whether an edge inside the macroblock is filtered.</summary>
    /// <param name="position">The distance of the edge from the macroblock edge in samples of the plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling, whose blocks are 4x4 whatever the transform of luma is.</param>
    /// <param name="big">Whether the macroblock uses the 8x8 transform.</param>
    /// <returns>Whether the edge is filtered.</returns>
    private static bool IsInternalFiltered(int position, bool chroma, bool big) => chroma || !big || position % BigEdgeSpacing == 0;

    /// <summary>Filters the edges of one macroblock.</summary>
    /// <param name="address">The address of the macroblock.</param>
    private void FilterMacroblock(int address)
    {
        _address = address;
        _info = Picture.Slices[Picture.SliceNumber[address]];
        _field = Picture.MacroblockAdaptiveFrameField && Picture.FieldMacroblock[address];
        _fieldMode = Picture.Structure != H264FullStructure.Frame || _field;
        PlanNeighbours(address);
        var planes = _colourPlane >= 0 || SequenceParameterSet.ChromaArrayType == 0 ? 1 : H264FullFrame.PlaneCount;
        for (var plane = 0; plane < planes; plane++)
        {
            FilterPlane(plane);
        }
    }

    /// <summary>Finds which edges at the left and top of the macroblock are filtered and what lies beyond them.</summary>
    /// <param name="address">The address of the macroblock.</param>
    private void PlanNeighbours(int address)
    {
        var width = Picture.WidthMacroblocks;
        var macroblockAdaptiveFrameField = Picture.MacroblockAdaptiveFrameField;
        var unit = macroblockAdaptiveFrameField ? address >> 1 : address;
        var column = unit % width;
        var row = unit / width;
        _left = -1;
        _leftMixed = false;
        _topPasses = 0;
        _topMixed = false;
        if (column > 0)
        {
            var left = macroblockAdaptiveFrameField ? (unit - 1) << 1 : address - 1;
            if (Usable(left))
            {
                _left = left;
                _leftMixed = macroblockAdaptiveFrameField && Picture.FieldMacroblock[left] != _field;
            }
        }

        if (!macroblockAdaptiveFrameField)
        {
            if (row > 0 && Usable(address - width))
            {
                _topPasses = 1;
                _topBefore[0] = address - width;
            }

            return;
        }

        PlanTopOfPair(address, row, width);
    }

    /// <summary>Finds what lies above a macroblock of a frame of macroblock pairs.</summary>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="row">The row of the macroblock pair.</param>
    /// <param name="width">The width of the picture in macroblocks.</param>
    private void PlanTopOfPair(int address, int row, int width)
    {
        if (!_field && (address & 1) != 0)
        {
            _topPasses = 1;
            _topBefore[0] = address - 1;
            return;
        }

        if (row == 0)
        {
            return;
        }

        var above = ((address >> 1) - width) << 1;
        if (!Usable(above))
        {
            return;
        }

        var aboveField = Picture.FieldMacroblock[above];
        _topMixed = aboveField != _field;
        if (!_field && aboveField)
        {
            _topPasses = FieldCount;
            _topBefore[0] = above;
            _topBefore[1] = above + 1;
        }
        else
        {
            _topPasses = 1;
            _topBefore[0] = _field && aboveField ? above + (_address & 1) : above + 1;
        }
    }

    /// <summary>Checks whether the edge to a neighbouring macroblock is filtered.</summary>
    /// <param name="neighbour">The address of the neighbouring macroblock, or of its pair's top macroblock.</param>
    /// <returns>Whether the neighbour was decoded and the slice's setting lets the edge be filtered.</returns>
    private bool Usable(int neighbour)
    {
        var slice = Picture.SliceNumber[neighbour];
        return slice >= 0 && (_info.DisableDeblockingFilterIndicator != NoFilterAcrossSlices || slice == Picture.SliceNumber[_address]);
    }

    /// <summary>Filters the edges of a colour plane of the macroblock.</summary>
    /// <param name="plane">The colour plane.</param>
    private void FilterPlane(int plane)
    {
        var chroma = plane > 0 && SequenceParameterSet.ChromaArrayType is SubsampledFormat or HalfHeightFormat;
        var subWidth = chroma ? SequenceParameterSet.ChromaWidthDivisor : 1;
        var subHeight = chroma ? SequenceParameterSet.ChromaHeightDivisor : 1;
        var width = Size / subWidth;
        var height = Size / subHeight;
        var big = Picture.Transform8x8[_address];
        for (var x = 0; x < width; x += EdgeSpacing)
        {
            var wanted = x == 0 ? _left >= 0 : IsInternalFiltered(x, chroma, big);
            if (!wanted)
            {
                continue;
            }

            ComputeVertical(x * subWidth / EdgeSpacing);
            FilterVertical(plane, chroma, x, width, height);
        }

        FilterTop(plane, chroma, width, height);
        for (var y = EdgeSpacing; y < height; y += EdgeSpacing)
        {
            if (IsInternalFiltered(y, chroma, big))
            {
                FilterInternalHorizontal(plane, chroma, y, subHeight);
            }
        }
    }

    /// <summary>Works out the strength of each line of a vertical edge.</summary>
    /// <param name="lumaEdge">The index of the luma edge, from 0 for the macroblock edge.</param>
    private void ComputeVertical(int lumaEdge)
    {
        for (var line = 0; line < Size; line++)
        {
            var block = (line >> 2) * EdgeCount;
            if (lumaEdge > 0)
            {
                _before[line] = _address;
                _strength[line] = H264FullStrength.Of(Picture, _address, block + lumaEdge - 1, _address, block + lumaEdge, new(false, true, false, _fieldMode));
                continue;
            }

            LeftNeighbour(line, out var before, out var beforeBlock);
            _before[line] = before;
            _strength[line] = H264FullStrength.Of(Picture, before, beforeBlock, _address, block, new(true, true, _leftMixed, _fieldMode));
        }
    }

    /// <summary>Finds the macroblock and block that contain the sample to the left of a line of the left macroblock edge.</summary>
    /// <param name="line">The luma line of the macroblock.</param>
    /// <param name="before">Receives the address of the macroblock.</param>
    /// <param name="beforeBlock">Receives the raster index of the block, which is in the last column.</param>
    private void LeftNeighbour(int line, out int before, out int beforeBlock)
    {
        var row = line;
        if (!Picture.MacroblockAdaptiveFrameField)
        {
            before = _left;
        }
        else if (!_leftMixed)
        {
            before = _left + (_address & 1);
        }
        else
        {
            var inPair = _field ? (FieldCount * line) + (_address & 1) : ((_address & 1) * Size) + line;
            if (Picture.FieldMacroblock[_left])
            {
                before = _left + (inPair & 1);
                row = inPair >> 1;
            }
            else
            {
                before = _left + (inPair >> 4);
                row = inPair & (Size - 1);
            }
        }

        beforeBlock = ((row >> 2) * EdgeCount) + (EdgeCount - 1);
    }

    /// <summary>Filters a vertical edge of a plane.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling.</param>
    /// <param name="offset">The column of the edge in the plane.</param>
    /// <param name="width">The width of the macroblock in the plane.</param>
    /// <param name="height">The height of the macroblock in the plane.</param>
    private void FilterVertical(int plane, bool chroma, int offset, int width, int height)
    {
        var geometry = GeometryOf(plane, _address, width, height);
        var samples = Frame.Plane(_colourPlane >= 0 ? _colourPlane : plane);
        var edgeColumn = offset;
        for (var line = 0; line < height; line++)
        {
            var luma = chroma ? LumaLine(line, height) : line;
            var strength = _strength[luma];
            if (strength == 0)
            {
                continue;
            }

            var limits = LimitsOf(plane, chroma, _before[luma], strength);
            H264FullDeblockFilter.Line(samples, geometry.Base + (line * geometry.Step) + edgeColumn, 1, limits);
        }
    }

    /// <summary>Finds the luma line whose strength a line of a subsampled chroma plane uses.</summary>
    /// <param name="line">The line of the chroma plane.</param>
    /// <param name="height">The height of the macroblock in the plane.</param>
    /// <returns>The luma line.</returns>
    private int LumaLine(int line, int height)
    {
        if (height == Size)
        {
            return line;
        }

        return _fieldMode ? line << 1 : ((line >> 1) << 2) + (line & 1);
    }

    /// <summary>Works out the limits of the filter for a line.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling.</param>
    /// <param name="before">The address of the macroblock before the edge.</param>
    /// <param name="strength">The boundary strength.</param>
    /// <returns>The limits.</returns>
    private H264FullDeblockLimits LimitsOf(int plane, bool chroma, int before, int strength)
    {
        var quantiserBefore = QuantiserOf(plane, before);
        var quantiserAfter = QuantiserOf(plane, _address);
        var bitDepth = plane == 0 || _colourPlane >= 0 ? SequenceParameterSet.BitDepthLuma : SequenceParameterSet.BitDepthChroma;
        return H264FullDeblockFilter.LimitsFor((quantiserBefore + quantiserAfter + 1) >> 1, _info.AlphaOffset, _info.BetaOffset, strength, bitDepth, chroma);
    }

    /// <summary>Gets the quantiser used to derive the thresholds for a macroblock and plane.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <returns>The quantiser.</returns>
    private int QuantiserOf(int plane, int address)
    {
        var luma = Picture.Quantiser[address];
        if (plane == 0 || _colourPlane >= 0)
        {
            return luma;
        }

        var offset = plane == 1 ? _info.ChromaOffset : _info.SecondChromaOffset;
        var index = Math.Clamp(luma + offset, -SequenceParameterSet.QuantiserBitDepthOffsetChroma, MaxQuantiser);
        return index < H264Tables.ChromaQuantiserKnee ? index : H264Tables.ChromaQuantiser(index);
    }

    /// <summary>Gets where the samples of a macroblock lie in a plane.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="width">The width of the macroblock in the plane.</param>
    /// <param name="height">The height of the macroblock in the plane.</param>
    /// <returns>The index of the first sample and the distance between lines.</returns>
    private H264FullGeometry GeometryOf(int plane, int address, int width, int height)
    {
        var stride = Frame.PlaneWidth(_colourPlane >= 0 ? _colourPlane : plane);
        var columns = Picture.WidthMacroblocks;
        if (!Picture.MacroblockAdaptiveFrameField)
        {
            var column = address % columns;
            var row = address / columns;
            if (Picture.Structure != H264FullStructure.Frame)
            {
                var parity = Picture.Structure == H264FullStructure.Bottom ? stride : 0;
                return new(parity + (row * height * stride * FieldCount) + (column * width), stride * FieldCount);
            }

            return new((row * height * stride) + (column * width), stride);
        }

        var pair = address >> 1;
        var pairColumn = pair % columns;
        var origin = (pair / columns) * FieldCount * height;
        var bottom = address & 1;
        return Picture.FieldMacroblock[address]
            ? new(((origin + bottom) * stride) + (pairColumn * width), stride * FieldCount)
            : new(((origin + (bottom * height)) * stride) + (pairColumn * width), stride);
    }

    /// <summary>Filters the top edge of the macroblock, once or once for each field.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling.</param>
    /// <param name="width">The width of the macroblock in the plane.</param>
    /// <param name="height">The height of the macroblock in the plane.</param>
    private void FilterTop(int plane, bool chroma, int width, int height)
    {
        for (var pass = 0; pass < _topPasses; pass++)
        {
            FilterTopPass(plane, chroma, pass, width, height);
        }
    }

    /// <summary>Filters a horizontal edge inside the macroblock.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling.</param>
    /// <param name="y">The row of the edge in the plane.</param>
    /// <param name="subHeight">The vertical subsampling of the plane.</param>
    private void FilterInternalHorizontal(int plane, bool chroma, int y, int subHeight)
    {
        var subWidth = chroma ? SequenceParameterSet.ChromaWidthDivisor : 1;
        var width = Size / subWidth;
        ComputeHorizontal(y * subHeight / EdgeSpacing, _address, false, false);
        var geometry = GeometryOf(plane, _address, width, Size / subHeight);
        FilterRow(plane, chroma, geometry.Base + (y * geometry.Step), geometry.Step, _address, width, subWidth);
    }

    /// <summary>Filters the top edge of the macroblock once.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling.</param>
    /// <param name="pass">The pass, 0 or 1; the second pass is for the bottom field when the edge is filtered once for each field.</param>
    /// <param name="width">The width of the macroblock in the plane.</param>
    /// <param name="height">The height of the macroblock in the plane.</param>
    private void FilterTopPass(int plane, bool chroma, int pass, int width, int height)
    {
        var geometry = GeometryOf(plane, _address, width, height);
        var before = _topBefore[pass];
        var perField = _topPasses == FieldCount;
        ComputeHorizontal(0, before, _topMixed, perField);
        var stride = geometry.Step;
        var start = perField ? geometry.Base + (pass * stride) : geometry.Base;
        FilterRow(plane, chroma, start, perField ? stride * FieldCount : stride, before, width, chroma ? SequenceParameterSet.ChromaWidthDivisor : 1);
    }

    /// <summary>Works out the strength of each group of four columns of a horizontal edge.</summary>
    /// <param name="lumaEdge">The index of the luma edge, from 0 for the macroblock edge.</param>
    /// <param name="before">The address of the macroblock before the edge.</param>
    /// <param name="mixed">Whether the macroblocks on each side are of different kinds.</param>
    /// <param name="forceFieldMode">Whether the edge is filtered between fields.</param>
    private void ComputeHorizontal(int lumaEdge, int before, bool mixed, bool forceFieldMode)
    {
        for (var group = 0; group < EdgeCount; group++)
        {
            _before[group] = before;
            _strength[group] = lumaEdge == 0
                ? H264FullStrength.Of(Picture, before, ((EdgeCount - 1) * EdgeCount) + group, _address, group, new(true, false, mixed, _fieldMode || forceFieldMode))
                : H264FullStrength.Of(Picture, _address, ((lumaEdge - 1) * EdgeCount) + group, _address, (lumaEdge * EdgeCount) + group, new(false, false, false, _fieldMode));
        }
    }

    /// <summary>Filters the samples along a horizontal edge.</summary>
    /// <param name="plane">The colour plane.</param>
    /// <param name="chroma">Whether the plane is a chroma plane with subsampling.</param>
    /// <param name="start">The index of the first sample after the edge.</param>
    /// <param name="across">The distance between lines across the edge.</param>
    /// <param name="before">The address of the macroblock before the edge.</param>
    /// <param name="width">The width of the macroblock in the plane.</param>
    /// <param name="subWidth">The horizontal subsampling of the plane.</param>
    private void FilterRow(int plane, bool chroma, int start, int across, int before, int width, int subWidth)
    {
        var samples = Frame.Plane(_colourPlane >= 0 ? _colourPlane : plane);
        for (var column = 0; column < width; column++)
        {
            var strength = _strength[(column * subWidth) >> 2];
            if (strength == 0)
            {
                continue;
            }

            H264FullDeblockFilter.Line(samples, start + column, across, LimitsOf(plane, chroma, before, strength));
        }
    }
}
