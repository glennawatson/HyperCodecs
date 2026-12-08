// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Dsp;
using HyperCodecs.Flac;
using HyperCodecs.Vorbis;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar paths of the audio helpers give the same results, so each host runs both whatever hardware it has.</summary>
public sealed class VectorScalarParityTests
{
    /// <summary>The seed of the generated samples.</summary>
    private const int Seed = 20_270_615;

    /// <summary>The largest magnitude of a 32 bit sample whose sum and difference still fit a 32 bit word.</summary>
    private const int NarrowLimit = 1 << 28;

    /// <summary>The shift that turns a narrow sample into a difference of about 33 bits.</summary>
    private const int WidenShift = 3;

    /// <summary>The scale from 16 bit samples to floats.</summary>
    private const float Scale = 1F / 32_768F;

    /// <summary>The steps of a spectrum value.</summary>
    private const int SpectrumSteps = 2_000;

    /// <summary>The most two transform results may differ.</summary>
    private const float Tolerance = 1e-4F;

    /// <summary>The most lines in one Bark run of the test.</summary>
    private const int LongestRun = 20;

    /// <summary>The number of Bark runs of the test.</summary>
    private const int Runs = 9;

    /// <summary>The steps of a gain.</summary>
    private const int GainSteps = 100;

    /// <summary>Checks that stereo is separated and decorrelated the same way with and without vectors.</summary>
    /// <param name="size">The samples in each channel.</param>
    /// <param name="alternatives">Whether the decorrelated planes are built.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(3, true)]
    [Arguments(4, false)]
    [Arguments(4, true)]
    [Arguments(5, true)]
    [Arguments(17, false)]
    [Arguments(17, true)]
    [Arguments(100, true)]
    public async Task GatherStereo_VectorsAndScalar_BuildTheSamePlanes(int size, bool alternatives)
    {
        var random = new SeededRandom(Seed + size);
        var samples = Integers(random, size * FlacChannelEncoding.Stereo, NarrowLimit);
        var vectors = new int[FlacChannelEncoding.StereoPlanes * size];
        var scalar = new int[vectors.Length];
        FlacChannelEncoding.GatherStereo(samples, vectors, size, alternatives, vectors: true);
        FlacChannelEncoding.GatherStereo(samples, scalar, size, alternatives, vectors: false);
        await Assert.That(vectors.SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Checks that stereo output is converted and interleaved the same way with and without vectors.</summary>
    /// <param name="size">The samples in each channel.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(4)]
    [Arguments(7)]
    [Arguments(64)]
    [Arguments(101)]
    public async Task WriteStereo_VectorsAndScalar_WriteTheSameSamples(int size)
    {
        var random = new SeededRandom(Seed + size);
        var left = Integers(random, size, NarrowLimit);
        var right = Integers(random, size, NarrowLimit);
        var vectors = new float[size * FlacChannelEncoding.Stereo];
        var scalar = new float[vectors.Length];
        FlacPcmOutput.WriteStereo(left, right, Scale, vectors, vectors: true);
        FlacPcmOutput.WriteStereo(left, right, Scale, scalar, vectors: false);
        await Assert.That(vectors.SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Checks that wide stereo is restored the same way with and without vectors.</summary>
    /// <param name="size">The samples in each channel.</param>
    /// <param name="assignment">The stereo assignment.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1, FlacWideStereo.LeftSide)]
    [Arguments(9, FlacWideStereo.LeftSide)]
    [Arguments(9, FlacWideStereo.SideRight)]
    [Arguments(9, FlacWideStereo.MidSide)]
    [Arguments(64, FlacWideStereo.MidSide)]
    [Arguments(67, FlacWideStereo.SideRight)]
    public async Task Restore_VectorsAndScalar_GiveTheSameChannels(int size, int assignment)
    {
        var random = new SeededRandom(Seed + size + assignment);
        var side = new long[size];
        for (var index = 0; index < size; index++)
        {
            side[index] = (long)random.Next(-NarrowLimit, NarrowLimit) << WidenShift;
        }

        var plane = Integers(random, size, NarrowLimit);
        var (vectorLeft, vectorRight) = (plane.ToArray(), plane.ToArray());
        var (scalarLeft, scalarRight) = (plane.ToArray(), plane.ToArray());
        FlacWideStereo.Restore(side, vectorLeft, vectorRight, assignment, vectors: true);
        FlacWideStereo.Restore(side, scalarLeft, scalarRight, assignment, vectors: false);
        await Assert.That(vectorLeft.SequenceEqual(scalarLeft)).IsTrue();
        await Assert.That(vectorRight.SequenceEqual(scalarRight)).IsTrue();
    }

    /// <summary>Checks that the inverse transform agrees with and without vectors.</summary>
    /// <param name="size">The number of coefficients.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(64)]
    [Arguments(256)]
    public async Task Inverse_VectorsAndScalar_AgreeWithinRounding(int size)
    {
        var random = new SeededRandom(Seed + size);
        var spectrum = new float[size];
        for (var index = 0; index < size; index++)
        {
            spectrum[index] = random.Next(-SpectrumSteps, SpectrumSteps) / (float)SpectrumSteps;
        }

        var vectors = new float[size + size];
        var scalar = new float[vectors.Length];
        new InverseModifiedDiscreteCosineTransform(size) { UseVectors = true }.Inverse(spectrum, vectors);
        new InverseModifiedDiscreteCosineTransform(size) { UseVectors = false }.Inverse(spectrum, scalar);
        var worst = 0F;
        for (var index = 0; index < vectors.Length; index++)
        {
            worst = Math.Max(worst, Math.Abs(vectors[index] - scalar[index]));
        }

        await Assert.That(worst).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks that Bark runs of every width are scaled the same way with and without vectors.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Multiply_VectorsAndScalar_ScaleTheSameRuns()
    {
        var random = new SeededRandom(Seed);
        var bands = new VorbisLineSpectralPairBand[Runs];
        var gains = new float[Runs];
        var end = 0;
        for (var index = 0; index < Runs; index++)
        {
            end += random.Next(1, LongestRun);
            bands[index] = new(end, 0D);
            gains[index] = random.Next(1, GainSteps) / (float)GainSteps;
        }

        var source = new float[end];
        for (var index = 0; index < end; index++)
        {
            source[index] = random.Next(-SpectrumSteps, SpectrumSteps) / (float)SpectrumSteps;
        }

        var vectors = source.ToArray();
        var scalar = source.ToArray();
        VorbisLineSpectralPairBands.Multiply(vectors, bands, gains, vectors: true);
        VorbisLineSpectralPairBands.Multiply(scalar, bands, gains, vectors: false);
        await Assert.That(vectors.SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Makes random whole numbers.</summary>
    /// <param name="random">The random numbers.</param>
    /// <param name="count">How many.</param>
    /// <param name="limit">The largest magnitude.</param>
    /// <returns>The numbers.</returns>
    private static int[] Integers(SeededRandom random, int count, int limit)
    {
        var values = new int[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = random.Next(-limit, limit);
        }

        return values;
    }
}
