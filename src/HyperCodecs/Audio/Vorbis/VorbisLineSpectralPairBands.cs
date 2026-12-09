// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Vorbis;

/// <summary>Maps linear spectrum lines to the discrete Bark scale in Vorbis I §6.2.3.</summary>
internal static class VorbisLineSpectralPairBands
{
    /// <summary>The rounded multiplier for the first arctangent in the Vorbis Bark equation.</summary>
    private const double FirstWeight = 13.1;

    /// <summary>The frequency scale of the first arctangent.</summary>
    private const double FirstScale = 0.00074;

    /// <summary>The rounded multiplier for the second arctangent in the Vorbis Bark equation.</summary>
    private const double SecondWeight = 2.24;

    /// <summary>The scale of the squared frequency in the second arctangent.</summary>
    private const double SecondScale = 0.0000000185;

    /// <summary>The weight of the linear frequency contribution.</summary>
    private const double LinearScale = 0.0001;

    /// <summary>The scale applied to cosines in the LSP products.</summary>
    private const double CosineScale = 2;

    /// <summary>Precalculates the occupied Bark bands without keeping one value per spectrum line.</summary>
    /// <param name="rate">The floor's analysis sample rate in Hz.</param>
    /// <param name="barkSize">The number of steps on its Bark frequency axis.</param>
    /// <param name="halfBlock">The number of spectrum lines in a block.</param>
    /// <returns>The nonempty Bark bands in spectrum order.</returns>
    internal static ReadOnlyMemory<VorbisLineSpectralPairBand> Create(int rate, int barkSize, int halfBlock)
    {
        const double Half = 0.5;
        var nyquist = rate * Half;
        var frequencyStep = nyquist / halfBlock;
        var barkScale = barkSize / ToBark(nyquist);
        var bands = new VorbisLineSpectralPairBand[Math.Min(halfBlock, barkSize)];
        var count = 0;
        var previous = 0;
        for (var index = 1; index < halfBlock; index++)
        {
            var mapped = Math.Min(barkSize - 1, (int)(ToBark(index * frequencyStep) * barkScale));
            if (mapped == previous)
            {
                continue;
            }

            bands[count] = new(index, TwiceCosine(previous, barkSize));
            count++;
            previous = mapped;
        }

        bands[count] = new(halfBlock, TwiceCosine(previous, barkSize));
        return bands.AsMemory(0, count + 1);
    }

    /// <summary>Applies one gain to each Bark run, using a vector loop for wide runs.</summary>
    /// <param name="spectrum">The channel's residue after coupling.</param>
    /// <param name="bands">The nonempty Bark bands.</param>
    /// <param name="gains">One decoded gain per band.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Multiply(Span<float> spectrum, ReadOnlySpan<VorbisLineSpectralPairBand> bands, ReadOnlySpan<float> gains) =>
        Multiply(spectrum, bands, gains, Vector.IsHardwareAccelerated);

    /// <summary>Applies one gain to each Bark run.</summary>
    /// <param name="spectrum">The channel's residue after coupling.</param>
    /// <param name="bands">The nonempty Bark bands.</param>
    /// <param name="gains">One decoded gain per band.</param>
    /// <param name="vectors">Whether wide runs use vectors; tests pass both values.</param>
    internal static void Multiply(Span<float> spectrum, ReadOnlySpan<VorbisLineSpectralPairBand> bands, ReadOnlySpan<float> gains, bool vectors)
    {
        var start = 0;
        for (var index = 0; index < bands.Length; index++)
        {
            var end = bands[index].End;
            MultiplyBand(spectrum[start..end], gains[index], vectors);
            start = end;
        }
    }

    /// <summary>Computes the corrected Bark equation, with the linear term outside both arctangents.</summary>
    /// <param name="frequency">The frequency in Hz.</param>
    /// <returns>The corresponding Bark coordinate.</returns>
    private static double ToBark(double frequency) =>
        (FirstWeight * Math.Atan(FirstScale * frequency)) + (SecondWeight * Math.Atan(SecondScale * frequency * frequency)) + (LinearScale * frequency);

    /// <summary>Calculates the doubled cosine used by the line spectral pair products.</summary>
    /// <param name="index">The discrete Bark coordinate.</param>
    /// <param name="size">The number of Bark steps.</param>
    /// <returns>The cosine input for both products.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double TwiceCosine(int index, int size) => CosineScale * Math.Cos(Math.PI * index / size);

    /// <summary>Scales a contiguous run of spectrum lines.</summary>
    /// <param name="values">The samples to scale in place.</param>
    /// <param name="gain">The common linear gain.</param>
    /// <param name="vectors">Whether a wide run uses vectors.</param>
    private static void MultiplyBand(Span<float> values, float gain, bool vectors)
    {
        var index = 0;
        var width = Vector<float>.Count;
        if (vectors && values.Length >= width)
        {
            var scale = new Vector<float>(gain);
            for (; index <= values.Length - width; index += width)
            {
                var scaled = new Vector<float>(values[index..]) * scale;
                scaled.CopyTo(values[index..]);
            }
        }

        for (; index < values.Length; index++)
        {
            values[index] *= gain;
        }
    }
}
