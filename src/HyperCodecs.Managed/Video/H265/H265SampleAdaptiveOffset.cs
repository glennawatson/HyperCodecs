// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.H264;

namespace HyperCodecs.H265;

/// <summary>Applies sample adaptive offset to a deblocked picture (8.7.3).</summary>
internal static class H265SampleAdaptiveOffset
{
    /// <summary>The 16 bit samples in a 128 bit vector.</summary>
    private const int ShortLanes = 8;

    /// <summary>The sum of the two comparison signs of a valley.</summary>
    private const short ValleySum = -2;

    /// <summary>The sum of the two comparison signs of a peak.</summary>
    private const short PeakSum = 2;

    /// <summary>The largest bit depth the vector path takes: samples are held as signed 16 bit values, with room for the offsets.</summary>
    private const int MaximumVectorBits = 14;

    /// <summary>The bands of a band offset.</summary>
    private const int Bands = 32;

    /// <summary>The bit depth term of the band shift.</summary>
    private const int BandBits = 5;

    /// <summary>The blocks around a block in each direction, counting itself.</summary>
    private const int Around = 3;

    /// <summary>The coding tree blocks in the square around a block, counting itself.</summary>
    private const int Neighbourhood = Around * Around;

    /// <summary>The number of edge classes.</summary>
    private const int EdgeClasses = 4;

    /// <summary>The value added to the sum of the two comparison signs to index <see cref="Categories"/>.</summary>
    private const int SignBias = 2;

    /// <summary>Gets the edge category from the sum of the comparison signs plus the bias: valley, step, flat, step, peak (8-412). A category of 0 leaves the sample alone.</summary>
    private static ReadOnlySpan<byte> Categories => [0x01, 0x02, 0x00, 0x03, 0x04];

    /// <summary>Gets the horizontal offsets of the two neighbours of each edge class, first neighbours then second (Table 8-13).</summary>
    private static ReadOnlySpan<sbyte> HorizontalOffsets => [-1, 0, -1, 1, 1, 0, 1, -1];

    /// <summary>Gets the vertical offsets of the two neighbours of each edge class, first neighbours then second (Table 8-13).</summary>
    private static ReadOnlySpan<sbyte> VerticalOffsets => [0, -1, -1, -1, 0, 1, 1, 1];

    /// <summary>
    /// Applies the offsets to one row of coding tree blocks. Each block reads the deblocked copy of the plane that the filtering keeps, which holds the
    /// deblocked samples of the row, the line above it and the line below it, and writes only its own samples.
    /// </summary>
    /// <param name="context">The slice context of the picture.</param>
    /// <param name="codingTreeBlockRow">The row of coding tree blocks.</param>
    internal static void FilterRow(H265SliceContext context, int codingTreeBlockRow)
    {
        var components = context.HasChroma ? H265SampleAdaptiveOffsetParameters.Components : 1;
        for (var component = 0; component < components; component++)
        {
            ApplyRows(context, component, context.SampleAdaptiveOffsetSources[component], codingTreeBlockRow, context.Layout.HeightInCodingTreeBlocks);
        }
    }

    /// <summary>Tells whether the offsets of a coding tree block may use the samples of a neighbouring block: both must have been decoded, and the slice and tile settings must allow it.</summary>
    /// <param name="header">The slice header of the block, or <see langword="null"/> when it was not decoded.</param>
    /// <param name="other">The slice header of the neighbour, or <see langword="null"/> when it was not decoded.</param>
    /// <param name="sameSlice">Whether both blocks are in the same slice.</param>
    /// <param name="neighbourIsEarlier">Whether the neighbour comes before the block in decoding order.</param>
    /// <param name="acrossTiles">Whether loop filters may cross tile edges.</param>
    /// <param name="sameTile">Whether both blocks are in the same tile.</param>
    /// <returns><see langword="true"/> when the neighbour may be used.</returns>
    internal static bool CanCrossBetween(H265SliceHeader? header, H265SliceHeader? other, bool sameSlice, bool neighbourIsEarlier, bool acrossTiles, bool sameTile)
    {
        if (header is null || other is null)
        {
            return false;
        }

        if (!sameSlice && !(neighbourIsEarlier ? header : other).Deblocking.LoopFilterAcrossSlices)
        {
            return false;
        }

        return acrossTiles || sameTile;
    }

