// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>Turns the indices of a SILK frame into the gains, filters and pitch lags that the synthesis uses (RFC 6716 sections 4.2.7.4 to 4.2.7.6).</summary>
internal static class SilkParameters
{
    /// <summary>The gain scale offset, in Q7: the lowest gain in decibels plus 16 steps.</summary>
    private const int GainOffset = 2090;

    /// <summary>The step of the gain scale, in Q16.</summary>
    private const int GainStep = 1_907_825;

    /// <summary>The most a gain index may fall from the one before when it is coded without reference to it.</summary>
    private const int MaximumGainDrop = 16;

    /// <summary>The bits the filter coefficients of the long-term prediction codebook are shifted up by.</summary>
    private const int LongTermPredictionShift = 7;

    /// <summary>The shortest pitch lag in milliseconds.</summary>
    private const int MinimumLagMilliseconds = 2;

    /// <summary>The longest pitch lag in milliseconds.</summary>
    private const int MaximumLagMilliseconds = 18;

    /// <summary>The offsets a pitch contour has for a 20 ms frame at 8 kHz.</summary>
    private const int ContoursNarrow = 11;

    /// <summary>The offsets a pitch contour has for a 10 ms frame at 8 kHz.</summary>
    private const int ContoursNarrow10Milliseconds = 3;

    /// <summary>The offsets a pitch contour has for a 20 ms frame at 12 or 16 kHz.</summary>
    private const int ContoursWide = 34;

    /// <summary>The offsets a pitch contour has for a 10 ms frame at 12 or 16 kHz.</summary>
    private const int Contours10Milliseconds = 12;

    /// <summary>The quarters of interpolation at which the first half of the frame uses the filter of the frame before.</summary>
    private const int InterpolationQuarters = 2;

    /// <summary>Works out the parameters of a frame from its indices.</summary>
    /// <param name="channel">The channel, whose parameters are filled in.</param>
    /// <param name="codingMode">How the frame is coded.</param>
    internal static void Decode(SilkChannel channel, int codingMode)
    {
        var indices = channel.Indices;
        var parameters = channel.Parameters;
        DequantizeGains(channel, codingMode == SilkConstants.CodeConditionally);
        DecodeFilters(channel);
        if (indices.SignalType == SilkConstants.TypeVoiced)
        {
            DecodePitch(channel);
            DecodeLongTermPrediction(channel);
        }
        else
        {
            Array.Clear(parameters.PitchLags);
            Array.Clear(parameters.LongTermPredictionCoefficients);
            indices.PeriodicityIndex = 0;
            parameters.LongTermPredictionScaleFixedPoint14 = 0;
        }
    }

    /// <summary>Turns the gain indices into gains on a linear scale, each as a change from the one before.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="conditional">Whether the first index is a change from the frame before.</param>
    private static void DequantizeGains(SilkChannel channel, bool conditional)
    {
        var indices = channel.Indices;
        var gains = channel.Parameters.Gains;
        var previous = channel.LastGainIndex;
        for (var subframeIndex = 0; subframeIndex < channel.SubframeCount; subframeIndex++)
        {
            if (subframeIndex == 0 && !conditional)
            {
                previous = Math.Max(indices.Gains[subframeIndex], previous - MaximumGainDrop);
            }
            else
            {
                var change = indices.Gains[subframeIndex] + SilkConstants.MinimumDeltaGain;
                var threshold = (SilkConstants.Pair * SilkConstants.MaximumDeltaGain) - SilkConstants.GainLevels + previous;
                previous += change > threshold ? (change << 1) - threshold : change;
            }

            previous = Math.Clamp(previous, 0, SilkConstants.GainLevels - 1);
            gains[subframeIndex] = SilkMath.PowerOfTwoFixedPoint7(SilkMath.LimitGainLogarithm(SilkMath.MultiplyWordBottom(GainStep, previous) + GainOffset));
        }

        channel.LastGainIndex = previous;
    }

