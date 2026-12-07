// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The coded sample grid of an MPEG video sequence.</summary>
/// <param name="Width">The luma width, before macroblock padding.</param>
/// <param name="Height">The luma height, before macroblock padding.</param>
/// <param name="Chroma">The chroma format from the sequence extension.</param>
/// <param name="Progressive">Whether the sequence uses progressive frame geometry.</param>
/// <param name="Mpeg2">Whether H.262 sequence extensions are present.</param>
/// <param name="LowDelay">Whether the sequence excludes reordered pictures.</param>
/// <param name="FrameRate">The rate at which frames are presented.</param>
internal readonly record struct MpegVideoSequence(int Width, int Height, int Chroma, bool Progressive, bool Mpeg2, bool LowDelay, MpegVideoEncodeRate FrameRate)
{
    /// <summary>The side of one luma macroblock.</summary>
    internal const int MacroblockSide = 16;

    /// <summary>Gets the exponent of the horizontal chroma subsampling.</summary>
    internal int HorizontalShift => Chroma == ChromaSampling.Yuv444 ? 0 : 1;

    /// <summary>Gets the exponent of the vertical chroma subsampling.</summary>
    internal int VerticalShift => Chroma == ChromaSampling.Yuv420 ? 1 : 0;

    /// <summary>Gets the number of complete macroblocks stored per picture row.</summary>
    internal int Columns => DivideRoundedUp(Width, MacroblockSide);

    /// <summary>Gets the number of macroblock rows in a coded frame picture (H.262 6.3.3).</summary>
    internal int Rows => Progressive ? DivideRoundedUp(Height, MacroblockSide) : DivideRoundedUp(Height, MacroblockSide + MacroblockSide) << 1;

    /// <summary>Rounds a nonnegative dimension up to a count of complete units.</summary>
    /// <param name="dimension">The uncropped extent.</param>
    /// <param name="unit">The unit size.</param>
    /// <returns>The number of units.</returns>
    private static int DivideRoundedUp(int dimension, int unit) => (dimension + unit - 1) / unit;
}