    /// <summary>Tells whether samples are filtered with 128 bit vectors: the processor accelerates them, no sample is exempt, and the samples fit in 16 bits and fill a vector.</summary>
    /// <param name="accelerated">Whether the processor accelerates 128 bit vectors.</param>
    /// <param name="protectedSamples">Whether some samples may be exempt because they are lossless.</param>
    /// <param name="bitDepth">The bit depth of the component.</param>
    /// <param name="fitsVector">Whether the block is wide enough for a vector.</param>
    /// <returns>Whether the vector routines are used.</returns>
    internal static bool UseVectors(bool accelerated, bool protectedSamples, int bitDepth, bool fitsVector) =>
        accelerated && !protectedSamples && bitDepth <= MaximumVectorBits && fitsVector;

    /// <summary>Tells whether runs of samples are filtered with vectors wider than 128 bits.</summary>
    /// <param name="accelerated">Whether the processor accelerates vectors.</param>
    /// <param name="lanes">The 16 bit values in the widest vector.</param>
    /// <returns>Whether the wide routines are used.</returns>
    internal static bool UseWideRun(bool accelerated, int lanes) => accelerated && lanes > ShortLanes;

    /// <summary>Tells whether the vector loop of an edge run may read all the samples it needs: the neighbours before the start and the last vector after the run.</summary>
    /// <param name="start">The index of the first sample.</param>
    /// <param name="count">The samples in the run.</param>
    /// <param name="steps">The distances to the two neighbours of each sample.</param>
    /// <param name="lanes">The samples in a vector.</param>
    /// <param name="length">The length of the plane.</param>
    /// <returns><see langword="true"/> when every read is inside the plane.</returns>
    internal static bool IsReadable(int start, int count, H265SampleAdaptiveOffsetSteps steps, int lanes, int length) =>
        start + steps.First >= 0 && start + steps.Second >= 0 && start + count + Math.Max(steps.First, steps.Second) + lanes <= length;

    /// <summary>Applies edge offset to a run of samples that all have both neighbours inside the block, eight at a time.</summary>
    /// <param name="block">The block.</param>
    /// <param name="steps">The distance in the plane from a sample to each of its two neighbours.</param>
    /// <param name="offsets">The four offsets: valley, step, step, peak.</param>
    /// <param name="start">The index in the plane of the first sample.</param>
    /// <param name="count">The number of samples, a multiple of eight.</param>
    /// <param name="wide">Whether vectors wider than 128 bits do the first part of the run.</param>
    internal static void EdgeRun(in H265SampleAdaptiveOffsetBlock block, H265SampleAdaptiveOffsetSteps steps, ReadOnlySpan<int> offsets, int start, int count, bool wide)
    {
        ReadOnlySpan<short> source = MemoryMarshal.Cast<ushort, short>(block.Source.AsSpan());
        var target = MemoryMarshal.Cast<ushort, short>(block.Target.AsSpan());
        var valley = Vector128.Create((short)offsets[0]);
        var stepDown = Vector128.Create((short)offsets[1]);
        var stepUp = Vector128.Create((short)offsets[2]);
        var peak = Vector128.Create((short)offsets[3]);
        var maximum = Vector128.Create((short)((1 << block.BitDepth) - 1));
        var done = wide ? EdgeRunWide(block, steps, offsets, start, count) : 0;
        for (var index = start + done; index < start + count; index += ShortLanes)
        {
            var centre = Vector128.Create(source.Slice(index, ShortLanes));
            var first = Vector128.Create(source.Slice(index + steps.First, ShortLanes));
            var second = Vector128.Create(source.Slice(index + steps.Second, ShortLanes));

            // The sign of a difference is the count of smaller neighbours less the count of larger ones; the masks are -1 where true.
            var sum = Vector128.LessThan(centre, first) - Vector128.GreaterThan(centre, first) + Vector128.LessThan(centre, second) - Vector128.GreaterThan(centre, second);
            var offset = Vector128.ConditionalSelect(Vector128.Equals(sum, Vector128.Create(ValleySum)), valley, Vector128<short>.Zero);
            offset = Vector128.ConditionalSelect(Vector128.Equals(sum, Vector128.Create((short)-1)), stepDown, offset);
            offset = Vector128.ConditionalSelect(Vector128.Equals(sum, Vector128.Create((short)1)), stepUp, offset);
            offset = Vector128.ConditionalSelect(Vector128.Equals(sum, Vector128.Create(PeakSum)), peak, offset);
            Vector128.Min(Vector128.Max(centre + offset, Vector128<short>.Zero), maximum).CopyTo(target.Slice(index, ShortLanes));
        }
    }

