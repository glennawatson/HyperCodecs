// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Encodes quantized residuals and maintains reconstructed reference samples in raster order.</summary>
internal static class Vp8EncoderResidual
{
    /// <summary>The number of samples per transform edge.</summary>
    private const int Edge = Vp8Coefficients.Edge;

    /// <summary>The first horizontal or vertical chroma-U context.</summary>
    private const int ChromaBlueOffset = Vp8EncoderLayout.LumaContexts;

    /// <summary>The first horizontal or vertical chroma-V context.</summary>
    private const int ChromaRedOffset = ChromaBlueOffset + Vp8EncoderLayout.ChromaContexts;

    /// <summary>Writes the coefficient partition, RFC 6386 §13, with one macroblock row of reconstruction.</summary>
    /// <param name="writer">The coefficient partition writer.</param>
    /// <param name="input">The original visible 4:2:0 samples.</param>
    /// <param name="layout">The padded reconstruction dimensions.</param>
    /// <param name="scratch">The uninitialized storage for the row and its contexts.</param>
    /// <param name="cancellationToken">Cancels before coding each macroblock row.</param>
    internal static void Write(
        scoped ref Vp8BoolWriter writer,
        scoped LumaChromaPlanes input,
        Vp8EncoderLayout layout,
        scoped Span<byte> scratch,
        CancellationToken cancellationToken)
    {
        var blueOffset = layout.LumaLength;
        var redOffset = blueOffset + layout.ChromaLength;
        var luma = new Vp8EncoderPlane(input.Y, scratch[..blueOffset], input.Width, input.Height, layout.LumaStride);
        var blue = new Vp8EncoderPlane(input.U, scratch[blueOffset..redOffset], input.ChromaWidth, input.ChromaHeight, layout.ChromaStride);
        var red = new Vp8EncoderPlane(input.V, scratch.Slice(redOffset, layout.ChromaLength), input.ChromaWidth, input.ChromaHeight, layout.ChromaStride);
        var top = scratch[(redOffset + layout.ChromaLength)..];
        top.Clear();
        for (var row = 0; row < layout.MacroblockRows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteRow(ref writer, luma, blue, red, top, row);
        }
    }

    /// <summary>Codes every macroblock in a row and keeps the bottom prediction line.</summary>
    /// <param name="writer">The coefficient partition writer.</param>
    /// <param name="luma">The original luma and its reconstruction.</param>
    /// <param name="blue">The original Cb and its reconstruction.</param>
    /// <param name="red">The original Cr and its reconstruction.</param>
    /// <param name="top">The coefficient contexts from above.</param>
    /// <param name="row">The absolute macroblock row index.</param>
    private static void WriteRow(
        scoped ref Vp8BoolWriter writer,
        scoped Vp8EncoderPlane luma,
        scoped Vp8EncoderPlane blue,
        scoped Vp8EncoderPlane red,
        scoped Span<byte> top,
        int row)
    {
        var stripY = row == 0 ? 0 : 1;
        Span<byte> left = stackalloc byte[Vp8EncoderLayout.ContextCount];
        left.Clear();
        var offset = 0;
        for (var x = 0; x < luma.Stride; x += Vp8EncoderLayout.LumaEdge)
        {
            var current = top.Slice(offset, Vp8EncoderLayout.ContextCount);
            var lumaBlock = new Vp8Block(x, stripY, Vp8EncoderLayout.LumaEdge, luma.Stride);
            var chromaBlock = new Vp8Block(x >> 1, stripY, Vp8EncoderLayout.ChromaEdge, blue.Stride);
            WriteRegion(ref writer, luma, lumaBlock, row, current[..ChromaBlueOffset], left[..ChromaBlueOffset]);
            WriteRegion(ref writer, blue, chromaBlock, row, current[ChromaBlueOffset..ChromaRedOffset], left[ChromaBlueOffset..ChromaRedOffset]);
            WriteRegion(ref writer, red, chromaBlock, row, current[ChromaRedOffset..], left[ChromaRedOffset..]);
            offset += Vp8EncoderLayout.ContextCount;
        }

        luma.KeepBottom(stripY + Vp8EncoderLayout.LumaEdge - 1);
        blue.KeepBottom(stripY + Vp8EncoderLayout.ChromaEdge - 1);
        red.KeepBottom(stripY + Vp8EncoderLayout.ChromaEdge - 1);
    }

