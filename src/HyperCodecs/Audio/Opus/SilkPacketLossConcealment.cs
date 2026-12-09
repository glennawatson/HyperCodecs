// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>
/// Packet loss concealment for the SILK layer (RFC 6716 section 4.4): after each good frame the pitch, the long-term and short-term
/// filters and the gains are kept, and a lost frame is made by running those filters on noise or on the last pitch pulse, fading as the loss goes on.
/// </summary>
internal static class SilkPacketLossConcealment
{
    /// <summary>The number of levels of attenuation.</summary>
    private const int Attenuations = 2;

    /// <summary>The bandwidth expansion of the filter in each lost frame, 0.99 in Q16.</summary>
    private const int FilterExpansion = 64_881;

    /// <summary>The lowest pitch gain a concealed voiced frame starts with, 0.7 in Q14.</summary>
    private const int PitchGainStartMinimum = 11_469;

    /// <summary>The highest pitch gain a concealed voiced frame starts with, 0.95 in Q14.</summary>
    private const int PitchGainStartMaximum = 15_565;

    /// <summary>The highest pitch lag in milliseconds.</summary>
    private const int MaximumPitchLagMilliseconds = 18;

    /// <summary>The samples of past excitation the noise is picked from.</summary>
    private const int RandomBufferSize = 128;

    /// <summary>The mask of an index into the noise buffer.</summary>
    private const int RandomBufferMask = RandomBufferSize - 1;

    /// <summary>The log2 of the inverse filter gain above which the noise is not reduced.</summary>
    private const int InverseGainHighLogarithm = 3;

    /// <summary>The log2 of the inverse filter gain below which the noise is not reduced further.</summary>
    private const int InverseGainLowLogarithm = 8;

    /// <summary>The slow rise of the pitch lag in each subframe of a lost frame, 0.01 in Q16.</summary>
    private const int PitchDrift = 655;

    /// <summary>The lowest scale of the noise of a voiced frame, 0.2 in Q14.</summary>
    private const int MinimumRandomScale = 3277;

    /// <summary>One, in Q14.</summary>
    private const int OneFixedPoint14 = 1 << 14;

    /// <summary>The bits of the gain in the concealed signal.</summary>
    private const int GainBits = 6;

    /// <summary>The samples of a subframe the state assumes before any frame is decoded.</summary>
    private const int InitialSubframeLength = 20;

    /// <summary>The fractional bits of the pitch lag.</summary>
    private const int LagBits = 8;

    /// <summary>The bits the frame length is shifted up by to give half a frame as the starting pitch lag, in Q8.</summary>
    private const int InitialLagShift = LagBits - 1;

    /// <summary>The fractional bits of the scale that raises a weak long-term filter.</summary>
    private const int LowScaleBits = 10;

    /// <summary>The fractional bits of the scale that lowers a strong long-term filter.</summary>
    private const int HighScaleBits = 14;

    /// <summary>The fractional bits the inverse of a gain is computed in.</summary>
    private const int ConcealInverseBits = 46;

    /// <summary>The bits the extended excitation is shifted up by.</summary>
    private const int ExcitationShift = 2;

    /// <summary>The bits of headroom the energy is normalised to before it is divided.</summary>
    private const int EnergyHeadroomBits = 24;

    /// <summary>The bits the root of the energy ratio is shifted up by to give a gain in Q16.</summary>
    private const int RatioShift = 4;

    /// <summary>The factor the slope of the fade-in is steepened by, as a shift.</summary>
    private const int SlopeShift = 2;

    /// <summary>The fractional bits of the fade-in gain.</summary>
    private const int FadeBits = 16;

    /// <summary>The fractional bits of the weights that fade the long-term filter and the noise.</summary>
    private const int FadeWeightBits = 15;

    /// <summary>The bits a scaled signal is shifted down by to reach the scale of the samples.</summary>
    private const int ScaleShift = 8;

    /// <summary>Gets how the long-term filter fades in each lost frame, in Q15: first lost frame then every one after.</summary>
    private static ReadOnlySpan<short> HarmonicAttenuation => [0x7EB8, 0x798A];