    /// <summary>Applies edge offset to one row of a block: the samples inside the block eight at a time where vectors are available, and the samples at its ends one by one.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The block.</param>
    /// <param name="allowed">Whether each of the 3x3 coding tree blocks around the block may be used.</param>
    /// <param name="y">The row.</param>
    /// <param name="neighbours">The column and row distance from a sample to each of its two neighbours.</param>
    /// <param name="offsets">The four offsets.</param>
    /// <param name="limits">The largest sample value and which paths apply.</param>
    internal static void EdgeLine(
        H265SliceContext context,
        in H265SampleAdaptiveOffsetBlock block,
        ReadOnlySpan<bool> allowed,
        int y,
        H265SampleAdaptiveOffsetNeighbours neighbours,
        ReadOnlySpan<int> offsets,
        H265SampleAdaptiveOffsetLimits limits)
    {
        var area = block.Area;
        var from = area.X;
        var to = area.X + area.Width;
        if (limits.Vector)
        {
            // A sample is left alone when a neighbour may not be used. The neighbours of the samples between the ends of the row lie in the same column of
            // blocks, so they are all usable or none is, and only the two ends can differ.
            if (!Usable(block, allowed, new(area.X + 1, y), neighbours))
            {
                return;
            }

            from += Usable(block, allowed, new(from, y), neighbours) ? 0 : 1;
            to -= Usable(block, allowed, new(to - 1, y), neighbours) ? 0 : 1;
            var count = (to - from) & ~(ShortLanes - 1);
            var plane = block.PlaneWidth;
            EdgeRun(block, new((neighbours.Vertical0 * plane) + neighbours.Horizontal0, (neighbours.Vertical1 * plane) + neighbours.Horizontal1), offsets, (y * plane) + from, count, limits.Wide);
            from += count;
        }

        for (var x = from; x < to; x++)
        {
            EdgeSample(context, block, allowed, new(x, y), neighbours, offsets, limits);
        }
    }

    /// <summary>Applies band offset to a block (8-414 and 8-415).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The block.</param>
    /// <param name="leftBand">The first of the four bands that get an offset.</param>
    /// <param name="offsets">The four offsets.</param>
    /// <param name="limits">The largest sample value and which paths apply.</param>
    internal static void ApplyBand(H265SliceContext context, in H265SampleAdaptiveOffsetBlock block, int leftBand, ReadOnlySpan<int> offsets, H265SampleAdaptiveOffsetLimits limits)
    {
        Span<int> table = stackalloc int[Bands];
        for (var offsetIndex = 0; offsetIndex < H265SampleAdaptiveOffsetParameters.OffsetCount; offsetIndex++)
        {
            table[(offsetIndex + leftBand) & (Bands - 1)] = offsetIndex + 1;
        }

        var area = block.Area;
        var vectorWidth = limits.Vector ? area.Width & ~(ShortLanes - 1) : 0;
        for (var y = area.Y; y < area.Y + area.Height; y++)
        {
            if (vectorWidth > 0)
            {
                BandRow(block, leftBand, offsets, (y * block.PlaneWidth) + area.X, vectorWidth);
            }

            BandSamples(context, block, table, offsets, new(area.X + vectorWidth, y), limits.Protected);
        }
    }

