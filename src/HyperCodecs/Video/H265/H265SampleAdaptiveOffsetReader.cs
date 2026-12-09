// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H265;

/// <summary>Reads the sample adaptive offset parameters of a coding tree block (7.3.8.3).</summary>
internal static class H265SampleAdaptiveOffsetReader
{
    /// <summary>The largest bit depth the offset range follows.</summary>
    private const int MaximumOffsetBits = 10;

    /// <summary>The shift that finds the largest offset from the bit depth.</summary>
    private const int OffsetShift = 5;

    /// <summary>The bits of the band position.</summary>
    private const int BandPositionBits = 5;

    /// <summary>The bits of the edge class.</summary>
    private const int EdgeClassBits = 2;

    /// <summary>Reads the parameters for a coding tree block and stores them in the picture.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="rasterBlockAddress">The raster scan address of the coding tree block.</param>
    internal static void Read(ref CabacEngine engine, H265SliceContext context, int rasterBlockAddress)
    {
        var layout = context.Layout;
        var blockColumn = rasterBlockAddress % layout.WidthInCodingTreeBlocks;
        var blockRow = rasterBlockAddress / layout.WidthInCodingTreeBlocks;
        var sampleAdaptiveOffsets = context.Picture.SampleAdaptiveOffset;
        var target = rasterBlockAddress * H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock;
        if (blockColumn > 0 && CanMerge(context, rasterBlockAddress, rasterBlockAddress - 1) && engine.DecodeDecision(H265CabacContexts.SampleAdaptiveOffsetMerge) == 1)
        {
            var left = sampleAdaptiveOffsets.AsSpan((rasterBlockAddress - 1) * H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock, H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock);
            left.CopyTo(sampleAdaptiveOffsets.AsSpan(target, H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock));
            return;
        }

        if (blockRow > 0 && CanMerge(context, rasterBlockAddress, rasterBlockAddress - layout.WidthInCodingTreeBlocks) && engine.DecodeDecision(H265CabacContexts.SampleAdaptiveOffsetMerge) == 1)
        {
            var aboveStart = (rasterBlockAddress - layout.WidthInCodingTreeBlocks) * H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock;
            var above = sampleAdaptiveOffsets.AsSpan(aboveStart, H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock);
            above.CopyTo(sampleAdaptiveOffsets.AsSpan(target, H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock));
            return;
        }

        ReadComponents(ref engine, context, sampleAdaptiveOffsets.AsSpan(target, H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock));
    }

    /// <summary>Clears the parameters of a coding tree block, for a slice that has no sample adaptive offset.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="rasterBlockAddress">The raster scan address of the coding tree block.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Clear(H265SliceContext context, int rasterBlockAddress) =>
        context.Picture.SampleAdaptiveOffset.AsSpan(rasterBlockAddress * H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock, H265SampleAdaptiveOffsetParameters.IntsPerCodingTreeBlock).Clear();

    /// <summary>Tells whether a neighbouring coding tree block is in the same slice and tile, so that the parameters may be copied from it.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="rasterBlockAddress">The current coding tree block.</param>
    /// <param name="neighbour">The neighbouring coding tree block.</param>
    /// <returns><see langword="true"/> when merging is allowed.</returns>
    private static bool CanMerge(H265SliceContext context, int rasterBlockAddress, int neighbour) =>
        context.Picture.SliceOfCodingTreeBlock[neighbour] == context.SliceAddressRasterScan
            && context.Layout.TileIdentifierByRasterScan[neighbour] == context.Layout.TileIdentifierByRasterScan[rasterBlockAddress];

    /// <summary>Reads the type, offsets and class of each colour component.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="target">Receives the parameters.</param>
    private static void ReadComponents(ref CabacEngine engine, H265SliceContext context, Span<int> target)
    {
        target.Clear();
        var components = context.HasChroma ? H265SampleAdaptiveOffsetParameters.Components : 1;
        for (var component = 0; component < components; component++)
        {
            if (component == 0 ? context.Header.SampleAdaptiveOffsetLuma : context.Header.SampleAdaptiveOffsetChroma)
            {
                ReadComponent(ref engine, context, component, target);
            }
        }
    }

