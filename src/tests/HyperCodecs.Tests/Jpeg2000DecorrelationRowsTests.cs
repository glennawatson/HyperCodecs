// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the row helpers of the array decorrelation on rows that are not a whole number of vectors.</summary>
public sealed class Jpeg2000DecorrelationRowsTests
{
    /// <summary>The row length, which leaves a tail after every vector width.</summary>
    private const int Length = 7;

    /// <summary>The matrix coefficient.</summary>
    private const double Weight = 0.5;

    /// <summary>Starts a row with the first weighted input.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Multiply_RowWithATail_ScalesEverySample()
    {
        var input = Input();
        var row = new double[Length];

        Jpeg2000DecorrelationRows.Multiply(row, input, Weight);

        await Assert.That(row.SequenceEqual(input.Select(static value => value * Weight))).IsTrue();
    }

    /// <summary>Adds the weighted input to a row that is not a whole number of vectors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MultiplyAdd_RowWithATail_AddsEverySample()
    {
        var input = Input();
        var row = new double[Length];
        Array.Fill(row, 1.0);

        Jpeg2000DecorrelationRows.MultiplyAdd(row, input, Weight);

        await Assert.That(row.SequenceEqual(input.Select(static value => 1.0 + (value * Weight)))).IsTrue();
    }

    /// <summary>Builds distinct input samples.</summary>
    /// <returns>The samples.</returns>
    private static double[] Input() => [.. Enumerable.Range(1, Length).Select(static value => (double)value)];
}
