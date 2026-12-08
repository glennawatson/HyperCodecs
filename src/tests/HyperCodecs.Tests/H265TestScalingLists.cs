// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The scaling lists the tests write into an H.265 parameter set: each coded matrix either copies an earlier one or carries a ramp of values.</summary>
internal sealed class H265TestScalingLists
{
    /// <summary>The prediction code that picks no reference matrix: the list is coded in full.</summary>
    internal const int Explicit = -1;

    /// <summary>The number of matrices of each size.</summary>
    private const int Matrices = 6;

    /// <summary>The number of sizes.</summary>
    private const int Sizes = 4;

    /// <summary>The index of the 32x32 size.</summary>
    private const int LargestSize = 3;

    /// <summary>The step between the coded matrices of the 32x32 size.</summary>
    private const int LargestStep = 3;

    /// <summary>The number of coefficients of a 4x4 matrix.</summary>
    private const int SmallCoefficients = 16;

    /// <summary>The number of coefficients of a larger matrix.</summary>
    private const int LargeCoefficients = 64;

    /// <summary>Gets the offset of each coded matrix that copies another, by size number times six plus matrix number; matrices that are not listed are coded in full.</summary>
    internal Dictionary<int, int> Prediction { get; init; } = [];

    /// <summary>Writes the lists.</summary>
    /// <param name="bits">The bit writer.</param>
    internal void Write(H264BitWriter bits)
    {
        for (var size = 0; size < Sizes; size++)
        {
            var step = size == LargestSize ? LargestStep : 1;
            for (var matrix = 0; matrix < Matrices; matrix += step)
            {
                WriteMatrix(bits, size, matrix);
            }
        }
    }

    /// <summary>Writes one matrix.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="size">The size number.</param>
    /// <param name="matrix">The matrix number.</param>
    private void WriteMatrix(H264BitWriter bits, int size, int matrix)
    {
        var delta = Prediction.GetValueOrDefault((size * Matrices) + matrix, Explicit);
        bits.WriteFlag(delta == Explicit);
        if (delta != Explicit)
        {
            bits.WriteUnsignedExponentialGolomb((uint)delta);
            return;
        }

        if (size > 1)
        {
            bits.WriteSignedExponentialGolomb(0);
        }

        var count = size == 0 ? SmallCoefficients : LargeCoefficients;
        for (var index = 0; index < count; index++)
        {
            bits.WriteSignedExponentialGolomb(index == 0 ? 0 : 1);
        }
    }
}
