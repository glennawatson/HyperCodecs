// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the picture order count syntax comparison that finds the first slice of a new picture.</summary>
public sealed class H264OrderCountDifferenceTests
{
    /// <summary>The number of order count fields.</summary>
    private const int Fields = 4;

    /// <summary>The index of the bottom delta.</summary>
    private const int Bottom = 2;

    /// <summary>The index of delta 0.</summary>
    private const int Delta0 = 3;

    /// <summary>The index of delta 1.</summary>
    private const int Delta1 = 4;

    /// <summary>The value of a field that differs.</summary>
    private const int Other = 7;

    /// <summary>Checks that a difference in any one of the four order count fields, and only in those, makes the slices differ.</summary>
    /// <param name="field">Which field differs: 0 for none, 1 to 4 for the least significant bits, the bottom delta, delta 0 and delta 1.</param>
    /// <param name="expected">Whether the slices differ.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, true)]
    [Arguments(2, true)]
    [Arguments(3, true)]
    [Arguments(4, true)]
    public async Task DiffersInOrderCount_ComparesEachField(int field, bool expected)
    {
        var previous = new H264PictureIdentifier(0, false, false, 0, 0, 0, 0, 0, 0, 0);
        var values = new int[Fields + 1];
        values[field] = Other;
        var current = new H264PictureIdentifier(0, false, false, 0, values[1], values[Bottom], values[Delta0], values[Delta1], 0, 0);
        await Assert.That(H264FullDecoder.DiffersInOrderCount(current, previous)).IsEqualTo(expected);
    }
}
