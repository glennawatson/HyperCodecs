// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that the inverse transform gives the same values with the widest vectors as with 128 bit vectors, and when each is chosen.</summary>
public sealed class H265TransformVectorTests
{
    /// <summary>The shift that scales the result of the second stage of an 8 bit transform.</summary>
    private const int RowShift = 12;

    /// <summary>The prime that spreads the coefficient values.</summary>
    private const int Spread = 37;

    /// <summary>The number of different coefficient values.</summary>
    private const int Values = 201;

    /// <summary>The offset that makes the coefficient values negative as well as positive.</summary>
    private const int Centre = 100;

    /// <summary>Checks that each combination of acceleration, block side and vector width chooses the right routines.</summary>
    /// <param name="accelerated">Whether the processor accelerates vectors.</param>
    /// <param name="side">The block side.</param>
    /// <param name="lanes">The 32 bit values in the widest vector.</param>
    /// <param name="expected">Whether the wide routines are used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 16, 8, true)]
    [Arguments(true, 4, 8, false)]
    [Arguments(false, 16, 8, false)]
    [Arguments(false, 4, 8, false)]
    public async Task UseWideVectors_NeedsAccelerationAndAWholeVectorInARow(bool accelerated, int side, int lanes, bool expected) =>
        await Assert.That(H265Transform.UseWideVectors(accelerated, side, lanes)).IsEqualTo(expected);

    /// <summary>Checks that both stages give the same values with and without the widest vectors, for blocks and extents of several sizes.</summary>
    /// <param name="log2Size">The base 2 logarithm of the block side.</param>
    /// <param name="lastColumn">The last column that holds coefficients.</param>
    /// <param name="lastRow">The last row that holds coefficients.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(4, 15, 15)]
    [Arguments(4, 3, 7)]
    [Arguments(5, 31, 31)]
    [Arguments(5, 7, 3)]
    public async Task Stages_GiveTheSameValuesWithAndWithoutTheWidestVectors(int log2Size, int lastColumn, int lastRow)
    {
        var straight = Transform(log2Size, new(lastColumn, lastRow), wide: false);
        var wide = Transform(log2Size, new(lastColumn, lastRow), wide: true);
        await Assert.That(wide.AsSpan().SequenceEqual(straight)).IsTrue();
        await Assert.That(Array.Exists(straight, static value => value != 0)).IsTrue();
    }

    /// <summary>Runs both stages over a block of spread coefficients.</summary>
    /// <param name="log2Size">The base 2 logarithm of the block side.</param>
    /// <param name="extent">The columns and rows that hold coefficients.</param>
    /// <param name="wide">Whether to use the widest vectors.</param>
    /// <returns>The residual.</returns>
    private static int[] Transform(int log2Size, H265BlockExtent extent, bool wide)
    {
        var side = 1 << log2Size;
        var block = new int[side * side];
        for (var row = 0; row <= extent.LastRow; row++)
        {
            for (var column = 0; column <= extent.LastColumn; column++)
            {
                block[(row * side) + column] = (((row * side) + column) * Spread % Values) - Centre;
            }
        }

        var table = new H265TransformTable(H265TransformMatrix.DiscreteCosineTransformWide(), H265TransformMatrix.Side, H265TransformMatrix.Side >> log2Size);
        var scratch = new int[side * side];
        H265Transform.Columns(block, scratch, side, table, extent, wide);
        var residual = new int[side * side];
        H265Transform.Rows(residual, scratch, side, table, (extent.LastColumn, RowShift), wide);
        return residual;
    }
}