    /// <summary>Applies the offsets to every n-th row of coding tree blocks of one colour component.</summary>
    /// <param name="context">The slice context of the picture.</param>
    /// <param name="component">The colour component.</param>
    /// <param name="source">The deblocked samples of the plane.</param>
    /// <param name="first">The first row of coding tree blocks.</param>
    /// <param name="step">The distance between the rows.</param>
    private static void ApplyRows(H265SliceContext context, int component, ushort[] source, int first, int step)
    {
        var picture = context.Picture;
        var layout = context.Layout;
        var plane = picture.PlaneOf(component);
        for (var row = first; row < layout.HeightInCodingTreeBlocks; row += step)
        {
            for (var codingTreeBlock = row * layout.WidthInCodingTreeBlocks; codingTreeBlock < (row + 1) * layout.WidthInCodingTreeBlocks; codingTreeBlock++)
            {
                var offset = (codingTreeBlock * H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock) + (component * H265SampleAdaptiveOffsetParameters.IntsPerComponent);
                if (picture.SampleAdaptiveOffset[offset] == H265SampleAdaptiveOffsetParameters.None || picture.HeaderOfCodingTreeBlock[codingTreeBlock] is null)
                {
                    continue;
                }

                var block = MakeBlock(context, component, codingTreeBlock, source, plane);
                ApplyBlock(context, block, picture.SampleAdaptiveOffset.AsSpan(offset, H265SampleAdaptiveOffsetParameters.IntsPerComponent));
            }
        }
    }

    /// <summary>Describes a coding tree block of a colour component.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="component">The colour component.</param>
    /// <param name="codingTreeBlock">The raster scan address of the block.</param>
    /// <param name="source">The deblocked samples of the plane.</param>
    /// <param name="target">The plane to write to.</param>
    /// <returns>The block.</returns>
    private static H265SampleAdaptiveOffsetBlock MakeBlock(H265SliceContext context, int component, int codingTreeBlock, ushort[] source, ushort[] target)
    {
        var sequenceParameterSet = context.SequenceParameterSet;
        var layout = context.Layout;
        var picture = context.Picture;
        var horizontalSubsampling = component == 0 ? 1 : sequenceParameterSet.SubWidthChroma;
        var verticalSubsampling = component == 0 ? 1 : sequenceParameterSet.SubHeightChroma;
        var codingTreeBlockWidth = (1 << layout.CodingTreeBlockLog2) / horizontalSubsampling;
        var codingTreeBlockHeight = (1 << layout.CodingTreeBlockLog2) / verticalSubsampling;
        var planeWidth = component == 0 ? picture.Width : picture.ChromaWidth;
        var planeHeight = component == 0 ? picture.Height : picture.ChromaHeight;
        var originX = (codingTreeBlock % layout.WidthInCodingTreeBlocks) * codingTreeBlockWidth;
        var originY = (codingTreeBlock / layout.WidthInCodingTreeBlocks) * codingTreeBlockHeight;
        var area = new BlockRect(originX, originY, Math.Min(codingTreeBlockWidth, planeWidth - originX), Math.Min(codingTreeBlockHeight, planeHeight - originY));
        return new(component, codingTreeBlock, source, target, area, planeWidth, planeHeight, component == 0 ? sequenceParameterSet.BitDepthLuma : sequenceParameterSet.BitDepthChroma);
    }

