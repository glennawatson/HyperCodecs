// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>
/// Comfort noise for the SILK layer: while frames arrive without voice activity it keeps a smoothed estimate of the background's spectrum
/// and loudness, and when a frame is lost it plays noise made from that estimate.
/// </summary>
internal static class SilkComfortNoiseGeneration
{
    /// <summary>The seed the noise generator starts from.</summary>
    private const int InitialSeed = 3_176_576;

    /// <summary>The smoothing of the spectrum estimate, 0.25 in Q16.</summary>
    private const int FrequencySmoothing = 16_348;

    /// <summary>The smoothing of the gain estimate, 0.25 to the power of a quarter in Q16.</summary>
    private const int GainSmoothing = 4_634;

    /// <summary>The largest index of the excitation buffer, as a mask.</summary>
    private const int BufferMask = 255;

    /// <summary>The bits of the generator's number that pick an excitation sample.</summary>
    private const int IndexShift = 24;

    /// <summary>The bits the gain is shifted down by before it scales the excitation.</summary>
    private const int GainShift = 4;

    /// <summary>The bits of the filtered signal.</summary>
    private const int SignalBits = 4;

    /// <summary>The bits the synthesised sample is shifted down by to reach 16 bits.</summary>
    private const int OutputShift = 6;

    /// <summary>Spreads the smoothed spectrum evenly and clears the smoothed gain.</summary>
    /// <param name="channel">The channel.</param>
    internal static void Reset(SilkChannel channel)
    {
        var comfortNoiseGeneration = channel.ComfortNoiseGeneration;
        var step = short.MaxValue / (channel.LinearPredictionOrder + 1);
        var accumulated = 0;
        for (var index = 0; index < channel.LinearPredictionOrder; index++)
        {
            accumulated += step;
            comfortNoiseGeneration.SmoothedFrequencies[index] = (short)accumulated;
        }

        comfortNoiseGeneration.SmoothedGainFixedPoint16 = 0;
        comfortNoiseGeneration.RandomSeed = InitialSeed;
    }

    /// <summary>Updates the background estimate from a frame without voice activity, and adds comfort noise when the packet was lost.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">The decoded frame, to which the noise is added.</param>
    /// <param name="length">The samples of the frame.</param>
    internal static void Apply(SilkChannel channel, Span<short> frame, int length)
    {
        var comfortNoiseGeneration = channel.ComfortNoiseGeneration;
        if (channel.SampleRateKilohertz != comfortNoiseGeneration.SampleRateKilohertz)
        {
            Reset(channel);
            comfortNoiseGeneration.SampleRateKilohertz = channel.SampleRateKilohertz;
        }

        if (channel.LossCount == 0 && channel.PreviousSignalType == SilkConstants.TypeNoVoiceActivity)
        {
            Update(channel);
        }

        if (channel.LossCount != 0)
        {
            AddNoise(channel, frame, length);
        }
        else
        {
            comfortNoiseGeneration.SynthesisState.AsSpan(0, channel.LinearPredictionOrder).Clear();
        }
    }

    /// <summary>Folds a frame without voice activity into the background estimate.</summary>
    /// <param name="channel">The channel.</param>
    private static void Update(SilkChannel channel)
    {
        var comfortNoiseGeneration = channel.ComfortNoiseGeneration;
        var gains = channel.Parameters.Gains;
        for (var index = 0; index < channel.LinearPredictionOrder; index++)
        {
            var frequencyDifference = channel.PreviousNormalisedLineSpectralFrequency[index] - comfortNoiseGeneration.SmoothedFrequencies[index];
            comfortNoiseGeneration.SmoothedFrequencies[index] += (short)SilkMath.MultiplyWordBottom(frequencyDifference, FrequencySmoothing);
        }

        var loudest = FindLoudest(gains, channel.SubframeCount);
        var length = channel.SubframeLength;
        comfortNoiseGeneration.Excitation.AsSpan(0, (channel.SubframeCount - 1) * length).CopyTo(comfortNoiseGeneration.Excitation.AsSpan(length));
        channel.Excitation.AsSpan(loudest * length, length).CopyTo(comfortNoiseGeneration.Excitation);
        for (var subframeIndex = 0; subframeIndex < channel.SubframeCount; subframeIndex++)
        {
            comfortNoiseGeneration.SmoothedGainFixedPoint16 += SilkMath.MultiplyWordBottom(gains[subframeIndex] - comfortNoiseGeneration.SmoothedGainFixedPoint16, GainSmoothing);
        }
    }