    /// <summary>Decodes the short-term prediction filters: one for the second half of the frame, and one for the first, interpolated from the frame before.</summary>
    /// <param name="channel">The channel.</param>
    private static void DecodeFilters(SilkChannel channel)
    {
        var indices = channel.Indices;
        var order = channel.LinearPredictionOrder;
        var predictors = channel.Parameters.Predictors;
        Span<short> frequencies = stackalloc short[SilkConstants.MaximumLinearPredictionOrder];
        SilkNormalisedLineSpectralFrequency.Decode(indices.NormalisedLineSpectralFrequency, channel.Codebook, frequencies);
        SilkNormalisedLineSpectralFrequency.ToFilter(predictors.AsSpan(SilkConstants.MaximumLinearPredictionOrder), frequencies, order);
        if (channel.FirstFrameAfterReset)
        {
            indices.NormalisedLineSpectralFrequencyInterpolation = SilkConstants.NoInterpolation;
        }

        if (indices.NormalisedLineSpectralFrequencyInterpolation < SilkConstants.NoInterpolation)
        {
            Span<short> interpolated = stackalloc short[SilkConstants.MaximumLinearPredictionOrder];
            for (var orderIndex = 0; orderIndex < order; orderIndex++)
            {
                var previous = channel.PreviousNormalisedLineSpectralFrequency[orderIndex];
                var interpolation = indices.NormalisedLineSpectralFrequencyInterpolation * (frequencies[orderIndex] - previous);
                interpolated[orderIndex] = (short)(previous + (interpolation >> InterpolationQuarters));
            }

            SilkNormalisedLineSpectralFrequency.ToFilter(predictors, interpolated, order);
        }
        else
        {
            predictors.AsSpan(SilkConstants.MaximumLinearPredictionOrder, order).CopyTo(predictors);
        }

        frequencies[..order].CopyTo(channel.PreviousNormalisedLineSpectralFrequency);
        if (channel.LossCount == 0)
        {
            return;
        }

        SilkLinearPrediction.BandwidthExpand(predictors.AsSpan(0, order), order, SilkConstants.BandwidthExpansionAfterLoss);
        SilkLinearPrediction.BandwidthExpand(predictors.AsSpan(SilkConstants.MaximumLinearPredictionOrder, order), order, SilkConstants.BandwidthExpansionAfterLoss);
    }

    /// <summary>Works out the pitch lag of each subframe from the first lag and the contour.</summary>
    /// <param name="channel">The channel.</param>
    private static void DecodePitch(SilkChannel channel)
    {
        var indices = channel.Indices;
        var rate = channel.SampleRateKilohertz;
        var longFrame = channel.SubframeCount == SilkConstants.MaximumSubframes;
        var offsets = GetPitchOffsets(rate, longFrame, out var contours);
        var minimum = MinimumLagMilliseconds * rate;
        var maximum = MaximumLagMilliseconds * rate;
        var lag = minimum + indices.LagIndex;
        for (var subframeIndex = 0; subframeIndex < channel.SubframeCount; subframeIndex++)
        {
            channel.Parameters.PitchLags[subframeIndex] = Math.Clamp(lag + offsets[(subframeIndex * contours) + indices.ContourIndex], minimum, maximum);
        }
    }

    /// <summary>Gets the table of pitch lag offsets for a rate and frame size.</summary>
    /// <param name="rate">The rate in kHz.</param>
    /// <param name="longFrame">Whether the frame is 20 ms.</param>
    /// <param name="contours">Receives the offsets in a row of the table.</param>
    /// <returns>The offsets, a row for each subframe.</returns>
    private static ReadOnlySpan<sbyte> GetPitchOffsets(int rate, bool longFrame, out int contours)
    {
        if (rate == SilkConstants.NarrowbandKilohertz)
        {
            contours = longFrame ? ContoursNarrow : ContoursNarrow10Milliseconds;
            return longFrame ? SilkTables.PitchOffsetsNarrow : SilkTables.PitchOffsets10MillisecondsNarrow;
        }

        contours = longFrame ? ContoursWide : Contours10Milliseconds;
        return longFrame ? SilkTables.PitchOffsets : SilkTables.PitchOffsets10Milliseconds;
    }

    /// <summary>Looks up the long-term prediction filter of each subframe and its scale.</summary>
    /// <param name="channel">The channel.</param>
    private static void DecodeLongTermPrediction(SilkChannel channel)
    {
        var indices = channel.Indices;
        var parameters = channel.Parameters;
        var codebook = GetLongTermPredictionFilters(indices.PeriodicityIndex);
        for (var subframeIndex = 0; subframeIndex < channel.SubframeCount; subframeIndex++)
        {
            for (var index = 0; index < SilkConstants.LongTermPredictionOrder; index++)
            {
                var coefficient = codebook[(indices.LongTermPredictionFilters[subframeIndex] * SilkConstants.LongTermPredictionOrder) + index];
                parameters.LongTermPredictionCoefficients[(subframeIndex * SilkConstants.LongTermPredictionOrder) + index] = (short)(coefficient << LongTermPredictionShift);
            }
        }

        parameters.LongTermPredictionScaleFixedPoint14 = SilkTables.LongTermPredictionScales[indices.LongTermPredictionScaleIndex];
    }

    /// <summary>Gets the codebook of long-term prediction filters for a periodicity.</summary>
    /// <param name="periodicity">The periodicity index.</param>
    /// <returns>The filters, five taps each.</returns>
    private static ReadOnlySpan<sbyte> GetLongTermPredictionFilters(int periodicity) => periodicity switch
    {
        0 => SilkTables.LongTermPredictionFilters0,
        1 => SilkTables.LongTermPredictionFilters1,
        _ => SilkTables.LongTermPredictionFilters2,
    };
}
