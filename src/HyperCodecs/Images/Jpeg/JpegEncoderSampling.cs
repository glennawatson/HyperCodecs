// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Defines the luminance block grid of a coding unit and the components in its scan.</summary>
/// <param name="Horizontal">The number of horizontal luminance blocks.</param>
/// <param name="Vertical">The number of vertical luminance blocks.</param>
/// <param name="Components">The number of components in the frame.</param>
/// <param name="Color">The color interpretation signaled in the file.</param>
internal readonly record struct JpegEncoderSampling(int Horizontal, int Vertical, int Components, JpegColor Color)
{
    /// <summary>The sampling factor on an axis with half its original chroma resolution.</summary>
    internal const int HalfChroma = 2;

    /// <summary>The component count of a YCbCr frame.</summary>
    internal const int ColourComponents = 3;

    /// <summary>The number of packed CMYK channels.</summary>
    internal const int InkComponents = 4;

    /// <summary>The position of black in a CMYK or YCCK scan.</summary>
    internal const int BlackComponent = InkComponents - 1;

    /// <summary>The packed sampling factors for one block on each axis.</summary>
    internal const byte SingleBlock = 0x11;

    /// <summary>Gets the sampling for a single-component grayscale scan.</summary>
    internal static JpegEncoderSampling Gray => new(1, 1, 1, JpegColor.Gray);

    /// <summary>Gets the sampling for full-resolution YCbCr.</summary>
    internal static JpegEncoderSampling FullColour => new(1, 1, ColourComponents, JpegColor.LumaChroma);

    /// <summary>Gets the full-resolution sampling for standalone Adobe CMYK.</summary>
    internal static JpegEncoderSampling CyanMagentaYellowBlack => new(1, 1, InkComponents, JpegColor.AdobeCyanMagentaYellowBlack);

    /// <summary>Gets the number of distinct quantisation and Huffman table pairs.</summary>
    internal int TablePairs => Color is JpegColor.LumaChroma or JpegColor.LumaChromaBlack ? JpegEncoderTables.TablePairs : 1;

    /// <summary>Gets the packed luminance sampling factors for SOF0 (T.81 B.2.2).</summary>
    internal byte LumaCode => (byte)((Horizontal << JpegHeader.NibbleBits) | Vertical);

    /// <summary>Maps the requested chroma resolution to the corresponding luminance block grid.</summary>
    /// <param name="subsampling">The requested chroma resolution.</param>
    /// <returns>The sampling for an interleaved YCbCr scan.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The sampling mode is not defined.</exception>
    internal static JpegEncoderSampling ForColour(JpegChromaSubsampling subsampling) => subsampling switch
    {
        JpegChromaSubsampling.Yuv444 => FullColour,
        JpegChromaSubsampling.Yuv422 => new(HalfChroma, 1, ColourComponents, JpegColor.LumaChroma),
        JpegChromaSubsampling.Yuv420 => new(HalfChroma, HalfChroma, ColourComponents, JpegColor.LumaChroma),
        _ => throw new ArgumentOutOfRangeException(nameof(subsampling)),
    };

    /// <summary>Gets the quantisation and Huffman table pair for a component.</summary>
    /// <param name="component">The zero-based position in the frame.</param>
    /// <returns>Zero for full-resolution components, or one for chroma.</returns>
    internal int TablePair(int component) => TablePairs > 1 && component is > 0 and < BlackComponent ? 1 : 0;
}