    /// <summary>Applies the offsets to one coding tree block of one colour component.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The block.</param>
    /// <param name="parameters">The parameters of the block's component.</param>
    private static void ApplyBlock(H265SliceContext context, in H265SampleAdaptiveOffsetBlock block, ReadOnlySpan<int> parameters)
    {
        var offsets = parameters.Slice(H265SampleAdaptiveOffsetParameters.OffsetsOffset, H265SampleAdaptiveOffsetParameters.OffsetCount);
        var protectedSamples = context.PictureParameterSet.Flags.TransformQuantizationBypass || context.SequenceParameterSet.Pcm.LoopFilterDisabled;
        if (parameters[0] == H265SampleAdaptiveOffsetParameters.Band)
        {
            var limits = new H265SampleAdaptiveOffsetLimits((1 << block.BitDepth) - 1, protectedSamples, UseVectors(Vector128.IsHardwareAccelerated, protectedSamples, block.BitDepth, true), false);
            ApplyBand(context, block, parameters[H265SampleAdaptiveOffsetParameters.ClassOffset], offsets, limits);
        }
        else
        {
            ApplyEdge(context, block, parameters[H265SampleAdaptiveOffsetParameters.ClassOffset], offsets, protectedSamples);
        }
    }

    /// <summary>Applies band offset to the samples of a row from a column to the end of the block, one by one.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The block.</param>
    /// <param name="table">The offset number, 1 to 4, of each band; 0 for a band without an offset.</param>
    /// <param name="offsets">The four offsets.</param>
    /// <param name="from">The column to start at, and the row.</param>
    /// <param name="protectedSamples">Whether some samples may be exempt because they are lossless.</param>
    private static void BandSamples(H265SliceContext context, in H265SampleAdaptiveOffsetBlock block, ReadOnlySpan<int> table, ReadOnlySpan<int> offsets, SamplePlace from, bool protectedSamples)
    {
        var shift = block.BitDepth - BandBits;
        var maximum = (1 << block.BitDepth) - 1;
        var (start, y) = from;
        for (var x = start; x < block.Area.X + block.Area.Width; x++)
        {
            var index = (y * block.PlaneWidth) + x;
            var band = table[block.Source[index] >> shift];
            if (band != 0 && !(protectedSamples && IsProtected(context, block.Component, x, y)))
            {
                block.Target[index] = (ushort)Math.Clamp(block.Source[index] + offsets[band - 1], 0, maximum);
            }
        }
    }

    /// <summary>Applies edge offset to a block (8-409 to 8-413).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The block.</param>
    /// <param name="edgeClass">The edge class, 0 to 3.</param>
    /// <param name="offsets">The four offsets.</param>
    /// <param name="protectedSamples">Whether some samples may be exempt because they are lossless.</param>
    private static void ApplyEdge(H265SliceContext context, in H265SampleAdaptiveOffsetBlock block, int edgeClass, ReadOnlySpan<int> offsets, bool protectedSamples)
    {
        Span<bool> allowed = stackalloc bool[Neighbourhood];
        FillAllowed(context, block.CodingTreeBlock, allowed);
        var horizontal0 = HorizontalOffsets[edgeClass];
        var vertical0 = VerticalOffsets[edgeClass];
        var horizontal1 = HorizontalOffsets[edgeClass + EdgeClasses];
        var vertical1 = VerticalOffsets[edgeClass + EdgeClasses];
        var area = block.Area;
        var limits = new H265SampleAdaptiveOffsetLimits(
            (1 << block.BitDepth) - 1,
            protectedSamples,
            UseVectors(Vector128.IsHardwareAccelerated, protectedSamples, block.BitDepth, area.Width >= Around),
            UseWideRun(Vector.IsHardwareAccelerated, Vector<short>.Count));
        var neighbours = new H265SampleAdaptiveOffsetNeighbours(horizontal0, vertical0, horizontal1, vertical1);
        for (var y = area.Y; y < area.Y + area.Height; y++)
        {
            EdgeLine(context, block, allowed, y, neighbours, offsets, limits);
        }
    }

