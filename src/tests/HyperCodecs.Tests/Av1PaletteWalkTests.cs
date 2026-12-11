// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks diagonal order independently of the AV1 reader and writer.</summary>
public sealed class Av1PaletteWalkTests
{
    /// <summary>Checks that a rectangular map skips its literal and stops at its last row.</summary>
    /// <param name="cancellationToken">Cancels the traversal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Walk_Rectangle_VisitsDiagonalsFromRightToLeft(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 2;
        const int SecondColumn = 2;
        var positions = new List<Av1PalettePosition>();
        var walk = new Av1PaletteWalk(new(Width, Height), cancellationToken);
        while (walk.MoveNext())
        {
            positions.Add(walk.Current);
        }

        Av1PalettePosition[] expected = [new(0, 1), new(1, 0), new(0, SecondColumn), new(1, 1), new(1, SecondColumn)];
        await Assert.That(positions.SequenceEqual(expected)).IsTrue();
    }
}