    /// <summary>Finds the subframe with the highest gain.</summary>
    /// <param name="gains">The gains of the subframes.</param>
    /// <param name="count">The subframes.</param>
    /// <returns>The index of the loudest subframe; the first if all are zero.</returns>
    private static int FindLoudest(ReadOnlySpan<int> gains, int count)
    {
        var loudest = 0;
        var maximumGain = 0;
        for (var index = 0; index < count; index++)
        {
            if (gains[index] <= maximumGain)
            {
                continue;
            }

            maximumGain = gains[index];
            loudest = index;
        }

        return loudest;
    }

    /// <summary>Synthesises noise from the background estimate and adds it to a frame.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="length">The samples of the frame.</param>
    private static void AddNoise(SilkChannel channel, Span<short> frame, int length)
    {
        var comfortNoiseGeneration = channel.ComfortNoiseGeneration;
        var order = channel.LinearPredictionOrder;
        Span<int> signal = stackalloc int[SilkConstants.MaximumFrameLength + SilkConstants.MaximumLinearPredictionOrder];
        Span<short> filter = stackalloc short[SilkConstants.MaximumLinearPredictionOrder];
        GenerateExcitation(comfortNoiseGeneration, signal[SilkConstants.MaximumLinearPredictionOrder..], length);
        SilkNormalisedLineSpectralFrequency.ToFilter(filter, comfortNoiseGeneration.SmoothedFrequencies, order);
        comfortNoiseGeneration.SynthesisState.AsSpan(0, SilkConstants.MaximumLinearPredictionOrder).CopyTo(signal);
        for (var index = 0; index < length; index++)
        {
            var sum = order >> 1;
            for (var orderIndex = 0; orderIndex < order; orderIndex++)
            {
                sum = SilkMath.MultiplyAddWordBottom(sum, signal[SilkConstants.MaximumLinearPredictionOrder + index - 1 - orderIndex], filter[orderIndex]);
            }

            signal[SilkConstants.MaximumLinearPredictionOrder + index] += sum << SignalBits;
            frame[index] = (short)SilkMath.Saturate16(frame[index] + SilkMath.RoundShift(sum, OutputShift));
        }

        signal.Slice(length, SilkConstants.MaximumLinearPredictionOrder).CopyTo(comfortNoiseGeneration.SynthesisState);
    }

    /// <summary>Picks random samples of the excitation buffer, scaled by the smoothed gain.</summary>
    /// <param name="comfortNoiseGeneration">The comfort noise state.</param>
    /// <param name="residual">Receives the excitation.</param>
    /// <param name="length">The samples.</param>
    private static void GenerateExcitation(SilkComfortNoiseGenerationState comfortNoiseGeneration, Span<int> residual, int length)
    {
        var mask = BufferMask;
        while (mask > length)
        {
            mask >>= 1;
        }

        var seed = comfortNoiseGeneration.RandomSeed;
        for (var index = 0; index < length; index++)
        {
            seed = SilkMath.Random(seed);
            var excitation = comfortNoiseGeneration.Excitation[(seed >> IndexShift) & mask];
            residual[index] = (short)SilkMath.Saturate16(SilkMath.MultiplyWord(excitation, comfortNoiseGeneration.SmoothedGainFixedPoint16 >> GainShift));
        }

        comfortNoiseGeneration.RandomSeed = seed;
    }
}