    /// <summary>Tells whether both neighbours of a sample may be used.</summary>
    /// <param name="block">The block.</param>
    /// <param name="allowed">Whether each of the 3x3 coding tree blocks around the block may be used.</param>
    /// <param name="samplePosition">The sample's column and row.</param>
    /// <param name="neighbours">The column and row distance from a sample to each of its two neighbours.</param>
    /// <returns><see langword="true"/> when the sample can be filtered.</returns>
    private static bool Usable(in H265SampleAdaptiveOffsetBlock block, ReadOnlySpan<bool> allowed, SamplePlace samplePosition, H265SampleAdaptiveOffsetNeighbours neighbours) =>
        Neighbour(block, allowed, samplePosition.Column + neighbours.Horizontal0, samplePosition.Row + neighbours.Vertical0)
        && Neighbour(block, allowed, samplePosition.Column + neighbours.Horizontal1, samplePosition.Row + neighbours.Vertical1);

    /// <summary>Applies edge offset to one sample, checking that both neighbours may be used.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The block.</param>
    /// <param name="allowed">Whether each of the 3x3 coding tree blocks around the block may be used.</param>
    /// <param name="samplePosition">The sample's column and row.</param>
    /// <param name="neighbours">The column and row distance from a sample to each of its two neighbours.</param>
    /// <param name="offsets">The four offsets.</param>
    /// <param name="limits">The largest sample value and whether some samples may be exempt because they are lossless.</param>
    private static void EdgeSample(
        H265SliceContext context,
        in H265SampleAdaptiveOffsetBlock block,
        ReadOnlySpan<bool> allowed,
        SamplePlace samplePosition,
        H265SampleAdaptiveOffsetNeighbours neighbours,
        ReadOnlySpan<int> offsets,
        H265SampleAdaptiveOffsetLimits limits)
    {
        var (x, y) = samplePosition;
        var plane = block.PlaneWidth;
        var firstX = x + neighbours.Horizontal0;
        var firstY = y + neighbours.Vertical0;
        var secondX = x + neighbours.Horizontal1;
        var secondY = y + neighbours.Vertical1;
        if (!Neighbour(block, allowed, firstX, firstY) || !Neighbour(block, allowed, secondX, secondY))
        {
            return;
        }

        var index = (y * plane) + x;
        int centre = block.Source[index];
        var first = block.Source[(firstY * plane) + firstX];
        var second = block.Source[(secondY * plane) + secondX];
        var category = Categories[SignBias + Math.Sign(centre - first) + Math.Sign(centre - second)];
        if (category != 0 && !(limits.Protected && IsProtected(context, block.Component, x, y)))
        {
            block.Target[index] = (ushort)Math.Clamp(centre + offsets[category - 1], 0, limits.Maximum);
        }
    }

