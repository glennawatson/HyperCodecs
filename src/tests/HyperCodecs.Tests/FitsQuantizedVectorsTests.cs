// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector restore kernels agree with the scalar formula.</summary>
public sealed class FitsQuantizedVectorsTests
{
    /// <summary>The number of words, which is a whole number of vectors.</summary>
    private const int WordCount = 16;

    /// <summary>The marker for undefined samples.</summary>
    private const int Blank = -5;

    /// <summary>The marker for exact zero.</summary>
    private const int ZeroCode = -6;

    /// <summary>The seed of the generator.</summary>
    private const int Seed = 0x2F4B;

    /// <summary>The scale of the grid.</summary>
    private const double Scale = 0.25;

    /// <summary>The zero point of the grid.</summary>
    private const double Zero = 1.5;

    /// <summary>Restores doubles with the portable kernel for every marker combination.</summary>
    /// <param name="dithered">Whether noise is applied.</param>
    /// <param name="useBlank">Whether a blank marker is set.</param>
    /// <param name="useZero">Whether a zero marker is set.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(true, true, true)]
    [Arguments(false, true, false)]
    public async Task RestorePortable_Double_MatchesScalar(bool dithered, bool useBlank, bool useZero)
    {
        var (words, noise, grid) = Build(dithered, useBlank, useZero);
        var actual = new double[WordCount];
        FitsQuantizedVectors.RestorePortable(words, actual, noise, grid);
        await Assert.That(actual.AsSpan().SequenceEqual(Expected<double>(words, noise, grid))).IsTrue();
    }

    /// <summary>Restores floats with the portable kernel for every marker combination.</summary>
    /// <param name="dithered">Whether noise is applied.</param>
    /// <param name="useBlank">Whether a blank marker is set.</param>
    /// <param name="useZero">Whether a zero marker is set.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, true, true)]
    public async Task RestorePortable_Single_MatchesScalar(bool dithered, bool useBlank, bool useZero)
    {
        var (words, noise, grid) = Build(dithered, useBlank, useZero);
        var actual = new float[WordCount];
        FitsQuantizedVectors.RestorePortable(words, actual, noise, grid);
        await Assert.That(actual.AsSpan().SequenceEqual(Expected<float>(words, noise, grid))).IsTrue();
    }

    /// <summary>Restores with the AVX kernel when the processor has it, and with the portable kernel otherwise.</summary>
    /// <param name="dithered">Whether noise is applied.</param>
    /// <param name="useBlank">Whether a blank marker is set.</param>
    /// <param name="useZero">Whether a zero marker is set.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, true, true)]
    public async Task Restore_BothTypes_MatchesScalar(bool dithered, bool useBlank, bool useZero)
    {
        var (words, noise, grid) = Build(dithered, useBlank, useZero);
        var doubles = new double[WordCount];
        var singles = new float[WordCount];
        var restoredDoubles = FitsQuantizedVectors.Restore(words, doubles, noise, grid);
        var restoredSingles = FitsQuantizedVectors.Restore(words, singles, noise, grid);
        if (Avx.IsSupported)
        {
            FitsQuantizedVectors.RestoreAvx(words, doubles, noise, grid);
            FitsQuantizedVectors.RestoreAvx(words, singles, noise, grid);
            restoredDoubles = WordCount;
            restoredSingles = WordCount;
        }

        await Assert.That(restoredDoubles).IsEqualTo(restoredSingles);
        await Assert.That(restoredDoubles == 0 || doubles.AsSpan().SequenceEqual(Expected<double>(words, noise, grid))).IsTrue();
        await Assert.That(restoredSingles == 0 || singles.AsSpan().SequenceEqual(Expected<float>(words, noise, grid))).IsTrue();
    }

    /// <summary>Builds the inputs.</summary>
    /// <param name="dithered">Whether noise is applied.</param>
    /// <param name="useBlank">Whether a blank marker is set.</param>
    /// <param name="useZero">Whether a zero marker is set.</param>
    /// <returns>The words, the noise and the grid.</returns>
    private static (int[] Words, float[] Noise, FitsQuantizedVectorsGrid Grid) Build(bool dithered, bool useBlank, bool useZero)
    {
        var random = new SeededRandom(Seed);
        var words = new int[WordCount];
        var noise = dithered ? new float[WordCount] : [];
        for (var index = 0; index < WordCount; index++)
        {
            words[index] = random.Next(-0x100, 0x100);
            if (dithered)
            {
                noise[index] = random.Next(0, 0x100) / (float)0x100;
            }
        }

        words[1] = Blank;
        words[WordCount - 1] = ZeroCode;
        return (words, noise, new(Scale, Zero, useBlank ? Blank : null, useZero ? ZeroCode : null));
    }

    /// <summary>Computes the expected values one sample at a time.</summary>
    /// <typeparam name="T">The output type.</typeparam>
    /// <param name="words">The quantized words.</param>
    /// <param name="noise">The optional noise.</param>
    /// <param name="grid">The grid.</param>
    /// <returns>The expected values.</returns>
    private static T[] Expected<T>(int[] words, float[] noise, in FitsQuantizedVectorsGrid grid)
        where T : unmanaged, System.Numerics.IFloatingPointIeee754<T>
    {
        var values = new T[words.Length];
        for (var index = 0; index < words.Length; index++)
        {
            var value = (double)words[index];
            if (noise.Length != 0)
            {
                value = (value - noise[index]) + FitsQuantizedVectors.HalfStep;
            }

            var restored = (value * grid.Scale) + grid.Zero;
            if (words[index] == grid.ZeroMarker)
            {
                restored = 0;
            }

            values[index] = words[index] == grid.Blank ? T.NaN : T.CreateTruncating(restored);
        }

        return values;
    }
}
