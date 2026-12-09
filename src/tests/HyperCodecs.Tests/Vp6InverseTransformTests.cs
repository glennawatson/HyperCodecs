// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Checks that the eight-lane VP6 inverse transform matches the one-value-at-a-time transform.</summary>
public sealed class Vp6InverseTransformTests
{
    /// <summary>The coefficients in a block.</summary>
    private const int BlockLength = Vp6Geometry.BlockSize * Vp6Geometry.BlockSize;

    /// <summary>The stride of the test plane, wider than a block so rows are not contiguous.</summary>
    private const int Stride = 24;

    /// <summary>The offset of the block in the test plane.</summary>
    private const int Offset = 3;

    /// <summary>The blocks tried for each combination.</summary>
    private const int Blocks = 400;

    /// <summary>The span of small coefficient values.</summary>
    private const int SmallSpan = 64;

    /// <summary>One in this many coefficients is coded.</summary>
    private const int CodedOneIn = 3;

    /// <summary>The seed of the random blocks.</summary>
    private const uint Seed = 11;

    /// <summary>Checks that a block coding only its first coefficient matches the full passes over the whole 16-bit range.</summary>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Transform_FirstCoefficientOnly_MatchesTheScalarTransform(bool isIntra)
    {
        const int Step = 7;
        const int PlaneLength = Offset + ((Vp6Geometry.BlockSize - 1) * Stride) + Vp6Geometry.BlockSize;
        var random = new Vp6TestRandom(Seed);
        var mismatches = 0;
        for (var first = (int)short.MinValue; first <= short.MaxValue; first += Step)
        {
            var plane = new byte[PlaneLength];
            for (var index = 0; index < plane.Length; index++)
            {
                plane[index] = (byte)random.Next(byte.MaxValue + 1);
            }

            var scalarPlane = plane.ToArray();
            var coefficients = new short[BlockLength];
            coefficients[0] = (short)first;
            Vp6InverseTransform.Transform(plane, Offset, Stride, coefficients.ToArray(), isIntra);
            Vp6InverseTransform.TransformScalar(scalarPlane, Offset, Stride, coefficients, isIntra);
            mismatches += plane.AsSpan().SequenceEqual(scalarPlane) ? 0 : 1;
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Checks random blocks, small and full range, sparse and dense, stored and added.</summary>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    /// <param name="fullRange">Whether coefficients span the full 16-bit range, which makes the first pass wrap.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task TransformLanes_RandomBlocks_MatchesTheScalarTransform(bool isIntra, bool fullRange)
    {
        var random = new Vp6TestRandom(Seed);
        var mismatches = 0;
        for (var trial = 0; trial < Blocks; trial++)
        {
            mismatches += CountMismatches(random, isIntra, fullRange);
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Builds a random block and plane, runs every path over them and counts the paths that differ from the one-value path.</summary>
    /// <param name="random">The source of the block and plane.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    /// <param name="fullRange">Whether coefficients span the full 16-bit range.</param>
    /// <returns>The number of paths whose plane differs.</returns>
    private static int CountMismatches(Vp6TestRandom random, bool isIntra, bool fullRange)
    {
        const int PlaneLength = Offset + ((Vp6Geometry.BlockSize - 1) * Stride) + Vp6Geometry.BlockSize;
        var coefficients = new short[BlockLength];
        for (var index = 0; index < BlockLength; index++)
        {
            if (random.Next(CodedOneIn) == 0)
            {
                coefficients[index] = (short)(fullRange ? random.Next(short.MinValue, short.MaxValue + 1) : random.Next(-SmallSpan, SmallSpan));
            }
        }

        var plane = new byte[PlaneLength];
        for (var index = 0; index < plane.Length; index++)
        {
            plane[index] = (byte)random.Next(byte.MaxValue + 1);
        }

        var scalarPlane = plane.ToArray();
        Vp6InverseTransform.TransformScalar(scalarPlane, Offset, Stride, coefficients.ToArray(), isIntra);
        var mismatches = 0;
        mismatches += Differs(plane, scalarPlane, coefficients, static (destination, block, intra) => Vp6InverseTransform.TransformLanes(destination, Offset, Stride, block, intra), isIntra);
        mismatches += Differs(plane, scalarPlane, coefficients, static (destination, block, intra) => Vp6InverseTransform.Transform(destination, Offset, Stride, block, intra, true), isIntra);
        mismatches += Differs(plane, scalarPlane, coefficients, static (destination, block, intra) => Vp6InverseTransform.Transform(destination, Offset, Stride, block, intra, false), isIntra);
        mismatches += Differs(plane, scalarPlane, coefficients, static (destination, block, intra) => Vp6InverseTransform.Transform(destination, Offset, Stride, block, intra), isIntra);
        return mismatches;
    }

    /// <summary>Runs one path over copies of the plane and block and compares its plane with the expected one.</summary>
    /// <param name="plane">The plane before the transform.</param>
    /// <param name="expected">The plane the one-value path produced.</param>
    /// <param name="coefficients">The block before the transform.</param>
    /// <param name="path">The path to run.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    /// <returns>1 when the plane differs, otherwise 0.</returns>
    private static int Differs(byte[] plane, byte[] expected, short[] coefficients, Action<byte[], short[], bool> path, bool isIntra)
    {
        var copy = plane.ToArray();
        path(copy, coefficients.ToArray(), isIntra);
        return copy.AsSpan().SequenceEqual(expected) ? 0 : 1;
    }
}
