// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes the sequential arithmetic average and detail decision models in T.81 F.2.4.</summary>
internal static class JpegArithmeticCoefficients
{
    /// <summary>The average probability bins per table, as listed in Table F.4.</summary>
    internal const int AverageBins = 49;

    /// <summary>The detail probability bins per table, as listed in Table F.5.</summary>
    internal const int DetailBins = 245;

    /// <summary>The first shared average magnitude bin (X1 in Table F.4).</summary>
    private const int AverageMagnitude = 20;

    /// <summary>The first detail magnitude bin used at or below the spectral conditioning pivot.</summary>
    private const int DetailBelowPivotMagnitude = 189;

    /// <summary>The first detail magnitude bin used above the spectral conditioning pivot.</summary>
    private const int DetailAbovePivotMagnitude = 217;

    /// <summary>The first leading magnitude bit represented by the shared detail contexts.</summary>
    private const int FirstSharedDetailLeadingBit = 2;

    /// <summary>The offset from the final magnitude category bin to its suffix bin.</summary>
    private const int SuffixOffset = 14;

    /// <summary>The number of decision bins per zigzag position.</summary>
    private const int DetailPositionBins = 3;

    /// <summary>The offset from the zero decision to the first sign-conditioned magnitude decision.</summary>
    private const int AverageSignMagnitude = 2;

    /// <summary>The offset from the end-of-block decision to the detail magnitude decision.</summary>
    private const int DetailPositionMagnitude = 2;

    /// <summary>The first nonzero average conditioning context.</summary>
    private const int SmallPositive = 4;

    /// <summary>The offset from the positive to the negative average context.</summary>
    private const int NegativeOffset = 4;

    /// <summary>The offset from the small to the large average context.</summary>
    private const int LargeOffset = 8;

    /// <summary>The first leading bit outside the signed 16-bit magnitude decision tree.</summary>
    private const int MagnitudeLimit = 0x8000;

    /// <summary>Reconstructs the next average coefficient and updates the per-component prediction context.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active average table's probability bins.</param>
    /// <param name="bounds">The active average conditioning bounds.</param>
    /// <param name="previous">The component's preceding average coefficient.</param>
    /// <param name="context">The component's preceding average difference class.</param>
    /// <returns>The current average coefficient.</returns>
    /// <exception cref="InvalidDataException">The average coefficient exceeds the supported signed range.</exception>
    internal static int ReadAverage(
        scoped ref JpegArithmeticReader reader,
        scoped Span<byte> statistics,
        JpegArithmeticCondition bounds,
        int previous,
        scoped ref int context)
    {
        var first = context;
        if (reader.Read(ref statistics[first]) == 0)
        {
            context = 0;
            return previous;
        }

        var sign = reader.Read(ref statistics[first + 1]);
        var magnitude = ReadAverageMagnitude(ref reader, statistics, first + AverageSignMagnitude + sign);
        var suffix = ReadSuffix(ref reader, statistics, magnitude);
        context = Classify(magnitude.LeadingBit, sign, bounds);
        var constantCoefficient = previous + (sign == 0 ? suffix : -suffix);
        return (uint)(constantCoefficient - short.MinValue) <= ushort.MaxValue
            ? constantCoefficient
            : throw new InvalidDataException("JPEG arithmetic DC coefficient exceeds its range.");
    }

    /// <summary>Decodes detail coefficients, scanning over runs of zeros and stopping at EOB.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active detail table's probability bins.</param>
    /// <param name="pivot">The last zigzag position that uses the low magnitude contexts.</param>
    /// <param name="coefficients">The cleared block coefficients in natural order.</param>
    internal static void ReadDetail(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, int pivot, scoped Span<int> coefficients)
    {
        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        var position = 1;
        while (position < order.Length)
        {
            if (reader.Read(ref statistics[PositionBin(position)]) != 0)
            {
                return;
            }

            position = FindNonzero(ref reader, statistics, position);
            coefficients[order[position]] = ReadDetailValue(ref reader, statistics, position, pivot);
            position++;
        }
    }

    /// <summary>Locates the next nonzero coefficient after a negative EOB decision.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active detail probability bins.</param>
    /// <param name="start">The first possible zigzag position.</param>
    /// <returns>The next nonzero position.</returns>
    /// <exception cref="InvalidDataException">The sequence runs out of coefficient positions.</exception>
    private static int FindNonzero(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, int start)
    {
        for (var index = start; index < JpegDiscreteCosineTransformOrder.Coefficients; index++)
        {
            if (reader.Read(ref statistics[PositionBin(index) + 1]) != 0)
            {
                return index;
            }
        }

        throw new InvalidDataException("JPEG arithmetic AC zero run exceeds its block.");
    }

