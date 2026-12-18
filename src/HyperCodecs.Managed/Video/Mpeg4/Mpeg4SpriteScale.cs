// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The constants of ISO/IEC 14496-2 section 7.8.4 that follow from the picture size and the warping accuracy.</summary>
/// <param name="Accuracy">The warping accuracy, from 0 for half sample to 3 for sixteenth sample.</param>
/// <param name="WidthLogarithm">The base 2 logarithm of the smallest power of two not below the width.</param>
/// <param name="HeightLogarithm">The base 2 logarithm of the smallest power of two not below the height.</param>
/// <param name="Width">The picture width.</param>
/// <param name="Height">The picture height.</param>
internal readonly record struct Mpeg4SpriteScale(int Accuracy, int WidthLogarithm, int HeightLogarithm, int Width, int Height)
{
    /// <summary>The warping vector steps in a sample at the lowest accuracy.</summary>
    private const int HalfSampleSteps = 2;

    /// <summary>The highest warping accuracy code.</summary>
    private const int MaximumAccuracy = 3;

    /// <summary>The number of sixteenth sample steps in a sample.</summary>
    private const int SixteenthSteps = 16;

    /// <summary>Gets twice the number of warping vector steps per sample.</summary>
    internal int TwiceStepsPerSample => HalfSampleSteps << Accuracy;

    /// <summary>Gets the extra fractional bits of the warping vectors compared with sixteenth sample steps.</summary>
    internal int ExtraFractionBits => MaximumAccuracy - Accuracy;

    /// <summary>Gets the ratio of the sixteenth sample step to the warping vector step.</summary>
    internal int SixteenthStepRatio => SixteenthSteps / TwiceStepsPerSample;

    /// <summary>Gets the smallest power of two not below the width.</summary>
    internal int PowerWidth => 1 << WidthLogarithm;

    /// <summary>Gets the smallest power of two not below the height.</summary>
    internal int PowerHeight => 1 << HeightLogarithm;

    /// <summary>Creates the constants for a picture size and accuracy.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="accuracy">The warping accuracy, from 0 to 3.</param>
    /// <returns>The constants.</returns>
    internal static Mpeg4SpriteScale Create(int width, int height, int accuracy)
    {
        var widthLogarithm = 1;
        var heightLogarithm = 0;
        while ((1 << widthLogarithm) < width)
        {
            widthLogarithm++;
        }

        while ((1 << heightLogarithm) < height)
        {
            heightLogarithm++;
        }

        return new(accuracy, widthLogarithm, heightLogarithm, width, height);
    }
}
