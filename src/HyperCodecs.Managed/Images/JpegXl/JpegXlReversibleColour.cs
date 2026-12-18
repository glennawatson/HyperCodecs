// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Undoes the reversible colour transform defined by ISO/IEC 18181-1:2024 clause H.6.3.</summary>
internal static class JpegXlReversibleColour
{
    /// <summary>The number of prediction variants for each channel permutation.</summary>
    private const int Variants = 7;

    /// <summary>The variant for the YCoCg lifting transform.</summary>
    private const int YCoCg = 6;

    /// <summary>Reads the colour transform variant from Table H.7.</summary>
    /// <param name="bits">The Modular group reader.</param>
    /// <returns>The variant and channel permutation.</returns>
    /// <exception cref="InvalidDataException">The permutation index is outside the six permutations.</exception>
    internal static int ReadVariant(ref JpegXlBits bits)
    {
        const int MediumBase = 2;
        const int MediumBits = 4;
        const int LargeBase = 10;
        const int LargeBits = 6;
        const int MaximumVariant = 41;
        var variant = bits.Read(JpegXlBits.Selector) switch
        {
            0 => YCoCg,
            1 => (int)bits.Read(JpegXlBits.Selector),
            JpegXlBits.Selector => MediumBase + (int)bits.Read(MediumBits),
            _ => LargeBase + (int)bits.Read(LargeBits),
        };
        if (variant > MaximumVariant)
        {
            throw new InvalidDataException("Invalid JPEG XL reversible colour transform.");
        }

        return variant;
    }

    /// <summary>Applies sample lifting and restores the original channel order.</summary>
    /// <param name="transform">The transform and starting channel.</param>
    /// <param name="channels">The descriptors of the sample planes.</param>
    /// <param name="samples">The sample storage.</param>
    /// <param name="cancellationToken">Cancels colour reconstruction.</param>
    internal static void Reverse(JpegXlTransform transform, Span<JpegXlChannel> channels, Span<int> samples, CancellationToken cancellationToken)
    {
        const int Third = 2;
        var planes = channels.Slice(transform.Start, JpegXlPixels.RedGreenBlueChannels);
        var first = planes[0];
        var second = planes[1];
        var third = planes[Third];
        var kind = transform.Variant % Variants;
        Lift(
            samples.Slice(first.Offset, first.Length),
            samples.Slice(second.Offset, second.Length),
            samples.Slice(third.Offset, third.Length),
            kind,
            cancellationToken);
        var permutation = transform.Variant / Variants;
        var rotation = permutation % JpegXlPixels.RedGreenBlueChannels;
        var flipped = permutation / JpegXlPixels.RedGreenBlueChannels;
        planes[rotation] = first;
        planes[(rotation + 1 + flipped) % JpegXlPixels.RedGreenBlueChannels] = second;
        planes[(rotation + Third - flipped) % JpegXlPixels.RedGreenBlueChannels] = third;
    }

    /// <summary>Reverses the sample differences in place before permuting the channel descriptors.</summary>
    /// <param name="first">The first coded plane.</param>
    /// <param name="second">The second coded plane.</param>
    /// <param name="third">The third coded plane.</param>
    /// <param name="kind">The prediction variant without the permutation.</param>
    /// <param name="cancellationToken">Cancels colour reconstruction.</param>
    private static void Lift(Span<int> first, Span<int> second, Span<int> third, int kind, CancellationToken cancellationToken)
    {
        const int CancellationStride = 256;
        for (var index = 0; index < first.Length; index++)
        {
            if ((index & (CancellationStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (kind == YCoCg)
            {
                var luma = first[index] - (third[index] >> 1);
                var green = third[index] + luma;
                var blue = luma - (second[index] >> 1);
                first[index] = blue + second[index];
                second[index] = green;
                third[index] = blue;
                continue;
            }

            const int Average = 2;
            if ((kind & 1) != 0)
            {
                third[index] += first[index];
            }

            second[index] += (kind >> 1) switch
            {
                1 => first[index],
                Average => (first[index] + third[index]) >> 1,
                _ => 0,
            };
        }
    }
}
