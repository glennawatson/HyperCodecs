// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Loads edge-padded samples for an MPEG transform and builds the quantization factors.</summary>
internal static class MpegVideoIntraEncodeBlock
{
    /// <summary>The number of luminance transform blocks in a macroblock.</summary>
    internal const int LuminanceBlocks = 4;

    /// <summary>Builds the transform's reciprocal quantization steps.</summary>
    /// <param name="factors">The factor for each coefficient in transform order.</param>
    /// <param name="quantizer">The active slice quantizer code.</param>
    internal static void SetFactors(Span<float> factors, int quantizer)
    {
        const float Scale = JpegDiscreteCosineTransformOrder.Side;
        var weights = MpegVideoQuantization.DefaultMatrix;
        factors[0] = 1F / Scale;
        for (var coefficient = 1; coefficient < JpegDiscreteCosineTransformOrder.Coefficients; coefficient++)
        {
            factors[coefficient] = Scale / (quantizer * weights[coefficient]);
        }
    }

    /// <summary>Loads one block in macroblock order and transforms it to quantized coefficients.</summary>
    /// <param name="frame">The packed native sample planes.</param>
    /// <param name="macroblockColumn">The coded macroblock column.</param>
    /// <param name="macroblockRow">The coded macroblock row.</param>
    /// <param name="index">The transform block index within the macroblock.</param>
    /// <param name="factors">The reciprocal quantization steps.</param>
    /// <param name="values">Receives the quantized transform coefficients.</param>
    /// <returns>The index of the source component.</returns>
    internal static int Transform(VideoFrame frame, int macroblockColumn, int macroblockRow, int index, ReadOnlySpan<float> factors, Span<int> values)
    {
        const int MacroblockSide = MpegVideoSequence.MacroblockSide;
        const int BlockSide = JpegDiscreteCosineTransformOrder.Side;
        var component = index < LuminanceBlocks ? 0 : 1 + (index & 1);
        var luminance = component == 0;
        var horizontalShift = luminance ? 0 : frame.HorizontalChromaShift;
        var verticalShift = luminance ? 0 : frame.VerticalChromaShift;
        var block = luminance ? index : (index - LuminanceBlocks) >> 1;
        var left = (macroblockColumn * (MacroblockSide >> horizontalShift)) + (luminance ? (block & 1) * BlockSide : 0);
        var top = (macroblockRow * (MacroblockSide >> verticalShift)) + ((block >> (1 - horizontalShift)) * BlockSide);
        var width = luminance ? frame.Width : frame.ChromaWidth;
        var height = luminance ? frame.Height : frame.ChromaHeight;
        var plane = component switch { 0 => frame.Y, 1 => frame.U, _ => frame.V };
        Span<float> samples = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        LoadSamples(plane, width, height, left, top, samples);
        JpegForwardDiscreteCosineTransform.Transform(samples, factors, values);
        return component;
    }

    /// <summary>Loads centered samples, repeating the last row and column at the picture's edges.</summary>
    /// <param name="plane">The packed source samples.</param>
    /// <param name="width">The visible plane width.</param>
    /// <param name="height">The visible plane height.</param>
    /// <param name="left">The first coded column.</param>
    /// <param name="top">The first coded row.</param>
    /// <param name="samples">Receives a complete eight-by-eight block.</param>
    private static void LoadSamples(ReadOnlySpan<byte> plane, int width, int height, int left, int top, Span<float> samples)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        for (var row = 0; row < Side; row++)
        {
            var line = plane.Slice(Math.Min(top + row, height - 1) * width, width);
            var target = samples.Slice(row * Side, Side);
            for (var column = 0; column < Side; column++)
            {
                target[column] = line[Math.Min(left + column, width - 1)] - MpegVideoIntraCoefficients.Center;
            }
        }
    }
}