    /// <summary>Gets how the noise fades in each lost voiced frame, in Q15.</summary>
    private static ReadOnlySpan<short> VoicedNoiseAttenuation => [0x798A, 0x6666];

    /// <summary>Gets how the noise fades in each lost unvoiced frame, in Q15.</summary>
    private static ReadOnlySpan<short> UnvoicedNoiseAttenuation => [0x7EB8, 0x7333];

    /// <summary>Sets the concealment state to what it is before any frame.</summary>
    /// <param name="channel">The channel.</param>
    internal static void Reset(SilkChannel channel)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        packetLossConcealment.PitchLagFixedPoint8 = channel.FrameLength << InitialLagShift;
        packetLossConcealment.PreviousGains[0] = SilkChannel.UnityGain;
        packetLossConcealment.PreviousGains[1] = SilkChannel.UnityGain;
        packetLossConcealment.SubframeLength = InitialSubframeLength;
        packetLossConcealment.SubframeCount = SilkConstants.Pair;
    }

    /// <summary>Either keeps the parameters of a good frame, or makes up a lost frame.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">The frame; for a lost frame it receives the concealed signal.</param>
    /// <param name="lost">Whether the frame is lost.</param>
    internal static void Process(SilkChannel channel, Span<short> frame, bool lost)
    {
        if (channel.SampleRateKilohertz != channel.PacketLossConcealment.SampleRateKilohertz)
        {
            Reset(channel);
            channel.PacketLossConcealment.SampleRateKilohertz = channel.SampleRateKilohertz;
        }

        if (lost)
        {
            Conceal(channel, frame);
            channel.LossCount++;
        }
        else
        {
            Update(channel);
        }
    }

    /// <summary>Blends a good frame in after a concealed one, so a sudden jump in loudness does not click.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">The decoded frame, changed in place.</param>
    /// <param name="length">The samples of the frame.</param>
    internal static void GlueFrames(SilkChannel channel, Span<short> frame, int length)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        if (channel.LossCount != 0)
        {
            packetLossConcealment.ConcealedEnergy = SilkLinearPrediction.SumSquaresShift(frame[..length], out var shift);
            packetLossConcealment.ConcealedEnergyShift = shift;
            packetLossConcealment.LastFrameLost = true;
            return;
        }

        if (packetLossConcealment.LastFrameLost)
        {
            FadeIn(packetLossConcealment, frame, length);
        }

        packetLossConcealment.LastFrameLost = false;
    }

    /// <summary>Keeps the parameters of a good frame that a lost one is made from.</summary>
    /// <param name="channel">The channel.</param>
    private static void Update(SilkChannel channel)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        var parameters = channel.Parameters;
        var subframes = channel.SubframeCount;
        channel.PreviousSignalType = channel.Indices.SignalType;
        if (channel.Indices.SignalType == SilkConstants.TypeVoiced)
        {
            KeepPitch(channel);
        }
        else
        {
            packetLossConcealment.PitchLagFixedPoint8 = (channel.SampleRateKilohertz * MaximumPitchLagMilliseconds) << LagBits;
            Array.Clear(packetLossConcealment.LongTermPredictionCoefficients);
        }

        parameters.Predictors.AsSpan(SilkConstants.MaximumLinearPredictionOrder, channel.LinearPredictionOrder).CopyTo(packetLossConcealment.PreviousLinearPrediction);
        packetLossConcealment.PreviousLongTermPredictionScaleFixedPoint14 = parameters.LongTermPredictionScaleFixedPoint14;
        packetLossConcealment.PreviousGains[0] = parameters.Gains[subframes - SilkConstants.Pair];
        packetLossConcealment.PreviousGains[1] = parameters.Gains[subframes - 1];
        packetLossConcealment.SubframeLength = channel.SubframeLength;
        packetLossConcealment.SubframeCount = subframes;
    }

    /// <summary>Finds the subframe with a pitch pulse that has the strongest long-term filter and keeps its pitch and filter.</summary>
    /// <param name="channel">The channel.</param>
    private static void KeepPitch(SilkChannel channel)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        var parameters = channel.Parameters;
        var subframes = channel.SubframeCount;
        var best = 0;
        for (var subframeIndex = 0; subframeIndex * channel.SubframeLength < parameters.PitchLags[subframes - 1] && subframeIndex != subframes; subframeIndex++)
        {
            var sum = 0;
            for (var index = 0; index < SilkConstants.LongTermPredictionOrder; index++)
            {
                sum += parameters.LongTermPredictionCoefficients[((subframes - 1 - subframeIndex) * SilkConstants.LongTermPredictionOrder) + index];
            }

            if (sum <= best)
            {
                continue;
            }

            best = sum;
            packetLossConcealment.PitchLagFixedPoint8 = parameters.PitchLags[subframes - 1 - subframeIndex] << LagBits;
        }

        Array.Clear(packetLossConcealment.LongTermPredictionCoefficients);
        packetLossConcealment.LongTermPredictionCoefficients[SilkConstants.LongTermPredictionCentre] = (short)best;
        if (best < PitchGainStartMinimum)
        {
            ScaleCoefficients(packetLossConcealment.LongTermPredictionCoefficients, (PitchGainStartMinimum << LowScaleBits) / Math.Max(best, 1), LowScaleBits);
        }
        else if (best > PitchGainStartMaximum)
        {
            ScaleCoefficients(packetLossConcealment.LongTermPredictionCoefficients, (PitchGainStartMaximum << HighScaleBits) / Math.Max(best, 1), HighScaleBits);
        }
    }

    /// <summary>Multiplies the long-term filter by a scale.</summary>
    /// <param name="coefficients">The filter, changed in place.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="bits">The fractional bits of the scale.</param>
    private static void ScaleCoefficients(short[] coefficients, int scale, int bits)
    {
        for (var coefficientIndex = 0; coefficientIndex < coefficients.Length; coefficientIndex++)
        {
            coefficients[coefficientIndex] = (short)(SilkMath.MultiplyBottoms(coefficients[coefficientIndex], scale) >> bits);
        }
    }

    /// <summary>Makes up a lost frame.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">Receives the signal.</param>
    private static void Conceal(SilkChannel channel, Span<short> frame)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        Span<int> previousGainFixedPoint10 = stackalloc int[SilkConstants.Pair];
        previousGainFixedPoint10[0] = packetLossConcealment.PreviousGains[0] >> GainBits;
        previousGainFixedPoint10[1] = packetLossConcealment.PreviousGains[1] >> GainBits;
        if (channel.FirstFrameAfterReset)
        {
            Array.Clear(packetLossConcealment.PreviousLinearPrediction);
        }

        var noiseStart = FindNoiseStart(channel, previousGainFixedPoint10);
        var attenuation = Math.Min(Attenuations - 1, channel.LossCount);
        int harmonic = HarmonicAttenuation[attenuation];
        int noiseGain = (channel.PreviousSignalType == SilkConstants.TypeVoiced ? VoicedNoiseAttenuation : UnvoicedNoiseAttenuation)[attenuation];
        SilkLinearPrediction.BandwidthExpand(packetLossConcealment.PreviousLinearPrediction, channel.LinearPredictionOrder, FilterExpansion);
        Span<short> filter = stackalloc short[SilkConstants.MaximumLinearPredictionOrder];
        packetLossConcealment.PreviousLinearPrediction.AsSpan(0, channel.LinearPredictionOrder).CopyTo(filter);
        var randomScale = packetLossConcealment.RandomScaleFixedPoint14;
        if (channel.LossCount == 0)
        {
            randomScale = FirstLossScale(channel, ref noiseGain);
        }

        var state = new ConcealState(randomScale, noiseGain, harmonic, noiseStart);
        Synthesize(channel, frame, filter, state, previousGainFixedPoint10[1]);
    }

    /// <summary>Picks the quieter of the last two subframes of excitation as the source of noise.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="gainFixedPoint10">The gains of the last two subframes, in Q10.</param>
    /// <returns>Where in the excitation the noise is taken from.</returns>
    private static int FindNoiseStart(SilkChannel channel, ReadOnlySpan<int> gainFixedPoint10)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        var length = packetLossConcealment.SubframeLength;
        Span<short> scaled = stackalloc short[SilkConstants.Pair * SilkConstants.MaximumSubframeLength];
        for (var pairIndex = 0; pairIndex < SilkConstants.Pair; pairIndex++)
        {
            for (var index = 0; index < length; index++)
            {
                var excitation = channel.Excitation[index + ((pairIndex + packetLossConcealment.SubframeCount - SilkConstants.Pair) * length)];
                scaled[(pairIndex * length) + index] = (short)SilkMath.Saturate16(SilkMath.MultiplyWord(excitation, gainFixedPoint10[pairIndex]) >> ScaleShift);
            }
        }

        var energy1 = SilkLinearPrediction.SumSquaresShift(scaled[..length], out var shift1);
        var energy2 = SilkLinearPrediction.SumSquaresShift(scaled.Slice(length, length), out var shift2);
        var subframe = (energy1 >> shift2) < (energy2 >> shift1) ? packetLossConcealment.SubframeCount - 1 : packetLossConcealment.SubframeCount;
        return Math.Max(0, (subframe * length) - RandomBufferSize);
    }

    /// <summary>Works out the scale of the noise of the first lost frame, which depends on how voiced the last frame was.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="noiseGain">The attenuation of the noise, which is lowered for an unvoiced frame with a strong filter.</param>
    /// <returns>The scale of the noise, in Q14.</returns>
    private static int FirstLossScale(SilkChannel channel, ref int noiseGain)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        if (channel.PreviousSignalType == SilkConstants.TypeVoiced)
        {
            var scale = OneFixedPoint14;
            foreach (var tap in packetLossConcealment.LongTermPredictionCoefficients)
            {
                scale -= tap;
            }

            scale = Math.Max(MinimumRandomScale, scale);
            return (short)(SilkMath.MultiplyBottoms(scale, packetLossConcealment.PreviousLongTermPredictionScaleFixedPoint14) >> 14);
        }

        var inverseGain = SilkLinearPrediction.InversePredictionGain(packetLossConcealment.PreviousLinearPrediction, channel.LinearPredictionOrder);
        var down = Math.Min((1 << 30) >> InverseGainHighLogarithm, inverseGain);
        down = Math.Max((1 << 30) >> InverseGainLowLogarithm, down);
        down = SilkMath.ShiftLeft(down, InverseGainHighLogarithm);
        noiseGain = SilkMath.MultiplyWordBottom(down, noiseGain) >> 14;
        return OneFixedPoint14;
    }

    /// <summary>Runs the long-term filter on noise, then the short-term filter on that, to make the concealed frame.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">Receives the signal.</param>
    /// <param name="filter">The short-term filter, in Q12.</param>
    /// <param name="state">How the noise and the long-term filter fade.</param>
    /// <param name="gainFixedPoint10">The gain of the last subframe, in Q10.</param>
    private static void Synthesize(SilkChannel channel, Span<short> frame, ReadOnlySpan<short> filter, ConcealState state, int gainFixedPoint10)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        var memory = channel.LongTermPredictionMemoryLength;
        Span<short> whitened = stackalloc short[SilkConstants.MaximumFrameLength];
        Span<int> signal = stackalloc int[SilkConstants.Pair * SilkConstants.MaximumFrameLength];
        var lag = SilkMath.RoundShift(packetLossConcealment.PitchLagFixedPoint8, LagBits);
        var start = memory - lag - channel.LinearPredictionOrder - SilkConstants.LongTermPredictionCentre;
        SilkLinearPrediction.AnalysisFilter(whitened[start..], channel.OutputBuffer.AsSpan(start), filter, memory - start, channel.LinearPredictionOrder);
        var inverseGain = Math.Min(SilkMath.InvertScaled(packetLossConcealment.PreviousGains[1], ConcealInverseBits), int.MaxValue >> 1);
        for (var memoryIndex = start + channel.LinearPredictionOrder; memoryIndex < memory; memoryIndex++)
        {
            signal[memoryIndex] = SilkMath.MultiplyWordBottom(inverseGain, whitened[memoryIndex]);
        }

        var seed = packetLossConcealment.RandomSeed;
        var randomScale = state.RandomScale;
        var position = memory;
        for (var subframeIndex = 0; subframeIndex < channel.SubframeCount; subframeIndex++)
        {
            seed = ExtendExcitation(channel, signal, ref position, lag, new(seed, randomScale, state.NoiseStart));
            FadeSubframe(packetLossConcealment, state.HarmonicGain);
            randomScale = SilkMath.MultiplyBottoms(randomScale, state.NoiseGain) >> FadeWeightBits;
            var drifted = SilkMath.MultiplyAddWordBottom(packetLossConcealment.PitchLagFixedPoint8, packetLossConcealment.PitchLagFixedPoint8, PitchDrift);
            packetLossConcealment.PitchLagFixedPoint8 = Math.Min(drifted, (MaximumPitchLagMilliseconds * channel.SampleRateKilohertz) << LagBits);
            lag = SilkMath.RoundShift(packetLossConcealment.PitchLagFixedPoint8, LagBits);
        }

        SynthesizeShortTerm(channel, frame, signal, filter, gainFixedPoint10);
        packetLossConcealment.RandomSeed = seed;
        packetLossConcealment.RandomScaleFixedPoint14 = randomScale;
        Array.Fill(channel.Parameters.PitchLags, lag);
    }

    /// <summary>Applies the long-term filter to noise for one subframe, extending the signal.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="signal">The signal, extended in place.</param>
    /// <param name="position">Where the next sample goes; advanced.</param>
    /// <param name="lag">The pitch lag.</param>
    /// <param name="step">The noise generator's seed, the scale of the noise and where the noise is taken from.</param>
    /// <returns>The generator's seed after the subframe.</returns>
    private static int ExtendExcitation(SilkChannel channel, Span<int> signal, ref int position, int lag, ExcitationStep step)
    {
        var packetLossConcealment = channel.PacketLossConcealment;
        var seed = step.Seed;
        var ahead = position - lag + SilkConstants.LongTermPredictionCentre;
        for (var subframeIndex = 0; subframeIndex < channel.SubframeLength; subframeIndex++)
        {
            var prediction = 2;
            for (var index = 0; index < SilkConstants.LongTermPredictionOrder; index++)
            {
                prediction = SilkMath.MultiplyAddWordBottom(prediction, signal[ahead + subframeIndex - index], packetLossConcealment.LongTermPredictionCoefficients[index]);
            }

            seed = SilkMath.Random(seed);
            var noise = channel.Excitation[step.NoiseStart + ((seed >> 25) & RandomBufferMask)];
            signal[position] = SilkMath.ShiftLeft(SilkMath.MultiplyAddWordBottom(prediction, noise, step.Scale), ExcitationShift);
            position++;
        }

        return seed;
    }

    /// <summary>Lowers the long-term filter for the next subframe.</summary>
    /// <param name="packetLossConcealment">The concealment state.</param>
    /// <param name="harmonicGain">The attenuation, in Q15.</param>
    private static void FadeSubframe(SilkPacketLossConcealmentState packetLossConcealment, int harmonicGain)
    {
        for (var index = 0; index < SilkConstants.LongTermPredictionOrder; index++)
        {
            var faded = SilkMath.MultiplyBottoms(harmonicGain, packetLossConcealment.LongTermPredictionCoefficients[index]);
            packetLossConcealment.LongTermPredictionCoefficients[index] = (short)(faded >> FadeWeightBits);
        }
    }

    /// <summary>Runs the short-term filter over the concealed excitation and scales the result.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="frame">Receives the signal.</param>
    /// <param name="signal">The excitation, which also holds the filter's state.</param>
    /// <param name="filter">The filter, in Q12.</param>
    /// <param name="gainFixedPoint10">The gain, in Q10.</param>
    private static void SynthesizeShortTerm(SilkChannel channel, Span<short> frame, Span<int> signal, ReadOnlySpan<short> filter, int gainFixedPoint10)
    {
        var order = channel.LinearPredictionOrder;
        var state = signal[(channel.LongTermPredictionMemoryLength - SilkConstants.MaximumLinearPredictionOrder)..];
        channel.LinearPredictionState.CopyTo(state);
        for (var frameIndex = 0; frameIndex < channel.FrameLength; frameIndex++)
        {
            var prediction = order >> 1;
            for (var orderIndex = 0; orderIndex < order; orderIndex++)
            {
                prediction = SilkMath.MultiplyAddWordBottom(prediction, state[SilkConstants.MaximumLinearPredictionOrder + frameIndex - 1 - orderIndex], filter[orderIndex]);
            }

            state[SilkConstants.MaximumLinearPredictionOrder + frameIndex] += prediction << 4;
            frame[frameIndex] = (short)SilkMath.Saturate16(SilkMath.RoundShift(SilkMath.MultiplyWord(state[SilkConstants.MaximumLinearPredictionOrder + frameIndex], gainFixedPoint10), ScaleShift));
        }

        state.Slice(channel.FrameLength, SilkConstants.MaximumLinearPredictionOrder).CopyTo(channel.LinearPredictionState);
    }

    /// <summary>Fades a good frame in from the level of the concealed signal before it when it is louder.</summary>
    /// <param name="packetLossConcealment">The concealment state.</param>
    /// <param name="frame">The decoded frame, changed in place.</param>
    /// <param name="length">The samples of the frame.</param>
    private static void FadeIn(SilkPacketLossConcealmentState packetLossConcealment, Span<short> frame, int length)
    {
        var energy = SilkLinearPrediction.SumSquaresShift(frame[..length], out var shift);
        var concealed = packetLossConcealment.ConcealedEnergy;
        if (shift > packetLossConcealment.ConcealedEnergyShift)
        {
            concealed >>= shift - packetLossConcealment.ConcealedEnergyShift;
        }
        else if (shift < packetLossConcealment.ConcealedEnergyShift)
        {
            energy >>= packetLossConcealment.ConcealedEnergyShift - shift;
        }

        if (energy <= concealed)
        {
            return;
        }

        var zeros = SilkMath.LeadingZeros(concealed) - 1;
        concealed = SilkMath.ShiftLeft(concealed, zeros);
        energy >>= Math.Max(EnergyHeadroomBits - zeros, 0);
        var fraction = concealed / Math.Max(energy, 1);
        var gain = SilkMath.ShiftLeft(SilkMath.SquareRootApproximation(fraction), RatioShift);
        var slope = ((1 << FadeBits) - gain) / length;
        slope = SilkMath.ShiftLeft(slope, SlopeShift);
        for (var index = 0; index < length; index++)
        {
            frame[index] = (short)SilkMath.MultiplyWordBottom(gain, frame[index]);
            gain += slope;
            if (gain > 1 << FadeBits)
            {
                break;
            }
        }
    }

    /// <summary>How the noise and the long-term filter fade over a lost frame.</summary>
    /// <param name="RandomScale">The scale of the noise, in Q14.</param>
    /// <param name="NoiseGain">How the noise fades in each subframe, in Q15.</param>
    /// <param name="HarmonicGain">How the long-term filter fades in each subframe, in Q15.</param>
    /// <param name="NoiseStart">Where in the excitation the noise is taken from.</param>
    private readonly record struct ConcealState(int RandomScale, int NoiseGain, int HarmonicGain, int NoiseStart);

    /// <summary>What a subframe of excitation needs to know about the noise.</summary>
    /// <param name="Seed">The noise generator's seed.</param>
    /// <param name="Scale">The scale of the noise, in Q14.</param>
    /// <param name="NoiseStart">Where in the excitation the noise is taken from.</param>
    private readonly record struct ExcitationStep(int Seed, int Scale, int NoiseStart);
}
