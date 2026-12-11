// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Measures samples against the reference audio from independent decoders.</summary>
internal static class AudioTestMetrics
{
    /// <summary>The number of decibels in a tenfold energy ratio.</summary>
    private const double DecibelsPerDecade = 10D;

    /// <summary>Measures a signal's root mean square level.</summary>
    /// <param name="samples">The signal samples.</param>
    /// <returns>The level, with full scale being 1.</returns>
    internal static double RootMeanSquare(ReadOnlySpan<float> samples)
    {
        double energy = 0;
        foreach (var sample in samples)
        {
            energy += sample * sample;
        }

        return Math.Sqrt(energy / samples.Length);
    }

    /// <summary>Compares the reference signal energy with the error over the samples the signals share.</summary>
    /// <param name="decoded">The decoded samples.</param>
    /// <param name="reference">The reference samples.</param>
    /// <returns>The ratio in decibels, or positive infinity when the error is zero.</returns>
    internal static double SignalToError(ReadOnlySpan<float> decoded, ReadOnlySpan<float> reference)
    {
        var count = Math.Min(decoded.Length, reference.Length);
        double signal = 0;
        double error = 0;
        for (var index = 0; index < count; index++)
        {
            var difference = decoded[index] - reference[index];
            signal += reference[index] * reference[index];
            error += difference * difference;
        }

        return error == 0 ? double.PositiveInfinity : DecibelsPerDecade * Math.Log10(signal / error);
    }
}
