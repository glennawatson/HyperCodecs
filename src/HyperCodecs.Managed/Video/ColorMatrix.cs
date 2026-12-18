// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Video;

/// <summary>
/// The whole number weights that turn 8 bit Y, Cb and Cr samples into red, green and blue, with 8 fractional bits:
/// <c>R = (LumaScale * (Y - LumaOffset) + RedFromCr * (Cr - 128) + 128) &gt;&gt; 8</c>, and likewise for green and blue.
/// </summary>
/// <param name="LumaOffset">The luma value that is black: 16 for limited range video, 0 for full range.</param>
/// <param name="LumaScale">The weight of luma, 298 for limited range and 256 for full range.</param>
/// <param name="RedFromChromaRed">The weight of Cr in red.</param>
/// <param name="GreenFromChromaBlue">The weight of Cb in green, which is negative.</param>
/// <param name="GreenFromChromaRed">The weight of Cr in green, which is negative.</param>
/// <param name="BlueFromChromaBlue">The weight of Cb in blue.</param>
[DebuggerDisplay("ColorMatrix: scale {LumaScale}, offset {LumaOffset}")]
public readonly record struct ColorMatrix(int LumaOffset, int LumaScale, int RedFromChromaRed, int GreenFromChromaBlue, int GreenFromChromaRed, int BlueFromChromaBlue)
{
    /// <summary>The first picture height, in lines, that is taken to be high definition and so uses the BT.709 weights.</summary>
    private const int HighDefinitionHeight = 720;

    /// <summary>The luma value that is black in limited range video.</summary>
    private const int LimitedBlack = 16;

    /// <summary>The weight of luma in limited range video: 255 / 219 with 8 fractional bits.</summary>
    private const int LimitedScale = 298;

    /// <summary>The weight of luma in full range video.</summary>
    private const int FullScale = 256;

    /// <summary>The weight of Cr in red for BT.601 limited range.</summary>
    private const int Bt601LimitedRedFromChromaRed = 409;

    /// <summary>The weight of Cb in green for BT.601 limited range.</summary>
    private const int Bt601LimitedGreenFromChromaBlue = -100;

    /// <summary>The weight of Cr in green for BT.601 limited range.</summary>
    private const int Bt601LimitedGreenFromChromaRed = -208;

    /// <summary>The weight of Cb in blue for BT.601 limited range.</summary>
    private const int Bt601LimitedBlueFromChromaBlue = 516;

    /// <summary>The weight of Cr in red for BT.709 limited range.</summary>
    private const int Bt709LimitedRedFromChromaRed = 459;

    /// <summary>The weight of Cb in green for BT.709 limited range.</summary>
    private const int Bt709LimitedGreenFromChromaBlue = -55;

    /// <summary>The weight of Cr in green for BT.709 limited range.</summary>
    private const int Bt709LimitedGreenFromChromaRed = -136;

    /// <summary>The weight of Cb in blue for BT.709 limited range.</summary>
    private const int Bt709LimitedBlueFromChromaBlue = 541;

    /// <summary>The weight of Cr in red for BT.601 full range.</summary>
    private const int Bt601FullRedFromChromaRed = 359;

    /// <summary>The weight of Cb in green for BT.601 full range.</summary>
    private const int Bt601FullGreenFromChromaBlue = -88;

    /// <summary>The weight of Cr in green for BT.601 full range.</summary>
    private const int Bt601FullGreenFromChromaRed = -183;

    /// <summary>The weight of Cb in blue for BT.601 full range.</summary>
    private const int Bt601FullBlueFromChromaBlue = 454;

    /// <summary>The weight of Cr in red for BT.709 full range.</summary>
    private const int Bt709FullRedFromChromaRed = 403;

    /// <summary>The weight of Cb in green for BT.709 full range.</summary>
    private const int Bt709FullGreenFromChromaBlue = -48;

    /// <summary>The weight of Cr in green for BT.709 full range.</summary>
    private const int Bt709FullGreenFromChromaRed = -120;

    /// <summary>The weight of Cb in blue for BT.709 full range.</summary>
    private const int Bt709FullBlueFromChromaBlue = 475;

    /// <summary>Gets the weights of ITU-R BT.601 for limited range video, which standard definition pictures use.</summary>
    public static ColorMatrix Bt601Limited { get; } = new(
        LimitedBlack,
        LimitedScale,
        Bt601LimitedRedFromChromaRed,
        Bt601LimitedGreenFromChromaBlue,
        Bt601LimitedGreenFromChromaRed,
        Bt601LimitedBlueFromChromaBlue);

    /// <summary>Gets the weights of ITU-R BT.709 for limited range video, which high definition pictures use.</summary>
    public static ColorMatrix Bt709Limited { get; } = new(
        LimitedBlack,
        LimitedScale,
        Bt709LimitedRedFromChromaRed,
        Bt709LimitedGreenFromChromaBlue,
        Bt709LimitedGreenFromChromaRed,
        Bt709LimitedBlueFromChromaBlue);

    /// <summary>Gets the weights of ITU-R BT.601 for full range video.</summary>
    public static ColorMatrix Bt601Full { get; } = new(0, FullScale, Bt601FullRedFromChromaRed, Bt601FullGreenFromChromaBlue, Bt601FullGreenFromChromaRed, Bt601FullBlueFromChromaBlue);

    /// <summary>Gets the weights of ITU-R BT.709 for full range video.</summary>
    public static ColorMatrix Bt709Full { get; } = new(0, FullScale, Bt709FullRedFromChromaRed, Bt709FullGreenFromChromaBlue, Bt709FullGreenFromChromaRed, Bt709FullBlueFromChromaBlue);

    /// <summary>Picks the weights a picture most likely uses when the stream does not say: BT.709 from 720 lines up, BT.601 below, both limited range.</summary>
    /// <param name="height">The height of the picture in lines.</param>
    /// <returns>The weights.</returns>
    public static ColorMatrix For(int height) => height >= HighDefinitionHeight ? Bt709Limited : Bt601Limited;
}