    /// <summary>Applies edge offset to as many whole wide vectors of a run of samples as fit; the 128 bit loop of <see cref="EdgeRun"/> does the rest.</summary>
    /// <param name="block">The block.</param>
    /// <param name="steps">The distance in the plane from a sample to each of its two neighbours.</param>
    /// <param name="offsets">The four offsets: valley, step, step, peak.</param>
    /// <param name="start">The index in the plane of the first sample.</param>
    /// <param name="count">The number of samples.</param>
    /// <returns>The number of samples done.</returns>
    private static int EdgeRunWide(in H265SampleAdaptiveOffsetBlock block, H265SampleAdaptiveOffsetSteps steps, ReadOnlySpan<int> offsets, int start, int count)
    {
        var lanes = Vector<short>.Count;
        var done = 0;
        ref var source = ref Unsafe.As<ushort, short>(ref MemoryMarshal.GetArrayDataReference(block.Source));
        ref var target = ref Unsafe.As<ushort, short>(ref MemoryMarshal.GetArrayDataReference(block.Target));
        var valley = new Vector<short>((short)offsets[0]);
        var stepDown = new Vector<short>((short)offsets[1]);
        var stepUp = new Vector<short>((short)offsets[2]);
        var peak = new Vector<short>((short)offsets[3]);
        var maximum = new Vector<short>((short)((1 << block.BitDepth) - 1));
        var valleySum = new Vector<short>(ValleySum);
        var peakSum = new Vector<short>(PeakSum);
        var minusOne = -Vector<short>.One;
        if (!IsReadable(start, count, steps, lanes, block.Source.Length))
        {
            return done;
        }

        for (; done + lanes <= count; done += lanes)
        {
            var index = (nuint)(start + done);
            var centre = Vector.LoadUnsafe(ref source, index);
            var first = Vector.LoadUnsafe(ref source, (nuint)(start + done + steps.First));
            var second = Vector.LoadUnsafe(ref source, (nuint)(start + done + steps.Second));
            var sum = Vector.LessThan(centre, first) - Vector.GreaterThan(centre, first) + Vector.LessThan(centre, second) - Vector.GreaterThan(centre, second);
            var offset = Vector.ConditionalSelect(Vector.Equals(sum, valleySum), valley, Vector<short>.Zero);
            offset = Vector.ConditionalSelect(Vector.Equals(sum, minusOne), stepDown, offset);
            offset = Vector.ConditionalSelect(Vector.Equals(sum, Vector<short>.One), stepUp, offset);
            offset = Vector.ConditionalSelect(Vector.Equals(sum, peakSum), peak, offset);
            Vector.StoreUnsafe(Vector.Min(Vector.Max(centre + offset, Vector<short>.Zero), maximum), ref target, index);
        }

        return done;
    }

    /// <summary>Applies band offset to a run of samples, eight at a time.</summary>
    /// <param name="block">The block.</param>
    /// <param name="leftBand">The first of the four bands that get an offset.</param>
    /// <param name="offsets">The four offsets.</param>
    /// <param name="start">The index in the plane of the first sample.</param>
    /// <param name="count">The number of samples, a multiple of eight.</param>
    private static void BandRow(in H265SampleAdaptiveOffsetBlock block, int leftBand, ReadOnlySpan<int> offsets, int start, int count)
    {
        ReadOnlySpan<short> source = MemoryMarshal.Cast<ushort, short>(block.Source.AsSpan());
        var target = MemoryMarshal.Cast<ushort, short>(block.Target.AsSpan());
        var shift = block.BitDepth - BandBits;
        var maximum = Vector128.Create((short)((1 << block.BitDepth) - 1));
        for (var index = start; index < start + count; index += ShortLanes)
        {
            var value = Vector128.Create(source.Slice(index, ShortLanes));
            var band = Vector128.ShiftRightLogical(value, shift);
            var offset = Vector128<short>.Zero;
            for (var offsetIndex = 0; offsetIndex < H265SampleAdaptiveOffsetParameters.OffsetCount; offsetIndex++)
            {
                offset += Vector128.Create((short)offsets[offsetIndex]) & Vector128.Equals(band, Vector128.Create((short)((offsetIndex + leftBand) & (Bands - 1))));
            }

            Vector128.Min(Vector128.Max(value + offset, Vector128<short>.Zero), maximum).CopyTo(target.Slice(index, ShortLanes));
        }
    }

    /// <summary>Tells whether a neighbouring sample may be used: it is inside the picture and, when it lies in another coding tree block, that block may be crossed.</summary>
    /// <param name="block">The block.</param>
    /// <param name="allowed">Whether each of the 3x3 coding tree blocks around the block may be used.</param>
    /// <param name="x">The neighbour's column.</param>
    /// <param name="y">The neighbour's row.</param>
    /// <returns><see langword="true"/> when the neighbour can be used.</returns>
    private static bool Neighbour(in H265SampleAdaptiveOffsetBlock block, ReadOnlySpan<bool> allowed, int x, int y)
    {
        if ((uint)x >= (uint)block.PlaneWidth || (uint)y >= (uint)block.PlaneHeight)
        {
            return false;
        }

        var area = block.Area;
        return allowed[(Side(y, area.Y, area.Height) * Around) + Side(x, area.X, area.Width)];
    }

