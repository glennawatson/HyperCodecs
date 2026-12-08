// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reconstructs and places the intra or residual transform blocks of a macroblock.</summary>
internal static class MpegVideoMacroblockBlocks
{
    /// <summary>The number of luminance blocks in a macroblock.</summary>
    private const int LumaBlocks = 4;

    /// <summary>The number of chroma components.</summary>
    private const int ChromaPlanes = 2;

    /// <summary>Reads and applies the transform blocks marked by the macroblock's coded pattern.</summary>
    /// <param name="bits">The slice reader at the transform data.</param>
    /// <param name="frame">The output plane storage.</param>
    /// <param name="plan">The geometry and picture parameters.</param>
    /// <param name="macroblock">The address, coded block mask and active quantizer.</param>
    /// <param name="weights">The current quantizer weights.</param>
    /// <param name="predictors">The current DC predictor for each of the three components.</param>
    /// <exception cref="InvalidDataException">An MPEG-1 D macroblock has no end marker.</exception>
    internal static void Read(
        scoped ref MostSignificantBitReader bits,
        VideoFrame frame,
        in MpegVideoSlicePlan plan,
        in MpegVideoMacroblockPlan macroblock,
        scoped ReadOnlySpan<byte> weights,
        scoped Span<int> predictors)
    {
        Span<int> values = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        var count = Count(plan.Sequence);
        var usesConstantCoefficientsOnly = plan.Header.Type == MpegVideoPictureType.ConstantCoefficientsOnly;
        for (var block = 0; block < count; block++)
        {
            if ((macroblock.Pattern & (1 << (count - block - 1))) == 0)
            {
                continue;
            }

            var component = block < LumaBlocks ? 0 : 1 + (block & 1);
            var blockIdentifier = component == 0 ? block : (block - LumaBlocks) >> 1;
            var matrix = MpegVideoQuantization.GetMatrix(weights, macroblock.Intra, component == 0 || plan.Sequence.Chroma == ChromaSampling.Yuv420);
            var blockPlan = new MpegVideoBlockPlan(matrix, macroblock.Scale, plan.Picture, plan.Sequence.Mpeg2, usesConstantCoefficientsOnly);
            if (macroblock.Intra)
            {
                MpegVideoCoefficients.ReadIntra(ref bits, values, ref predictors[component], component == 0, blockPlan);
            }
            else
            {
                MpegVideoCoefficients.ReadInter(ref bits, values, blockPlan);
            }

            Write(values, frame, macroblock, plan.Picture, blockIdentifier, component);
        }

        if (usesConstantCoefficientsOnly && !bits.ReadBit())
        {
            throw new InvalidDataException("Missing MPEG-1 D-picture macroblock end bit.");
        }
    }

    /// <summary>Gets the number of luma and chroma blocks in a macroblock.</summary>
    /// <param name="sequence">The active chroma layout.</param>
    /// <returns>The number of transform blocks in luma then chroma order.</returns>
    internal static int Count(MpegVideoSequence sequence) => LumaBlocks + ((LumaBlocks >> (sequence.HorizontalShift + sequence.VerticalShift)) * ChromaPlanes);

    /// <summary>Calculates the frame or field lattice for a block and writes its samples.</summary>
    /// <param name="values">The dequantized transform coefficients.</param>
    /// <param name="frame">The decoded output planes.</param>
    /// <param name="macroblock">The raster address and transform layout.</param>
    /// <param name="picture">Whether the current picture is a separate field.</param>
    /// <param name="block">The index of the block in its component.</param>
    /// <param name="component">The output component index.</param>
    private static void Write(Span<int> values, VideoFrame frame, in MpegVideoMacroblockPlan macroblock, in MpegVideoPictureCoding picture, int block, int component)
    {
        var bounds = GetBounds(frame, macroblock, picture, block, component == 0, out var rowStep);
        var destination = component switch { 0 => frame.Y, 1 => frame.U, _ => frame.V };
        if (macroblock.Intra)
        {
            MpegVideoBlockPixels.Write(values, destination, bounds, rowStep);
            return;
        }

        MpegVideoBlockPixels.Add(values, destination, bounds, rowStep);
    }

    /// <summary>Maps a transform block to its component's frame or field lattice.</summary>
    /// <param name="frame">The coded surface.</param>
    /// <param name="macroblock">The macroblock geometry and transform mode.</param>
    /// <param name="picture">The frame or independent field being decoded.</param>
    /// <param name="block">The block index within the component.</param>
    /// <param name="luma">Whether the block is in the luma plane.</param>
    /// <param name="rowStep">Receives the row spacing on the selected lattice.</param>
    /// <returns>The block position and plane width.</returns>
    private static MpegVideoBlockBounds GetBounds(VideoFrame frame, in MpegVideoMacroblockPlan macroblock, in MpegVideoPictureCoding picture, int block, bool luma, out int rowStep)
    {
        var horizontal = luma ? 0 : frame.HorizontalChromaShift;
        var vertical = luma ? 0 : frame.VerticalChromaShift;
        const int MacroblockSide = MpegVideoSequence.MacroblockSide;
        var columns = frame.Width / MacroblockSide;
        var rowShift = macroblock.FieldDiscreteCosineTransform && vertical == 0 ? 1 : 0;
        rowStep = 1 << rowShift;
        var blockRowDistance = rowShift == 0 ? JpegDiscreteCosineTransformOrder.Side : 1;
        var left = (macroblock.Address % columns) * (MacroblockSide >> horizontal);
        left += horizontal == 0 ? (block & 1) * JpegDiscreteCosineTransformOrder.Side : 0;
        var top = ((macroblock.Address / columns) * (MacroblockSide >> vertical)) + ((block >> (1 - horizontal)) * blockRowDistance);
        if (picture.IsField)
        {
            rowStep = 1 << 1;
            top = (top << 1) + picture.Parity;
        }

        return new(luma ? frame.Width : frame.ChromaWidth, left, top);
    }
}