    /// <summary>Reads the type, offsets and class of one colour component.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="component">The colour component.</param>
    /// <param name="target">The parameters of all components.</param>
    private static void ReadComponent(ref CabacEngine engine, H265SliceContext context, int component, Span<int> target)
    {
        var part = target.Slice(component * H265SampleAdaptiveOffsetParameters.IntsPerComponent, H265SampleAdaptiveOffsetParameters.IntsPerComponent);
        var shared = target.Slice(H265SampleAdaptiveOffsetParameters.IntsPerComponent, H265SampleAdaptiveOffsetParameters.IntsPerComponent);
        var sharesChroma = component == H265Component.ChromaRed;
        part[0] = sharesChroma ? shared[0] : ReadType(ref engine);
        if (part[0] == H265SampleAdaptiveOffsetParameters.None)
        {
            return;
        }

        ReadOffsets(ref engine, context, component, part);
        if (part[0] == H265SampleAdaptiveOffsetParameters.Edge)
        {
            part[H265SampleAdaptiveOffsetParameters.ClassOffset] = sharesChroma ? shared[H265SampleAdaptiveOffsetParameters.ClassOffset] : H265Bins.ReadBypass(ref engine, EdgeClassBits);
        }
    }

    /// <summary>Reads sao_type_idx: a context coded bin and, when it is set, one bypass bin that picks band or edge.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <returns>0 for none, 1 for band offset, 2 for edge offset.</returns>
    private static int ReadType(ref CabacEngine engine)
    {
        if (engine.DecodeDecision(H265CabacContexts.SampleAdaptiveOffsetType) == 0)
        {
            return H265SampleAdaptiveOffsetParameters.None;
        }

        return engine.DecodeBypass() == 0 ? H265SampleAdaptiveOffsetParameters.Band : H265SampleAdaptiveOffsetParameters.Edge;
    }

    /// <summary>Reads the four offsets of a component and, for band offset, their signs and the band position.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="component">The colour component.</param>
    /// <param name="part">The component's values; the type is already set.</param>
    private static void ReadOffsets(ref CabacEngine engine, H265SliceContext context, int component, Span<int> part)
    {
        var bitDepth = component == 0 ? context.SequenceParameterSet.BitDepthLuma : context.SequenceParameterSet.BitDepthChroma;
        var maximum = (1 << (Math.Min(bitDepth, MaximumOffsetBits) - OffsetShift)) - 1;
        var scale = component == 0 ? context.PictureParameterSet.Range.Log2SampleAdaptiveOffsetOffsetScaleLuma : context.PictureParameterSet.Range.Log2SampleAdaptiveOffsetOffsetScaleChroma;
        var offsets = part.Slice(H265SampleAdaptiveOffsetParameters.OffsetsOffset, H265SampleAdaptiveOffsetParameters.OffsetCount);
        for (var index = 0; index < H265SampleAdaptiveOffsetParameters.OffsetCount; index++)
        {
            offsets[index] = H265Bins.ReadTruncatedUnaryBypass(ref engine, maximum);
        }

        if (part[0] == H265SampleAdaptiveOffsetParameters.Band)
        {
            for (var outerIndex = 0; outerIndex < H265SampleAdaptiveOffsetParameters.OffsetCount; outerIndex++)
            {
                if (offsets[outerIndex] != 0 && engine.DecodeBypass() == 1)
                {
                    offsets[outerIndex] = -offsets[outerIndex];
                }
            }

            part[H265SampleAdaptiveOffsetParameters.ClassOffset] = H265Bins.ReadBypass(ref engine, BandPositionBits);
        }
        else
        {
            // Edge offsets are positive for the first two categories and negative for the last two.
            for (var loopIndex = H265SampleAdaptiveOffsetParameters.FirstNegativeEdgeOffset; loopIndex < H265SampleAdaptiveOffsetParameters.OffsetCount; loopIndex++)
            {
                offsets[loopIndex] = -offsets[loopIndex];
            }
        }

        for (var firstIndex = 0; firstIndex < H265SampleAdaptiveOffsetParameters.OffsetCount; firstIndex++)
        {
            offsets[firstIndex] <<= scale;
        }
    }
}
