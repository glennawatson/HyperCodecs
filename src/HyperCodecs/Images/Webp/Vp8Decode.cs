// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using HyperCodecs.Video;

namespace HyperCodecs.Images.Webp;

/// <summary>Decodes an unsegmented VP8 still keyframe with one coefficient partition.</summary>
internal static class Vp8Decode
{
    /// <summary>The luma macroblock edge length.</summary>
    internal const int MacroblockEdge = Vp8Modes.BlocksPerEdge * Vp8Coefficients.Edge;

    /// <summary>The bytes in the mode state needed for the top of one macroblock.</summary>
    private const int TopModeBytes = Vp8Modes.BlocksPerEdge * sizeof(int);

    /// <summary>The aligned bytes in the complete state for the top of one macroblock.</summary>
    private const int TopBytes = ((TopModeBytes + Vp8Macroblock.CoefficientContextCount + sizeof(int) - 1) / sizeof(int)) * sizeof(int);

    /// <summary>Decodes the standalone frame into packed straight-alpha RGBA pixels.</summary>
    /// <param name="payload">The compressed VP8 keyframe.</param>
    /// <param name="size">The validated visible frame dimensions.</param>
    /// <param name="output">The caller's output pixels.</param>
    /// <param name="cancellationToken">Cancels decoding and conversion.</param>
    internal static void Decode(ReadOnlySpan<byte> payload, ImageSize size, Span<byte> output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var partitionLength = Vp8KeyHeader.PartitionLength(payload);
        var control = new Vp8Boolean(payload.Slice(Vp8KeyHeader.PrefixBytes, partitionLength));
        Span<byte> probabilities = stackalloc byte[Vp8KeyHeader.CoefficientProbabilities];
        var header = Vp8KeyHeader.Read(ref control, probabilities);
        var residual = new Vp8Boolean(payload[(Vp8KeyHeader.PrefixBytes + partitionLength)..]);
        var width = Pad(size.Width);
        var height = Pad(size.Height);
        var lumaSamples = width * height;
        var storage = ArrayPool<byte>.Shared.Rent(lumaSamples + (lumaSamples >> 1));
        try
        {
            var planes = new Vp8Planes(storage, width, height);
            Reconstruct(ref control, ref residual, planes, in header, probabilities, cancellationToken);
            Convert(planes, size, output, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(storage);
        }
    }

    /// <summary>Reconstructs the frame before filtering any edges used by intra prediction.</summary>
    /// <param name="control">The control partition decoder.</param>
    /// <param name="residual">The coefficient partition decoder.</param>
    /// <param name="planes">The reconstructed planes.</param>
    /// <param name="header">The keyframe settings.</param>
    /// <param name="probabilities">The coefficient probabilities.</param>
    /// <param name="cancellationToken">Cancels reconstruction and filtering.</param>
    private static void Reconstruct(
        scoped ref Vp8Boolean control,
        scoped ref Vp8Boolean residual,
        scoped Vp8Planes planes,
        in Vp8KeyHeader header,
        scoped ReadOnlySpan<byte> probabilities,
        CancellationToken cancellationToken)
    {
        var count = (planes.LumaStride / MacroblockEdge) * (planes.LumaRows / MacroblockEdge);
        var storage = header.LoopFilter.Level == 0 ? null : ArrayPool<Vp8LoopFilterBlock>.Shared.Rent(count);
        try
        {
            var filterBlocks = storage is null ? Span<Vp8LoopFilterBlock>.Empty : storage.AsSpan(0, count);
            DecodeRows(ref control, ref residual, planes, filterBlocks, in header, probabilities, cancellationToken);
            if (!filterBlocks.IsEmpty)
            {
                Vp8LoopFilter.Apply(planes, filterBlocks, header.LoopFilter, cancellationToken);
            }
        }
        finally
        {
            if (storage is not null)
            {
                ArrayPool<Vp8LoopFilterBlock>.Shared.Return(storage);
            }
        }
    }

    /// <summary>Reconstructs the padded planes in macroblock scan order.</summary>
    /// <param name="control">The control partition decoder.</param>
    /// <param name="residual">The coefficient partition decoder.</param>
    /// <param name="planes">The reconstructed planes.</param>
    /// <param name="filterBlocks">The filter metadata for the frame, empty when filtering is disabled.</param>
    /// <param name="header">The keyframe settings.</param>
    /// <param name="probabilities">The coefficient probabilities.</param>
    /// <param name="cancellationToken">Cancels macroblock decoding.</param>
    private static void DecodeRows(
        scoped ref Vp8Boolean control,
        scoped ref Vp8Boolean residual,
        scoped Vp8Planes planes,
        scoped Span<Vp8LoopFilterBlock> filterBlocks,
        in Vp8KeyHeader header,
        scoped ReadOnlySpan<byte> probabilities,
        CancellationToken cancellationToken)
    {
        var columns = planes.LumaStride / MacroblockEdge;
        var topLength = columns * TopBytes;
        var rented = ArrayPool<byte>.Shared.Rent(topLength);
        var top = rented.AsSpan(0, topLength);
        top.Clear();
        try
        {
            for (var y = 0; y < planes.LumaRows; y += MacroblockEdge)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var blocks = filterBlocks.IsEmpty ? Span<Vp8LoopFilterBlock>.Empty : filterBlocks.Slice((y / MacroblockEdge) * columns, columns);
                var row = new Vp8MacroblockRow(top, blocks, y);
                DecodeRow(ref control, ref residual, planes, in header, probabilities, row);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Reconstructs one row of macroblocks.</summary>
    /// <param name="control">The control partition decoder.</param>
    /// <param name="residual">The residual partition decoder.</param>
    /// <param name="planes">The reconstructed planes.</param>
    /// <param name="header">The keyframe settings.</param>
    /// <param name="probabilities">The coefficient probabilities.</param>
    /// <param name="row">The top predictors and filter outputs for the current macroblock row.</param>
    private static void DecodeRow(
        scoped ref Vp8Boolean control,
        scoped ref Vp8Boolean residual,
        scoped Vp8Planes planes,
        in Vp8KeyHeader header,
        scoped ReadOnlySpan<byte> probabilities,
        scoped Vp8MacroblockRow row)
    {
        Span<Vp8BlockMode> leftModes = stackalloc Vp8BlockMode[Vp8Modes.BlocksPerEdge];
        leftModes.Clear();
        Span<byte> leftCoefficients = stackalloc byte[Vp8Macroblock.CoefficientContextCount];
        leftCoefficients.Clear();
        Span<Vp8BlockMode> subblocks = stackalloc Vp8BlockMode[Vp8Coefficients.BlockSize];
        var offset = 0;
        for (var x = 0; x < planes.LumaStride; x += MacroblockEdge)
        {
            var context = row.Top.Slice(offset, TopBytes);
            var modes = MemoryMarshal.Cast<byte, Vp8BlockMode>(context[..TopModeBytes]);
            var neighbors = new Vp8NeighborState(modes, leftModes, context.Slice(TopModeBytes, Vp8Macroblock.CoefficientContextCount), leftCoefficients, subblocks);
            var luma = new Vp8Block(x, row.Y, MacroblockEdge, planes.LumaStride);
            var filterBlock = Vp8Macroblock.Decode(ref control, ref residual, in header, probabilities, planes, neighbors, luma);
            if (!row.FilterBlocks.IsEmpty)
            {
                row.FilterBlocks[x / MacroblockEdge] = filterBlock;
            }

            offset += TopBytes;
        }
    }

    /// <summary>Converts the cropped visible rectangle with the shared BT.601 YUV kernel.</summary>
    /// <param name="planes">The reconstructed padded frame.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="output">The packed RGBA output.</param>
    /// <param name="cancellationToken">Cancels color conversion.</param>
    private static void Convert(Vp8Planes planes, ImageSize size, Span<byte> output, CancellationToken cancellationToken)
    {
        var chromaWidth = (size.Width + 1) >> 1;
        var pixels = MemoryMarshal.Cast<byte, int>(output);
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lumaStart = y * planes.LumaStride;
            var chromaStart = (y >> 1) * planes.ChromaStride;
            var row = pixels.Slice(y * size.Width, size.Width);
            LumaChromaConverter.ConvertRow(
                planes.Luma.Slice(lumaStart, size.Width),
                planes.ChromaBlue.Slice(chromaStart, chromaWidth),
                planes.ChromaRed.Slice(chromaStart, chromaWidth),
                ColorMatrix.Bt601Limited,
                row);
            WebpAlphaRedGreenBlue.ToRedGreenBlueAlpha(MemoryMarshal.Cast<int, uint>(row));
        }
    }

    /// <summary>Rounds a dimension up to the macroblock boundary.</summary>
    /// <param name="length">The visible dimension.</param>
    /// <returns>The reconstruction dimension.</returns>
    private static int Pad(int length) => ((length + MacroblockEdge - 1) / MacroblockEdge) * MacroblockEdge;
}