    /// <summary>Codes one luma or chroma macroblock component's subblocks in raster order.</summary>
    /// <param name="writer">The coefficient partition writer.</param>
    /// <param name="plane">The source and reconstructed samples of the component.</param>
    /// <param name="region">The component's reconstructed location in the strip.</param>
    /// <param name="row">The absolute macroblock row.</param>
    /// <param name="top">The nonzero context from directly above each subblock column.</param>
    /// <param name="left">The nonzero context from directly left of each subblock row.</param>
    private static void WriteRegion(
        scoped ref Vp8BoolWriter writer,
        scoped Vp8EncoderPlane plane,
        Vp8Block region,
        int row,
        scoped Span<byte> top,
        scoped Span<byte> left)
    {
        var isLuma = region.Edge == Vp8EncoderLayout.LumaEdge;
        var kind = isLuma ? Vp8Coefficients.Luma : Vp8Coefficients.Chroma;
        if (!isLuma)
        {
            Vp8IntraPrediction.Predict(plane.Reconstructed, region, Vp8BlockMode.AveragePredictionMode);
        }

        Span<short> coefficients = stackalloc short[Vp8Coefficients.BlockSize];
        for (var y = 0; y < left.Length; y++)
        {
            for (var x = 0; x < top.Length; x++)
            {
                var block = new Vp8Block(region.X + (x * Edge), region.Y + (y * Edge), Edge, region.Stride);
                var source = new Vp8Block(block.X, (row * region.Edge) + (y * Edge), Edge, plane.Width);
                if (isLuma)
                {
                    Vp8SubblockPrediction.Predict(plane.Reconstructed, block, region.Y, Vp8BlockMode.AveragePredictionMode);
                }

                var end = WriteBlock(ref writer, plane, block, source, coefficients, kind, top[x] + left[y]);
                var nonzero = end == 0 ? (byte)0 : (byte)1;
                top[x] = nonzero;
                left[y] = nonzero;
            }
        }
    }

    /// <summary>Transforms the residue and reconstructs from the transmitted quantized values, RFC 6386 §14.</summary>
    /// <param name="writer">The coefficient partition writer.</param>
    /// <param name="plane">The source and reconstructed channel.</param>
    /// <param name="block">The location of the predicted 4×4 output.</param>
    /// <param name="source">The corresponding location in the original plane.</param>
    /// <param name="coefficients">The scratch coefficients used by both transforms.</param>
    /// <param name="kind">The RFC coefficient probability plane.</param>
    /// <param name="context">The combined top and left block context.</param>
    /// <returns>The last written scan position plus one.</returns>
    private static int WriteBlock(
        scoped ref Vp8BoolWriter writer,
        scoped Vp8EncoderPlane plane,
        Vp8Block block,
        Vp8Block source,
        scoped Span<short> coefficients,
        int kind,
        int context)
    {
        var predictor = plane.Reconstructed[(block.Y * block.Stride) + block.X];
        Vp8ForwardDiscreteCosineTransform.Transform(plane.Input, source, plane.Height, predictor, coefficients);
        var end = Vp8TokenWriter.Write(ref writer, coefficients, kind, context);
        if (end == 0)
        {
            return 0;
        }

        Dequantize(coefficients, end);
        Vp8Inverse.AddDiscreteCosineTransform(coefficients, end, plane.Reconstructed, block);
        return end;
    }

    /// <summary>Restores the transmitted coefficients to their scale for decoder-side reconstruction.</summary>
    /// <param name="coefficients">The sixteen signed coefficient values.</param>
    /// <param name="end">The number of scan positions until end-of-block.</param>
    private static void Dequantize(Span<short> coefficients, int end)
    {
        if (end == 1)
        {
            coefficients[0] *= Vp8ForwardDiscreteCosineTransform.Quantizer;
            return;
        }

        var factor = Vector128.Create((short)Vp8ForwardDiscreteCosineTransform.Quantizer);
        var low = Vector128.Create(coefficients);
        var highSpan = coefficients[Vector128<short>.Count..];
        var high = Vector128.Create(highSpan);
        (low * factor).CopyTo(coefficients);
        (high * factor).CopyTo(highSpan);
    }
}