    /// <summary>Tells on which side of a block a coordinate lies along one axis.</summary>
    /// <param name="value">The coordinate.</param>
    /// <param name="start">The first coordinate of the block.</param>
    /// <param name="size">The size of the block.</param>
    /// <returns>0 before the block, 1 inside it, 2 after it.</returns>
    private static int Side(int value, int start, int size)
    {
        if (value < start)
        {
            return 0;
        }

        return value >= start + size ? Around - 1 : 1;
    }

    /// <summary>Works out which of the coding tree blocks around a block may supply neighbours: those in the picture whose slice and tile settings allow the filter to cross into them.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="codingTreeBlock">The block.</param>
    /// <param name="allowed">Receives a flag for each of the 3x3 blocks.</param>
    private static void FillAllowed(H265SliceContext context, int codingTreeBlock, Span<bool> allowed)
    {
        var layout = context.Layout;
        var picture = context.Picture;
        var blockColumn = codingTreeBlock % layout.WidthInCodingTreeBlocks;
        var blockRow = codingTreeBlock / layout.WidthInCodingTreeBlocks;
        for (var deltaY = -1; deltaY <= 1; deltaY++)
        {
            for (var deltaX = -1; deltaX <= 1; deltaX++)
            {
                var neighbourX = blockColumn + deltaX;
                var neighbourY = blockRow + deltaY;
                var slot = ((deltaY + 1) * Around) + deltaX + 1;
                if (neighbourX < 0 || neighbourY < 0 || neighbourX >= layout.WidthInCodingTreeBlocks || neighbourY >= layout.HeightInCodingTreeBlocks)
                {
                    allowed[slot] = false;
                    continue;
                }

                var neighbour = (neighbourY * layout.WidthInCodingTreeBlocks) + neighbourX;
                allowed[slot] = neighbour == codingTreeBlock || CanCross(context, picture, codingTreeBlock, neighbour);
            }
        }
    }

    /// <summary>Tells whether the filter may use samples of another coding tree block (8.7.3.2).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="codingTreeBlock">The block being filtered.</param>
    /// <param name="neighbour">The block the neighbour lies in.</param>
    /// <returns><see langword="true"/> when the neighbour may be used.</returns>
    private static bool CanCross(H265SliceContext context, H265Picture picture, int codingTreeBlock, int neighbour)
    {
        var layout = context.Layout;
        var header = picture.HeaderOfCodingTreeBlock[codingTreeBlock];
        var other = picture.HeaderOfCodingTreeBlock[neighbour];
        return CanCrossBetween(
            header,
            other,
            picture.SliceOfCodingTreeBlock[codingTreeBlock] == picture.SliceOfCodingTreeBlock[neighbour],
            layout.RasterScanToTileScan[neighbour] < layout.RasterScanToTileScan[codingTreeBlock],
            context.PictureParameterSet.Tiles.LoopFilterAcrossTiles,
            layout.TileIdentifierByRasterScan[codingTreeBlock] == layout.TileIdentifierByRasterScan[neighbour]);
    }

    /// <summary>Tells whether a sample belongs to a coding unit that the in-loop filters leave alone.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="component">The colour component.</param>
    /// <param name="x">The column in the colour plane.</param>
    /// <param name="y">The row in the colour plane.</param>
    /// <returns><see langword="true"/> when the sample must not be changed.</returns>
    private static bool IsProtected(H265SliceContext context, int component, int x, int y)
    {
        var picture = context.Picture;
        var lumaX = component == 0 ? x : x * context.SequenceParameterSet.SubWidthChroma;
        var lumaY = component == 0 ? y : y * context.SequenceParameterSet.SubHeightChroma;
        return (picture.Flags[picture.GridIndex(lumaX, lumaY)] & H265Picture.BypassFlag) != 0;
    }
}
