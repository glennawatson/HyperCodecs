// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks that VP8 motion predictors follow the sign convention of the reference each neighbor used.</summary>
public sealed class Vp8MotionContextTests
{
    /// <summary>The size of the buffer the boolean reader consumes.</summary>
    private const int Capacity = 8;

    /// <summary>The horizontal displacement of the neighbor.</summary>
    private const int Horizontal = 5;

    /// <summary>The vertical displacement of the neighbor.</summary>
    private const int Vertical = 3;

    /// <summary>Checks that a neighbor that used the alternate reference with the opposite sign contributes a negated vector.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NeighborWithOppositeSign_ContributesANegatedVector()
    {
        var choice = ReadWithAlternateNeighbor(alternateBias: true);
        await Assert.That(choice.Nearest).IsEqualTo(new(-Horizontal, -Vertical));
    }

    /// <summary>Checks that a neighbor with the same sign convention contributes its vector unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NeighborWithSameSign_ContributesItsVector()
    {
        var choice = ReadWithAlternateNeighbor(alternateBias: false);
        await Assert.That(choice.Nearest).IsEqualTo(new(Horizontal, Vertical));
    }

    /// <summary>Reads a mode for a last-reference block whose upper neighbor used the alternate reference.</summary>
    /// <param name="alternateBias">Whether the alternate reference reverses motion.</param>
    /// <returns>The choice that was read.</returns>
    private static Vp8MotionChoice ReadWithAlternateNeighbor(bool alternateBias)
    {
        var intra = new Vp8MotionBlock(Vp8Reference.Intra, default, Vp8InterMode.Zero);
        var above = new Vp8MotionBlock(Vp8Reference.Alternate, new(Horizontal, Vertical), Vp8InterMode.New);
        var update = new Vp8ReferenceUpdate(true, false, false, 0, 0, false, alternateBias, false);
        var reader = new Vp8Boolean(new byte[Capacity]);
        return Vp8MotionContext.Read(ref reader, new(above, intra, intra), Vp8Reference.Last, update);
    }
}
