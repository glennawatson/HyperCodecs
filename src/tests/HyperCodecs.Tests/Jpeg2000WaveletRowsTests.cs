// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies row-wise Annex F synthesis, including symmetric extension and rolling cache reuse.</summary>
public sealed class Jpeg2000WaveletRowsTests
{
    /// <summary>The number of generated origins and decomposition shapes to check.</summary>
    private const int Iterations = 240;

    /// <summary>Compares the reversible lifting result with the full-plane transform for generated geometry.</summary>
    /// <param name="token">Cancels coefficient generation and reconstruction.</param>
    [Test]
    public void Read_ReversibleWavelet_MatchesFullPlane(CancellationToken token) =>
        Shapes().Sample(shape => Verify53(shape, token), iter: Iterations, threads: 1);

    /// <summary>Compares the irreversible lifting result and checks that sequential delivery reads each coefficient once.</summary>
    /// <param name="token">Cancels coefficient generation and reconstruction.</param>
    [Test]
    public void Read_IrreversibleWavelet_MatchesFullPlane(CancellationToken token) =>
        Shapes().Sample(shape => Verify97(shape, token), iter: Iterations, threads: 1);

    /// <summary>Checks full-range reversible arithmetic at both phases of an isolated sample and mirrored edges.</summary>
    /// <param name="width">The component width.</param>
    /// <param name="height">The component height.</param>
    /// <param name="origin">The origin on both axes.</param>
    /// <param name="levels">The decomposition count.</param>
    /// <param name="token">Cancels synthesis.</param>
    /// <returns>The exact row comparison.</returns>
    [Test]
    [Arguments(1U, 1U, 0U, 1)]
    [Arguments(1U, 1U, 1U, 3)]
    [Arguments(1U, 513U, 0U, 6)]
    [Arguments(65U, 1U, 1U, 6)]
    [Arguments(66U, 513U, 1U, 6)]
    [Arguments(65U, 512U, 0U, 0)]
    public async Task Read_DegenerateAndTallComponents_MatchesFullPlane(uint width, uint height, uint origin, int levels, CancellationToken token)
    {
        var shape = new Shape(new(origin, origin, origin + width, origin + height), levels);
        await Assert.That(Verify53(shape, token)).IsTrue();
        await Assert.That(Verify97(shape, token)).IsTrue();
    }

    /// <summary>Rejects an unrepresentable row cache before allocating sample storage.</summary>
    /// <returns>The format error assertion.</returns>
    [Test]
    public async Task Prepare_OversizedRowCache_RejectsBeforeAllocation() =>
        await Assert.That(PrepareOversized).Throws<InvalidDataException>();

    /// <summary>Measures the cache for a line wider than one cache array can represent.</summary>
    private static void PrepareOversized()
    {
        Span<Jpeg2000WaveletRowsResolution> layout = stackalloc Jpeg2000WaveletRowsResolution[1];
        _ = Jpeg2000WaveletRows.Prepare<int>(new(0, 0, int.MaxValue, 1), layout);
    }

    /// <summary>Generates plane sizes, absolute grid origins and decomposition counts independently.</summary>
    /// <returns>The generated coefficient geometries.</returns>
    private static Gen<Shape> Shapes()
    {
        const uint MaximumOrigin = 31;
        const uint MaximumSide = 93;
        return Gen.Select(
            Gen.UInt[0, MaximumOrigin],
            Gen.UInt[0, MaximumOrigin],
            Gen.UInt[1, MaximumSide],
            Gen.UInt[1, MaximumSide],
            Gen.Int[0, Jpeg2000Header.MaximumLevels],
            static (left, top, width, height, levels) => new Shape(new(left, top, left + width, top + height), levels));
    }

    /// <summary>Compares the reversible rows with the existing full-plane lifting implementation.</summary>
    /// <param name="shape">The absolute grid bounds and levels.</param>
    /// <param name="token">Cancels synthesis.</param>
    /// <returns>Whether every integer sample agrees.</returns>
    private static bool Verify53(Shape shape, CancellationToken token)
    {
        const uint CoefficientStep = 2_654_435_761U;
        var size = shape.Bounds.Size;
        var packed = new int[size.Width * size.Height];
        for (var index = 0; index < packed.Length; index++)
        {
            packed[index] = unchecked((int)((uint)index * CoefficientStep));
        }

        var expected = packed.AsSpan().ToArray();
        Jpeg2000Wavelet.Reconstruct(expected, shape.Bounds, shape.Levels, token);
        return MatchesRows(packed, expected, shape, token);
    }

    /// <summary>Compares irreversible rows before rounding or clipping to native integer samples.</summary>
    /// <param name="shape">The absolute grid bounds and levels.</param>
    /// <param name="token">Cancels synthesis.</param>
    /// <returns>Whether every floating-point sample agrees.</returns>
    private static bool Verify97(Shape shape, CancellationToken token)
    {
        const float Scale = 0.1875F;
        const int Stride = 31;
        var size = shape.Bounds.Size;
        var packed = new float[size.Width * size.Height];
        for (var index = 0; index < packed.Length; index++)
        {
            packed[index] = (sbyte)(index * Stride) * Scale;
        }

        var expected = packed.AsSpan().ToArray();
        Jpeg2000Wavelet97.Reconstruct(expected, shape.Bounds, shape.Levels, token);
        return MatchesRows(packed, expected, shape, token);
    }

    /// <summary>Drains the rolling cache and verifies its results and reads at every row.</summary>
    /// <typeparam name="T">The coefficient type.</typeparam>
    /// <param name="packed">The reference subband coefficients.</param>
    /// <param name="expected">The full-plane transform output.</param>
    /// <param name="shape">The effective output bounds and levels.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>Whether the samples agree and no input samples were read twice.</returns>
    private static bool MatchesRows<T>(ReadOnlySpan<T> packed, ReadOnlySpan<T> expected, Shape shape, CancellationToken token)
        where T : unmanaged, IEquatable<T>
    {
        var (bounds, levels) = shape;
        Span<Jpeg2000WaveletRowsResolution> storage = stackalloc Jpeg2000WaveletRowsResolution[Jpeg2000Header.MaximumDecodedLevels + 1];
        var layout = storage[..(levels + 1)];
        var capacity = Jpeg2000WaveletRows.Prepare<T>(bounds, layout);
        var cache = new Jpeg2000WaveletRowsWorkspace<T>(layout, new T[capacity.Samples], new uint[capacity.Tags], new T[capacity.Line]);
        scoped var source = new Jpeg2000PackedWaveletInput<T>(packed, bounds, levels);
        var width = bounds.Size.Width;
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            var actual = Jpeg2000WaveletRows.Read(cache, ref source, y, token);
            if (!actual.SequenceEqual(expected.Slice((int)(y - bounds.Top) * width, width)))
            {
                return false;
            }
        }

        return source.SamplesRead == packed.Length;
    }

    /// <summary>Specifies an absolute coefficient grid and its wavelet depth.</summary>
    /// <param name="Bounds">The output bounds.</param>
    /// <param name="Levels">The number of decompositions.</param>
    private readonly record struct Shape(Jpeg2000Bounds Bounds, int Levels);
}
