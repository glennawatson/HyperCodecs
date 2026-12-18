// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The exact frame duration ratio and the matching header code.</summary>
/// <param name="Code">The frame rate syntax value (H.262 Table 6-4).</param>
/// <param name="Numerator">The frame rate numerator in frames per second.</param>
/// <param name="Denominator">The frame rate denominator.</param>
internal readonly record struct MpegVideoEncodeRate(MpegVideoFrameRate Code, int Numerator, int Denominator)
{
    /// <summary>Converts a published frame rate code to its exact ratio.</summary>
    /// <param name="code">The user-selected MPEG frame rate.</param>
    /// <returns>The code and its exact frame rate.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The code is not assigned a frame rate.</exception>
    internal static MpegVideoEncodeRate FromCode(MpegVideoFrameRate code) =>
        TryFromCode(code, out var rate) ? rate : throw new ArgumentOutOfRangeException(nameof(code));

    /// <summary>Gets the exact rate of an assigned sequence code.</summary>
    /// <param name="code">The rate code in the sequence header.</param>
    /// <param name="rate">Receives the rate when the code is not reserved.</param>
    /// <returns>Whether the rate was assigned by the standard.</returns>
    internal static bool TryFromCode(MpegVideoFrameRate code, out MpegVideoEncodeRate rate)
    {
        const int Cinema = 24;
        const int Pal = 25;
        const int Ntsc = 30;
        const int Double = 2;
        const int FractionalRateScale = 1000;
        const int FractionalRateDenominator = 1001;
        rate = code switch
        {
            MpegVideoFrameRate.FramesPerSecond24000Over1001 => new(code, Cinema * FractionalRateScale, FractionalRateDenominator),
            MpegVideoFrameRate.FramesPerSecond24 => new(code, Cinema, 1),
            MpegVideoFrameRate.FramesPerSecond25 => new(code, Pal, 1),
            MpegVideoFrameRate.FramesPerSecond30000Over1001 => new(code, Ntsc * FractionalRateScale, FractionalRateDenominator),
            MpegVideoFrameRate.FramesPerSecond30 => new(code, Ntsc, 1),
            MpegVideoFrameRate.FramesPerSecond50 => new(code, Pal * Double, 1),
            MpegVideoFrameRate.FramesPerSecond60000Over1001 => new(code, Ntsc * Double * FractionalRateScale, FractionalRateDenominator),
            MpegVideoFrameRate.FramesPerSecond60 => new(code, Ntsc * Double, 1),
            _ => default,
        };
        return rate.Numerator != 0;
    }
}