    /// <summary>Reads the detail sign from its fixed bin and determines its magnitude.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active detail probability bins.</param>
    /// <param name="position">The current zigzag position.</param>
    /// <param name="pivot">The last position using the low detail magnitude contexts.</param>
    /// <returns>The signed nonzero detail coefficient.</returns>
    private static int ReadDetailValue(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, int position, int pivot)
    {
        var fixedContext = JpegArithmeticProbabilities.Fixed;
        var sign = reader.Read(ref fixedContext);
        var bin = PositionBin(position) + DetailPositionMagnitude;
        var magnitude = ReadDetailMagnitude(ref reader, statistics, bin, position <= pivot);
        var suffix = ReadSuffix(ref reader, statistics, magnitude);
        return sign == 0 ? suffix : -suffix;
    }

    /// <summary>Reads the sign-conditioned average prefix and the shared magnitude category.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active average probability bins.</param>
    /// <param name="bin">The first sign-conditioned decision bin.</param>
    /// <returns>The leading bit and final decision bin for the magnitude.</returns>
    private static JpegArithmeticMagnitude ReadAverageMagnitude(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, int bin) =>
        reader.Read(ref statistics[bin]) == 0 ? new(0, bin) : ReadLargeMagnitude(ref reader, statistics, AverageMagnitude, 1);

    /// <summary>Reads both position-conditioned detail magnitude decisions before using the shared bins.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active detail probability bins.</param>
    /// <param name="bin">The position-conditioned magnitude bin.</param>
    /// <param name="belowPivot">Whether to use the low detail magnitude contexts.</param>
    /// <returns>The leading bit and final decision bin for the magnitude.</returns>
    private static JpegArithmeticMagnitude ReadDetailMagnitude(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, int bin, bool belowPivot)
    {
        if (reader.Read(ref statistics[bin]) == 0)
        {
            return new(0, bin);
        }

        if (reader.Read(ref statistics[bin]) == 0)
        {
            return new(1, bin);
        }

        return ReadLargeMagnitude(ref reader, statistics, belowPivot ? DetailBelowPivotMagnitude : DetailAbovePivotMagnitude, FirstSharedDetailLeadingBit);
    }

    /// <summary>Finds the leading magnitude bit using successive powers of two.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active table's probability bins.</param>
    /// <param name="bin">The first shared magnitude bin to read.</param>
    /// <param name="bit">The initial candidate leading bit.</param>
    /// <returns>The leading bit and final decision bin for the magnitude.</returns>
    /// <exception cref="InvalidDataException">The magnitude tree exceeds 16 signed bits.</exception>
    private static JpegArithmeticMagnitude ReadLargeMagnitude(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, int bin, int bit)
    {
        while (reader.Read(ref statistics[bin]) != 0)
        {
            bit <<= 1;
            if (bit >= MagnitudeLimit)
            {
                throw new InvalidDataException("JPEG arithmetic coefficient magnitude exceeds its range.");
            }

            bin++;
        }

        return new(bit, bin);
    }

    /// <summary>Reads the magnitude suffix and restores the implicit addition of one.</summary>
    /// <param name="reader">The scan's arithmetic interval reader.</param>
    /// <param name="statistics">The active table's probability bins.</param>
    /// <param name="magnitude">The leading bit and final decision bin for the magnitude.</param>
    /// <returns>The absolute value of a nonzero coefficient or average difference.</returns>
    private static int ReadSuffix(scoped ref JpegArithmeticReader reader, scoped Span<byte> statistics, JpegArithmeticMagnitude magnitude)
    {
        var (leadingBit, bin) = magnitude;
        var value = leadingBit;
        for (var bit = leadingBit >> 1; bit != 0; bit >>= 1)
        {
            if (reader.Read(ref statistics[bin + SuffixOffset]) != 0)
            {
                value |= bit;
            }
        }

        return value + 1;
    }

    /// <summary>Returns the zero, small or large context used for the component's next average difference.</summary>
    /// <param name="leadingBit">The leading bit of the last coded magnitude.</param>
    /// <param name="sign">Zero for positive or one for negative.</param>
    /// <param name="bounds">The active average conditioning bounds.</param>
    /// <returns>The first bin of the next average context.</returns>
    private static int Classify(int leadingBit, int sign, JpegArithmeticCondition bounds)
    {
        if (leadingBit < bounds.LowerDifferenceBound)
        {
            return 0;
        }

        var context = SmallPositive + (sign * NegativeOffset);
        return leadingBit > bounds.UpperDifferenceBound ? context + LargeOffset : context;
    }

    /// <summary>Returns the first detail bin at the requested zigzag position.</summary>
    /// <param name="position">A zigzag position in the detail band.</param>
    /// <returns>The end-of-block decision bin.</returns>
    private static int PositionBin(int position) => (position - 1) * DetailPositionBins;
}
