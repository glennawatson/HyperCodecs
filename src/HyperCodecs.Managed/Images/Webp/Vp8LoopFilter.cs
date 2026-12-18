// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Webp;

/// <summary>Applies RFC 6386 §15.1 filtering in macroblock raster order after reconstruction.</summary>
internal static class Vp8LoopFilter
{
    /// <summary>Filters the reconstructed keyframe without feeding filtered samples back into prediction.</summary>
    /// <param name="planes">The padded reconstructed planes.</param>
    /// <param name="blocks">The mode and coefficient state for each macroblock.</param>
    /// <param name="settings">The keyframe's loop filter settings.</param>
    /// <param name="cancellationToken">Cancels the filtering pass.</param>
    internal static void Apply(
        scoped Vp8Planes planes,
        ReadOnlySpan<Vp8LoopFilterBlock> blocks,
        Vp8LoopFilterSettings settings,
        CancellationToken cancellationToken)
    {
        var macroblockLimits = Vp8LoopFilterLimits.Create(settings, subblockMode: false);
        var subblockLimits = Vp8LoopFilterLimits.Create(settings, subblockMode: true);
        var position = 0;
        for (var y = 0; y < planes.LumaRows; y += Vp8Decode.MacroblockEdge)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < planes.LumaStride; x += Vp8Decode.MacroblockEdge)
            {
                var block = blocks[position];
                position++;
                var limits = block.SubblockMode ? subblockLimits : macroblockLimits;
                if (limits.MacroEdge == 0)
                {
                    continue;
                }

                ApplyMacroblock(planes, x, y, limits, settings.Simple, block.FilterInner);
            }
        }
    }

    /// <summary>Filters luma and, for the normal filter, both chroma blocks.</summary>
    /// <param name="planes">The reconstructed planes.</param>
    /// <param name="x">The luma column of the macroblock.</param>
    /// <param name="y">The luma row of the macroblock.</param>
    /// <param name="limits">The chosen mode's thresholds.</param>
    /// <param name="simple">Whether to filter only luma.</param>
    /// <param name="inside">Whether to filter edges within the macroblock.</param>
    internal static void ApplyMacroblock(scoped Vp8Planes planes, int x, int y, Vp8LoopFilterLimits limits, bool simple, bool inside)
    {
        var luma = new Vp8Block(x, y, Vp8Decode.MacroblockEdge, planes.LumaStride);
        ApplyPlane(planes.Luma, luma, limits, simple, inside);
        if (simple)
        {
            return;
        }

        var chroma = new Vp8Block(x >> 1, y >> 1, Vp8Decode.MacroblockEdge >> 1, planes.ChromaStride);
        ApplyPlane(planes.ChromaBlue, chroma, limits, simple: false, inside);
        ApplyPlane(planes.ChromaRed, chroma, limits, simple: false, inside);
    }

    /// <summary>Filters the left and internal vertical edges before the top and internal horizontal edges.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="block">The macroblock component's coordinates and padded stride.</param>
    /// <param name="limits">The chosen mode's thresholds.</param>
    /// <param name="simple">Whether to use the simple filter.</param>
    /// <param name="inside">Whether to filter edges within the macroblock.</param>
    private static void ApplyPlane(Span<byte> pixels, Vp8Block block, Vp8LoopFilterLimits limits, bool simple, bool inside)
    {
        var start = (block.Y * block.Stride) + block.X;
        var vertical = new Vp8FilterEdge(start, block.Edge, block.Stride, 1);
        ApplyDirection(pixels, vertical, limits, simple, inside, block.X != 0);

        var horizontal = new Vp8FilterEdge(start, block.Edge, 1, block.Stride);
        ApplyDirection(pixels, horizontal, limits, simple, inside, block.Y != 0);
    }

    /// <summary>Filters the outer edge in one direction, followed by any subblock edges in that direction.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edge">The outer edge geometry, also used to locate interior edges.</param>
    /// <param name="limits">The selected filter thresholds.</param>
    /// <param name="simple">Whether to use the simple filter.</param>
    /// <param name="inside">Whether to filter the internal edges.</param>
    /// <param name="outer">Whether there is a neighboring macroblock in this direction.</param>
    private static void ApplyDirection(Span<byte> pixels, Vp8FilterEdge edge, Vp8LoopFilterLimits limits, bool simple, bool inside, bool outer)
    {
        if (outer)
        {
            ApplyEdge(pixels, edge, limits, simple, macroblock: true);
        }

        if (!inside)
        {
            return;
        }

        for (var offset = Vp8Coefficients.Edge; offset < edge.Length; offset += Vp8Coefficients.Edge)
        {
            ApplyEdge(pixels, edge with { Start = edge.Start + (offset * edge.Across) }, limits, simple, macroblock: false);
        }
    }

    /// <summary>Dispatches an edge to the simple SIMD or scalar kernel, or to the scalar normal kernel.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edge">The edge geometry.</param>
    /// <param name="limits">The selected filter thresholds.</param>
    /// <param name="simple">Whether to use the simple filter.</param>
    /// <param name="macroblock">Whether the edge lies between macroblocks.</param>
    private static void ApplyEdge(Span<byte> pixels, Vp8FilterEdge edge, Vp8LoopFilterLimits limits, bool simple, bool macroblock)
    {
        if (!simple)
        {
            Vp8LoopFilterKernel.Normal(pixels, edge, limits, macroblock);
            return;
        }

        var limit = macroblock ? limits.MacroEdge : limits.SubblockEdge;
        if (edge.Along == 1 && edge.Length == Vector128<byte>.Count && Vector128.IsHardwareAccelerated)
        {
            Vp8SimpleFilterVector.Apply(pixels, edge, limit);
            return;
        }

        Vp8LoopFilterKernel.Simple(pixels, edge, limit);
    }
}
